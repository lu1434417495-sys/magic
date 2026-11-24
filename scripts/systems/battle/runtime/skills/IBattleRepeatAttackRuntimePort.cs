using System.Collections.Generic;
using Godot;

internal interface IBattleRepeatAttackRuntimePort
{
    BattleState GetState();
    BattleGridService GetGridService();
    BattleDamageResolver GetDamageResolver();
    BattleAttackCheckPolicyService GetAttackCheckPolicyService();
    BattleLayeredBarrierService GetLayeredBarrierService();
    bool IsUnitFollowUpLocked(BattleUnitState unitState);
    int GetUnitSkillLevel(BattleUnitState unitState, StringName skillId);
    void AppendChangedUnitId(BattleEventBatch batch, StringName unitId);
    void AppendChangedUnitCoords(BattleEventBatch batch, BattleUnitState unitState);
    void AppendResultReportEntry(BattleEventBatch batch, AttackEffectResolutionResult result);
    void AppendResultSourceStatusEffects(
        BattleEventBatch batch,
        BattleUnitState sourceUnit,
        AttackEffectResolutionResult result
    );
    void AppendDamageResultLogLines(
        BattleEventBatch batch,
        string subjectLabel,
        string targetDisplayName,
        AttackEffectResolutionResult result
    );
    void MarkAppliedStatusesForTurnTiming(
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> statusEffectIds
    );
    void ApplySourceBoundWeaponBonusMasteryGrants(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        AttackEffectResolutionResult result,
        BattleEventBatch batch
    );
    void HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState targetUnit,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options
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
}
