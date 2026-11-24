using System.Collections.Generic;
using Godot;

internal sealed class BattleCastingTimeBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleCastingTimeRuntimePort
{
    BattleState IBattleCastingTimeRuntimePort.GetState() => _runtime?._state;

    BattleDamageResolver IBattleCastingTimeRuntimePort.GetDamageResolver() =>
        _runtime?.GetDamageResolver();

    BattleRuntimeSkillTurnResolver IBattleCastingTimeRuntimePort.GetSkillTurnResolver() =>
        _runtime?._skill_turn_resolver;

    BattleAttackActionCoordinator IBattleCastingTimeRuntimePort.GetAttackActionCoordinator() =>
        _runtime?._attackActionCoordinator;

    SkillDefinition IBattleCastingTimeRuntimePort.GetSkillDefinitionTyped(StringName skillId) =>
        _runtime?.GetSkillDefinitionTyped(skillId);

    int IBattleCastingTimeRuntimePort.GetUnitSkillLevel(
        BattleUnitState unitState,
        StringName skillId
    ) => _runtime?._get_unit_skill_level(unitState, skillId) ?? 0;

    void IBattleCastingTimeRuntimePort.RecordSkillAttempt(
        BattleUnitState unitState,
        StringName skillId
    ) => _runtime?._record_skill_attempt(unitState, skillId);

    void IBattleCastingTimeRuntimePort.RecordActionIssued(
        BattleUnitState unitState,
        StringName commandType,
        int apCost
    ) => _runtime?._record_action_issued(unitState, commandType, apCost);

    void IBattleCastingTimeRuntimePort.AppendChangedUnitId(
        BattleEventBatch batch,
        StringName unitId
    ) => _runtime?._append_changed_unit_id(batch, unitId);

    void IBattleCastingTimeRuntimePort.OnEquipmentSkillCommitted(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    ) => _runtime?.OnEquipmentSkillCommitted(activeUnit, skillDefinition, batch);

    void IBattleCastingTimeRuntimePort.FaceCommittedSkill(
        BattleUnitState activeUnit,
        BattleCommand command,
        BattleEventBatch batch,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition
    ) =>
        _runtime?.FaceCommittedSkill(
            activeUnit,
            command,
            batch,
            skillDefinition,
            castVariantDefinition
        );

    void IBattleCastingTimeRuntimePort.CancelEquipmentRangedPendingCommand(
        BattleUnitState unitState,
        BattleEquipmentRangedCommandState rangedCommandState
    ) => _runtime?._equipmentRangedRuntimeService?.CancelPendingCommand(unitState, rangedCommandState);

    bool IBattleCastingTimeRuntimePort.ResolveSpellReactionsAfterCostInterrupted(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    ) =>
        _runtime?._skill_orchestrator?.ResolveSpellReactionsAfterCost(
            activeUnit,
            skillDefinition,
            batch
        ).Interrupted == true;

    bool IBattleCastingTimeRuntimePort.ResolvePendingCast(
        BattleUnitState unitState,
        BattlePendingCastState pendingCast,
        BattleEventBatch batch
    ) => _runtime?._skill_orchestrator?.ResolvePendingCast(unitState, pendingCast, batch) == true;

    BattleUnitSkillValidationResult IBattleCastingTimeRuntimePort.ValidateUnitSkillTargetsResult(
        BattleUnitState activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition
    ) =>
        _runtime?._skill_orchestrator?._validate_unit_skill_targets_result(
            activeUnit,
            command,
            skillDefinition,
            castVariantDefinition
        ) ?? BattleUnitSkillValidationResult.Denied("技能或目标无效。");

    BattleGroundSkillValidationResult
        IBattleCastingTimeRuntimePort.ValidateGroundSkillCommandResultTyped(
            BattleUnitState activeUnit,
            SkillDefinition skillDefinition,
            CombatCastVariantDefinition castVariantDefinition,
            BattleCommand command
        ) =>
        _runtime?.ValidateGroundSkillCommandResultTyped(
            activeUnit,
            skillDefinition,
            castVariantDefinition,
            command
        ) ?? BattleGroundSkillValidationResult.Denied("技能或目标无效。");

    string IBattleCastingTimeRuntimePort.GetGroundSpecialEffectValidationMessageTyped(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<Vector2I> targetCoords
    ) =>
        _runtime?.GetGroundSpecialEffectValidationMessageTyped(
            activeUnit,
            skillDefinition,
            castVariantDefinition,
            targetCoords
        ) ?? "";
}
