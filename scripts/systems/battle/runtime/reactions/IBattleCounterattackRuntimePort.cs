using System.Collections.Generic;

internal interface IBattleCounterattackRuntimePort
{
    BattleState GetState();
    bool IsUnitCounterattackLocked(BattleUnitState unitState);
    BattleReportFormatter GetReportFormatter();
    void AppendReportEntryToBatch(
        BattleEventBatch batch,
        IReadOnlyDictionary<string, object> reportEntry
    );
}
