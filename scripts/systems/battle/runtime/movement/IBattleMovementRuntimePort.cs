using System.Collections.Generic;
using Godot;

internal interface IBattleMovementRuntimePort
{
    void AssertRuntimeAvailable();
    BattleState GetState();
    BattleGridService GetGridService();
    BattleTerrainEffectSystem GetTerrainEffectSystem();
    BattleLayeredBarrierService GetLayeredBarrierService();
    BattleConcealmentService GetConcealmentService();
    BattleEffectExecutionContextService GetEffectExecutionContext();
    BattleImmediateWeaponAttackService GetImmediateWeaponAttackService();
    BattleMovementService GetMovementService();
    BattleSpecialSkillResolver GetSpecialSkillResolver();
    BattleRuntimeSkillTurnResolver GetSkillTurnResolver();
    StringName GetBasicAttackSkillId();
    SkillDefinition GetSkillDefinitionTyped(StringName skillId);
    void RecordActionIssued(BattleUnitState unitState, StringName commandType, int apCost = 0);
    bool IsMovementBlocked(BattleUnitState unitState);
    bool HasStatus(BattleUnitState unitState, StringName statusId);
    bool HasCounterattackLockStatus(BattleUnitState unitState);
    StringName AllocateContingencySourceEventId(StringName eventKind);
    void EmitContingencyPositionChanged(
        BattleUnitState unitState,
        Vector2I fromAnchor,
        Vector2I toAnchor,
        StringName sourceEventId
    );
    void ResolveEquipmentUnitEnterRadius(
        BattleUnitState enteredUnit,
        Vector2I previousAnchor,
        BattleEventBatch batch
    );
    void ApplyEquipmentMovementTrails(
        BattleUnitState sourceUnit,
        IReadOnlyList<Vector2I> executedPath,
        StringName skillId,
        BattleEventBatch batch
    );
    IReadOnlySet<string> CaptureEquipmentMoveSources(BattleUnitState unitState);
    void OnEquipmentOrdinaryMoveEnded(
        BattleUnitState unitState,
        Vector2I fromAnchor,
        Vector2I toAnchor,
        bool equipmentMoveUnlocked,
        IReadOnlySet<string> capturedSources
    );
    void DrainBeforeMovementContinues(BattleEventBatch batch);
}
