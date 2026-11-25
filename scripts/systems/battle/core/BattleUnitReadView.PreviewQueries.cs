using System.Collections.Generic;
using System.Linq;
using Godot;

internal readonly partial struct BattleUnitReadView
{
    internal bool CanObserveTarget(BattleState state, BattleGridService grid, BattleUnitReadView target) =>
        BattleObservationRules.CanTarget(state, grid, ResolveUnit(in this), ResolveUnit(in target));
    internal bool CanRevive(BattleState state) => BattleRevivalRules.CanRevive(state, ResolveUnit(in this));
    internal BattleSaveProbabilityResult EstimateSave(BattleUnitReadView target, CombatEffectDefinition effect,
        BattleSaveContext context) => BattleSaveResolver.EstimateSaveSuccessProbabilityResult(ResolveUnit(in this), ResolveUnit(in target), effect, context);
    internal BattleGradedSaveGradeDistribution EstimateGradedSave(BattleUnitReadView target, CombatEffectDefinition effect,
        BattleSaveContext context) => PhantasmalKillExecutionRules.EstimateGradeDistribution(ResolveUnit(in this), ResolveUnit(in target), effect, context);
    internal BattleForcedMovePreviewData PreviewPullTowardSource(BattleState state, BattleGridService grid,
        BattleUnitReadView target, IReadOnlyList<CombatEffectDefinition> effects, BattleSaveContext context) =>
        BattlePullTowardSourceRules.BuildPreview(state, grid, ResolveUnit(in this), ResolveUnit(in target), effects, context);
    internal BattleForcedMovePreviewData PreviewPullTowardCoord(BattleState state, BattleGridService grid,
        IReadOnlyList<StringName> targets, Vector2I center, IReadOnlyList<CombatEffectDefinition> effects,
        BattleSaveContext context) => BattlePullTowardCoordRules.BuildPreview(state, grid, ResolveUnit(in this), targets, center, effects, context);
    internal BattleForcedMovePreviewData PreviewWindPush(BattleState state, BattleGridService grid,
        CombatEffectDefinition effect, IReadOnlyList<StringName> targets, Vector2I direction, StringName skillId,
        BattleSaveContext context) => BattleWindPushRules.BuildPreview(state, grid, ResolveUnit(in this), effect, targets, direction, skillId, context);
    internal BattleEquipmentDurabilityPreviewData PreviewEquipmentDurability(BattleUnitReadView target,
        CombatEffectDefinition effect, StringName skillId, IReadOnlyDictionary<StringName, ItemDefinition> items,
        BattleSaveContext context) => new BattleEquipmentDurabilityResolver().BuildPreview(ResolveUnit(in this), ResolveUnit(in target), effect, skillId, items, context);

    internal bool HasBoundaryBarrier(BattleState state, BattleGridService grid, Vector2I from, Vector2I to) =>
        BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(state, grid, ResolveUnit(in this), from, to);
    internal bool CanFitFootprintIgnoringOccupants(BattleState state, BattleGridService grid, Vector2I coord, Vector2I size) =>
        grid.CanFitFootprintIgnoringOccupants(state, coord, size, ResolveUnit(in this));
    internal bool CanPlaceFootprint(BattleState state, BattleGridService grid, Vector2I coord) =>
        grid.CanPlaceFootprint(state, coord, FootprintSize, UnitId, ResolveUnit(in this));
    internal bool EquipmentForcedMoveImmune(bool knockback = false) => BattleEquipmentDefenseRules.ForcedMoveImmune(ResolveUnit(in this), knockback);
    internal bool RequiresObservedLanding(StringName skillId) => BattleEquipmentStealthRules.RequiresObservedLanding(ResolveUnit(in this), skillId);
    internal string ObservedLandingBlockReason(BattleState state, BattleGridService grid, Vector2I coord, int range) =>
        BattleObservationRules.GetObservedLandingBlockReason(state, grid, ResolveUnit(in this), coord, range);
    internal int LandingFootprintDistance(BattleGridService grid, Vector2I coord) =>
        BattleObservationRules.GetLandingFootprintDistance(grid, ResolveUnit(in this), coord);
    internal string StealthBlockReason(BattleState state, BattleGridService grid, StringName skillId, BattleUnitReadView target = default) =>
        BattleEquipmentStealthRules.GetBlockReason(state, grid, ResolveUnit(in this), skillId, ResolveUnit(in target));
    internal string CommandCategoryBlockReason(SkillDefinition skill, CombatCastVariantDefinition variant) =>
        BattleCommandCategoryLockRules.GetBlockReason(ResolveUnit(in this), skill, variant);
    internal string SpatialSkillBlockReason(BattleState state, StringName skillId) =>
        BattleEquipmentSpatialRules.GetGrantedSkillBlockReason(state, ResolveUnit(in this), skillId);
    internal bool HasSkipTurnControl => BattleStatusSemanticTable.HasSkipTurnControl(ResolveUnit(in this));
    internal bool DamageBonusConditionMet(CombatEffectDefinition effect, BattleUnitReadView target) =>
        BattleDamageBonusConditionRules.IsMet(effect, ResolveUnit(in this), ResolveUnit(in target));
    internal BattleEquipmentSpellCast DuplicateSpellCastForPreview() => ResolveUnit(in this)?.EquipmentSpellCast?.Clone();

    internal IReadOnlyList<BattleEquipmentDefenseSource> ActiveDefenseSources() =>
        BattleEquipmentDefenseRules.ActiveSources(ResolveUnit(in this)).ToArray();
    internal int StealthRearAttackBonus => BattleEquipmentStealthRules.ActiveSources(ResolveUnit(in this))
        .Select(source => source.Profile.RearAttackBonus).DefaultIfEmpty(0).Max();
    internal bool HasActiveSpatialFormGroup(StringName groupId)
    {
        BattleUnitState unit = ResolveUnit(in this);
        return unit != null
            && BattleEquipmentSpatialRules.HasActiveFormGroup(unit, groupId, unit.EquipmentSpatialState.EvaluatedAtTu);
    }
    internal bool VisualAttackDisadvantage(BattleState state, BattleGridService grid, BattleUnitReadView target) =>
        BattleObservationRules.HasVisualAttackDisadvantage(state, grid, ResolveUnit(in this), ResolveUnit(in target));
    internal bool CanDesignateHuntTarget(BattleState state, BattleGridService grid, StringName skillId, BattleUnitReadView target)
    {
        BattleUnitState unit = ResolveUnit(in this);
        var profile = BattleEquipmentHuntRules.FindDesignateProfile(state, unit, skillId);
        return profile == null || BattleEquipmentHuntRules.CanDesignate(state, grid, unit, ResolveUnit(in target), profile);
    }
    internal bool InDefenseReach(BattleState state, BattleGridService grid, BattleUnitReadView target, int radius) =>
        BattleEquipmentDefenseRules.InReach(state, grid, ResolveUnit(in this), ResolveUnit(in target), radius);
    internal IReadOnlyList<StringName> SelectCleanseStatuses(CombatEffectDefinition effect) =>
        BattleHealingRules.SelectCleanseStatuses(ResolveUnit(in this), effect);

    internal BattlePreparedChainDamage PreparedChainPreview(BattleState state, BattleUnitReadView target,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, bool backlash) =>
        BattleChainDamagePreparationRules.BuildPreparedPlan(state, ResolveUnit(in this), ResolveUnit(in target), skill, effects, backlash);

    internal BattleSourceRetreatPlan BuildBonusStepPlan(BattleState state, BattleGridService grid, Vector2I target, bool movementBlocked) =>
        BattleBonusStepRules.BuildPlan(state, grid, ResolveUnit(in this), target, movementBlocked);
    internal BattlePreparedMovementPlan BuildPreparedMovementPlan(BattleState state, BattleGridService grid, Vector2I target) =>
        BattlePreparedMovementRules.BuildPlan(state, grid, ResolveUnit(in this), target);

    internal BattleDetachedPreviewState CreateDetachedAttackPreview(BattleState state, BattleUnitReadView target) =>
        UnitId == target.UnitId
            ? BattleDetachedPreviewState.Create(state, ResolveUnit(in this))
            : BattleDetachedPreviewState.Create(state, ResolveUnit(in this), ResolveUnit(in target));
    internal BattleHuntDesignationPreview HuntDesignationPreview(BattleState state, BattleGridService grid,
        BattleUnitReadView target, StringName skillId, int apCost) =>
        BattleEquipmentHuntPresentation.Preview(state, grid, ResolveUnit(in this), ResolveUnit(in target), skillId, apCost);
}
