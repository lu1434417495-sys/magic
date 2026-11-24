using System.Collections.Generic;
using Godot;

internal interface IBattleCastingTimeRuntimePort
{
    BattleState GetState();
    BattleDamageResolver GetDamageResolver();
    BattleRuntimeSkillTurnResolver GetSkillTurnResolver();
    BattleAttackActionCoordinator GetAttackActionCoordinator();
    SkillDefinition GetSkillDefinitionTyped(StringName skillId);
    int GetUnitSkillLevel(BattleUnitState unitState, StringName skillId);
    void RecordSkillAttempt(BattleUnitState unitState, StringName skillId);
    void RecordActionIssued(BattleUnitState unitState, StringName commandType, int apCost = 0);
    void AppendChangedUnitId(BattleEventBatch batch, StringName unitId);
    void OnEquipmentSkillCommitted(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    );
    void FaceCommittedSkill(
        BattleUnitState activeUnit,
        BattleCommand command,
        BattleEventBatch batch,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition
    );
    void CancelEquipmentRangedPendingCommand(
        BattleUnitState unitState,
        BattleEquipmentRangedCommandState rangedCommandState
    );
    bool ResolveSpellReactionsAfterCostInterrupted(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    );
    bool ResolvePendingCast(
        BattleUnitState unitState,
        BattlePendingCastState pendingCast,
        BattleEventBatch batch
    );
    BattleUnitSkillValidationResult ValidateUnitSkillTargetsResult(
        BattleUnitState activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition
    );
    BattleGroundSkillValidationResult ValidateGroundSkillCommandResultTyped(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleCommand command
    );
    string GetGroundSpecialEffectValidationMessageTyped(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<Vector2I> targetCoords
    );
}
