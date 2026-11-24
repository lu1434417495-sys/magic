using Godot;

internal sealed class BattleEquipmentRangedBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleEquipmentRangedRuntimePort
{
    BattleState IBattleEquipmentRangedRuntimePort.GetState() => _runtime?._state;

    BattleGridService IBattleEquipmentRangedRuntimePort.GetGridService() =>
        _runtime?.GetGridService();

    void IBattleEquipmentRangedRuntimePort.AppendChangedUnitId(
        BattleEventBatch batch,
        StringName unitId
    ) => _runtime?._append_changed_unit_id(batch, unitId);

    void IBattleEquipmentRangedRuntimePort.HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState unitState,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options
    ) =>
        _runtime?.HandleUnitDefeatedByRuntimeEffect(
            unitState,
            killerUnit,
            batch,
            defeatLogMessage,
            options
        );
}
