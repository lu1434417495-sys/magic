using System.Collections.Generic;

internal sealed class BattleCounterattackBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleCounterattackRuntimePort
{
    BattleState IBattleCounterattackRuntimePort.GetState() => _runtime?.GetState();

    bool IBattleCounterattackRuntimePort.IsUnitCounterattackLocked(BattleUnitState unitState) =>
        _runtime?.IsUnitCounterattackLocked(unitState) == true;

    BattleReportFormatter IBattleCounterattackRuntimePort.GetReportFormatter() =>
        _runtime?._report_formatter;

    void IBattleCounterattackRuntimePort.AppendReportEntryToBatch(
        BattleEventBatch batch,
        IReadOnlyDictionary<string, object> reportEntry
    ) => _runtime?._append_report_entry_to_batch(batch, reportEntry);
}
