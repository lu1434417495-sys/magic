using Godot;

internal interface IBattleEquipmentRangedRuntimePort
{
    BattleState GetState();
    BattleGridService GetGridService();
    void AppendChangedUnitId(BattleEventBatch batch, StringName unitId);
    void HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState unitState,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options = default
    );
}
