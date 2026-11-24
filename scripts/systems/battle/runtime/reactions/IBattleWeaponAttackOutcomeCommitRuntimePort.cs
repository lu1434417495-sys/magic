using System.Collections.Generic;
using Godot;

internal interface IBattleWeaponAttackOutcomeCommitRuntimePort
{
    void RequireActiveReactionBatch(BattleEventBatch batch);
    void MarkAppliedStatusesForTurnTiming(
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> statusEffectIds
    );
    void AppendChangedUnitId(BattleEventBatch batch, StringName unitId);
    void AppendChangedUnitCoords(BattleEventBatch batch, BattleUnitState unitState);
    void AppendResultSourceStatusEffects(
        BattleEventBatch batch,
        BattleUnitState sourceUnit,
        AttackEffectResolutionResult result
    );
    void EmitContingencyHpAndStatusHooks(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int previousTargetHp,
        IReadOnlyList<StringName> appliedStatusIds,
        StringName sourceEventId
    );
    void AppendResultReportEntry(
        BattleEventBatch batch,
        AttackEffectResolutionResult result
    );
    void AppendDamageResultLogLines(
        BattleEventBatch batch,
        string subjectLabel,
        string targetDisplayLabel,
        AttackEffectResolutionResult result
    );
    void RecordMovementFollowupDirectKill(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit
    );
    void HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState targetUnit,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options
    );
    void RecordEffectMetrics(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int damage,
        int healing,
        int killCount
    );
    void RecordContributionFromUnits(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int damage,
        int healing,
        bool causedDefeat,
        StringName originKind,
        StringName skillId
    );
}
