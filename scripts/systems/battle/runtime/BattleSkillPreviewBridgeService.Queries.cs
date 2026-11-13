using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleSkillPreviewBridgeService
{
    private BattleSaveContext BindPreviewSaveContext(BattleSaveContext context) =>
        context.WithEquipmentSaveModifierPorts(_runtime?._state,
            _runtime?._equipment_ability_runtime_service?.SaveModifierQuery, null, isPreview: true);

    BattleSequentialLineHitPreviewPlan IBattleSkillPreviewRuntimePort.BuildSequentialLineHitPlan(
        StringName sourceId, StringName targetId, SkillDefinition skill) => new(
            BattleSequentialLineHitRules.BuildPlan(_runtime?._state, _runtime?.GetGridService(),
                _runtime?._state?.GetAliveUnit(sourceId), _runtime?._state?.GetAliveUnit(targetId), skill));

    BattleLineThroughAttackPreviewPlan IBattleSkillPreviewRuntimePort.BuildLineThroughAttackPlan(
        StringName sourceId, StringName targetId, SkillDefinition skill)
    {
        var source = _runtime?._state?.GetAliveUnit(sourceId);
        return new(BattleLineThroughAttackRules.BuildPlan(_runtime?._state, _runtime?.GetGridService(),
            source, _runtime?._state?.GetAliveUnit(targetId), skill,
            _runtime?._movement_service?.IsMovementBlocked(source) == true));
    }

    BattleDirectionalPiercingPreviewPlan IBattleSkillPreviewRuntimePort.BuildDirectionalPiercingPlan(
        StringName sourceId, SkillDefinition skill, Vector2I target, int range) => new(
            BattleDirectionalPiercingRules.BuildPlan(_runtime?._state, _runtime?.GetGridService(),
                _runtime?._state?.GetAliveUnit(sourceId), skill, target, range));

    AttackPreviewData IBattleSkillPreviewRuntimePort.BuildAttackPreview(BattleUnitReadView source,
        BattleUnitReadView target, SkillDefinition skill, StringName rollKind, bool forceHit,
        IReadOnlyList<CombatEffectDefinition> effects, int flatBonus, BattleState detachedState, BattleDetachedUnitPreviewScope actorScope)
    {
        var policy = _runtime?.GetAttackCheckPolicyService();
        if (policy == null) return null;
        var context = policy.BuildSkillDefinitionAttackContext(detachedState ?? _runtime?._state,
            source, target, skill, rollKind, "hud_preview", forceHit, effects);
        BindDetachedAttackOwners(context, detachedState, actorScope);
        return policy.BuildAttackPreview(BattleAttackCheckPolicyService.AsPrimaryCommandPreview(context), flatBonus, 0);
    }

    AttackPreviewData IBattleSkillPreviewRuntimePort.BuildRepeatAttackPreview(BattleUnitReadView source,
        BattleUnitReadView target, SkillDefinition skill, IReadOnlyList<BattleRepeatAttackStageSpec> stages,
        BattleState detachedState, BattleDetachedUnitPreviewScope actorScope)
    {
        var policy = _runtime?.GetAttackCheckPolicyService();
        if (policy == null) return null;
        var context = policy.BuildRepeatAttackStageContext(detachedState ?? _runtime?._state,
            source, target, skill, default, "repeat_attack_preview", "hud_preview");
        BindDetachedAttackOwners(context, detachedState, actorScope);
        return policy.BuildRepeatAttackPreview(BattleAttackCheckPolicyService.AsPrimaryCommandPreview(context), new List<BattleRepeatAttackStageSpec>(stages));
    }

    private static void BindDetachedAttackOwners(BattleAttackCheckPolicyContext context,
        BattleState detachedState, BattleDetachedUnitPreviewScope actorScope)
    {
        // Only explicit preview owners are installed on a mutable attack context.
        var source = detachedState?.GetUnit(context.attacker_view.UnitId)
            ?? (actorScope?.Actor?.unit_id == context.attacker_view.UnitId ? actorScope.Actor : null);
        var target = context.target_view.UnitId == source?.unit_id
            ? source : detachedState?.GetUnit(context.target_view.UnitId);
        if (source != null) context.attacker = source;
        if (target != null) context.target = target;
    }

    BattleHuntDesignationPreview IBattleSkillPreviewRuntimePort.BuildHuntDesignationPreview(
        BattleUnitReadView source, BattleCommand command)
    {
        var skill = _runtime?.GetSkillDefinitionTyped(command.skill_id);
        return source.HuntDesignationPreview(_runtime?._state, _runtime?.GetGridService(),
            new BattleUnitReadView(_runtime?._state?.GetUnit(command.target_unit_id)), command.skill_id,
            skill == null ? 0 : _runtime._skill_turn_resolver.GetEffectiveSkillResourceCosts(source, skill).ApCost);
    }

    BattleDetachedPreviewState IBattleSkillPreviewRuntimePort.CreateDetachedAttackPreview(
        BattleUnitReadView source, BattleUnitReadView target)
        => source.CreateDetachedAttackPreview(_runtime?._state, target);

    BattleDamagePreviewWorkingSet IBattleSkillPreviewRuntimePort.CreateDetachedDamagePreview(
        StringName sourceId, StringName targetId) => BattleDamagePreviewWorkingSet.CreateDetached(
            _runtime?._state?.GetUnit(sourceId), _runtime?._state?.GetUnit(targetId), _runtime?._state);

    BattlePositionSwapPlan IBattleSkillPreviewRuntimePort.BuildPositionSwapPlan(
        BattleUnitReadView source, BattleUnitReadView target) =>
        BattlePositionSwapRules.BuildPlan(_runtime?._state, _runtime?.GetGridService(), source, target);

    BattleAirbornePullPlan IBattleSkillPreviewRuntimePort.BuildAirbornePullPlan(BattleUnitReadView source,
        BattleUnitReadView target, CombatEffectDefinition effect, Vector2I destination) =>
        BattleAirbornePullRules.BuildPlan(_runtime?._state, _runtime?.GetGridService(), source, target, effect, destination);

    bool IBattleSkillPreviewRuntimePort.CanObserveTarget(BattleUnitReadView source, BattleUnitReadView target) =>
        source.CanObserveTarget(_runtime?._state, _runtime?.GetGridService(), target);

    bool IBattleSkillPreviewRuntimePort.CanRevive(BattleUnitReadView target) =>
        target.CanRevive(_runtime?._state);

    BattleForcedMovePreviewData IBattleSkillPreviewRuntimePort.BuildPullTowardSourcePreview(
        BattleUnitReadView source, BattleUnitReadView target, IReadOnlyList<CombatEffectDefinition> effects,
        BattleSaveContext saveContext) => source.PreviewPullTowardSource(_runtime?._state,
            _runtime?.GetGridService(), target, effects, BindPreviewSaveContext(saveContext));

    BattleForcedMovePreviewData IBattleSkillPreviewRuntimePort.BuildPullTowardCoordPreview(
        BattleUnitReadView source, IReadOnlyList<StringName> targets, Vector2I center,
        IReadOnlyList<CombatEffectDefinition> effects, BattleSaveContext saveContext) =>
        source.PreviewPullTowardCoord(_runtime?._state, _runtime?.GetGridService(), targets, center,
            effects, BindPreviewSaveContext(saveContext));

    BattleForcedMovePreviewData IBattleSkillPreviewRuntimePort.BuildWindPushPreview(
        BattleUnitReadView source, CombatEffectDefinition effect, IReadOnlyList<StringName> targets,
        Vector2I direction, StringName skillId, BattleSaveContext saveContext) =>
        source.PreviewWindPush(_runtime?._state, _runtime?.GetGridService(), effect, targets, direction,
            skillId, BindPreviewSaveContext(saveContext));

    BattleSaveProbabilityResult IBattleSkillPreviewRuntimePort.EstimateSave(BattleUnitReadView source,
        BattleUnitReadView target, CombatEffectDefinition effect, BattleSaveContext context) =>
        source.EstimateSave(target, effect, BindPreviewSaveContext(context));

    BattleGradedSaveGradeDistribution IBattleSkillPreviewRuntimePort.EstimateGradedSave(BattleUnitReadView source,
        BattleUnitReadView target, CombatEffectDefinition effect, BattleSaveContext context) =>
        source.EstimateGradedSave(target, effect, BindPreviewSaveContext(context));

    BattleEquipmentDurabilityPreviewData IBattleSkillPreviewRuntimePort.BuildDurabilityPreview(
        BattleUnitReadView source, BattleUnitReadView target, CombatEffectDefinition effect, StringName skillId) =>
        source.PreviewEquipmentDurability(target, effect, skillId, _runtime?.GetItemDefIndexTyped(),
            BindPreviewSaveContext(BattleSaveContext.ForSkill(skillId)));
}
