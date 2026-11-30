using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static partial class BattleSkillExpectedOutcomeCalculator
{
    internal sealed class DamageEstimateInternal
    {
        public int EquipmentHarmfulStatusProbabilityBasisPoints;
        public int EquipmentRecoveryHealing;
        public BattleUnitState EquipmentMeleeSourceAfter;
        public int Damage;
        public int HpDamage;
        public int PostSaveDamage;
        public int IncomingBudgetDamage;
        public int ShieldAbsorbed;
        public int TemporaryHpAbsorbed;
        public bool ShieldBroken;
        public bool StableLethal;
        public int LethalProbabilityBasisPoints;
        public int FatalInterceptProbabilityBasisPoints;
        public int ExpectedSurvivalHp;
        public bool HasTypedLethalPreview;
        public List<BattleExpectedSaveEstimate> SaveEstimates = new();
        public List<BattleExpectedDamageBreakdown> DamageEstimates = new();
    }

    internal static BattleTargetExpectedOutcome BuildTargetExpectedOutcome(
        BattleSkillExpectedOutcomeRequest request,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        int hitCount,
        BattleEquipmentDefenseUnitProjection defenseProjection,
        IReadOnlyList<(int Drained, int Restored)> resourceSiphonByTargetIndex,
        int targetOccurrenceIndex,
        out BattleUnitState meleeSourceAfter
    )
    {
        meleeSourceAfter = null;
        int enemyMpDrained = 0;
        int selfMpRestored = 0;
        if (
            resourceSiphonByTargetIndex != null
            && targetOccurrenceIndex >= 0
            && targetOccurrenceIndex < resourceSiphonByTargetIndex.Count
        )
        {
            (int Drained, int Restored) siphon = resourceSiphonByTargetIndex[targetOccurrenceIndex];
            enemyMpDrained = siphon.Drained;
            selfMpRestored = siphon.Restored;
        }

        if (sourceUnit == null || targetUnit == null || hitCount <= 0)
        {
            return new BattleTargetExpectedOutcome
            {
                TargetUnitId = targetUnit?.unit_id ?? new StringName(""),
                IsEmpty = true,
                EnemyMpDrained = enemyMpDrained,
                SelfMpRestored = selfMpRestored,
            };
        }
        if (
            defenseProjection?.SuppressedByDefense == true
            && defenseProjection.ResolvedAttackOccurrences == 0
        )
        {
            return new BattleTargetExpectedOutcome
            {
                TargetUnitId = targetUnit.unit_id,
                IsEmpty = true,
                EnemyMpDrained = enemyMpDrained,
                SelfMpRestored = selfMpRestored,
            };
        }

        SkillDefinition skillDefinition = request.SkillDefinition;
        BattleState state = request.State;
        BattleDamageResolver damageResolver = request.DamageResolver;

        bool isEmpty = true;
        int damage = 0;
        int retimedDamage = 0;
        int postSaveDamage = 0;
        int shieldAbsorbed = 0;
        bool stableLethal = false;
        int lethalProbabilityBasisPoints = 0;
        bool hasTypedLethalPreview = false;
        int healing = 0;
        int shieldGainBasisPoints = 0;
        int durabilityLossBasisPoints = 0;
        int durabilityDestructionProbabilityBasisPoints = 0;
        int harmfulStatusCount = 0;
        int beneficialStatusCount = 0;
        int harmfulControlCount = 0;
        int beneficialControlCount = 0;
        int harmfulControlProbabilityBasisPoints = 0;
        int terrainEffectCount = 0;
        int heightDelta = 0;
        var saveEstimates = new List<BattleExpectedSaveEstimate>();
        var damageEstimates = new List<BattleExpectedDamageBreakdown>();

        var damageEffects = new List<CombatEffectDefinition>();
        BattleDamagePreviewWorkingSet advanceWorkingSet = null;
        BattleDamagePreviewWorkingSet advanceMinimumSet = null;
        using var advanceFallback = damageResolver == null
            && effectDefinitions?.Any(e => e?.EffectKind == BattleEffectKind.AdvanceStatusTicks)
                == true
                ? new BattleDamageResolver()
                : null;
        advanceFallback?.SetSkillDefinitions(request.SkillDefinitions);
        BattleDamageResolver advanceResolver = damageResolver ?? advanceFallback;

        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition == null
                || effectDefinition.EffectKind == BattleEffectKind.ChainDamage
                || !BattleDamageResolver.TargetStatusRequirementPasses(
                    sourceUnit,
                    targetUnit,
                    effectDefinition
                )
            )
            {
                continue;
            }
            StringName targetFilter = ResolveEffectTargetFilter(skillDefinition, effectDefinition);
            if (!IsUnitValidForEffect(sourceUnit, targetUnit, targetFilter, effectDefinition))
            {
                continue;
            }

            BattleEffectKind effectKind = effectDefinition.EffectKind;
            if (effectKind == BattleEffectKind.AdvanceStatusTicks && advanceResolver != null)
            {
                advanceWorkingSet ??= BattleDamagePreviewWorkingSet.CreateDetached(
                    sourceUnit,
                    targetUnit,
                    state
                );
                advanceMinimumSet ??= BattleDamagePreviewWorkingSet.CreateDetached(
                    sourceUnit,
                    targetUnit,
                    state
                );
                for (int hit = 0; hit < hitCount; hit++)
                {
                    BattleStatusTickAdvancePreview advance =
                        advanceResolver.PreviewStatusTickAdvanceOnWorkingSetTyped(
                            advanceWorkingSet,
                            effectDefinition
                        );
                    isEmpty &= advance.TickCount == 0;
                    damage += advance.HpDamage;
                    postSaveDamage += advance.IncomingDamage;
                    retimedDamage += advance.HpDamage;
                    shieldAbsorbed += advance.ShieldAbsorbed + advance.TemporaryHpAbsorbed;
                    BattleStatusTickAdvancePreview minimum =
                        advanceResolver.PreviewStatusTickAdvanceOnWorkingSetTyped(
                            advanceMinimumSet,
                            effectDefinition,
                            BattleStatusTickAdvancePreviewMode.Minimum
                        );
                    stableLethal |= minimum.TargetDefeated && minimum.HpDamage > 0;
                    hasTypedLethalPreview = true;
                    lethalProbabilityBasisPoints = stableLethal ? 10000 : 0;
                }
            }
            else if (effectKind == BattleEffectKind.Damage)
            {
                isEmpty = false;
                damageEffects.Add(effectDefinition);
                StringName failureStatusId = ProgressionDataUtils.to_string_name(
                    effectDefinition.SaveFailureStatusId
                );
                if (
                    failureStatusId != ""
                    && BattleStatusSemanticTable.UsesSourceDefinitionStacking(failureStatusId)
                    && BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                        sourceUnit,
                        targetUnit,
                        effectDefinition,
                        BuildSaveContext(damageResolver, state, ResolveSkillId(skillDefinition), sourceUnit)
                    ).FailureProbabilityBasisPoints > 0
                    && WouldAddSourceScopedStatusContribution(
                        skillDefinition,
                        sourceUnit,
                        targetUnit,
                        effectDefinition,
                        failureStatusId
                    )
                )
                {
                    harmfulStatusCount += 1;
                }
            }
            else if (effectKind == BattleEffectKind.Execute)
            {
                BattleTargetExpectedOutcome executeOutcome = EstimateExecuteOutcome(
                    damageResolver,
                    skillDefinition,
                    sourceUnit,
                    targetUnit,
                    effectDefinition,
                    hitCount,
                    state,
                    enemyMpDrained,
                    selfMpRestored
                );
                if (!executeOutcome.IsEmpty)
                {
                    return executeOutcome;
                }
            }
            else if (effectKind == BattleEffectKind.GradedSaveExecute)
            {
                BattleTargetExpectedOutcome executeOutcome = EstimateGradedSaveExecuteOutcome(
                    damageResolver,
                    skillDefinition,
                    sourceUnit,
                    targetUnit,
                    effectDefinition,
                    hitCount,
                    state,
                    enemyMpDrained,
                    selfMpRestored
                );
                if (!executeOutcome.IsEmpty)
                {
                    return executeOutcome;
                }
            }
            else if (effectKind == BattleEffectKind.Heal)
            {
                isEmpty = false;
                healing +=
                    BattleHealingRules.ResolveEffectiveDirectHealing(
                        sourceUnit,
                        targetUnit,
                        EstimateRecoveryAmount(effectDefinition, sourceUnit, targetUnit)
                    ) * hitCount;
            }
            else if (effectKind == BattleEffectKind.HealFatal && effectDefinition.HealFatalDeadOnly)
            {
                if (BattleRevivalRules.CanRevive(state, targetUnit))
                {
                    isEmpty = false;
                    healing += 1;
                }
            }
            else if (effectKind == BattleEffectKind.CleanseHarmful)
            {
                int cleansed = BattleHealingRules.SelectCleanseStatuses(
                    targetUnit,
                    effectDefinition
                ).Count;
                isEmpty &= cleansed == 0;
                beneficialControlCount += cleansed;
            }
            else if (
                effectKind == BattleEffectKind.Status
                || effectKind == BattleEffectKind.ApplyStatus
            )
            {
                if (
                    effectDefinition.LockFacing
                    || effectDefinition.HealMultiplierPercent < 100
                    || effectDefinition.MitigationTier == new StringName("double")
                )
                {
                    isEmpty = false;
                    continue;
                }
                if (skillDefinition?.CombatProfile?.SpellReaction != null)
                {
                    continue;
                }
                StringName statusId = ProgressionDataUtils.to_string_name(
                    effectDefinition.StatusId
                );
                if (
                    effectDefinition.IncomingAttackRollDisadvantage
                    || statusId == BattleStatusSemanticTable.STATUS_GUARDING
                    || statusId == BattleStatusSemanticTable.STATUS_TAUNTED
                )
                {
                    continue;
                }
                if (BattleStatusSemanticTable.UsesSourceDefinitionStacking(statusId))
                {
                    if (
                        !WouldAddSourceScopedStatusContribution(
                            skillDefinition,
                            sourceUnit,
                            targetUnit,
                            effectDefinition,
                            statusId
                        )
                    )
                    {
                        continue;
                    }
                    isEmpty = false;
                    if (BattleTargetTeamRules.IsBeneficialFilter(targetFilter))
                    {
                        beneficialStatusCount += 1;
                    }
                    else
                    {
                        harmfulStatusCount += 1;
                    }
                    continue;
                }
                if (BattleTargetTeamRules.IsBeneficialFilter(targetFilter))
                {
                    if (BattleStatusSemanticTable.IsHarmfulStatus(statusId))
                    {
                        continue;
                    }
                    isEmpty = false;
                    beneficialControlCount += hitCount;
                }
                else
                {
                    int marginalControlBasisPoints =
                        EstimateAggregateRefreshStatusMarginalControlBasisPoints(
                            sourceUnit,
                            targetUnit,
                            effectDefinition,
                            statusId
                        );
                    BattleSaveProbabilityResult saveProbability =
                        BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                            sourceUnit,
                            targetUnit,
                            effectDefinition,
                            BuildSaveContext(
                                damageResolver,
                                state,
                                ResolveSkillId(skillDefinition),
                                sourceUnit
                            )
                        );
                    if (saveProbability.HasSave)
                    {
                        marginalControlBasisPoints = (int)Math.Clamp(
                            (long)marginalControlBasisPoints
                                * Math.Clamp(saveProbability.FailureProbabilityBasisPoints, 0, 10000)
                                / 10000L,
                            0L,
                            10000L
                        );
                    }
                    if (marginalControlBasisPoints <= 0)
                    {
                        continue;
                    }
                    isEmpty = false;
                    if (marginalControlBasisPoints >= 10000)
                    {
                        harmfulControlCount += hitCount;
                    }
                    else
                    {
                        harmfulControlProbabilityBasisPoints = (int)Math.Clamp(
                            (long)harmfulControlProbabilityBasisPoints
                                + (long)marginalControlBasisPoints * hitCount,
                            0L,
                            int.MaxValue
                        );
                    }
                }
            }
            else if (effectKind == BattleEffectKind.ForcedMove)
            {
                if (
                    BattleKnockbackDistanceRules.ResolveEffectiveDistance(
                        sourceUnit,
                        targetUnit,
                        effectDefinition.ForcedMoveModeKind,
                        effectDefinition.ForcedMoveDistance
                    ) <= 0
                )
                {
                    continue;
                }
                isEmpty = false;
                if (BattleTargetTeamRules.IsBeneficialFilter(targetFilter))
                {
                    beneficialControlCount += hitCount;
                }
                else
                {
                    harmfulControlCount += hitCount;
                }
            }
            else if (effectKind == BattleEffectKind.LayeredBarrier)
            {
                BattleLayeredBarrierProjection projection =
                    BattleLayeredBarrierProjectionRules.Build(
                        state,
                        request.GridService,
                        request.BarrierProfileDefinitions,
                        sourceUnit,
                        targetUnit,
                        effectDefinition
                    );
                if (projection.UtilityControlCount > 0)
                {
                    isEmpty = false;
                    beneficialControlCount += projection.UtilityControlCount * hitCount;
                }
            }
            else if (effectKind == BattleEffectKind.Shield)
            {
                isEmpty = false;
                BattleShieldValueRange range = BattleShieldPreviewRules.BuildValueRange(
                    sourceUnit,
                    skillDefinition,
                    effectDefinition
                );
                shieldGainBasisPoints += BattleShieldPreviewRules.EstimateExpectedNetGainBasisPoints(
                    targetUnit,
                    range
                );
            }
            else if (effectKind == BattleEffectKind.EquipmentDurabilityDamage)
            {
                BattleEquipmentDurabilityPreviewData durabilityPreview =
                    new BattleEquipmentDurabilityResolver().BuildPreview(
                        sourceUnit,
                        targetUnit,
                        effectDefinition,
                        skillDefinition?.SkillId ?? new StringName(""),
                        request.ItemDefinitions
                    );
                if (durabilityPreview?.HasMatchingEquipment == true)
                {
                    isEmpty = false;
                    durabilityLossBasisPoints +=
                        durabilityPreview.ExpectedDurabilityLossBasisPoints * hitCount;
                    durabilityDestructionProbabilityBasisPoints = Math.Max(
                        durabilityDestructionProbabilityBasisPoints,
                        durabilityPreview.DestructionProbabilityBasisPoints
                    );
                }
            }
            else if (
                effectKind == BattleEffectKind.StaminaRestore
                || effectKind == BattleEffectKind.BodySizeCategoryOverride
            )
            {
                isEmpty = false;
                beneficialControlCount += hitCount;
            }
            else if (
                effectKind == BattleEffectKind.Terrain
                || effectKind == BattleEffectKind.TerrainEffect
            )
            {
                if (!IsMarginalTerrainField(effectDefinition))
                {
                    isEmpty = false;
                    terrainEffectCount += hitCount;
                }
            }
            else if (
                effectKind == BattleEffectKind.Height
                || effectKind == BattleEffectKind.HeightDelta
            )
            {
                isEmpty = false;
                heightDelta += Math.Abs(effectDefinition.HeightDelta) * hitCount;
            }
        }

        if (damageEffects.Count > 0)
        {
            DamageEstimateInternal estimateResult = defenseProjection == null
                ? EstimateDamageForTarget(
                    damageResolver,
                    sourceUnit,
                    RepeatEffectDefinitions(damageEffects, hitCount),
                    targetUnit,
                    ResolveSkillId(skillDefinition),
                    state
                )
                : BuildEquipmentDefenseDirectDamageEstimate(defenseProjection);
            meleeSourceAfter = estimateResult.EquipmentMeleeSourceAfter;
            harmfulControlProbabilityBasisPoints +=
                estimateResult.EquipmentHarmfulStatusProbabilityBasisPoints;
            healing += estimateResult.EquipmentRecoveryHealing;
            damage += estimateResult.Damage;
            postSaveDamage += estimateResult.PostSaveDamage;
            shieldAbsorbed += estimateResult.ShieldAbsorbed + estimateResult.TemporaryHpAbsorbed;
            stableLethal |= estimateResult.StableLethal;
            lethalProbabilityBasisPoints = Math.Max(
                lethalProbabilityBasisPoints,
                estimateResult.LethalProbabilityBasisPoints
            );
            hasTypedLethalPreview |= estimateResult.HasTypedLethalPreview;
            saveEstimates.AddRange(estimateResult.SaveEstimates);
            damageEstimates = estimateResult.DamageEstimates;

            foreach (CombatEffectDefinition damageEffect in damageEffects)
            {
                if (
                    (damageEffect.SkipTurn || damageEffect.LockCounterattack)
                    && !IsEmpty(damageEffect.SaveFailureStatusId)
                    && !stableLethal
                    && BattleStatusApplicationRules.CanApply(
                        targetUnit,
                        damageEffect,
                        damageEffect.SaveFailureStatusId
                    )
                    && (
                        !damageEffect.SkipTurn
                        || ResolveThreatReadyInTu(state, targetUnit) < damageEffect.DurationTu
                    )
                )
                {
                    int marginal = EstimateAggregateRefreshStatusMarginalControlBasisPoints(
                        sourceUnit,
                        targetUnit,
                        damageEffect,
                        damageEffect.SaveFailureStatusId
                    );
                    if (
                        damageEffect.SkipTurn
                        && targetUnit.GetStatusEffectsTyped().Any(s =>
                            s.skip_turn
                            && s.stacks > 0
                            && (s.duration < 0 || s.duration >= damageEffect.DurationTu)
                        )
                    )
                    {
                        marginal = 0;
                    }
                    BattleSaveProbabilityResult probability =
                        BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                            sourceUnit,
                            targetUnit,
                            damageEffect,
                            BuildSaveContext(
                                damageResolver,
                                state,
                                ResolveSkillId(skillDefinition),
                                sourceUnit
                            )
                        );
                    if (probability.HasSave)
                    {
                        harmfulControlProbabilityBasisPoints = (int)Math.Clamp(
                            (long)harmfulControlProbabilityBasisPoints
                                + (long)marginal * probability.FailureProbabilityBasisPoints / 10000L,
                            0L,
                            int.MaxValue
                        );
                    }
                }
                if ((damageEffect?.SaveFailureStatusOutcomes?.Count ?? 0) == 0)
                {
                    continue;
                }
                BattleSaveProbabilityResult controlProbability =
                    BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                        sourceUnit,
                        targetUnit,
                        damageEffect,
                        BuildSaveContext(
                            damageResolver,
                            state,
                            ResolveSkillId(skillDefinition),
                            sourceUnit
                        )
                    );
                if (!controlProbability.HasSave)
                {
                    continue;
                }
                harmfulControlProbabilityBasisPoints = (int)Math.Clamp(
                    (long)harmfulControlProbabilityBasisPoints
                        + (long)Math.Clamp(controlProbability.FailureProbabilityBasisPoints, 0, 10000)
                            * hitCount,
                    0L,
                    int.MaxValue
                );
            }
        }

        return new BattleTargetExpectedOutcome
        {
            TargetUnitId = targetUnit.unit_id,
            IsEmpty = isEmpty,
            Damage = damage,
            RetimedDamage = retimedDamage,
            PostSaveDamage = postSaveDamage,
            ShieldAbsorbed = shieldAbsorbed,
            StableLethal = stableLethal,
            LethalProbabilityBasisPoints = lethalProbabilityBasisPoints,
            HasTypedLethalPreview = hasTypedLethalPreview,
            Healing = healing,
            ShieldGainBasisPoints = shieldGainBasisPoints,
            EquipmentDurabilityLossBasisPoints = durabilityLossBasisPoints,
            EquipmentDestructionProbabilityBasisPoints = durabilityDestructionProbabilityBasisPoints,
            HarmfulStatusCount = harmfulStatusCount,
            BeneficialStatusCount = beneficialStatusCount,
            HarmfulControlCount = harmfulControlCount,
            BeneficialControlCount = beneficialControlCount,
            HarmfulControlProbabilityBasisPoints = harmfulControlProbabilityBasisPoints,
            TerrainEffectCount = terrainEffectCount,
            HeightDelta = heightDelta,
            EnemyMpDrained = enemyMpDrained,
            SelfMpRestored = selfMpRestored,
            SaveEstimates = saveEstimates.AsReadOnly(),
            DamageEstimates = damageEstimates.AsReadOnly(),
        };
    }

    internal static bool TryEstimateIncomingBudgetDamageForTarget(
        BattleDamageResolver damageResolver,
        BattleUnitState sourceUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitState targetUnit,
        StringName skillId,
        BattleState battleState,
        out int incomingBudgetDamage
    )
    {
        incomingBudgetDamage = 0;
        if (
            damageResolver == null
            || sourceUnit == null
            || targetUnit == null
        )
        {
            return false;
        }

        CombatEffectDefinition damageEffect = null;
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition?.EffectKind != BattleEffectKind.Damage)
            {
                continue;
            }
            if (damageEffect != null)
            {
                return false;
            }
            damageEffect = effectDefinition;
        }
        if (damageEffect == null)
        {
            return false;
        }
        if (damageEffect.BonusWeaponDiceMultiplier > 0 || damageEffect.BonusDamageSeparateEvent)
        {
            return false;
        }

        bool spatialResolutionAllowed = TryInitializeDamageEstimatePreview(
            damageResolver,
            sourceUnit,
            effectDefinitions,
            targetUnit,
            skillId,
            battleState,
            out BattleDamagePreviewWorkingSet workingSet,
            out DamageResolutionContext damageContext
        );
        if (!spatialResolutionAllowed)
        {
            return true;
        }
        return damageResolver.TryEstimateIncomingBudgetDamageOnWorkingSetTyped(
            workingSet,
            damageEffect,
            damageContext,
            out incomingBudgetDamage
        );
    }

    private static bool TryInitializeDamageEstimatePreview(
        BattleDamageResolver damageResolver,
        BattleUnitState sourceUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitState targetUnit,
        StringName skillId,
        BattleState battleState,
        out BattleDamagePreviewWorkingSet workingSet,
        out DamageResolutionContext damageContext
    )
    {
        workingSet = BattleDamagePreviewWorkingSet.CreateDetached(
            sourceUnit,
            targetUnit,
            battleState
        );
        damageContext = DamageResolutionContext
            .ForSkill(skillId)
            .WithBattleState(workingSet?.BattleState)
            .WithDamageOriginKind(
                BattleDamageOriginContentRules.ResolveProducerOrigin(
                    BattleDamageOriginKind.MainDirectEffect,
                    sourceUnit,
                    targetUnit
                )
            );
        return damageResolver.TryResolveIncomingAttackSpatialReactionPreview(
            workingSet,
            skillId,
            effectDefinitions,
            damageContext.WithDetachedPreviewMode()
        );
    }

    internal static DamageEstimateInternal EstimateDamageForTarget(
        BattleDamageResolver damageResolver,
        BattleUnitState sourceUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitState targetUnit,
        StringName skillId,
        BattleState battleState
    )
    {
        if (damageResolver != null)
        {
            return EstimateDamageForTargetWithResolver(
                damageResolver,
                sourceUnit,
                effectDefinitions,
                targetUnit,
                skillId,
                battleState
            );
        }

        int total = 0;
        int postSaveTotal = 0;
        var saveEstimates = new List<BattleExpectedSaveEstimate>();
        var damageEstimates = new List<BattleExpectedDamageBreakdown>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition == null || effectDefinition.EffectKind != BattleEffectKind.Damage)
            {
                continue;
            }
            int baseDamage = EstimateDamageFromDefinition(effectDefinition, sourceUnit);
            int bonusDamage = EstimateConditionalBonusDamage(
                effectDefinition,
                sourceUnit,
                targetUnit
            );
            double multiplier = ResolveEffectDamageMultiplier(
                effectDefinition,
                sourceUnit,
                targetUnit
            );
            int preSaveDamage = Math.Max(RoundToInt((baseDamage + bonusDamage) * multiplier), 0);
            BattleExpectedSaveEstimate saveEstimate = BuildDamageSaveEstimate(
                damageResolver,
                sourceUnit,
                targetUnit,
                effectDefinition,
                preSaveDamage,
                skillId,
                battleState
            );
            int adjustedDamage = saveEstimate?.DamageAfterSaveEstimate ?? preSaveDamage;
            total += adjustedDamage;
            postSaveTotal += adjustedDamage;
            bool stableLethal = adjustedDamage >= Math.Max(targetUnit?.GetCurrentHp() ?? 1, 1);
            damageEstimates.Add(
                new BattleExpectedDamageBreakdown
                {
                    HpDamage = adjustedDamage,
                    Damage = adjustedDamage,
                    PostSaveDamage = adjustedDamage,
                    IncomingBudgetDamage = adjustedDamage,
                    ShieldAbsorbed = 0,
                    StableLethal = stableLethal,
                    LethalProbabilityBasisPoints = stableLethal ? 10000 : 0,
                }
            );
            if (saveEstimate != null && saveEstimate.HasSave)
            {
                saveEstimates.Add(saveEstimate);
            }
        }
        bool totalLethal = total >= Math.Max(targetUnit?.GetCurrentHp() ?? 1, 1);
        return new DamageEstimateInternal
        {
            Damage = total,
            HpDamage = total,
            PostSaveDamage = postSaveTotal,
            IncomingBudgetDamage = postSaveTotal,
            StableLethal = totalLethal,
            LethalProbabilityBasisPoints = totalLethal ? 10000 : 0,
            SaveEstimates = saveEstimates,
            DamageEstimates = damageEstimates,
        };
    }

    private static DamageEstimateInternal EstimateDamageForTargetWithResolver(
        BattleDamageResolver damageResolver,
        BattleUnitState sourceUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitState targetUnit,
        StringName skillId,
        BattleState battleState
    )
    {
        int totalHpDamage = 0;
        int equipmentHarmfulStatusProbability = 0;
        int equipmentRecoveryHealing = 0;
        int totalPostSaveDamage = 0;
        int totalIncomingBudgetDamage = 0;
        int totalShieldAbsorbed = 0;
        int totalTemporaryHpAbsorbed = 0;
        bool shieldBroken = false;
        bool stableLethal = false;
        int lethalProbabilityBasisPoints = 0;
        int fatalInterceptProbabilityBasisPoints = 0;
        int expectedSurvivalHp = 0;
        bool hasTypedLethalPreview = false;
        var saveEstimates = new List<BattleExpectedSaveEstimate>();
        var damageEstimates = new List<BattleExpectedDamageBreakdown>();

        if (
            !TryInitializeDamageEstimatePreview(
                damageResolver,
                sourceUnit,
                effectDefinitions,
                targetUnit,
                skillId,
                battleState,
                out BattleDamagePreviewWorkingSet previewWorkingSet,
                out DamageResolutionContext damageContext
            )
        )
        {
            return new DamageEstimateInternal { HasTypedLethalPreview = true };
        }
        BattleUnitState workingTarget = previewWorkingSet?.TargetPreview;

        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition == null || effectDefinition.EffectKind != BattleEffectKind.Damage)
            {
                continue;
            }
            int segmentCount =
                effectDefinition.BonusWeaponDiceMultiplier > 0
                || effectDefinition.BonusDamageSeparateEvent
                    ? 2
                    : 1;
            for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                BattleDamagePreviewScoreResult effectPreview =
                    damageResolver.PreviewDamageScoreOnWorkingSetTyped(
                        previewWorkingSet,
                        effectDefinition,
                        damageContext,
                        BattleDamagePreviewRollMode.Average,
                        BattleDamagePreviewSaveMode.Expected,
                        conditionalBonusOnly: segmentIndex == 1
                    );
                DamageEstimateInternal normalized = NormalizeDamageScorePreview(
                    effectPreview,
                    targetUnit
                );
                ApplyLethalEstimateToFirstBreakdown(normalized);

                totalHpDamage += normalized.Damage;
                equipmentHarmfulStatusProbability +=
                    normalized.EquipmentHarmfulStatusProbabilityBasisPoints;
                equipmentRecoveryHealing += normalized.EquipmentRecoveryHealing;
                totalPostSaveDamage += normalized.PostSaveDamage;
                totalIncomingBudgetDamage += normalized.IncomingBudgetDamage;
                totalShieldAbsorbed += normalized.ShieldAbsorbed;
                totalTemporaryHpAbsorbed += normalized.TemporaryHpAbsorbed;
                shieldBroken |= normalized.ShieldBroken;
                stableLethal |= normalized.StableLethal;
                lethalProbabilityBasisPoints = Math.Max(
                    lethalProbabilityBasisPoints,
                    normalized.LethalProbabilityBasisPoints
                );
                fatalInterceptProbabilityBasisPoints = Math.Max(
                    fatalInterceptProbabilityBasisPoints,
                    normalized.FatalInterceptProbabilityBasisPoints
                );
                expectedSurvivalHp = Math.Max(expectedSurvivalHp, normalized.ExpectedSurvivalHp);
                hasTypedLethalPreview |= normalized.HasTypedLethalPreview;
                saveEstimates.AddRange(normalized.SaveEstimates);
                damageEstimates.AddRange(normalized.DamageEstimates);
            }
        }

        if (damageEstimates.Count > 0)
        {
            damageEstimates[0].PeriodicHealingDenied = BattlePeriodicHealingDenialRules.Estimate(
                battleState,
                sourceUnit,
                targetUnit,
                previewWorkingSet?.TargetPreview
            );
        }

        return new DamageEstimateInternal
        {
            EquipmentMeleeSourceAfter = previewWorkingSet?.SourcePreview,
            EquipmentHarmfulStatusProbabilityBasisPoints = equipmentHarmfulStatusProbability,
            EquipmentRecoveryHealing = equipmentRecoveryHealing,
            Damage = totalHpDamage,
            HpDamage = totalHpDamage,
            PostSaveDamage = totalPostSaveDamage,
            IncomingBudgetDamage = totalIncomingBudgetDamage,
            ShieldAbsorbed = totalShieldAbsorbed,
            TemporaryHpAbsorbed = totalTemporaryHpAbsorbed,
            ShieldBroken = shieldBroken,
            StableLethal = stableLethal,
            LethalProbabilityBasisPoints = lethalProbabilityBasisPoints,
            FatalInterceptProbabilityBasisPoints = fatalInterceptProbabilityBasisPoints,
            ExpectedSurvivalHp = expectedSurvivalHp,
            HasTypedLethalPreview = hasTypedLethalPreview,
            SaveEstimates = saveEstimates,
            DamageEstimates = damageEstimates,
        };
    }

    private static DamageEstimateInternal NormalizeDamageScorePreview(
        BattleDamagePreviewScoreResult preview,
        BattleUnitState target
    )
    {
        preview ??= BattleDamagePreviewScoreResult.Empty();
        BattleExpectedSaveEstimate primarySaveEstimate =
            BattleExpectedSaveEstimate.FromPreviewSaveEstimate(preview.SaveEstimate);
        var saveEstimates = new List<BattleExpectedSaveEstimate>();
        var breakdownSaveEstimates = new List<BattleExpectedSaveEstimate>();
        if (primarySaveEstimate != null)
        {
            saveEstimates.Add(primarySaveEstimate);
            breakdownSaveEstimates.Add(primarySaveEstimate);
        }
        var diagnostics = new List<object>();
        if (preview.Diagnostics != null)
        {
            foreach (object diag in preview.Diagnostics)
            {
                diagnostics.Add(diag);
            }
        }
        var damageEstimate = new BattleExpectedDamageBreakdown
        {
            HpDamage = preview.HpDamage,
            Damage = preview.HpDamage,
            PostSaveDamage = preview.PostSaveDamage,
            IncomingBudgetDamage = preview.IncomingBudgetDamage,
            ShieldAbsorbed = preview.ShieldAbsorbed,
            ShieldBroken = preview.ShieldBroken,
            SaveEstimates = breakdownSaveEstimates.AsReadOnly(),
            Diagnostics = diagnostics.AsReadOnly(),
        };
        int recovery = EstimateEquipmentRecoveryHealing(preview, target);
        int netHpDamage = Math.Max(preview.HpDamage - recovery, 0);
        return new DamageEstimateInternal
        {
            EquipmentHarmfulStatusProbabilityBasisPoints = EstimateEquipmentStatusBenefit(
                preview,
                target
            ),
            EquipmentRecoveryHealing = Math.Max(recovery - preview.HpDamage, 0),
            Damage = netHpDamage,
            HpDamage = netHpDamage,
            PostSaveDamage = preview.PostSaveDamage,
            IncomingBudgetDamage = preview.IncomingBudgetDamage,
            ShieldAbsorbed = preview.ShieldAbsorbed,
            TemporaryHpAbsorbed = preview.TemporaryHpAbsorbed,
            ShieldBroken = preview.ShieldBroken,
            StableLethal = preview.StableLethal,
            LethalProbabilityBasisPoints = preview.LethalProbabilityBasisPoints,
            FatalInterceptProbabilityBasisPoints = preview.FatalInterceptProbabilityBasisPoints,
            ExpectedSurvivalHp = preview.ExpectedSurvivalHp,
            HasTypedLethalPreview = true,
            SaveEstimates = saveEstimates,
            DamageEstimates = new List<BattleExpectedDamageBreakdown> { damageEstimate },
        };
    }

    private static void ApplyLethalEstimateToFirstBreakdown(DamageEstimateInternal normalized)
    {
        if (normalized?.DamageEstimates == null || normalized.DamageEstimates.Count == 0)
        {
            return;
        }
        BattleExpectedDamageBreakdown estimate = normalized.DamageEstimates[0];
        estimate.StableLethal = normalized.StableLethal;
        estimate.LethalProbabilityBasisPoints = normalized.LethalProbabilityBasisPoints;
    }

    private static DamageEstimateInternal BuildEquipmentDefenseDirectDamageEstimate(
        BattleEquipmentDefenseUnitProjection projection
    )
    {
        int rawHpDamage = Math.Max(projection?.DirectHpDamage ?? 0, 0);
        int recoveryAppliedToDirect = Math.Min(
            rawHpDamage,
            Math.Max(projection?.RecoveryHealing ?? 0, 0)
        );
        int hpDamage = rawHpDamage - recoveryAppliedToDirect;
        int lethalProbability = projection?.LethalProbabilityBasisPoints ?? 0;
        bool stableLethal = rawHpDamage > 0 && lethalProbability >= 10000;
        var breakdown = new BattleExpectedDamageBreakdown
        {
            HpDamage = hpDamage,
            Damage = hpDamage,
            PostSaveDamage = hpDamage,
            IncomingBudgetDamage = rawHpDamage,
            StableLethal = stableLethal,
            LethalProbabilityBasisPoints = lethalProbability,
        };
        return new DamageEstimateInternal
        {
            EquipmentRecoveryHealing = Math.Max(
                (projection?.RecoveryHealing ?? 0) - rawHpDamage - (projection?.RedirectedHpDamage ?? 0),
                0
            ),
            Damage = hpDamage,
            HpDamage = hpDamage,
            PostSaveDamage = hpDamage,
            IncomingBudgetDamage = rawHpDamage,
            StableLethal = stableLethal,
            LethalProbabilityBasisPoints = lethalProbability,
            ExpectedSurvivalHp = Math.Max(projection?.HpAfter ?? 0, 0),
            HasTypedLethalPreview = true,
            DamageEstimates = new List<BattleExpectedDamageBreakdown> { breakdown },
        };
    }

    private static BattleTargetExpectedOutcome EstimateExecuteOutcome(
        BattleDamageResolver damageResolver,
        SkillDefinition skillDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        int hitCount,
        BattleState battleState,
        int enemyMpDrained,
        int selfMpRestored
    )
    {
        if (
            skillDefinition == null
            || sourceUnit == null
            || targetUnit == null
            || effectDefinition == null
        )
        {
            return new BattleTargetExpectedOutcome
            {
                TargetUnitId = targetUnit?.unit_id ?? new StringName(""),
                IsEmpty = true,
                IsExecute = true,
                EnemyMpDrained = enemyMpDrained,
                SelfMpRestored = selfMpRestored,
            };
        }
        StringName skillId = ResolveSkillId(skillDefinition);
        BattleExecutionRuleParams parameters = BattleExecutionRuleParams.FromEffect(
            effectDefinition,
            skillId
        );
        BattleExecutePlan plan = BattleExecutionRules.BuildExecutePlan(
            sourceUnit,
            targetUnit,
            parameters
        );
        if (!plan.CanExecute)
        {
            return new BattleTargetExpectedOutcome
            {
                TargetUnitId = targetUnit.unit_id,
                IsEmpty = true,
                IsExecute = true,
                EnemyMpDrained = enemyMpDrained,
                SelfMpRestored = selfMpRestored,
            };
        }

        BattleExpectedSaveEstimate saveEstimate = BuildDamageSaveEstimate(
            damageResolver,
            sourceUnit,
            targetUnit,
            effectDefinition,
            plan.FatalDamage,
            skillId,
            battleState
        );
        int saveFailureBps = saveEstimate?.HasSave == true
            ? Math.Clamp(saveEstimate.SaveFailureProbabilityBasisPoints, 0, 10000)
            : 10000;
        int protectionPenaltyBps = EstimateDeathProtectionPenaltyBasisPoints(targetUnit);
        int killBps = Math.Clamp(saveFailureBps - protectionPenaltyBps, 0, 10000);
        int expectedDamage = plan.FatalDamage * saveFailureBps / 10000;
        int scaledHitCount = Math.Max(hitCount, 1);
        var saveEstimates = new List<BattleExpectedSaveEstimate>();
        if (saveEstimate != null)
        {
            saveEstimates.Add(saveEstimate.Scaled(scaledHitCount));
        }

        int scaledDamage = expectedDamage * scaledHitCount;
        return new BattleTargetExpectedOutcome
        {
            TargetUnitId = targetUnit.unit_id,
            IsEmpty = false,
            IsExecute = true,
            Damage = scaledDamage,
            PostSaveDamage = scaledDamage,
            StableLethal = killBps >= 10000,
            KillProbabilityBasisPoints = killBps,
            SoulFractureApplied = plan.SoulFractureParams.HasValue,
            HarmfulControlCount = plan.SoulFractureParams.HasValue ? 1 : 0,
            EnemyMpDrained = enemyMpDrained,
            SelfMpRestored = selfMpRestored,
            SaveEstimates = saveEstimates.AsReadOnly(),
            DamageEstimates = new[]
            {
                new BattleExpectedDamageBreakdown
                {
                    HpDamage = scaledDamage,
                    Damage = scaledDamage,
                    PostSaveDamage = scaledDamage,
                    IncomingBudgetDamage = scaledDamage,
                    ShieldAbsorbed = 0,
                    StableLethal = killBps >= 10000,
                    LethalProbabilityBasisPoints = killBps,
                    SaveEstimates = saveEstimates.AsReadOnly(),
                },
            },
        };
    }

    private static BattleTargetExpectedOutcome EstimateGradedSaveExecuteOutcome(
        BattleDamageResolver damageResolver,
        SkillDefinition skillDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        int hitCount,
        BattleState battleState,
        int enemyMpDrained,
        int selfMpRestored
    )
    {
        if (
            skillDefinition == null
            || sourceUnit == null
            || targetUnit == null
            || effectDefinition == null
            || !PhantasmalKillExecutionRules.TryReadPhantasmalKillProfile(
                effectDefinition,
                out PhantasmalKillExecutionProfile profile,
                out _
            )
        )
        {
            return new BattleTargetExpectedOutcome
            {
                TargetUnitId = targetUnit?.unit_id ?? new StringName(""),
                IsEmpty = true,
                IsExecute = true,
                EnemyMpDrained = enemyMpDrained,
                SelfMpRestored = selfMpRestored,
            };
        }

        StringName skillId = ResolveSkillId(skillDefinition);
        BattleSaveContext saveContext = BuildSaveContext(
            damageResolver,
            battleState,
            skillId,
            sourceUnit
        );
        BattleGradedSaveGradeDistribution distribution =
            PhantasmalKillExecutionRules.EstimateGradeDistribution(
                sourceUnit,
                targetUnit,
                effectDefinition,
                saveContext
            );
        if (distribution.ImmuneBasisPoints >= 10000)
        {
            return new BattleTargetExpectedOutcome
            {
                TargetUnitId = targetUnit.unit_id,
                IsEmpty = true,
                IsExecute = true,
                EnemyMpDrained = enemyMpDrained,
                SelfMpRestored = selfMpRestored,
            };
        }

        int scaledHitCount = Math.Max(hitCount, 1);
        int failureDamage = PhantasmalKillExecutionRules.EstimateAverageDiceDamage(
            profile.FailureDamageDiceCount,
            profile.FailureDamageDiceSides
        );
        int criticalFailureDamage = PhantasmalKillExecutionRules.EstimateAverageDiceDamage(
            profile.CriticalFailureDamageDiceCount,
            profile.CriticalFailureDamageDiceSides
        );
        int expectedDamage = RoundToInt(
            (
                failureDamage * (double)distribution.FailureBasisPoints
                + criticalFailureDamage * (double)distribution.CriticalFailureBasisPoints
            ) / 10000.0
        );
        int targetMaxHp = GetUnitMaxHp(targetUnit);
        int failureExecuteThreshold =
            PhantasmalKillExecutionRules.ResolveFailureExecuteThreshold(profile, targetMaxHp);
        int criticalFailureExecuteThreshold =
            PhantasmalKillExecutionRules.ResolveCriticalFailureExecuteThreshold(
                profile,
                targetMaxHp
            );
        int killBasisPoints = 0;
        if (targetUnit.GetCurrentHp() <= failureExecuteThreshold)
        {
            killBasisPoints += distribution.FailureBasisPoints;
        }
        if (targetUnit.GetCurrentHp() <= criticalFailureExecuteThreshold)
        {
            killBasisPoints += distribution.CriticalFailureBasisPoints;
        }
        killBasisPoints = Math.Clamp(killBasisPoints, 0, 10000);

        int controlCount = RoundToInt(
            (
                distribution.SuccessBasisPoints
                + 2.0 * distribution.FailureBasisPoints
                + 2.0 * distribution.CriticalFailureBasisPoints
            ) / 10000.0
        );
        BattleExpectedSaveEstimate saveEstimate = BuildGradedSaveExecuteEstimate(
            damageResolver,
            sourceUnit,
            targetUnit,
            effectDefinition,
            skillId,
            failureDamage,
            criticalFailureDamage,
            expectedDamage,
            distribution,
            battleState
        );
        var saveEstimates = new List<BattleExpectedSaveEstimate>();
        if (saveEstimate != null)
        {
            saveEstimates.Add(saveEstimate.Scaled(scaledHitCount));
        }

        int scaledDamage = expectedDamage * scaledHitCount;
        return new BattleTargetExpectedOutcome
        {
            TargetUnitId = targetUnit.unit_id,
            IsEmpty = false,
            IsExecute = true,
            Damage = scaledDamage,
            PostSaveDamage = scaledDamage,
            StableLethal = killBasisPoints >= 10000,
            KillProbabilityBasisPoints = killBasisPoints,
            HarmfulControlCount = controlCount * scaledHitCount,
            EnemyMpDrained = enemyMpDrained,
            SelfMpRestored = selfMpRestored,
            SaveEstimates = saveEstimates.AsReadOnly(),
            DamageEstimates = new[]
            {
                new BattleExpectedDamageBreakdown
                {
                    HpDamage = scaledDamage,
                    Damage = scaledDamage,
                    PostSaveDamage = scaledDamage,
                    IncomingBudgetDamage = scaledDamage,
                    ShieldAbsorbed = 0,
                    StableLethal = killBasisPoints >= 10000,
                    LethalProbabilityBasisPoints = killBasisPoints,
                    SaveEstimates = saveEstimates.AsReadOnly(),
                },
            },
        };
    }

    private static BattleExpectedSaveEstimate BuildGradedSaveExecuteEstimate(
        BattleDamageResolver damageResolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName skillId,
        int failureDamage,
        int criticalFailureDamage,
        int expectedDamage,
        BattleGradedSaveGradeDistribution distribution,
        BattleState battleState
    )
    {
        BattleSaveProbabilityResult probability =
            BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                sourceUnit,
                targetUnit,
                effectDefinition,
                BuildSaveContext(damageResolver, battleState, skillId, sourceUnit)
            );
        if (!probability.HasSave)
        {
            return null;
        }
        int successBps = Math.Clamp(
            distribution.CriticalSuccessBasisPoints + distribution.SuccessBasisPoints,
            0,
            10000
        );
        int failureBps = Math.Clamp(
            distribution.FailureBasisPoints + distribution.CriticalFailureBasisPoints,
            0,
            10000
        );
        return new BattleExpectedSaveEstimate
        {
            HasSave = true,
            DamageBeforeSave = Math.Max(criticalFailureDamage, failureDamage),
            DamageAfterSaveEstimate = Math.Max(expectedDamage, 0),
            DamageOnSaveFailure = Math.Max(failureDamage, 0),
            DamageOnSaveSuccess = 0,
            SavePartialOnSuccess = false,
            SaveSuccessProbabilityBasisPoints = successBps,
            SaveSuccessRatePercent = RoundToInt(successBps / 100.0),
            SaveFailureProbabilityBasisPoints = failureBps,
            Dc = probability.Dc,
            Ability = probability.Ability.ToString(),
            SaveTag = probability.SaveTag.ToString(),
            AdvantageState = probability.AdvantageState.ToString(),
            AbilityValue = probability.AbilityValue,
            AbilityModifier = probability.AbilityModifier,
            Bonus = probability.Bonus,
            Immune = probability.Immune,
            HitCount = 1,
        };
    }

    private static BattleExpectedSaveEstimate BuildDamageSaveEstimate(
        BattleDamageResolver damageResolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        int damageBeforeSave,
        StringName skillId,
        BattleState battleState
    )
    {
        BattleSaveProbabilityResult probability =
            BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                sourceUnit,
                targetUnit,
                effectDefinition,
                BuildSaveContext(damageResolver, battleState, skillId, sourceUnit)
            );
        if (!probability.HasSave)
        {
            return new BattleExpectedSaveEstimate
            {
                HasSave = false,
                DamageBeforeSave = damageBeforeSave,
                DamageAfterSaveEstimate = damageBeforeSave,
                DamageOnSaveFailure = damageBeforeSave,
                DamageOnSaveSuccess = damageBeforeSave,
                HitCount = 1,
            };
        }
        int successBasisPoints = Math.Clamp(probability.SuccessProbabilityBasisPoints, 0, 10000);
        int failureBasisPoints = Math.Clamp(probability.FailureProbabilityBasisPoints, 0, 10000);
        int damageOnSaveSuccess = 0;
        if (effectDefinition.SavePartialOnSuccess && !probability.Immune)
        {
            damageOnSaveSuccess = damageBeforeSave / 2;
        }
        int expectedDamage = RoundToInt(
            (
                (double)damageBeforeSave * failureBasisPoints
                + (double)damageOnSaveSuccess * successBasisPoints
            ) / 10000.0
        );
        return new BattleExpectedSaveEstimate
        {
            HasSave = true,
            DamageBeforeSave = damageBeforeSave,
            DamageAfterSaveEstimate = Math.Max(expectedDamage, 0),
            DamageOnSaveFailure = damageBeforeSave,
            DamageOnSaveSuccess = damageOnSaveSuccess,
            SavePartialOnSuccess = effectDefinition.SavePartialOnSuccess,
            SaveSuccessProbabilityBasisPoints = successBasisPoints,
            SaveSuccessRatePercent = RoundToInt(successBasisPoints / 100.0),
            SaveFailureProbabilityBasisPoints = failureBasisPoints,
            Dc = probability.Dc,
            Ability = probability.Ability.ToString(),
            SaveTag = probability.SaveTag.ToString(),
            AdvantageState = probability.AdvantageState.ToString(),
            AbilityValue = probability.AbilityValue,
            AbilityModifier = probability.AbilityModifier,
            Bonus = probability.Bonus,
            Immune = probability.Immune,
            HitCount = 1,
        };
    }

    private static BattleSaveContext BuildSaveContext(
        BattleDamageResolver damageResolver,
        BattleState battleState,
        StringName skillId,
        BattleUnitState sourceUnit
    )
    {
        BattleSaveContext context = BattleSaveContext.ForSkill(skillId);
        return damageResolver?.AttachEquipmentSaveModifierPorts(
            context,
            battleState,
            isPreview: true,
            origin: sourceUnit?.EquipmentSpellCast?.IsEquipmentTriggered == true
                ? BattleDamageOriginKind.EquipmentTriggeredSkill
                : BattleDamageOriginKind.MainDirectEffect
        ) ?? context;
    }

    private static int EstimateEquipmentRecoveryHealing(
        BattleDamagePreviewScoreResult preview,
        BattleUnitState target
    )
    {
        int amount = 0;
        foreach (var action in preview.EquipmentActionPreviews)
        {
            foreach (var healing in action.HealingGrants)
            {
                if (healing.TargetUnitId == target?.unit_id)
                {
                    amount += healing.ExpectedAmount;
                }
            }
        }
        return amount;
    }

    private static int EstimateEquipmentStatusBenefit(
        BattleDamagePreviewScoreResult preview,
        BattleUnitState target
    )
    {
        int probability = 0;
        foreach (var action in preview.EquipmentActionPreviews)
        {
            foreach (var status in action.StatusApplications)
            {
                if (
                    status.TargetUnitId == target?.unit_id
                    && BattleStatusSemanticTable.IsHarmfulStatus(status.StatusId)
                    && target.GetStatusEffect(status.StatusId) == null
                )
                {
                    probability = (int)Math.Min(
                        (long)probability + status.ApplicationProbabilityBasisPoints,
                        int.MaxValue
                    );
                }
            }
        }
        return probability;
    }

    private static int EstimateDeathProtectionPenaltyBasisPoints(BattleUnitState targetUnit)
    {
        if (targetUnit == null)
        {
            return 0;
        }
        DeathResolutionContext executeContext =
            BattleDeathResolutionRules.PowerWordKillExecuteContext();
        foreach (StringName statusId in targetUnit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = targetUnit.GetStatusEffect(statusId);
            int priority = Math.Max(status?.death_prevention_priority ?? 0, 0);
            if (
                priority > 0
                && BattleDeathResolutionRules.CanDeathPreventionBlock(executeContext, priority)
            )
            {
                return 10000;
            }
        }
        return 0;
    }

    private static int EstimateAggregateRefreshStatusMarginalControlBasisPoints(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName statusId
    )
    {
        if (targetUnit == null || effectDefinition == null || IsEmpty(statusId))
        {
            return 0;
        }
        BattleStatusEffectState existingStatus = targetUnit.GetStatusEffect(statusId);
        if (existingStatus == null)
        {
            return 10000;
        }
        BattleStatusSemantic semantic = BattleStatusSemanticTable.GetSemantic(statusId);
        if (
            !semantic.Defined
            || semantic.StackingScope != BattleStatusStackingScope.Aggregate
            || semantic.StackMode != BattleStatusSemanticTable.STACK_REFRESH
        )
        {
            return 10000;
        }
        BattleStatusEffectState mergedStatus = BattleStatusSemanticTable.MergeStatus(
            effectDefinition,
            sourceUnit?.unit_id ?? new StringName(""),
            existingStatus,
            statusId,
            progressionEligibility: sourceUnit?.CurrentSkillProgressionEligibility
                ?? SkillProgressionEligibility.Eligible
        );
        if (mergedStatus == null)
        {
            return 0;
        }
        if (
            mergedStatus.power > existingStatus.power
            || mergedStatus.stacks > existingStatus.stacks
            || (mergedStatus.lock_counterattack && !existingStatus.lock_counterattack)
        )
        {
            return 10000;
        }
        int incomingDurationTu = Math.Max(effectDefinition.DurationTu, 0);
        int existingDurationTu = existingStatus.duration;
        int mergedDurationTu = mergedStatus.duration;
        if (
            incomingDurationTu <= 0
            || existingDurationTu < 0
            || mergedDurationTu <= existingDurationTu
        )
        {
            return 0;
        }
        int extensionTu = mergedDurationTu - Math.Max(existingDurationTu, 0);
        return (int)Math.Clamp((long)extensionTu * 10000L / incomingDurationTu, 0L, 10000L);
    }

    private static bool WouldAddSourceScopedStatusContribution(
        SkillDefinition skillDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName statusId
    )
    {
        if (
            sourceUnit == null
            || targetUnit == null
            || effectDefinition == null
            || !BattleStatusSemanticTable.UsesSourceDefinitionStacking(statusId)
        )
        {
            return false;
        }
        StringName skillId = ProgressionDataUtils.to_string_name(
            skillDefinition?.SkillId ?? new StringName("")
        );
        BattleStatusSourceIdentity sourceIdentity = skillId != ""
            ? BattleStatusSourceIdentity.Skill(sourceUnit.unit_id, skillId)
            : BattleStatusSourceIdentity.RuntimeEffect(sourceUnit.unit_id, statusId);
        BattleStatusEffectState existingStatus = targetUnit.GetStatusEffect(statusId);
        BattleStatusSourceContributionState before =
            existingStatus?.GetSourceContributionTyped(sourceIdentity);
        BattleStatusEffectState mergedStatus = BattleStatusSemanticTable.MergeStatus(
            effectDefinition,
            sourceUnit.unit_id,
            existingStatus,
            statusId,
            sourceIdentity,
            sourceUnit.CurrentSkillProgressionEligibility
        );
        BattleStatusSourceContributionState after =
            mergedStatus?.GetSourceContributionTyped(sourceIdentity);
        if (after == null)
        {
            return false;
        }
        return before == null
            || after.Stacks > before.Stacks
            || after.Power > before.Power
            || after.DurationTu > before.DurationTu
            || after.TickIntervalTu != before.TickIntervalTu;
    }

    private static int EstimateRecoveryAmount(
        CombatEffectDefinition effectDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit
    )
    {
        if (effectDefinition == null)
        {
            return 0;
        }
        if (effectDefinition.HealToHpPercentFloor > 0)
        {
            return BattleCombatEffectTargetRules.ResolveHealToHpPercentFloorAmount(
                targetUnit,
                effectDefinition.HealToHpPercentFloor
            );
        }
        if (effectDefinition.HealMissingHpPercent > 0)
        {
            return BattleCombatEffectTargetRules.ResolveHealMissingHpPercentAmount(
                targetUnit,
                effectDefinition.HealMissingHpPercent
            );
        }
        if (
            effectDefinition.HealMaxHpPercent > 0
            || effectDefinition.HealWillpowerModifierCoefficient > 0
        )
        {
            return BattleHealingRules.ResolveScaledHealing(
                sourceUnit,
                targetUnit,
                effectDefinition
            );
        }
        if (effectDefinition.DiceCount > 0 && effectDefinition.DiceSidesBase > 0)
        {
            int diceCount = Math.Max(effectDefinition.DiceCount, 1);
            int diceSides = EstimateAttributeScaledDiceSides(effectDefinition, sourceUnit);
            return Math.Max((int)Math.Round(diceCount * (diceSides + 1) / 2.0), 1);
        }
        int amount = Math.Max(effectDefinition.Power, 0);
        if (effectDefinition.DiceCount > 0 && effectDefinition.DiceSides > 0)
        {
            amount += (int)Math.Round(
                Math.Max(effectDefinition.DiceCount, 0)
                    * (Math.Max(effectDefinition.DiceSides, 0) + 1)
                    / 2.0
            );
        }
        return Math.Max(amount, 1);
    }

    private static int EstimateDamageFromDefinition(
        CombatEffectDefinition effectDefinition,
        BattleUnitState sourceUnit
    )
    {
        if (effectDefinition == null)
        {
            return 0;
        }
        int damage = Math.Max(effectDefinition.Power, 0);
        int diceSides =
            effectDefinition.DiceCount > 0 && effectDefinition.DiceSidesBase > 0
                ? EstimateAttributeScaledDiceSides(effectDefinition, sourceUnit)
                : Math.Max(effectDefinition.DiceSides, 0);
        damage += EstimateAverageDiceDamage(
            effectDefinition.DiceCount,
            diceSides,
            effectDefinition.DiceBonus
        );
        if (effectDefinition.AddWeaponDice && sourceUnit != null)
        {
            BattleWeaponProjectionValues weaponProjection =
                sourceUnit.GetWeaponProjectionReadViewTyped().Values;
            BattleWeaponDiceValues weaponDice = weaponProjection.ActiveDice;
            if (weaponDice.HasUsableDice)
            {
                damage += EstimateAverageDiceDamage(
                    weaponDice.DiceCount * Math.Max(effectDefinition.WeaponDiceMultiplier, 1),
                    weaponDice.DiceSides,
                    weaponDice.FlatBonus
                );
            }
        }
        return Math.Max(damage, 0);
    }

    private static int EstimateConditionalBonusDamage(
        CombatEffectDefinition effectDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit
    )
    {
        if (
            effectDefinition == null
            || !BattleDamageBonusConditionRules.IsMet(effectDefinition, sourceUnit, targetUnit)
        )
        {
            return 0;
        }
        int bonusWeaponDamage = 0;
        if (
            effectDefinition.BonusWeaponDiceMultiplier > 0
            && effectDefinition.AddWeaponDice
            && sourceUnit != null
        )
        {
            BattleWeaponDiceValues weaponDice =
                sourceUnit.GetWeaponProjectionReadViewTyped().Values.ActiveDice;
            if (weaponDice.HasUsableDice)
            {
                bonusWeaponDamage = EstimateAverageDiceDamage(
                    weaponDice.DiceCount * effectDefinition.BonusWeaponDiceMultiplier,
                    weaponDice.DiceSides,
                    0
                );
            }
        }
        int diceCount = Math.Max(effectDefinition.BonusDamageDiceCount, 0);
        int diceSides = Math.Max(effectDefinition.BonusDamageDiceSides, 0);
        if (diceCount <= 0 || diceSides <= 0)
        {
            return bonusWeaponDamage;
        }
        int numerator = diceCount * (diceSides + 1);
        int average = numerator / 2 + (numerator % 2 != 0 ? 1 : 0);
        return bonusWeaponDamage + average + effectDefinition.BonusDamageDiceBonus;
    }

    private static double ResolveEffectDamageMultiplier(
        CombatEffectDefinition effectDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit
    )
    {
        if (effectDefinition == null)
        {
            return 1.0;
        }
        double multiplier = Math.Max(effectDefinition.PreResistanceDamageMultiplier, 0.0);
        if (BattleDamageBonusConditionRules.IsMet(effectDefinition, sourceUnit, targetUnit))
        {
            multiplier *= Math.Max(effectDefinition.DamageRatioPercent / 100.0, 0.0);
        }
        return Math.Max(multiplier, 0.0);
    }

    private static int EstimateAverageDiceDamage(int diceCount, int diceSides, int diceBonus)
    {
        int normalizedCount = Math.Max(diceCount, 0);
        int normalizedSides = Math.Max(diceSides, 0);
        if (normalizedCount <= 0 || normalizedSides <= 0)
        {
            return 0;
        }
        return Math.Max(RoundToInt(normalizedCount * (normalizedSides + 1) / 2.0 + diceBonus), 0);
    }

    private static int EstimateAttributeScaledDiceSides(
        CombatEffectDefinition effectDefinition,
        BattleUnitState sourceUnit
    )
    {
        int conMod = GetBaseAttributeModifier(
            sourceUnit,
            UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution)
        );
        int willMod = GetBaseAttributeModifier(
            sourceUnit,
            UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower)
        );
        int baseSides = Math.Max(effectDefinition?.DiceSidesBase ?? 0, 0);
        int conModSides = Math.Max(effectDefinition?.DiceSidesPerConstitutionMod ?? 0, 0);
        int willModSides = Math.Max(effectDefinition?.DiceSidesPerWillpowerMod ?? 0, 0);
        long diceSidesRaw =
            (long)baseSides + (long)conMod * conModSides + (long)willMod * willModSides;
        return (int)Math.Clamp(diceSidesRaw, 4L, int.MaxValue);
    }

    private static int GetBaseAttributeModifier(BattleUnitState unitState, StringName attributeId)
    {
        if (unitState?.attribute_snapshot == null || IsEmpty(attributeId))
        {
            return 0;
        }
        StringName modifierId = AttributeSnapshot.GetBaseAttributeModifierId(attributeId);
        return IsEmpty(modifierId) ? 0 : unitState.attribute_snapshot.GetValue(modifierId);
    }

    private static int ResolveThreatReadyInTu(BattleState state, BattleUnitState threatUnit)
    {
        if (threatUnit == null)
        {
            return int.MaxValue;
        }
        if (state?.timeline?.ready_unit_ids?.Contains(threatUnit.unit_id) == true)
        {
            return 0;
        }
        int ratePercent = BattleTemporalStatusService.GetActionProgressRatePercent(threatUnit);
        if (ratePercent <= 0)
        {
            return int.MaxValue;
        }
        int threshold = threatUnit.GetActionThresholdTyped();
        if (threshold <= 0)
        {
            threshold = BattleUnitState.DefaultActionThreshold;
        }
        int progress = Math.Clamp(
            threatUnit.GetActionProgressTyped(),
            0,
            Math.Max(threshold - 1, 0)
        );
        int remainingProgress = Math.Max(threshold - progress, 0);
        return (remainingProgress * 100 + ratePercent - 1) / ratePercent;
    }

    private static bool IsMarginalTerrainField(CombatEffectDefinition effect) =>
        effect?.EffectKind == BattleEffectKind.TerrainEffect
        && effect.DurationTu > 0
        && (
            (effect.MoveCostDelta > 0 && effect.TerrainRequiresGroundContact)
            || effect.AccuracyModifierSpec?.AppliesToKind
                == BattleAttackRollModifierApplyTarget.AttackDisadvantage
        );

    private static List<CombatEffectDefinition> RepeatEffectDefinitions(
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        int hitCount
    )
    {
        var repeated = new List<CombatEffectDefinition>();
        int safeHitCount = Math.Max(hitCount, 1);
        for (int i = 0; i < safeHitCount; i++)
        {
            foreach (
                CombatEffectDefinition effectDefinition in effectDefinitions
                    ?? Array.Empty<CombatEffectDefinition>()
            )
            {
                if (effectDefinition != null)
                {
                    repeated.Add(effectDefinition);
                }
            }
        }
        return repeated;
    }

    private static bool IsEmpty(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());

    private static StringName ResolveEffectTargetFilter(
        SkillDefinition skillDefinition,
        CombatEffectDefinition effectDefinition
    )
    {
        StringName resolved =
            effectDefinition != null && !IsEmpty(effectDefinition.EffectTargetTeamFilter)
                ? effectDefinition.EffectTargetTeamFilter
                : skillDefinition?.CombatProfile?.TargetTeamFilter ?? new StringName("");
        if (!IsEmpty(resolved))
        {
            return resolved;
        }
        BattleEffectKind effectKind = effectDefinition?.EffectKind ?? BattleEffectKind.Unknown;
        if (
            effectKind
            is BattleEffectKind.Heal
                or BattleEffectKind.Shield
                or BattleEffectKind.LayeredBarrier
                or BattleEffectKind.StaminaRestore
        )
        {
            return "ally";
        }
        return "enemy";
    }

    private static bool IsUnitValidForEffect(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        StringName targetFilter,
        CombatEffectDefinition effectDefinition
    ) =>
        BattleTargetTeamRules.IsUnitValidForFilter(
            sourceUnit,
            targetUnit,
            targetFilter,
            new BattleTargetTeamRules.TargetFilterOptions(
                AllowDeadTargets: BattleEffectTargetRequirementRules.AllowsDeadUnitTarget(
                    effectDefinition
                )
            )
        ) && BattleEffectTargetRequirementRules.IsSatisfied(effectDefinition, targetUnit);

    private static IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>>
        BuildEffectTargetPlan(
            BattleUnitState sourceUnit,
            SkillDefinition skillDefinition,
            IReadOnlyList<CombatEffectDefinition> effectDefinitions,
            IReadOnlyList<BattleUnitState> candidateUnits
        )
    {
        var plan = new Dictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition == null || plan.ContainsKey(effectDefinition))
            {
                continue;
            }
            StringName targetFilter = ResolveEffectTargetFilter(skillDefinition, effectDefinition);
            var eligibleUnits = new List<BattleUnitState>();
            foreach (BattleUnitState candidateUnit in candidateUnits ?? Array.Empty<BattleUnitState>())
            {
                if (
                    candidateUnit != null
                    && IsUnitValidForEffect(sourceUnit, candidateUnit, targetFilter, effectDefinition)
                )
                {
                    eligibleUnits.Add(candidateUnit);
                }
            }
            plan[effectDefinition] = BattleCombatEffectTargetRules.SelectTargets(
                effectDefinition,
                sourceUnit,
                eligibleUnits
            );
        }
        return plan;
    }

    private static IReadOnlyList<CombatEffectDefinition> CollectEffectsForTarget(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>> plan,
        StringName targetUnitId
    )
    {
        var result = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition == null
                || plan == null
                || !plan.TryGetValue(effectDefinition, out IReadOnlyList<BattleUnitState> targets)
            )
            {
                continue;
            }
            foreach (BattleUnitState target in targets ?? Array.Empty<BattleUnitState>())
            {
                if (target?.unit_id == targetUnitId)
                {
                    result.Add(effectDefinition);
                    break;
                }
            }
        }
        return result;
    }

    private static IReadOnlyList<BattleUnitState> CollectPlannedTargets(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>> plan
    )
    {
        var result = new List<BattleUnitState>();
        var seenIds = new HashSet<StringName>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition == null
                || plan == null
                || !plan.TryGetValue(effectDefinition, out IReadOnlyList<BattleUnitState> targets)
            )
            {
                continue;
            }
            foreach (BattleUnitState target in targets ?? Array.Empty<BattleUnitState>())
            {
                if (target != null && seenIds.Add(target.unit_id))
                {
                    result.Add(target);
                }
            }
        }
        return result;
    }

    private static StringName ResolveSkillId(SkillDefinition skillDefinition) =>
        skillDefinition != null ? skillDefinition.SkillId : new StringName("");

    private static int GetUnitMaxHp(BattleUnitState unitState)
    {
        if (unitState == null)
        {
            return 1;
        }
        if (unitState.attribute_snapshot != null)
        {
            int maxHp = unitState.attribute_snapshot.GetValue("hp_max");
            if (maxHp > 0)
            {
                return maxHp;
            }
        }
        return Math.Max(unitState.GetCurrentHp(), 1);
    }

    private static int RoundToInt(double value) => (int)Mathf.Round((float)value);
}
