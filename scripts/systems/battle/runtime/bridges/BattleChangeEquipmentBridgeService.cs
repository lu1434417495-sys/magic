using System.Collections.Generic;
using Godot;

internal sealed class BattleChangeEquipmentBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleChangeEquipmentRuntimePort
{
    BattleState IBattleChangeEquipmentRuntimePort.GetState() => _runtime?.GetState();

    IBattleRuntimeCharacterGateway IBattleChangeEquipmentRuntimePort.GetCharacterGatewayTyped() =>
        _runtime?.GetCharacterGatewayTyped();

    BattleUnitFactory IBattleChangeEquipmentRuntimePort.GetUnitFactory() =>
        _runtime?._unit_factory;

    void IBattleChangeEquipmentRuntimePort.AppendReportEntryToBatch(
        BattleEventBatch batch,
        IReadOnlyDictionary<string, object> reportEntry
    ) => _runtime?._append_report_entry_to_batch(batch, reportEntry);

    void IBattleChangeEquipmentRuntimePort.RecordActionIssued(
        BattleUnitState unitState,
        StringName commandType,
        int apCost
    ) => _runtime?._record_action_issued(unitState, commandType, apCost);
}
