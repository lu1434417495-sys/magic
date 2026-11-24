using System.Collections.Generic;
using Godot;

internal interface IBattleSkillOutcomeCommitRuntimePort
{
    BattleState GetState();
    void AppendChangedUnitId(BattleEventBatch batch, StringName unitId);
    void AppendChangedCoord(BattleEventBatch batch, Vector2I coord);
    void AppendBatchLog(BattleEventBatch batch, string message);
    void AppendReportEntry(
        BattleEventBatch batch,
        IReadOnlyDictionary<string, object> reportEntry
    );
    void RecordBattleContributionResult(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int damage,
        int healing,
        bool causedDefeat,
        StringName originKind,
        StringName skillId
    );
    void MarkAppliedStatusesForTurnTiming(
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> statusEffectIds
    );
    void HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState unitState,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options
    );
}
