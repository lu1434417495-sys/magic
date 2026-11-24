using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleSkillExpectedOutcomeRequest
{
    internal BattleState State { get; init; }
    internal BattleGridService GridService { get; init; }
    internal BattleDamageResolver DamageResolver { get; init; }
    internal BattleUnitState SourceUnit { get; init; }
    internal SkillDefinition SkillDefinition { get; init; }
    internal BattleCommand Command { get; init; }
    internal BattlePreview Preview { get; init; }
    internal IReadOnlyList<CombatEffectDefinition> EffectDefinitions { get; init; }
    internal int SkillLevel { get; init; }
    internal IReadOnlyDictionary<StringName, SkillDefinition> SkillDefinitions { get; init; }
    internal IReadOnlyDictionary<StringName, ItemDefinition> ItemDefinitions { get; init; }
    internal IReadOnlyDictionary<StringName, BarrierProfileDefinition> BarrierProfileDefinitions { get; init; }
    internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> EquipmentAbilityBindings { get; init; }
    internal bool ActorAlreadyHasActiveAugmentScope { get; init; }
    internal BattleAmbushCommandPlan AmbushPlanOverride { get; init; }
    internal IReadOnlyList<StringName> RandomChainCandidateOverride { get; init; }
    internal int? RandomChainMaxHitsOverride { get; init; }
    internal int? RandomChainMaxAttemptOverride { get; init; }
}

/// Single canonical calculation engine for skill expected outcomes shared by
/// BattleSkillPreviewService (canonical preview emission) and BattleAiScoreService
/// (direct consumption, plus standalone fallback when tests construct bare previews).
internal static partial class BattleSkillExpectedOutcomeCalculator
{
    internal static BattleSkillExpectedOutcomePreview Build(
        BattleSkillExpectedOutcomeRequest request
    )
    {
        if (request == null)
        {
            return new BattleSkillExpectedOutcomePreview();
        }

        BattlePreview preview = request.Preview;
        SkillDefinition skillDefinition = request.SkillDefinition;
        BattleState state = request.State;
        BattleUnitState actor = request.SourceUnit;
        int hitRatePercent = ResolveEstimatedHitRatePercent(preview?.hit_preview);

        List<CombatEffectDefinition> effectiveEffects = FilterRangedWeaponReactionReadinessEffects(
            FilterEffectDefinitionsForSkillLevel(
                request.EffectDefinitions,
                request.SkillLevel,
                actor != null
            ),
            skillDefinition
        );
        IReadOnlyList<StringName> appliedStatusIds = CollectAppliedStatusIds(effectiveEffects);

        CombatDirectionalPiercingDefinition directionalPiercing =
            skillDefinition?.CombatProfile?.DirectionalPiercing;
        CombatLineThroughAttackDefinition lineThroughAttack =
            skillDefinition?.CombatProfile?.LineThroughAttack;
        CombatSequentialLineHitDefinition sequentialLineHit =
            skillDefinition?.CombatProfile?.SequentialLineHit;
        bool usesExactStageExpectedPayoff =
            lineThroughAttack != null || sequentialLineHit != null;
        int hitPayoffProbabilityBasisPoints = usesExactStageExpectedPayoff
            ? 10000
            : ResolveHitPayoffProbabilityBasisPoints(preview?.hit_preview, hitRatePercent);

        if (state == null || actor == null)
        {
            return new BattleSkillExpectedOutcomePreview
            {
                AppliedStatusIds = appliedStatusIds,
                HitRatePercent = hitRatePercent,
                HitPayoffProbabilityBasisPoints = hitPayoffProbabilityBasisPoints,
                UsesExactStageExpectedPayoff = usesExactStageExpectedPayoff,
            };
        }

        var candidateUnits = new List<BattleUnitState>();
        if (preview != null)
        {
            foreach (StringName rawTargetId in preview.TargetUnitIdsTyped)
            {
                StringName targetUnitId = ProgressionDataUtils.to_string_name(rawTargetId);
                if (IsEquipmentRangedSupplementOnlyTarget(request.Command, targetUnitId))
                {
                    continue;
                }
                BattleUnitState candidateUnit = state.GetUnit(targetUnitId);
                if (candidateUnit != null)
                {
                    candidateUnits.Add(candidateUnit);
                }
            }
        }

        bool usesOrderedTargetSlots =
            BattleTargetSlotCostRules.UsesOrderedTargetSlots(skillDefinition);
        IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>> effectTargetPlan =
            directionalPiercing == null && lineThroughAttack == null && sequentialLineHit == null
                ? BuildEffectTargetPlan(actor, skillDefinition, effectiveEffects, candidateUnits)
                : null;
        IReadOnlyList<BattleUnitState> plannedTargets =
            usesOrderedTargetSlots
                ? candidateUnits
                : directionalPiercing == null && lineThroughAttack == null && sequentialLineHit == null
                    ? CollectPlannedTargets(effectiveEffects, effectTargetPlan)
                    : candidateUnits;

        var plannedTargetIds = new List<StringName>(plannedTargets.Count);
        foreach (BattleUnitState plannedTarget in plannedTargets)
        {
            plannedTargetIds.Add(plannedTarget.unit_id);
        }

        int directionalBaseDamagePercent =
            directionalPiercing != null
                ? directionalPiercing.GetBaseDamagePercent(request.SkillLevel)
                : 100;
        CombatEffectDefinition repeatAttackEffect = FindRepeatAttackEffect(effectiveEffects);
        int repeatAttackStageCount =
            repeatAttackEffect != null
                ? Math.Max(preview?.hit_preview?.StageCount ?? 0, 1)
                : 0;

        BattleEquipmentDefenseCommandProjection defenseProjection =
            BuildEquipmentDefenseCommandProjection(
                request,
                effectiveEffects,
                plannedTargets,
                actor,
                repeatAttackStageCount,
                hitRatePercent,
                resolveHitProbabilities: false
            );

        BattleUnitState baseActor = actor;
        if (
            skillDefinition?.CombatProfile?.RearAttack != null
            && preview?.allowed == true
            && preview.resolved_anchor_coord != new Vector2I(-1, -1)
        )
        {
            baseActor = BattleRearAttackRules.ProjectSource(
                baseActor,
                preview.resolved_anchor_coord
            );
        }

        bool hasMeleeProjection =
            request.Command != null
            && (
                request.Command.GetEquipmentDischargePoolId() != ""
                || request.Command.GetEquipmentMeleeBurstSegments() > 0
            );
        BattleUnitState meleeProjectionSource = null;

        // Precompute resource siphon per target occurrence in one detached pass matching BattleAiScoreService.ResourceSiphon.cs.
        IReadOnlyList<(int Drained, int Restored)> resourceSiphonByTargetIndex =
            ComputeResourceSiphonByTarget(request, effectiveEffects, plannedTargetIds, actor);

        var targetOutcomes = new List<BattleTargetExpectedOutcome>(plannedTargets.Count);
        int directionalTargetIndex = 0;
        for (int targetIndex = 0; targetIndex < plannedTargets.Count; targetIndex++)
        {
            BattleUnitState targetUnit = plannedTargets[targetIndex];
            IReadOnlyList<CombatEffectDefinition> targetEffects;
            if (sequentialLineHit != null)
            {
                targetEffects = BuildSequentialLineHitExpectedEffects(
                    effectiveEffects,
                    directionalTargetIndex,
                    preview?.hit_preview
                );
            }
            else if (lineThroughAttack != null)
            {
                targetEffects = BuildLineThroughAttackExpectedEffects(
                    effectiveEffects,
                    lineThroughAttack,
                    request.SkillLevel,
                    directionalTargetIndex,
                    plannedTargets.Count,
                    preview?.hit_preview
                );
            }
            else if (directionalPiercing == null)
            {
                targetEffects = CollectEffectsForTarget(
                    effectiveEffects,
                    effectTargetPlan,
                    targetUnit.unit_id
                );
            }
            else
            {
                targetEffects = BattleDirectionalPiercingRules.BuildDirectionalPiercingEffects(
                    effectiveEffects,
                    directionalBaseDamagePercent / 100.0
                        * BattleDirectionalPiercingRules.GetExpectedDecayMultiplier(
                            directionalPiercing,
                            directionalTargetIndex,
                            hitRatePercent
                        )
                );
            }

            if (targetEffects.Count == 0)
            {
                if (
                    resourceSiphonByTargetIndex != null
                    && targetIndex < resourceSiphonByTargetIndex.Count
                )
                {
                    (int Drained, int Restored) siphon = resourceSiphonByTargetIndex[targetIndex];
                    if (siphon.Drained > 0 || siphon.Restored > 0)
                    {
                        targetOutcomes.Add(
                            new BattleTargetExpectedOutcome
                            {
                                TargetUnitId = targetUnit.unit_id,
                                IsEmpty = true,
                                EnemyMpDrained = siphon.Drained,
                                SelfMpRestored = siphon.Restored,
                            }
                        );
                    }
                }
                continue;
            }
            if (repeatAttackEffect != null)
            {
                targetEffects = BattleRepeatAttackEffectRules.BuildPreviewEffects(
                    targetEffects,
                    repeatAttackEffect,
                    repeatAttackStageCount
                );
            }

            BattleUnitState effectiveSource = baseActor;
            if (hasMeleeProjection)
            {
                if (meleeProjectionSource == null)
                {
                    meleeProjectionSource = baseActor.DuplicateForPreview();
                    if (!request.ActorAlreadyHasActiveAugmentScope)
                    {
                        BattleEquipmentMeleeCommandRules.BeginProjectedMeleeCommand(
                            meleeProjectionSource,
                            request.Command,
                            state,
                            request.EquipmentAbilityBindings,
                            out _,
                            targetEffects
                        );
                    }
                }
                effectiveSource = meleeProjectionSource;
            }

            BattleEquipmentDefenseUnitProjection unitDefenseProjection =
                GetEquipmentDefenseUnitProjection(defenseProjection, targetUnit.unit_id);
            BattleTargetExpectedOutcome targetOutcome = BuildTargetExpectedOutcome(
                request,
                effectiveSource,
                targetUnit,
                targetEffects,
                hitCount: 1,
                defenseProjection: unitDefenseProjection,
                resourceSiphonByTargetIndex: resourceSiphonByTargetIndex,
                targetOccurrenceIndex: targetIndex,
                out BattleUnitState meleeSourceAfter
            );
            if (meleeProjectionSource != null && meleeSourceAfter != null)
            {
                meleeProjectionSource = meleeSourceAfter;
            }
            targetOutcomes.Add(targetOutcome);
            directionalTargetIndex++;
        }

        List<BattleRedirectedDamageExpectedOutcome> redirectedOutcomes =
            BuildRedirectedOutcomes(defenseProjection, plannedTargets, state);

        List<BattleCommandEquipmentStatusExpectedOutcome> commandEquipmentStatusOutcomes =
            BuildCommandEquipmentStatusOutcomes(
                request,
                effectiveEffects,
                plannedTargets,
                actor,
                hitRatePercent,
                defenseProjection
            );

        // Random chain candidate outcomes
        bool isRandomChain =
            skillDefinition?.CombatProfile?.TargetSelectionModeKind
            == BattleTargetSelectionMode.RandomChain;
        var randomChainCandidateIds = new List<StringName>();
        int randomChainMaxHits = 1;
        int randomChainMaxAttempts = 1;
        var randomChainCandidateOutcomes = new List<BattleTargetExpectedOutcome>();
        if (isRandomChain)
        {
            IReadOnlyList<StringName> rawCandidates =
                (request.RandomChainCandidateOverride?.Count ?? 0) > 0
                    ? request.RandomChainCandidateOverride
                    : preview?.RandomChainCandidateUnitIdsTyped;
            foreach (StringName candidateId in rawCandidates ?? Array.Empty<StringName>())
            {
                StringName normalized = ProgressionDataUtils.to_string_name(candidateId);
                if (normalized != "")
                {
                    randomChainCandidateIds.Add(normalized);
                }
            }
            randomChainMaxHits = Math.Max(
                request.RandomChainMaxHitsOverride
                    ?? skillDefinition.CombatProfile.MaxHitsPerTarget,
                1
            );
            randomChainMaxAttempts = Math.Max(
                request.RandomChainMaxAttemptOverride
                    ?? (
                        skillDefinition.CombatProfile.RandomChainAttackCount > 0
                            ? skillDefinition.CombatProfile.RandomChainAttackCount
                            : randomChainCandidateIds.Count * randomChainMaxHits
                    ),
                1
            );
            foreach (StringName candidateId in randomChainCandidateIds)
            {
                BattleUnitState candidateUnit = state.GetUnit(candidateId);
                if (candidateUnit == null)
                {
                    continue;
                }
                BattleUnitState effectiveSource = baseActor;
                if (hasMeleeProjection)
                {
                    if (meleeProjectionSource == null)
                    {
                        meleeProjectionSource = baseActor.DuplicateForPreview();
                        if (!request.ActorAlreadyHasActiveAugmentScope)
                        {
                            BattleEquipmentMeleeCommandRules.BeginProjectedMeleeCommand(
                                meleeProjectionSource,
                                request.Command,
                                state,
                                request.EquipmentAbilityBindings,
                                out _,
                                effectiveEffects
                            );
                        }
                    }
                    effectiveSource = meleeProjectionSource;
                }
                BattleTargetExpectedOutcome candidateOutcome = BuildTargetExpectedOutcome(
                    request,
                    effectiveSource,
                    candidateUnit,
                    effectiveEffects,
                    hitCount: randomChainMaxHits,
                    defenseProjection: null,
                    resourceSiphonByTargetIndex: null,
                    targetOccurrenceIndex: -1,
                    out BattleUnitState meleeSourceAfter
                );
                if (meleeProjectionSource != null && meleeSourceAfter != null)
                {
                    meleeProjectionSource = meleeSourceAfter;
                }
                randomChainCandidateOutcomes.Add(candidateOutcome);
            }
        }

        BattleAmbushExpectedOutcome ambushOutcome = BuildAmbushExpectedOutcome(
            request,
            effectiveEffects,
            actor,
            isRandomChain ? randomChainCandidateIds : plannedTargetIds,
            isRandomChain,
            randomChainMaxAttempts
        );

        ulong stateFingerprint = ComputeStateFingerprint(
            state,
            actor,
            plannedTargetIds,
            randomChainCandidateIds,
            redirectedOutcomes
        );

        return new BattleSkillExpectedOutcomePreview
        {
            PlannedTargetUnitIds = plannedTargetIds.AsReadOnly(),
            TargetOutcomes = targetOutcomes.AsReadOnly(),
            RedirectedOutcomes = redirectedOutcomes.AsReadOnly(),
            CommandEquipmentStatusOutcomes = commandEquipmentStatusOutcomes.AsReadOnly(),
            AmbushOutcome = ambushOutcome,
            HasRandomChainOutcomes = isRandomChain,
            RandomChainCandidateUnitIds = randomChainCandidateIds.AsReadOnly(),
            RandomChainMaxHitsPerTarget = randomChainMaxHits,
            RandomChainMaxAttemptCount = randomChainMaxAttempts,
            RandomChainCandidateOutcomes = randomChainCandidateOutcomes.AsReadOnly(),
            AppliedStatusIds = appliedStatusIds,
            HitRatePercent = hitRatePercent,
            HitPayoffProbabilityBasisPoints = hitPayoffProbabilityBasisPoints,
            UsesExactStageExpectedPayoff = usesExactStageExpectedPayoff,
            StateFingerprint = stateFingerprint,
        };
    }

    internal static IReadOnlyList<CombatEffectDefinition> BuildSequentialLineHitExpectedEffects(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        int targetIndex,
        AttackPreviewData hitPreview
    )
    {
        if (
            targetIndex < 0
            || hitPreview?.Stages == null
            || targetIndex >= hitPreview.Stages.Count
        )
        {
            return Array.Empty<CombatEffectDefinition>();
        }
        AttackPreviewStage stage = hitPreview.Stages[targetIndex];
        double expectedResolutionMultiplier =
            Math.Clamp(stage.ReachProbabilityBasisPoints, 0, 10000) / 10000.0
            * Math.Clamp(stage.HitRatePercent, 0, 100) / 100.0;
        var result = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effect in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effect == null)
            {
                continue;
            }
            result.Add(
                effect.EffectKind == BattleEffectKind.Damage
                    ? effect.WithPreResistanceDamageMultiplier(
                        effect.PreResistanceDamageMultiplier * expectedResolutionMultiplier,
                        1
                    )
                    : effect
            );
        }
        return result.AsReadOnly();
    }

    internal static IReadOnlyList<CombatEffectDefinition> BuildLineThroughAttackExpectedEffects(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        CombatLineThroughAttackDefinition profile,
        int skillLevel,
        int targetIndex,
        int targetCount,
        AttackPreviewData hitPreview
    )
    {
        if (profile == null || targetCount <= 0 || targetIndex < 0 || targetIndex >= targetCount)
        {
            return Array.Empty<CombatEffectDefinition>();
        }

        int intermediateCount = Math.Max(targetCount - 1, 0);
        if (targetIndex < intermediateCount)
        {
            int hitRate = ReadStageHitRate(hitPreview, targetIndex);
            return ScaleLineThroughAttackEffects(
                effectDefinitions,
                profile.IntermediateWeaponDiceMultiplier,
                hitRate / 100.0
            );
        }

        double expectedSuccessfulWeaponDice = 0.0;
        int successCap = profile.GetSuccessfulIntermediateHitBonusCap(skillLevel);
        for (int successCount = 0; successCount <= successCap; successCount++)
        {
            int stageIndex = intermediateCount + successCount;
            if (hitPreview?.Stages == null || stageIndex >= hitPreview.Stages.Count)
            {
                continue;
            }
            AttackPreviewStage stage = hitPreview.Stages[stageIndex];
            expectedSuccessfulWeaponDice +=
                stage.ReachProbabilityBasisPoints / 10000.0
                * stage.HitRatePercent / 100.0
                * profile.GetPrimaryWeaponDiceMultiplier(skillLevel, successCount);
        }
        return ScaleLineThroughAttackEffects(
            effectDefinitions,
            1,
            expectedSuccessfulWeaponDice
        );
    }

    internal static int ResolveEstimatedHitRatePercent(AttackPreviewData hitPreview)
    {
        if (hitPreview == null || hitPreview.IsEmpty)
        {
            return 100;
        }
        if (hitPreview.StageSuccessRates != null && hitPreview.StageSuccessRates.Count > 0)
        {
            int total = 0;
            foreach (int stageRate in hitPreview.StageSuccessRates)
            {
                total += stageRate;
            }
            return Math.Max(RoundToInt((double)total / hitPreview.StageSuccessRates.Count), 0);
        }
        return hitPreview.SuccessRatePercent > 0 ? Math.Max(hitPreview.SuccessRatePercent, 0) : 100;
    }

    internal static int ResolveHitPayoffProbabilityBasisPoints(
        AttackPreviewData hitPreview,
        int fallbackHitRatePercent
    )
    {
        if (
            hitPreview?.RepeatAttackPotentialDamageBasisPoints > 0
            && hitPreview.RepeatAttackExpectedDamageBasisPoints >= 0
        )
        {
            return (int)Math.Clamp(
                (long)hitPreview.RepeatAttackExpectedDamageBasisPoints * 10000L
                    / hitPreview.RepeatAttackPotentialDamageBasisPoints,
                0L,
                10000L
            );
        }
        return Math.Clamp(fallbackHitRatePercent, 0, 100) * 100;
    }

    private static IReadOnlyList<CombatEffectDefinition> ScaleLineThroughAttackEffects(
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        int weaponDiceMultiplier,
        double expectedResolutionMultiplier
    )
    {
        var result = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effect in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effect == null)
            {
                continue;
            }
            CombatEffectDefinition scaled =
                effect.EffectKind == BattleEffectKind.Damage
                    ? effect
                        .WithWeaponDiceMultiplier(Math.Max(weaponDiceMultiplier, 1))
                        .WithPreResistanceDamageMultiplier(
                            effect.PreResistanceDamageMultiplier
                                * Math.Max(expectedResolutionMultiplier, 0.0),
                            Math.Max(weaponDiceMultiplier, 1)
                        )
                    : effect;
            result.Add(scaled);
        }
        return result.AsReadOnly();
    }

    private static int ReadStageHitRate(AttackPreviewData hitPreview, int stageIndex)
    {
        if (
            hitPreview?.Stages == null
            || stageIndex < 0
            || stageIndex >= hitPreview.Stages.Count
        )
        {
            return 0;
        }
        return Math.Clamp(hitPreview.Stages[stageIndex].HitRatePercent, 0, 100);
    }

    private static List<CombatEffectDefinition> FilterEffectDefinitionsForSkillLevel(
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        int skillLevel,
        bool shouldFilter
    )
    {
        var filtered = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition == null)
            {
                continue;
            }
            if (shouldFilter)
            {
                int minLevel = Math.Max(effectDefinition.MinSkillLevel, 0);
                int maxLevel = effectDefinition.MaxSkillLevel;
                if (skillLevel < minLevel || (maxLevel >= 0 && skillLevel > maxLevel))
                {
                    continue;
                }
            }
            filtered.Add(effectDefinition);
        }
        return filtered;
    }

    private static List<CombatEffectDefinition> FilterRangedWeaponReactionReadinessEffects(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        SkillDefinition skillDefinition
    )
    {
        CombatRangedWeaponReactionDefinition profile =
            skillDefinition?.CombatProfile?.RangedWeaponReaction;
        if (profile == null)
        {
            return new List<CombatEffectDefinition>(
                effectDefinitions ?? Array.Empty<CombatEffectDefinition>()
            );
        }
        var filtered = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effect in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effect?.EffectKind == BattleEffectKind.Status
                && effect.StatusId == profile.ReadinessStatusId
            )
            {
                continue;
            }
            filtered.Add(effect);
        }
        return filtered;
    }

    private static IReadOnlyList<StringName> CollectAppliedStatusIds(
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        var result = new List<StringName>();
        var seen = new HashSet<StringName>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition == null)
            {
                continue;
            }
            AddStatusId(result, seen, effectDefinition.StatusId);
            AddStatusId(result, seen, effectDefinition.SaveFailureStatusId);
            AddStatusId(result, seen, effectDefinition.RepeatHitStatusId);
        }
        return result.AsReadOnly();
    }

    private static void AddStatusId(
        List<StringName> result,
        HashSet<StringName> seen,
        StringName statusId
    )
    {
        StringName normalized = ProgressionDataUtils.to_string_name(statusId);
        if (normalized != "" && seen.Add(normalized))
        {
            result.Add(normalized);
        }
    }

    private static bool IsEquipmentRangedSupplementOnlyTarget(
        BattleCommand command,
        StringName targetUnitId
    )
    {
        if (
            command == null
            || command.GetEquipmentRangedAugmentMode() != BattleEquipmentRangedAugmentMode.Scatter
            || targetUnitId == ""
            || !ContainsUnitId(command.GetEquipmentRangedAugmentTargetUnitIds(), targetUnitId)
            || command.target_unit_id == targetUnitId
        )
        {
            return false;
        }
        return !ContainsUnitId(command.TargetUnitIdsTyped, targetUnitId);
    }

    private static bool ContainsUnitId(
        IReadOnlyList<StringName> unitIds,
        StringName targetUnitId
    )
    {
        foreach (StringName unitId in unitIds ?? Array.Empty<StringName>())
        {
            if (unitId == targetUnitId)
            {
                return true;
            }
        }
        return false;
    }

    private static CombatEffectDefinition FindRepeatAttackEffect(
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition?.EffectKind
                is BattleEffectKind.RepeatAttackUntilFail
                    or BattleEffectKind.FixedRepeatAttack
            )
            {
                return effectDefinition;
            }
        }
        return null;
    }

    private static IReadOnlyList<(int Drained, int Restored)>
        ComputeResourceSiphonByTarget(
            BattleSkillExpectedOutcomeRequest request,
            IReadOnlyList<CombatEffectDefinition> effectiveEffects,
            IReadOnlyList<StringName> plannedTargetIds,
            BattleUnitState source
        )
    {
        if (
            request.DamageResolver == null
            || request.State == null
            || request.SkillDefinition == null
            || source == null
            || plannedTargetIds.Count == 0
            || !effectiveEffects.Any(e => e?.ResourceSiphon != null)
        )
        {
            return null;
        }
        var result = new (int Drained, int Restored)[plannedTargetIds.Count];
        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(
            request.State,
            source
        );
        BattleUnitState actor = detached.GetUnit(source.unit_id);
        for (int targetIndex = 0; targetIndex < plannedTargetIds.Count; targetIndex++)
        {
            StringName id = plannedTargetIds[targetIndex];
            BattleUnitState target = detached.GetUnit(id);
            if (target?.IsAlive() != true || target.faction_id == actor.faction_id)
            {
                continue;
            }
            BattleDamagePreviewWorkingSet working = BattleDamagePreviewWorkingSet.FromDetachedState(
                actor,
                target,
                detached.State
            );
            DamageResolutionContext damageContext = DamageResolutionContext
                .ForSkill(request.SkillDefinition.SkillId)
                .WithBattleState(detached.State)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithDetachedPreviewMode();
            int drained = 0;
            int restored = 0;
            foreach (CombatEffectDefinition effect in effectiveEffects)
            {
                if (effect?.ResourceSiphon == null)
                {
                    continue;
                }
                BattleDamagePreviewScoreResult estimate =
                    request.DamageResolver.PreviewDamageScoreOnWorkingSetTyped(
                        working,
                        effect,
                        damageContext,
                        BattleDamagePreviewRollMode.Average,
                        BattleDamagePreviewSaveMode.Expected
                    );
                if (estimate.ResourceTransferKind != "mp")
                {
                    continue;
                }
                drained += Math.Max(0, estimate.ResourceDrained);
                restored += Math.Max(0, estimate.ResourceRestored);
            }
            if (drained > 0 || restored > 0)
            {
                result[targetIndex] = (drained, restored);
            }
        }
        return result;
    }

    private static BattleEquipmentDefenseCommandProjection BuildEquipmentDefenseCommandProjection(
        BattleSkillExpectedOutcomeRequest request,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyList<BattleUnitState> plannedTargets,
        BattleUnitState sourceUnit,
        int repeatAttackStageCount,
        int hitRatePercent,
        bool resolveHitProbabilities
    )
    {
        BattleDamageResolver damageResolver = request.DamageResolver;
        BattleState state = request.State;
        BattleGridService grid = request.GridService;
        SkillDefinition skillDefinition = request.SkillDefinition;
        if (
            damageResolver == null
            || state == null
            || grid == null
            || sourceUnit == null
            || skillDefinition == null
            || plannedTargets == null
            || plannedTargets.Count == 0
            || skillDefinition.CombatProfile?.TargetSelectionModeKind
                == BattleTargetSelectionMode.RandomChain
        )
        {
            return null;
        }

        bool commandScoped = damageResolver.RequiresCommandScopedPreview(sourceUnit, state);
        if (
            !commandScoped
            && !damageResolver.HasImmunityRecoveryPreview(state)
            && !BattleEquipmentDefenseCommandPreviewRules.HasRelevantDefense(state)
        )
        {
            return null;
        }

        bool hasDamage = false;
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition?.EffectKind == BattleEffectKind.Damage)
            {
                hasDamage = true;
                break;
            }
        }
        if (!hasDamage)
        {
            return null;
        }

        var targetIds = new List<StringName>(plannedTargets.Count);
        foreach (BattleUnitState target in plannedTargets)
        {
            if (target != null && !IsEmpty(target.unit_id))
            {
                targetIds.Add(target.unit_id);
            }
        }
        if (targetIds.Count == 0)
        {
            return null;
        }

        if (
            !commandScoped
            && !damageResolver.HasImmunityRecoveryPreview(state, targetIds)
            && !BattleEquipmentDefenseCommandPreviewRules.HasRelevantDefense(state, targetIds)
        )
        {
            return null;
        }

        var plannedEffects = new Dictionary<StringName, IReadOnlyList<CombatEffectDefinition>>();
        CombatSkillDefinition profile = skillDefinition.CombatProfile;
        for (int index = 0; index < plannedTargets.Count; index++)
        {
            IReadOnlyList<CombatEffectDefinition> targetEffects = null;
            if (profile.SequentialLineHit != null)
            {
                targetEffects = BuildSequentialLineHitExpectedEffects(
                    effectDefinitions,
                    index,
                    request.Preview?.hit_preview
                );
            }
            else if (profile.LineThroughAttack != null)
            {
                targetEffects = BuildLineThroughAttackExpectedEffects(
                    effectDefinitions,
                    profile.LineThroughAttack,
                    request.SkillLevel,
                    index,
                    plannedTargets.Count,
                    request.Preview?.hit_preview
                );
            }
            else if (profile.DirectionalPiercing != null)
            {
                targetEffects = BattleDirectionalPiercingRules.BuildDirectionalPiercingEffects(
                    effectDefinitions,
                    profile.DirectionalPiercing.GetBaseDamagePercent(request.SkillLevel) / 100.0
                        * BattleDirectionalPiercingRules.GetExpectedDecayMultiplier(
                            profile.DirectionalPiercing,
                            index,
                            hitRatePercent
                        )
                );
            }
            if (targetEffects != null)
            {
                plannedEffects[plannedTargets[index].unit_id] = targetEffects;
            }
        }

        BattleEquipmentDefenseCommandProjection projection =
            BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(
                state,
                sourceUnit,
                skillDefinition,
                effectDefinitions ?? Array.Empty<CombatEffectDefinition>(),
                targetIds,
                damageResolver,
                grid,
                repeatStages: Math.Max(repeatAttackStageCount, 1),
                hasAttackCheck: request.Preview?.hit_preview != null,
                plannedEffects: plannedEffects,
                hitProbabilities: resolveHitProbabilities ? request.Preview?.hit_preview : null
            );
        if (commandScoped)
        {
            return projection;
        }
        foreach (
            BattleEquipmentDefenseUnitProjection unitProjection in projection?.Units?.Values
                ?? Array.Empty<BattleEquipmentDefenseUnitProjection>()
        )
        {
            if (
                unitProjection != null
                && (
                    unitProjection.DefenseReduction > 0
                    || unitProjection.CancelledHits > 0
                    || unitProjection.RedirectedHpDamage > 0
                    || unitProjection.RecoveryHealing > 0
                )
            )
            {
                return projection;
            }
        }
        return null;
    }

    private static List<BattleRedirectedDamageExpectedOutcome> BuildRedirectedOutcomes(
        BattleEquipmentDefenseCommandProjection commandProjection,
        IReadOnlyList<BattleUnitState> plannedTargets,
        BattleState state
    )
    {
        var result = new List<BattleRedirectedDamageExpectedOutcome>();
        if (commandProjection?.Units == null || state == null)
        {
            return result;
        }
        foreach (
            KeyValuePair<StringName, BattleEquipmentDefenseUnitProjection> entry in
                commandProjection.Units
        )
        {
            BattleEquipmentDefenseUnitProjection projection = entry.Value;
            int rawRedirectedDamage = Math.Max(projection?.RedirectedHpDamage ?? 0, 0);
            int recoveryAfterDirect = Math.Max(
                (projection?.RecoveryHealing ?? 0) - (projection?.DirectHpDamage ?? 0),
                0
            );
            int redirectedDamage = Math.Max(rawRedirectedDamage - recoveryAfterDirect, 0);
            if (redirectedDamage <= 0)
            {
                continue;
            }
            BattleUnitState targetUnit = state.GetUnit(entry.Key);
            if (targetUnit == null)
            {
                continue;
            }
            bool wasPlannedTarget = false;
            foreach (BattleUnitState plannedTarget in plannedTargets)
            {
                if (plannedTarget?.unit_id == targetUnit.unit_id)
                {
                    wasPlannedTarget = true;
                    break;
                }
            }
            int lethalProbability = projection.LethalProbabilityBasisPoints;
            result.Add(
                new BattleRedirectedDamageExpectedOutcome(
                    targetUnit.unit_id,
                    redirectedDamage,
                    rawRedirectedDamage,
                    lethalProbability,
                    lethalProbability >= 10000,
                    wasPlannedTarget
                )
            );
        }
        return result;
    }

    private static List<BattleCommandEquipmentStatusExpectedOutcome>
        BuildCommandEquipmentStatusOutcomes(
            BattleSkillExpectedOutcomeRequest request,
            IReadOnlyList<CombatEffectDefinition> effectiveEffects,
            IReadOnlyList<BattleUnitState> plannedTargets,
            BattleUnitState source,
            int hitRatePercent,
            BattleEquipmentDefenseCommandProjection existingDefenseProjection
        )
    {
        var result = new List<BattleCommandEquipmentStatusExpectedOutcome>();
        BattleState state = request.State;
        if (
            state == null
            || source == null
            || plannedTargets.Count == 0
            || request.DamageResolver?.RequiresCommandScopedPreview(source, state) != true
        )
        {
            return result;
        }

        BattleEquipmentDefenseCommandProjection projection =
            request.Preview?.hit_preview == null && existingDefenseProjection != null
                ? existingDefenseProjection
                : BuildEquipmentDefenseCommandProjection(
                    request,
                    effectiveEffects,
                    plannedTargets,
                    source,
                    Math.Max(request.Preview?.hit_preview?.StageCount ?? 1, 1),
                    hitRatePercent,
                    resolveHitProbabilities: true
                );
        if (projection?.Units == null)
        {
            return result;
        }
        foreach (BattleEquipmentDefenseUnitProjection row in projection.Units.Values)
        {
            int probability = row.EquipmentHarmfulStatusProbabilityBasisPoints;
            if (probability <= 0)
            {
                continue;
            }
            BattleUnitState target = state.GetUnit(row.UnitId);
            if (target == null || target.faction_id == source.faction_id)
            {
                continue;
            }
            result.Add(new BattleCommandEquipmentStatusExpectedOutcome(row.UnitId, probability));
        }
        return result;
    }

    private static BattleAmbushExpectedOutcome BuildAmbushExpectedOutcome(
        BattleSkillExpectedOutcomeRequest request,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattleUnitState actor,
        IReadOnlyList<StringName> targets,
        bool randomChain,
        int randomChainAttempts
    )
    {
        BattleState state = request.State;
        BattleGridService grid = request.GridService;
        BattleDamageResolver damageResolver = request.DamageResolver;
        SkillDefinition skill = request.SkillDefinition;
        AttackPreviewData hitPreview = request.Preview?.hit_preview;
        bool hasDamageEffect = effects?.Any(e => e?.EffectKind == BattleEffectKind.Damage) == true;
        if (
            damageResolver == null
            || state == null
            || grid == null
            || actor == null
            || skill == null
            || !hasDamageEffect
            || targets == null
            || targets.Count == 0
        )
        {
            return null;
        }

        BattleAmbushCommandPlan plan = request.AmbushPlanOverride;
        if (plan == null)
        {
            bool ordinary =
                request.Command == null
                || request.Command.skill_entry_id == BattleSkillEntryIds.KnownSkill(skill.SkillId)
                || (
                    IsEmpty(request.Command.skill_entry_id)
                    && actor.GetKnownActiveSkillIdsTyped().Contains(skill.SkillId)
                );
            plan = damageResolver.CaptureAmbushPreviewPlan(
                state,
                actor,
                skill,
                state.active_unit_id == actor.unit_id,
                ordinary
            );
        }
        if (
            plan == null
            || plan.Candidates.Count == 0
            || plan.Candidates.All(candidate =>
                candidate.Ambush.ChecksAcceptedActionBudget
                && plan.IsConsumed(actor, candidate.GroupId)
            )
        )
        {
            return null;
        }

        if (
            (skill.CombatProfile?.RearAttack != null || skill.CombatProfile?.ApproachAttack != null)
            && request.Preview != null
            && request.Preview.resolved_anchor_coord != new Vector2I(-1, -1)
        )
        {
            actor = BattleRearAttackRules.ProjectSource(
                actor,
                request.Preview.resolved_anchor_coord
            );
        }

        bool hasAttackCheck = hitPreview != null;
        int stages = Math.Max(hitPreview?.StageCount ?? 1, 1);
        BattleEquipmentDefenseCommandProjection withAmbush =
            BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(
                state,
                actor,
                skill,
                effects,
                targets,
                damageResolver,
                grid,
                stages,
                hasAttackCheck,
                ambushPlan: plan,
                hitProbabilities: hitPreview,
                resolveRandomChain: randomChain,
                randomChainAttempts: randomChainAttempts
            );
        BattleEquipmentDefenseCommandProjection withoutAmbush =
            BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(
                state,
                actor,
                skill,
                effects,
                targets,
                damageResolver,
                grid,
                stages,
                hasAttackCheck,
                hitProbabilities: hitPreview,
                resolveRandomChain: randomChain,
                randomChainAttempts: randomChainAttempts
            );

        var deltas = new List<BattleAmbushTargetDamageDelta>();
        foreach (KeyValuePair<StringName, BattleEquipmentDefenseUnitProjection> pair in withAmbush.Units)
        {
            if (!withoutAmbush.Units.TryGetValue(pair.Key, out BattleEquipmentDefenseUnitProjection baseline))
            {
                continue;
            }
            int delta =
                pair.Value.DirectHpDamage
                + pair.Value.RedirectedHpDamage
                - baseline.DirectHpDamage
                - baseline.RedirectedHpDamage;
            if (delta != 0)
            {
                deltas.Add(new BattleAmbushTargetDamageDelta(pair.Key, delta));
            }
        }

        return new BattleAmbushExpectedOutcome
        {
            CompletionInvisibilityProbabilityBasisPoints =
                withAmbush.CompletionInvisibilityProbabilityBasisPoints,
            StatusPreviews = withAmbush.AmbushStatusPreviews ?? Array.Empty<BattleAmbushStatusPreview>(),
            TargetDamageDeltas = deltas.AsReadOnly(),
        };
    }

    private static BattleEquipmentDefenseUnitProjection GetEquipmentDefenseUnitProjection(
        BattleEquipmentDefenseCommandProjection commandProjection,
        StringName unitId
    ) =>
        commandProjection?.Units != null
        && commandProjection.Units.TryGetValue(
            ProgressionDataUtils.to_string_name(unitId),
            out BattleEquipmentDefenseUnitProjection unitProjection
        )
            ? unitProjection
            : null;

    internal static ulong ComputeStateFingerprint(
        BattleState state,
        BattleUnitState actor,
        IReadOnlyList<StringName> plannedTargetIds,
        IReadOnlyList<StringName> randomChainCandidateIds = null,
        IReadOnlyList<BattleRedirectedDamageExpectedOutcome> redirectedOutcomes = null
    )
    {
        if (state == null || actor == null)
        {
            return 0UL;
        }
        ulong hash = 14695981039346656037UL;
        int currentTu = state.timeline?.current_tu ?? 0;
        MixInt(ref hash, currentTu);
        MixInt(ref hash, state.LayeredBarrierFieldCount);
        if (state.LayeredBarrierFieldCount > 0 && state.LayeredBarrierStore != null)
        {
            foreach (BattleBarrierInstanceState barrier in state.LayeredBarrierStore.ValuesSorted())
            {
                if (barrier == null)
                {
                    MixInt(ref hash, 0);
                    continue;
                }
                MixInt(ref hash, 1);
                MixStringName(ref hash, barrier.BarrierInstanceId);
                MixStringName(ref hash, barrier.ProfileId);
                MixInt(ref hash, barrier.AnchorCoord.X);
                MixInt(ref hash, barrier.AnchorCoord.Y);
                MixInt(ref hash, barrier.RemainingTu);
                IReadOnlyList<BattleBarrierLayerState> layers = barrier.Layers;
                int layerCount = layers?.Count ?? 0;
                MixInt(ref hash, layerCount);
                for (int layerIndex = 0; layerIndex < layerCount; layerIndex++)
                {
                    BattleBarrierLayerState layer = layers[layerIndex];
                    if (layer == null)
                    {
                        MixInt(ref hash, 0);
                        continue;
                    }
                    MixStringName(ref hash, layer.LayerId);
                    MixInt(ref hash, layer.Broken ? 1 : 0);
                }
            }
        }

        MixStringName(ref hash, actor.unit_id);
        MixUnitCombatState(ref hash, actor, currentTu, includeAnchorAndFacing: true);

        MixUnitIdList(ref hash, state, plannedTargetIds, currentTu);
        MixUnitIdList(ref hash, state, randomChainCandidateIds, currentTu);
        if (redirectedOutcomes != null && redirectedOutcomes.Count > 0)
        {
            MixInt(ref hash, redirectedOutcomes.Count);
            foreach (BattleRedirectedDamageExpectedOutcome redirected in redirectedOutcomes)
            {
                MixStringName(ref hash, redirected.TargetUnitId);
                MixUnitCombatState(
                    ref hash,
                    state.GetUnit(redirected.TargetUnitId),
                    currentTu,
                    includeAnchorAndFacing: true
                );
            }
        }
        return hash == 0UL ? 1UL : hash;
    }

    private static void MixUnitIdList(
        ref ulong hash,
        BattleState state,
        IReadOnlyList<StringName> unitIds,
        int currentTu
    )
    {
        int count = unitIds?.Count ?? 0;
        MixInt(ref hash, count);
        for (int index = 0; index < count; index++)
        {
            StringName unitId = unitIds[index];
            MixStringName(ref hash, unitId);
            MixUnitCombatState(
                ref hash,
                state.GetUnit(unitId),
                currentTu,
                includeAnchorAndFacing: true
            );
        }
    }

    private static void MixUnitCombatState(
        ref ulong hash,
        BattleUnitState unit,
        int currentTu,
        bool includeAnchorAndFacing
    )
    {
        if (unit == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixInt(ref hash, unit.IsAlive() ? 1 : 0);
        MixInt(ref hash, unit.GetCurrentHp());
        MixInt(ref hash, unit.GetCurrentMp());
        MixInt(ref hash, unit.GetCurrentStamina());
        MixInt(ref hash, unit.GetCurrentAp());
        MixInt(ref hash, unit.GetActionProgressTyped());
        MixInt(ref hash, unit.GetActionThresholdTyped());
        if (includeAnchorAndFacing)
        {
            Vector2I coord = unit.GetAnchorCoord();
            MixInt(ref hash, coord.X);
            MixInt(ref hash, coord.Y);
            MixInt(ref hash, (int)unit.Facing);
        }
        BattleUnitShieldSnapshot shield = unit.GetShieldStateTyped();
        MixInt(ref hash, shield.CurrentHp);
        MixInt(ref hash, shield.Duration);
        BattleUnitTemporaryHitPointSnapshot tempHp = unit.GetTemporaryHitPointStateTyped(currentTu);
        MixInt(ref hash, tempHp.Remaining);
        MixInt(ref hash, tempHp.ExpiresTu);

        IReadOnlyList<BattleStatusEffectState> statuses = unit.GetStatusEffectsTyped();
        int statusCount = statuses?.Count ?? 0;
        MixInt(ref hash, statusCount);
        for (int index = 0; index < statusCount; index++)
        {
            BattleStatusEffectState status = statuses[index];
            if (status == null)
            {
                MixInt(ref hash, 0);
                continue;
            }
            MixStringName(ref hash, status.status_id);
            MixInt(ref hash, status.duration);
            MixInt(ref hash, status.stacks);
            MixInt(ref hash, status.power);
            MixInt(ref hash, status.next_tick_at_tu);
            MixInt(ref hash, status.tick_interval_tu);
            int flags =
                (status.skip_turn ? 1 : 0)
                | (status.lock_counterattack ? 2 : 0)
                | (status.lock_guard ? 4 : 0)
                | (status.lock_facing ? 8 : 0)
                | (status.lock_crit ? 16 : 0)
                | (status.lock_dodge_bonus ? 32 : 0)
                | (status.incoming_attack_roll_disadvantage ? 64 : 0)
                | (status.forced_move_immune ? 128 : 0)
                | (status.undispellable ? 256 : 0);
            MixInt(ref hash, flags);
            MixInt(ref hash, status.save_bonus);
            MixInt(ref hash, status.control_save_bonus);
            MixInt(ref hash, status.heal_multiplier_percent ?? -1);
            MixInt(ref hash, status.shield_gain_multiplier_percent ?? -1);
            MixStringNameList(ref hash, status.save_immunity_tags);
            MixStringNameList(ref hash, status.save_advantage_tags);
            MixStringNameList(ref hash, status.save_disadvantage_tags);
            MixStringNameList(ref hash, status.status_tags);

            IReadOnlyList<BattleStatusSourceContributionState> contributions =
                status.GetSourceContributionsTyped();
            int contributionCount = contributions?.Count ?? 0;
            MixInt(ref hash, contributionCount);
            for (int c = 0; c < contributionCount; c++)
            {
                BattleStatusSourceContributionState contribution = contributions[c];
                MixString(ref hash, contribution.Identity.StableKey);
                MixInt(ref hash, contribution.Stacks);
                MixInt(ref hash, contribution.DurationTu);
                MixInt(ref hash, contribution.Power);
                MixInt(ref hash, contribution.NextTickAtTu);
                MixInt(ref hash, contribution.TickIntervalTu);
            }
        }

        MixEquipmentSpellCast(ref hash, unit.EquipmentSpellCast);
        MixEquipmentDefenseState(ref hash, unit.EquipmentDefenseState);
        MixEquipmentChargeState(ref hash, unit.EquipmentChargeState);
        MixEquipmentTemporalState(ref hash, unit.EquipmentTemporalState);
        MixEquipmentSpatialState(ref hash, unit.EquipmentSpatialState);
        MixEquipmentSpellAbsorptionState(ref hash, unit.EquipmentSpellAbsorptionState);
        MixProfessionFeatureState(ref hash, unit.ProfessionFeatureState);
        MixUnitPredeterminedRolls(ref hash, unit.PredeterminedRolls);
        MixConcealmentState(ref hash, unit.ConcealmentState);
        MixEquipmentStealthState(ref hash, unit.EquipmentStealthState);
        MixAmbushUsageState(ref hash, unit.AmbushUsage);
    }

    private static void MixEquipmentSpellCast(ref ulong hash, BattleEquipmentSpellCast spellCast)
    {
        if (spellCast == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixStringName(ref hash, spellCast.SkillId);
        int flags =
            (spellCast.IsSpell ? 1 : 0)
            | (spellCast.IsEquipmentTriggered ? 2 : 0)
            | (spellCast.IsDirectSpell ? 4 : 0)
            | (spellCast.Committed ? 8 : 0)
            | (spellCast.ResolutionCompleted ? 16 : 0)
            | (spellCast.CompletionSettled ? 32 : 0)
            | (spellCast.InsightFrozen ? 64 : 0)
            | (spellCast.InsightConsumed ? 128 : 0)
            | (spellCast.InsightSaveAttempted ? 256 : 0);
        MixInt(ref hash, flags);
        MixStringName(ref hash, spellCast.OptionalModifierId);
        MixStringName(ref hash, spellCast.PreparedModifierId);
        MixInt(ref hash, spellCast.PreparedBaseMpCost);
        MixInt(ref hash, spellCast.PaidMp);
        MixInt(ref hash, spellCast.FrozenWillpowerModifier);
        MixInt(ref hash, spellCast.CastingReductionTu);
        MixInt(ref hash, spellCast.TeleportDamagePercent);
        MixString(ref hash, spellCast.TeleportEmpowermentSource);
        MixStringName(ref hash, spellCast.InsightRequestedTargetId);
        MixStringName(ref hash, spellCast.InsightTargetId);
        MixInt(ref hash, spellCast.InsightEffectIndex);
        MixInt(ref hash, spellCast.InsightProfile?.InsightSavePenalty ?? 0);
        IReadOnlyList<BattleEquipmentSpellSource> sources = spellCast.Sources;
        int sourceCount = sources?.Count ?? 0;
        MixInt(ref hash, sourceCount);
        for (int index = 0; index < sourceCount; index++)
        {
            BattleEquipmentSpellSource source = sources[index];
            MixStringName(ref hash, source.BindingId);
            MixStringName(ref hash, source.EffectiveInstanceKey);
            MixStringName(ref hash, source.Modifier?.ModifierId ?? new StringName(""));
        }
        MixInt(ref hash, spellCast.ReadySources?.Count ?? 0);
        MixInt(ref hash, spellCast.DamagedEnemies?.Count ?? 0);
        MixInt(ref hash, spellCast.BonusTargets?.Count ?? 0);
        MixInt(ref hash, spellCast.InsightAffectedTargets?.Count ?? 0);
    }

    private static void MixEquipmentDefenseState(
        ref ulong hash,
        BattleEquipmentDefenseState defense
    )
    {
        if (defense == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixInt(ref hash, defense.EvaluatedAtTu);
        MixLong(ref hash, defense.MovementEpoch);
        MixInt(ref hash, defense.NormalActivationSequence);
        int flags =
            (defense.NormalActivationActive ? 1 : 0)
            | (defense.Stationary ? 2 : 0)
            | (defense.AuraForcedMoveImmune ? 4 : 0)
            | (defense.AuraProneImmune ? 8 : 0);
        MixInt(ref hash, flags);
        MixInt(ref hash, defense.SacrificeAttackBonus);
        MixInt(ref hash, defense.SacrificeBonusExpiresAfterActivation);
        IReadOnlyList<BattleEquipmentDefenseSource> sources = defense.Sources;
        int sourceCount = sources?.Count ?? 0;
        MixInt(ref hash, sourceCount);
        for (int index = 0; index < sourceCount; index++)
        {
            BattleEquipmentDefenseSource source = sources[index];
            if (source == null)
            {
                MixInt(ref hash, 0);
                continue;
            }
            MixString(ref hash, source.Key);
            MixStringName(ref hash, source.BindingId);
            MixStringName(ref hash, source.Profile?.ProfileId ?? new StringName(""));
        }
        MixInt(ref hash, defense.Preparations.Count);
        ulong prepAcc = 0UL;
        foreach (KeyValuePair<string, BattleEquipmentDefensePreparation> pair in defense.Preparations)
        {
            ulong entry = StartEntryHash();
            MixString(ref entry, pair.Key);
            if (pair.Value != null)
            {
                MixStringName(ref entry, pair.Value.SkillId);
                MixStringName(ref entry, pair.Value.TargetUnitId);
            }
            prepAcc = unchecked(prepAcc + entry);
        }
        MixUlong(ref hash, prepAcc);
        MixUnorderedStringIntDictionary(ref hash, defense.CooldownUntilTu);
        MixUnorderedStringSet(ref hash, defense.SpentOpportunityGroups);
        MixUnorderedStringIntDictionary(ref hash, defense.FormExpiresAtTu);
        MixInt(ref hash, defense.TimedGrants.Count);
        ulong grantAcc = 0UL;
        foreach (KeyValuePair<string, BattleEquipmentTimedDefenseGrant> pair in defense.TimedGrants)
        {
            ulong entry = StartEntryHash();
            MixString(ref entry, pair.Key);
            if (pair.Value != null)
            {
                MixInt(ref entry, pair.Value.ExpiresAtTu);
                MixInt(ref entry, pair.Value.ArmorClassBonus);
                MixInt(ref entry, pair.Value.AttackBonus);
                MixInt(ref entry, pair.Value.SaveBonus);
                MixInt(
                    ref entry,
                    (pair.Value.ForcedMoveImmune ? 1 : 0)
                        | (pair.Value.ProneImmune ? 2 : 0)
                        | (pair.Value.ShoveOnly ? 4 : 0)
                );
            }
            grantAcc = unchecked(grantAcc + entry);
        }
        MixUlong(ref hash, grantAcc);
    }

    private static void MixEquipmentChargeState(ref ulong hash, BattleEquipmentChargeState charge)
    {
        if (charge == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixLong(ref hash, charge.Activation);
        MixInt(ref hash, charge.BattleStartProcessed ? 1 : 0);
        MixInt(ref hash, charge.Pools.Count);
        ulong poolAcc = 0UL;
        foreach (KeyValuePair<StringName, BattleEquipmentChargePool> pair in charge.Pools)
        {
            ulong entry = StartEntryHash();
            MixStringName(ref entry, pair.Key);
            if (pair.Value != null)
            {
                MixInt(ref entry, pair.Value.Capacity);
                MixInt(ref entry, pair.Value.Tokens.Count);
                for (int index = 0; index < pair.Value.Tokens.Count; index++)
                {
                    BattleEquipmentChargeToken token = pair.Value.Tokens[index];
                    if (token == null)
                    {
                        continue;
                    }
                    MixLong(ref entry, token.Sequence);
                    MixLong(ref entry, token.ReadyActivation);
                }
            }
            poolAcc = unchecked(poolAcc + entry);
        }
        MixUlong(ref hash, poolAcc);
        MixUnorderedStringSet(ref hash, charge.ChargeOpportunitySourceKeys);
        MixInt(ref hash, charge.Commands.Count);
        for (int index = 0; index < charge.Commands.Count; index++)
        {
            BattleEquipmentMeleeCommandState cmd = charge.Commands[index];
            if (cmd == null)
            {
                MixInt(ref hash, 0);
                continue;
            }
            MixStringName(ref hash, cmd.PoolId);
            MixInt(ref hash, cmd.Discharging ? 1 : 0);
            MixStringName(ref hash, cmd.BurstModifierId);
            MixInt(ref hash, cmd.BurstRemaining);
        }
    }

    private static void MixEquipmentTemporalState(
        ref ulong hash,
        BattleEquipmentTemporalState temporal
    )
    {
        if (temporal == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixInt(ref hash, temporal.InitialEvaluated ? 1 : 0);
        MixInt(ref hash, temporal.CapacityBonus);
        MixInt(ref hash, temporal.TimedDefenseCapacityBonus);
        MixInt(ref hash, temporal.MovingAreaCapacityDelta);
        MixInt(ref hash, temporal.HuntPreviewQuote != null ? 1 : 0);
        MixInt(ref hash, temporal.Moves.Count);
        ulong moveAcc = 0UL;
        foreach (KeyValuePair<string, PreparedEquipmentMove> pair in temporal.Moves)
        {
            ulong entry = StartEntryHash();
            MixString(ref entry, pair.Key);
            if (pair.Value != null)
            {
                MixStringName(ref entry, pair.Value.SkillId);
                MixInt(ref entry, pair.Value.Bonus);
                MixInt(ref entry, pair.Value.Active ? 1 : 0);
            }
            moveAcc = unchecked(moveAcc + entry);
        }
        MixUlong(ref hash, moveAcc);
        MixInt(ref hash, temporal.BoundStatuses.Count);
        ulong boundAcc = 0UL;
        foreach (KeyValuePair<string, EquipmentBoundStatus> pair in temporal.BoundStatuses)
        {
            ulong entry = StartEntryHash();
            MixString(ref entry, pair.Key);
            if (pair.Value != null)
            {
                MixStringName(ref entry, pair.Value.StatusId);
                MixInt(ref entry, pair.Value.ExpiresAtTu);
            }
            boundAcc = unchecked(boundAcc + entry);
        }
        MixUlong(ref hash, boundAcc);
        MixInt(ref hash, temporal.CommandSupportPreparations.Count);
        ulong supportAcc = 0UL;
        foreach (
            KeyValuePair<string, BattleEquipmentCommandSupportPreparation> pair in
                temporal.CommandSupportPreparations
        )
        {
            ulong entry = StartEntryHash();
            MixString(ref entry, pair.Key);
            if (pair.Value != null)
            {
                MixInt(ref entry, (int)pair.Value.Kind);
                MixStringName(ref entry, pair.Value.TargetUnitId);
                MixInt(ref entry, pair.Value.ExpiresAtTu);
                MixInt(ref entry, pair.Value.AttackRollBonus);
            }
            supportAcc = unchecked(supportAcc + entry);
        }
        MixUlong(ref hash, supportAcc);
    }

    private static void MixEquipmentSpatialState(
        ref ulong hash,
        BattleEquipmentSpatialState spatial
    )
    {
        if (spatial == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixInt(ref hash, spatial.EvaluatedAtTu);
        MixInt(ref hash, spatial.SpellEmpowermentExpiresAtTu);
        MixInt(ref hash, spatial.SpellEmpowermentPercent);
        MixString(ref hash, spatial.SpellEmpowermentSourceKey);
        MixInt(ref hash, spatial.Sources?.Count ?? 0);
        MixUnorderedStringIntDictionary(ref hash, spatial.Uses);
        MixUnorderedStringIntDictionary(ref hash, spatial.Cooldowns);
        MixInt(ref hash, spatial.ReactionEnabled.Count);
        ulong reactAcc = 0UL;
        foreach (KeyValuePair<string, bool> pair in spatial.ReactionEnabled)
        {
            ulong entry = StartEntryHash();
            MixString(ref entry, pair.Key);
            MixInt(ref entry, pair.Value ? 1 : 0);
            reactAcc = unchecked(reactAcc + entry);
        }
        MixUlong(ref hash, reactAcc);
        MixInt(ref hash, spatial.Permissions.Count);
        ulong permAcc = 0UL;
        foreach (KeyValuePair<string, BattleSpatialPermission> pair in spatial.Permissions)
        {
            ulong entry = StartEntryHash();
            MixString(ref entry, pair.Key);
            if (pair.Value != null)
            {
                MixInt(ref entry, pair.Value.ExpiresAtTu);
                MixInt(ref entry, pair.Value.Form ? 1 : 0);
                MixInt(ref entry, pair.Value.WallEdgesRemaining);
            }
            permAcc = unchecked(permAcc + entry);
        }
        MixUlong(ref hash, permAcc);
        MixInt(ref hash, spatial.AuraGrants.Count);
        ulong auraAcc = 0UL;
        foreach (KeyValuePair<string, BattleSpatialAuraGrant> pair in spatial.AuraGrants)
        {
            ulong entry = StartEntryHash();
            MixString(ref entry, pair.Key);
            if (pair.Value != null)
            {
                MixInt(ref entry, pair.Value.ExpiresAtTu);
                MixStringName(ref entry, pair.Value.StatusId);
            }
            auraAcc = unchecked(auraAcc + entry);
        }
        MixUlong(ref hash, auraAcc);
    }

    private static void MixEquipmentSpellAbsorptionState(
        ref ulong hash,
        BattleEquipmentSpellAbsorptionState absorption
    )
    {
        if (absorption == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixInt(ref hash, absorption.Sources?.Count ?? 0);
        if (absorption.Preparation != null)
        {
            MixInt(ref hash, 1);
            MixString(ref hash, absorption.Preparation.SourceKey);
            MixInt(ref hash, absorption.Preparation.ExpiresAtTu);
        }
        else
        {
            MixInt(ref hash, 0);
        }
        if (absorption.Energy != null)
        {
            MixInt(ref hash, 1);
            MixString(ref hash, absorption.Energy.SourceKey);
            MixInt(ref hash, absorption.Energy.Value);
            MixInt(ref hash, absorption.Energy.ExpiresAtTu);
        }
        else
        {
            MixInt(ref hash, 0);
        }
    }

    private static void MixProfessionFeatureState(
        ref ulong hash,
        BattleProfessionFeatureState profession
    )
    {
        if (profession == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixInt(ref hash, profession.DefenseNextEligibleTu);
        MixLong(ref hash, profession.DeathSequence);
        MixInt(ref hash, profession.Features?.Count ?? 0);
        MixInt(ref hash, profession.UsedRecoveryFeatureIds.Count);
        ulong usedAcc = 0UL;
        foreach (StringName featureId in profession.UsedRecoveryFeatureIds)
        {
            ulong entry = StartEntryHash();
            MixStringName(ref entry, featureId);
            usedAcc = unchecked(usedAcc + entry);
        }
        MixUlong(ref hash, usedAcc);
    }

    private static void MixUnitPredeterminedRolls(
        ref ulong hash,
        BattleUnitPredeterminedRollState rolls
    )
    {
        if (rolls == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixPredeterminedRollPreparation(ref hash, rolls.Get(PredeterminedCheckKind.Attack));
        MixPredeterminedRollPreparation(ref hash, rolls.Get(PredeterminedCheckKind.SavingThrow));
    }

    private static void MixPredeterminedRollPreparation(
        ref ulong hash,
        BattlePredeterminedRollPreparation preparation
    )
    {
        if (preparation == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixLong(ref hash, preparation.GrantId);
        MixInt(ref hash, preparation.NaturalRoll);
        MixInt(ref hash, preparation.ExpiresAtTu);
        MixString(ref hash, preparation.OptionId);
    }

    private static void MixConcealmentState(ref ulong hash, BattleConcealmentState concealment)
    {
        if (concealment == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixInt(ref hash, concealment.AcceptedActionSerial);
        MixInt(ref hash, concealment.HideAttemptActionSerial);
        MixInt(ref hash, concealment.HideTotal);
        MixInt(ref hash, concealment.InvisibleSearchDc);
        MixConcealmentSource(ref hash, concealment.Hidden);
        MixConcealmentSource(ref hash, concealment.Invisible);
        MixInt(ref hash, concealment.Observations.Count);
        ulong obsAcc = 0UL;
        foreach (KeyValuePair<StringName, BattleFactionObservationState> pair in concealment.Observations)
        {
            ulong entry = StartEntryHash();
            MixStringName(ref entry, pair.Key);
            if (pair.Value != null)
            {
                MixInt(ref entry, pair.Value.DiscoveredHidden ? 1 : 0);
                MixInt(ref entry, pair.Value.SearchLocatedUntilTu);
                MixInt(ref entry, pair.Value.LastKnownTu);
            }
            obsAcc = unchecked(obsAcc + entry);
        }
        MixUlong(ref hash, obsAcc);
        MixInt(ref hash, concealment.ObservationSenses.Count);
        MixInt(ref hash, concealment.SmokeFields.Count);
        MixInt(ref hash, concealment.DarknessFields.Count);
    }

    private static void MixConcealmentSource(ref ulong hash, BattleConcealmentSource source)
    {
        if (source == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixString(ref hash, source.SourceKey);
        MixInt(ref hash, source.ExpiresAtTu);
        MixInt(ref hash, source.Power);
        MixInt(ref hash, source.Radius);
        MixInt(ref hash, source.UntilNextAcceptedActionEnd ? 1 : 0);
        MixInt(ref hash, source.EndAfterActionSerial);
    }

    private static void MixEquipmentStealthState(
        ref ulong hash,
        BattleEquipmentStealthState stealth
    )
    {
        if (stealth == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixInt(ref hash, stealth.OpportunityAvailable ? 1 : 0);
        MixInt(ref hash, stealth.Sources?.Count ?? 0);
        MixInt(ref hash, stealth.CheckBonuses?.Count ?? 0);
        MixUnorderedStringSet(ref hash, stealth.UsedActionGroups);
        MixInt(ref hash, stealth.EffectGroups.Count);
        ulong groupAcc = 0UL;
        foreach (KeyValuePair<StringName, string> pair in stealth.EffectGroups)
        {
            ulong entry = StartEntryHash();
            MixStringName(ref entry, pair.Key);
            MixString(ref entry, pair.Value);
            groupAcc = unchecked(groupAcc + entry);
        }
        MixUlong(ref hash, groupAcc);
    }

    private static void MixAmbushUsageState(ref ulong hash, BattleAmbushUsageState ambushUsage)
    {
        if (ambushUsage == null)
        {
            MixInt(ref hash, 0);
            return;
        }
        MixInt(ref hash, 1);
        MixLong(ref hash, ambushUsage.AcceptedActionSerial);
        IReadOnlyList<string> consumedGroups = ambushUsage.CaptureConsumedGroups();
        MixInt(ref hash, consumedGroups.Count);
        for (int index = 0; index < consumedGroups.Count; index++)
        {
            MixString(ref hash, consumedGroups[index]);
        }
    }

    private static ulong StartEntryHash() => 14695981039346656037UL;

    private static void MixUnorderedStringIntDictionary(
        ref ulong hash,
        Dictionary<string, int> values
    )
    {
        MixInt(ref hash, values.Count);
        ulong acc = 0UL;
        foreach (KeyValuePair<string, int> pair in values)
        {
            ulong entry = StartEntryHash();
            MixString(ref entry, pair.Key);
            MixInt(ref entry, pair.Value);
            acc = unchecked(acc + entry);
        }
        MixUlong(ref hash, acc);
    }

    private static void MixUnorderedStringSet(ref ulong hash, HashSet<string> values)
    {
        MixInt(ref hash, values.Count);
        ulong acc = 0UL;
        foreach (string value in values)
        {
            ulong entry = StartEntryHash();
            MixString(ref entry, value);
            acc = unchecked(acc + entry);
        }
        MixUlong(ref hash, acc);
    }

    private static void MixStringNameList(ref ulong hash, IReadOnlyList<StringName> values)
    {
        int count = values?.Count ?? 0;
        MixInt(ref hash, count);
        for (int index = 0; index < count; index++)
        {
            MixStringName(ref hash, values[index]);
        }
    }

    private static void MixStringName(ref ulong hash, StringName value)
    {
        MixInt(ref hash, value is null || value.IsEmpty ? 0 : value.GetHashCode());
    }

    private static void MixString(ref ulong hash, string value)
    {
        MixInt(ref hash, string.IsNullOrEmpty(value) ? 0 : StringComparer.Ordinal.GetHashCode(value));
    }

    private static void MixLong(ref ulong hash, long value) =>
        MixUlong(ref hash, unchecked((ulong)value));

    private static void MixUlong(ref ulong hash, ulong value)
    {
        MixInt(ref hash, unchecked((int)(value & 0xFFFFFFFFUL)));
        MixInt(ref hash, unchecked((int)(value >> 32)));
    }

    private static void MixInt(ref ulong hash, int value)
    {
        hash ^= unchecked((uint)value);
        hash *= 1099511628211UL;
    }
}
