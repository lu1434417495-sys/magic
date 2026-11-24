using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleWeaponAttackOutcomeCommitBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleWeaponAttackOutcomeCommitRuntimePort
{
    void IBattleWeaponAttackOutcomeCommitRuntimePort.RequireActiveReactionBatch(
        BattleEventBatch batch
    )
    {
        BattleRuntimeModule runtime = _runtime
            ?? throw new InvalidOperationException("weapon outcome committer is not bound");
        runtime.RequireActiveReactionBatch(batch);
    }

    void IBattleWeaponAttackOutcomeCommitRuntimePort.MarkAppliedStatusesForTurnTiming(
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> statusEffectIds
    ) => _runtime?.MarkAppliedStatusesForTurnTiming(targetUnit, statusEffectIds);

    void IBattleWeaponAttackOutcomeCommitRuntimePort.AppendChangedUnitId(
        BattleEventBatch batch,
        StringName unitId
    ) => _runtime?._append_changed_unit_id(batch, unitId);

    void IBattleWeaponAttackOutcomeCommitRuntimePort.AppendChangedUnitCoords(
        BattleEventBatch batch,
        BattleUnitState unitState
    ) => _runtime?._append_changed_unit_coords(batch, unitState);

    void IBattleWeaponAttackOutcomeCommitRuntimePort.AppendResultSourceStatusEffects(
        BattleEventBatch batch,
        BattleUnitState sourceUnit,
        AttackEffectResolutionResult result
    ) => _runtime?.AppendResultSourceStatusEffects(batch, sourceUnit, result);

    void IBattleWeaponAttackOutcomeCommitRuntimePort.EmitContingencyHpAndStatusHooks(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int previousTargetHp,
        IReadOnlyList<StringName> appliedStatusIds,
        StringName sourceEventId
    ) =>
        _runtime?.EmitContingencyHpAndStatusHooks(
            sourceUnit,
            targetUnit,
            previousTargetHp,
            appliedStatusIds,
            sourceEventId
        );

    void IBattleWeaponAttackOutcomeCommitRuntimePort.AppendResultReportEntry(
        BattleEventBatch batch,
        AttackEffectResolutionResult result
    ) => _runtime?.AppendResultReportEntry(batch, result);

    void IBattleWeaponAttackOutcomeCommitRuntimePort.AppendDamageResultLogLines(
        BattleEventBatch batch,
        string subjectLabel,
        string targetDisplayLabel,
        AttackEffectResolutionResult result
    ) =>
        _runtime?._report_formatter?.AppendDamageResultLogLines(
            batch,
            subjectLabel,
            targetDisplayLabel,
            result
        );

    void IBattleWeaponAttackOutcomeCommitRuntimePort.RecordMovementFollowupDirectKill(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit
    ) => _runtime?.RecordMovementFollowupDirectKill(sourceUnit, targetUnit);

    void IBattleWeaponAttackOutcomeCommitRuntimePort.HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState targetUnit,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options
    ) =>
        _runtime?.HandleUnitDefeatedByRuntimeEffect(
            targetUnit,
            killerUnit,
            batch,
            defeatLogMessage,
            options
        );

    void IBattleWeaponAttackOutcomeCommitRuntimePort.RecordEffectMetrics(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int damage,
        int healing,
        int killCount
    ) => _runtime?._record_effect_metrics(sourceUnit, targetUnit, damage, healing, killCount);

    void IBattleWeaponAttackOutcomeCommitRuntimePort.RecordContributionFromUnits(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int damage,
        int healing,
        bool causedDefeat,
        StringName originKind,
        StringName skillId
    ) =>
        _runtime?._battle_rating_system?.RecordContributionFromUnits(
            sourceUnit,
            targetUnit,
            damage,
            healing,
            causedDefeat,
            originKind,
            skillId
        );
}
