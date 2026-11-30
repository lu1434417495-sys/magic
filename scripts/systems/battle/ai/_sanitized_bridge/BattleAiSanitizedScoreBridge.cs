using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Whitelist score-service forwarding bridge taking SanitizedBattleView and encapsulating
/// detached preview comparisons so BattleAiScoreService*.cs and score helpers hold zero
/// BattleState or BattleDetachedPreviewState references.
/// </summary>
internal static class BattleAiSanitizedScoreBridge
{
    internal readonly struct EquipmentAuraComparisonBranches
    {
        internal SanitizedBattleView BeforeView { get; }
        internal SanitizedBattleView AfterView { get; }
        internal BattleUnitState ThreatBefore { get; }
        internal BattleUnitState ThreatAfter { get; }
        internal BattleUnitState TargetBefore { get; }
        internal BattleUnitState TargetAfter { get; }

        internal bool IsValid =>
            BeforeView.IsValid
            && AfterView.IsValid
            && TargetBefore != null
            && TargetAfter != null;

        internal EquipmentAuraComparisonBranches(
            SanitizedBattleView beforeView,
            SanitizedBattleView afterView,
            BattleUnitState threatBefore,
            BattleUnitState threatAfter,
            BattleUnitState targetBefore,
            BattleUnitState targetAfter
        )
        {
            BeforeView = beforeView;
            AfterView = afterView;
            ThreatBefore = threatBefore;
            ThreatAfter = threatAfter;
            TargetBefore = targetBefore;
            TargetAfter = targetAfter;
        }
    }

    internal static IReadOnlyList<BattleUnitState> GetUnits(SanitizedBattleView view) =>
        BattleAiSanitizedBridge.GetUnitsReadOnly(view);

    internal static BattleUnitState GetUnit(SanitizedBattleView view, StringName unitId) =>
        BattleAiSanitizedBridge.TryGetUnit(view, unitId, out BattleUnitState unit) ? unit : null;

    internal static bool TryGetUnit(
        SanitizedBattleView view,
        StringName unitId,
        out BattleUnitState unit
    ) => BattleAiSanitizedBridge.TryGetUnit(view, unitId, out unit);

    internal static bool IsReadyUnit(SanitizedBattleView view, StringName unitId)
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state?.timeline?.ready_unit_ids?.Contains(unitId) == true;
    }

    internal static bool IsAttackDisadvantage(
        SanitizedBattleView view,
        BattleUnitState attacker,
        BattleUnitState defender
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && state.IsAttackDisadvantage(attacker, defender);
    }

    internal static BattleCellState GetCellState(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I coord
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null ? grid.GetCellState(state, coord) : null;
    }

    internal static bool IsKnown(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState observer,
        BattleUnitState target
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && BattleObservationRules.IsKnown(state, grid, observer, target);
    }

    internal static bool CanTarget(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState observer,
        BattleUnitState target
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && BattleObservationRules.CanTarget(state, grid, observer, target);
    }

    internal static BattleStealthBenefitPreview ForSkillStealthBenefit(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState actor,
        StringName skillId
    ) =>
        BattleStealthBenefitPreviewRules.ForSkill(
            BattleAiSanitizedBridge.UnwrapState(view),
            grid,
            actor,
            skillId
        );

    internal static IEnumerable<BattleUnitState> GetTemporaryDefenseTargets(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState source,
        BattleUnitState selected,
        EquipmentTemporaryAllyDefenseDefinition profile
    ) =>
        BattleEquipmentDefenseRules.TemporaryDefenseTargets(
            BattleAiSanitizedBridge.UnwrapState(view),
            grid,
            source,
            selected,
            profile
        );

    internal static bool IsEquipmentDefenseInReach(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState actor,
        BattleUnitState target,
        int radius
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && BattleEquipmentDefenseRules.InReach(state, grid, actor, target, radius);
    }

    internal static BattleFacing ChooseDefensiveFacing(
        SanitizedBattleView view,
        BattleUnitState target,
        BattleGridService grid
    ) =>
        BattleFacingRules.ChooseDefensiveFacing(
            BattleAiSanitizedBridge.UnwrapState(view),
            target,
            grid
        );

    internal static AttackCheckInput BuildFateAwareAttackCheckPreview(
        BattleHitResolver hitResolver,
        SanitizedBattleView view,
        BattleUnitState attacker,
        BattleUnitState target,
        AttackCheckInput attackCheck
    ) =>
        hitResolver.BuildFateAwareAttackCheckPreview(
            BattleAiSanitizedBridge.UnwrapState(view),
            attacker,
            target,
            attackCheck
        );

    internal static BattleHuntProgressView GetHuntProgress(
        SanitizedBattleView view,
        BattleUnitState actor,
        string groupId
    ) =>
        BattleEquipmentHuntRules.GetProgress(
            BattleAiSanitizedBridge.UnwrapState(view),
            actor,
            groupId
        );

    internal static BattleSaveContext AttachEquipmentSaveModifierPorts(
        BattleDamageResolver damageResolver,
        BattleSaveContext context,
        SanitizedBattleView view,
        bool isPreview,
        BattleDamageOriginKind origin
    ) =>
        damageResolver?.AttachEquipmentSaveModifierPorts(
            context,
            BattleAiSanitizedBridge.UnwrapState(view),
            isPreview: isPreview,
            origin: origin
        ) ?? context;

    internal static ulong ComputeExpectedOutcomeStateFingerprint(
        SanitizedBattleView view,
        BattleUnitState actor,
        IReadOnlyList<StringName> plannedTargetUnitIds,
        IReadOnlyList<StringName> randomChainCandidateUnitIds,
        IReadOnlyList<BattleRedirectedDamageExpectedOutcome> redirectedOutcomes
    ) =>
        BattleSkillExpectedOutcomeCalculator.ComputeStateFingerprint(
            BattleAiSanitizedBridge.UnwrapState(view),
            actor,
            plannedTargetUnitIds,
            randomChainCandidateUnitIds,
            redirectedOutcomes
        );

    internal static BattleSkillExpectedOutcomePreview BuildExpectedOutcome(
        SanitizedBattleView view,
        BattleGridService gridService,
        BattleDamageResolver damageResolver,
        BattleUnitState sourceUnit,
        SkillDefinition skillDefinition,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        int skillLevel,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        bool actorAlreadyHasActiveAugmentScope,
        IReadOnlyList<StringName> randomChainCandidateOverride,
        int? randomChainMaxHitsOverride,
        int? randomChainMaxAttemptOverride
    ) =>
        BattleSkillExpectedOutcomeCalculator.Build(
            new BattleSkillExpectedOutcomeRequest
            {
                State = BattleAiSanitizedBridge.UnwrapState(view),
                GridService = gridService,
                DamageResolver = damageResolver,
                SourceUnit = sourceUnit,
                SkillDefinition = skillDefinition,
                Command = command,
                Preview = preview,
                EffectDefinitions = effectDefinitions,
                SkillLevel = skillLevel,
                SkillDefinitions = skillDefinitions,
                ItemDefinitions = itemDefinitions,
                BarrierProfileDefinitions = barrierProfileDefinitions,
                EquipmentAbilityBindings = equipmentAbilityBindings,
                ActorAlreadyHasActiveAugmentScope = actorAlreadyHasActiveAugmentScope,
                RandomChainCandidateOverride = randomChainCandidateOverride,
                RandomChainMaxHitsOverride = randomChainMaxHitsOverride,
                RandomChainMaxAttemptOverride = randomChainMaxAttemptOverride,
            }
        );

    internal static BattleSkillExpectedOutcomeCalculator.DamageEstimateInternal EstimateDamageForTarget(
        BattleDamageResolver damageResolver,
        BattleUnitState sourceUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitState targetUnit,
        StringName skillId,
        SanitizedBattleView view
    ) =>
        BattleSkillExpectedOutcomeCalculator.EstimateDamageForTarget(
            damageResolver,
            sourceUnit,
            effectDefinitions,
            targetUnit,
            skillId,
            BattleAiSanitizedBridge.UnwrapState(view)
        );

    internal static bool TryEstimateIncomingBudgetDamageForTarget(
        BattleDamageResolver damageResolver,
        BattleUnitState sourceUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitState targetUnit,
        StringName skillId,
        SanitizedBattleView view,
        out int incomingBudgetDamage
    ) =>
        BattleSkillExpectedOutcomeCalculator.TryEstimateIncomingBudgetDamageForTarget(
            damageResolver,
            sourceUnit,
            effectDefinitions,
            targetUnit,
            skillId,
            BattleAiSanitizedBridge.UnwrapState(view),
            out incomingBudgetDamage
        );

    internal static BattleLayeredBarrierProjection BuildLayeredBarrierProjection(
        SanitizedBattleView view,
        BattleGridService grid,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition
    ) =>
        BattleLayeredBarrierProjectionRules.Build(
            BattleAiSanitizedBridge.UnwrapState(view),
            grid,
            barrierProfileDefinitions,
            sourceUnit,
            targetUnit,
            effectDefinition
        );

    internal static int EstimatePeriodicHealingDenial(
        SanitizedBattleView view,
        BattleUnitState actor,
        BattleUnitState before,
        BattleUnitState after
    ) =>
        BattlePeriodicHealingDenialRules.Estimate(
            BattleAiSanitizedBridge.UnwrapState(view),
            actor,
            before,
            after
        );

    internal static EquipmentAuraComparisonBranches CreateEquipmentAuraComparisonBranches(
        SanitizedBattleView view,
        BattleUnitState projectedThreat,
        BattleUnitState sourceAfter,
        StringName threatUnitId,
        StringName targetUnitId,
        int readyTu
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        if (state == null || projectedThreat == null || sourceAfter == null)
        {
            return default;
        }
        BattleDetachedPreviewState before = BattleDetachedPreviewState.Create(
            state,
            projectedThreat
        );
        BattleDetachedPreviewState after = BattleDetachedPreviewState.Create(
            state,
            projectedThreat,
            sourceAfter
        );
        before.State.timeline.current_tu += readyTu;
        after.State.timeline.current_tu += readyTu;
        BattleUnitState targetBefore = before.GetUnit(targetUnitId);
        BattleUnitState targetAfter = after.GetUnit(targetUnitId);
        if (targetBefore == null || targetAfter == null)
        {
            return default;
        }
        if (readyTu > 0)
        {
            BattleStatusDurationRules.AdvanceUnitProjection(targetBefore, readyTu);
            BattleStatusDurationRules.AdvanceUnitProjection(targetAfter, readyTu);
        }
        SanitizedBattleView beforeView = SanitizedBattleView.FromSanitizedState(
            before.State,
            view.ObserverUnitId,
            view.ObserverFactionId,
            view.ObservationClues,
            isDetachedObservedCopy: true
        );
        SanitizedBattleView afterView = SanitizedBattleView.FromSanitizedState(
            after.State,
            view.ObserverUnitId,
            view.ObserverFactionId,
            view.ObservationClues,
            isDetachedObservedCopy: true
        );
        return new EquipmentAuraComparisonBranches(
            beforeView,
            afterView,
            before.GetUnit(threatUnitId),
            after.GetUnit(threatUnitId),
            targetBefore,
            targetAfter
        );
    }

    internal static int EstimateVulnerabilityFollowUp(
        BattleDamageResolver damage,
        SanitizedBattleView view,
        BattleUnitState source,
        BattleUnitState target,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        BattleDamagePreviewWorkingSet working = BattleDamagePreviewWorkingSet.CreateDetached(
            source,
            target,
            state
        );
        DamageResolutionContext context = DamageResolutionContext
            .ForSkill(skill.SkillId)
            .WithBattleState(working.BattleState)
            .WithDamageOriginKind(
                BattleDamageOriginContentRules.ResolveProducerOrigin(
                    BattleDamageOriginKind.MainDirectEffect,
                    source,
                    target
                )
            );
        int value = 0;
        foreach (CombatEffectDefinition effect in effects)
        {
            BattleDamagePreviewScoreResult result = damage.PreviewDamageScoreOnWorkingSetTyped(
                working,
                effect,
                context,
                BattleDamagePreviewRollMode.Average,
                BattleDamagePreviewSaveMode.Expected
            );
            value +=
                Math.Max(result.HpDamage, 0)
                + Math.Max(result.ShieldAbsorbed, 0)
                + Math.Max(result.TemporaryHpAbsorbed, 0);
        }
        return value;
    }
}

public partial class BattleAiScoreService
{
    // Transitional compatibility overload for tests and Wave-4 entry callers passing BattleState.
    internal void BeginDecisionScope(
        BattleState _state,
        BattleUnitState _actorUnitState
    ) => BeginDecisionScope(default(SanitizedBattleView), _actorUnitState);

    // Transitional compatibility overload for BattleAiScoreService.TerrainFields.cs while T1.5 migrates it.
    private static int ResolveThreatReadyInTu(
        BattleState state,
        BattleUnitState threatUnit
    ) =>
        ResolveThreatReadyInTu(
            BattleAiSanitizedBridge.WrapUncheckedForFallback(state, null),
            threatUnit
        );
}

internal static partial class BattleAiPeriodicHealingDenialRules
{
    // Test compatibility overload for direct BattleState callers in tests/.
    internal static int Estimate(
        BattleState state,
        BattleUnitState actor,
        BattleUnitState before,
        BattleUnitState after
    ) => BattlePeriodicHealingDenialRules.Estimate(state, actor, before, after);
}
