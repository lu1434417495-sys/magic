using System.Collections.Generic;
using Godot;

internal sealed class BattleSkillOutcomeCommitBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleSkillOutcomeCommitRuntimePort
{
    BattleState IBattleSkillOutcomeCommitRuntimePort.GetState() => _runtime?._state;

    void IBattleSkillOutcomeCommitRuntimePort.AppendChangedUnitId(
        BattleEventBatch batch,
        StringName unitId
    ) => _runtime?.AppendChangedUnitId(batch, unitId);

    void IBattleSkillOutcomeCommitRuntimePort.AppendChangedCoord(
        BattleEventBatch batch,
        Vector2I coord
    ) => _runtime?.AppendChangedCoord(batch, coord);

    void IBattleSkillOutcomeCommitRuntimePort.AppendBatchLog(
        BattleEventBatch batch,
        string message
    ) => _runtime?.AppendBatchLog(batch, message);

    void IBattleSkillOutcomeCommitRuntimePort.AppendReportEntry(
        BattleEventBatch batch,
        IReadOnlyDictionary<string, object> reportEntry
    ) => _runtime?.AppendReportEntry(batch, reportEntry);

    void IBattleSkillOutcomeCommitRuntimePort.RecordBattleContributionResult(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int damage,
        int healing,
        bool causedDefeat,
        StringName originKind,
        StringName skillId
    ) =>
        _runtime?.RecordBattleContributionResult(
            sourceUnit,
            targetUnit,
            damage,
            healing,
            causedDefeat,
            originKind,
            skillId
        );

    void IBattleSkillOutcomeCommitRuntimePort.MarkAppliedStatusesForTurnTiming(
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> statusEffectIds
    ) => _runtime?.MarkAppliedStatusesForTurnTiming(targetUnit, statusEffectIds);

    void IBattleSkillOutcomeCommitRuntimePort.HandleUnitDefeatedByRuntimeEffect(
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
