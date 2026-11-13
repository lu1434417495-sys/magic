using System.Collections.Generic;
using System.Linq;
using Godot;

internal readonly partial struct BattleUnitReadView
{
    internal bool CanObserveTarget(BattleState state, BattleGridService grid, BattleUnitReadView target) =>
        BattleObservationRules.CanTarget(state, grid, _unit, target._unit);
    internal bool CanRevive(BattleState state) => BattleRevivalRules.CanRevive(state, _unit);
    internal BattleSaveProbabilityResult EstimateSave(BattleUnitReadView target, CombatEffectDefinition effect,
        BattleSaveContext context) => BattleSaveResolver.EstimateSaveSuccessProbabilityResult(_unit, target._unit, effect, context);
    internal BattleGradedSaveGradeDistribution EstimateGradedSave(BattleUnitReadView target, CombatEffectDefinition effect,
        BattleSaveContext context) => PhantasmalKillExecutionRules.EstimateGradeDistribution(_unit, target._unit, effect, context);
    internal BattleForcedMovePreviewData PreviewPullTowardSource(BattleState state, BattleGridService grid,
        BattleUnitReadView target, IReadOnlyList<CombatEffectDefinition> effects, BattleSaveContext context) =>
        BattlePullTowardSourceRules.BuildPreview(state, grid, _unit, target._unit, effects, context);
    internal BattleForcedMovePreviewData PreviewPullTowardCoord(BattleState state, BattleGridService grid,
        IReadOnlyList<StringName> targets, Vector2I center, IReadOnlyList<CombatEffectDefinition> effects,
        BattleSaveContext context) => BattlePullTowardCoordRules.BuildPreview(state, grid, _unit, targets, center, effects, context);
    internal BattleForcedMovePreviewData PreviewWindPush(BattleState state, BattleGridService grid,
        CombatEffectDefinition effect, IReadOnlyList<StringName> targets, Vector2I direction, StringName skillId,
        BattleSaveContext context) => BattleWindPushRules.BuildPreview(state, grid, _unit, effect, targets, direction, skillId, context);
    internal BattleEquipmentDurabilityPreviewData PreviewEquipmentDurability(BattleUnitReadView target,
        CombatEffectDefinition effect, StringName skillId, IReadOnlyDictionary<StringName, ItemDefinition> items,
        BattleSaveContext context) => new BattleEquipmentDurabilityResolver().BuildPreview(_unit, target._unit, effect, skillId, items, context);

    internal bool HasBoundaryBarrier(BattleState state, BattleGridService grid, Vector2I from, Vector2I to) =>
        BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(state, grid, _unit, from, to);
    internal bool CanFitFootprintIgnoringOccupants(BattleState state, BattleGridService grid, Vector2I coord, Vector2I size) =>
        grid.CanFitFootprintIgnoringOccupants(state, coord, size, _unit);
    internal bool CanPlaceFootprint(BattleState state, BattleGridService grid, Vector2I coord) =>
        grid.CanPlaceFootprint(state, coord, FootprintSize, UnitId, _unit);
    internal bool EquipmentForcedMoveImmune(bool knockback = false) => BattleEquipmentDefenseRules.ForcedMoveImmune(_unit, knockback);
    internal bool RequiresObservedLanding(StringName skillId) => BattleEquipmentStealthRules.RequiresObservedLanding(_unit, skillId);
    internal string ObservedLandingBlockReason(BattleState state, BattleGridService grid, Vector2I coord, int range) =>
        BattleObservationRules.GetObservedLandingBlockReason(state, grid, _unit, coord, range);
    internal int LandingFootprintDistance(BattleGridService grid, Vector2I coord) =>
        BattleObservationRules.GetLandingFootprintDistance(grid, _unit, coord);
    internal string StealthBlockReason(BattleState state, BattleGridService grid, StringName skillId, BattleUnitReadView target = default) =>
        BattleEquipmentStealthRules.GetBlockReason(state, grid, _unit, skillId, target._unit);
    internal string CommandCategoryBlockReason(SkillDefinition skill, CombatCastVariantDefinition variant) =>
        BattleCommandCategoryLockRules.GetBlockReason(_unit, skill, variant);
    internal string SpatialSkillBlockReason(BattleState state, StringName skillId) =>
        BattleEquipmentSpatialRules.GetGrantedSkillBlockReason(state, _unit, skillId);
    internal bool HasSkipTurnControl => BattleStatusSemanticTable.HasSkipTurnControl(_unit);
    internal bool DamageBonusConditionMet(CombatEffectDefinition effect, BattleUnitReadView target) =>
        BattleDamageBonusConditionRules.IsMet(effect, _unit, target._unit);
    internal BattleEquipmentSpellCast DuplicateSpellCastForPreview() => _unit?.EquipmentSpellCast?.Clone();

    internal IReadOnlyList<BattleEquipmentDefenseSource> ActiveDefenseSources() =>
        BattleEquipmentDefenseRules.ActiveSources(_unit).ToArray();
    internal int StealthRearAttackBonus => BattleEquipmentStealthRules.ActiveSources(_unit)
        .Select(source => source.Profile.RearAttackBonus).DefaultIfEmpty(0).Max();
    internal bool HasActiveSpatialFormGroup(StringName groupId) => _unit != null &&
        BattleEquipmentSpatialRules.HasActiveFormGroup(_unit, groupId, _unit.EquipmentSpatialState.EvaluatedAtTu);
    internal bool VisualAttackDisadvantage(BattleState state, BattleGridService grid, BattleUnitReadView target) =>
        BattleObservationRules.HasVisualAttackDisadvantage(state, grid, _unit, target._unit);
    internal bool CanDesignateHuntTarget(BattleState state, BattleGridService grid, StringName skillId, BattleUnitReadView target)
    {
        var profile = BattleEquipmentHuntRules.FindDesignateProfile(state, _unit, skillId);
        return profile == null || BattleEquipmentHuntRules.CanDesignate(state, grid, _unit, target._unit, profile);
    }
    internal bool InDefenseReach(BattleState state, BattleGridService grid, BattleUnitReadView target, int radius) =>
        BattleEquipmentDefenseRules.InReach(state, grid, _unit, target._unit, radius);
    internal IReadOnlyList<StringName> SelectCleanseStatuses(CombatEffectDefinition effect) =>
        BattleHealingRules.SelectCleanseStatuses(_unit, effect);

    internal BattlePreparedChainDamage PreparedChainPreview(BattleState state, BattleUnitReadView target,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, bool backlash) =>
        BattleChainDamagePreparationRules.BuildPreparedPlan(state, _unit, target._unit, skill, effects, backlash);

    internal BattleSourceRetreatPlan BuildBonusStepPlan(BattleState state, BattleGridService grid, Vector2I target, bool movementBlocked) =>
        BattleBonusStepRules.BuildPlan(state, grid, _unit, target, movementBlocked);
    internal BattlePreparedMovementPlan BuildPreparedMovementPlan(BattleState state, BattleGridService grid, Vector2I target) =>
        BattlePreparedMovementRules.BuildPlan(state, grid, _unit, target);

    internal BattleDetachedPreviewState CreateDetachedAttackPreview(BattleState state, BattleUnitReadView target) =>
        UnitId == target.UnitId
            ? BattleDetachedPreviewState.Create(state, _unit)
            : BattleDetachedPreviewState.Create(state, _unit, target._unit);
    internal BattleHuntDesignationPreview HuntDesignationPreview(BattleState state, BattleGridService grid,
        BattleUnitReadView target, StringName skillId, int apCost) =>
        BattleEquipmentHuntPresentation.Preview(state, grid, _unit, target._unit, skillId, apCost);
}
