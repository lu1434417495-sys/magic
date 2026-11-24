using System.Collections.Generic;
using Godot;

internal interface IBattleChangeEquipmentRuntimePort
{
    BattleState GetState();
    IBattleRuntimeCharacterGateway GetCharacterGatewayTyped();
    BattleUnitFactory GetUnitFactory();
    void AppendReportEntryToBatch(
        BattleEventBatch batch,
        IReadOnlyDictionary<string, object> reportEntry
    );
    void RecordActionIssued(BattleUnitState unitState, StringName commandType, int apCost = 0);
}
