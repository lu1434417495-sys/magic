using System.Collections.Generic;
using Godot;

internal sealed class BattleRepeatAttackBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleRepeatAttackRuntimePort
{
    BattleState IBattleRepeatAttackRuntimePort.GetState() => _runtime?.GetState();

    BattleGridService IBattleRepeatAttackRuntimePort.GetGridService() => _runtime?.GetGridService();

    BattleDamageResolver IBattleRepeatAttackRuntimePort.GetDamageResolver() =>
        _runtime?.GetDamageResolver();

    BattleAttackCheckPolicyService IBattleRepeatAttackRuntimePort.GetAttackCheckPolicyService() =>
        _runtime?.GetAttackCheckPolicyService();

    BattleLayeredBarrierService IBattleRepeatAttackRuntimePort.GetLayeredBarrierService() =>
        _runtime?._layered_barrier_service;

    bool IBattleRepeatAttackRuntimePort.IsUnitFollowUpLocked(BattleUnitState unitState) =>
        _runtime?.IsUnitFollowUpLocked(unitState) == true;

    int IBattleRepeatAttackRuntimePort.GetUnitSkillLevel(
        BattleUnitState unitState,
        StringName skillId
    ) => _runtime?._get_unit_skill_level(unitState, skillId) ?? 0;

    void IBattleRepeatAttackRuntimePort.AppendChangedUnitId(
        BattleEventBatch batch,
        StringName unitId
    ) => _runtime?.AppendChangedUnitId(batch, unitId);

    void IBattleRepeatAttackRuntimePort.AppendChangedUnitCoords(
        BattleEventBatch batch,
        BattleUnitState unitState
    ) => _runtime?._append_changed_unit_coords(batch, unitState);

    void IBattleRepeatAttackRuntimePort.AppendResultReportEntry(
        BattleEventBatch batch,
        AttackEffectResolutionResult result
    ) => _runtime?.AppendResultReportEntry(batch, result);

    void IBattleRepeatAttackRuntimePort.AppendResultSourceStatusEffects(
        BattleEventBatch batch,
        BattleUnitState sourceUnit,
        AttackEffectResolutionResult result
    ) => _runtime?.AppendResultSourceStatusEffects(batch, sourceUnit, result);

    void IBattleRepeatAttackRuntimePort.AppendDamageResultLogLines(
        BattleEventBatch batch,
        string subjectLabel,
        string targetDisplayName,
        AttackEffectResolutionResult result
    ) =>
        _runtime?.AppendDamageResultLogLines(
            batch,
            subjectLabel,
            targetDisplayName,
            result
        );

    void IBattleRepeatAttackRuntimePort.MarkAppliedStatusesForTurnTiming(
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> statusEffectIds
    ) => _runtime?.MarkAppliedStatusesForTurnTiming(targetUnit, statusEffectIds);

    void IBattleRepeatAttackRuntimePort.ApplySourceBoundWeaponBonusMasteryGrants(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        AttackEffectResolutionResult result,
        BattleEventBatch batch
    ) =>
        _runtime?._apply_source_bound_weapon_bonus_mastery_grants(
            sourceUnit,
            targetUnit,
            result,
            batch
        );

    void IBattleRepeatAttackRuntimePort.HandleUnitDefeatedByRuntimeEffect(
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

    void IBattleRepeatAttackRuntimePort.RecordBattleContributionResult(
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
}
