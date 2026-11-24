using System.Collections.Generic;
using Godot;

internal interface IBattleSkillTurnRuntimePort
{
    BattleState GetState();
    BattleGridService GetGridService();
    BattleDamageResolver GetDamageResolver();
    BattleReportFormatter GetReportFormatter();
    BattleAttackActionCoordinator GetAttackActionCoordinator();
    BattleStatusCompletionHealingService GetStatusCompletionHealingService();
    BattleEquipmentAbilityRuntimeService GetEquipmentAbilityRuntimeService();
    BattleMovementQueryService GetForcedWeaponConfusionMovementQuery();
    StringName GetBasicAttackSkillId();
    SkillDefinition GetSkillDefinitionTyped(StringName skillId);
    IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionIndexTyped();
    IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefIndexTyped();
    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        GetEquipmentAbilityBindingIndexTyped();
    int GetBattleWorldStep();
    int GetUnitSkillLevel(BattleUnitState unitState, StringName skillId);
    int GetUnitStaminaMax(BattleUnitState unitState);
    string GetMisfortuneSkillCastBlockReason(
        BattleUnitState unitState,
        StringName skillId
    );
    MisfortuneSkillCastResult ConsumeMisfortuneSkillCastResult(
        BattleUnitState unitState,
        StringName skillId
    );
    void OnStealthSkillCommitted(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    );
    void RecordActionIssued(BattleUnitState unitState, StringName commandType, int apCost = 0);
    void AppendChangedUnitId(BattleEventBatch batch, StringName unitId);
    void AppendChangedUnitCoords(BattleEventBatch batch, BattleUnitState unitState);
    void AppendChangedCoords(BattleEventBatch batch, IEnumerable<Vector2I> coords);
    void SetRuntimeDebuffStatusEffect(
        BattleUnitState unitState,
        StringName statusId,
        int durationTu,
        StringName sourceUnitId,
        int power
    );
    bool ValidateHuntCost(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    );
    bool CommitBattleResourceCost(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    );
    void CommitHuntCost(BattleUnitState activeUnit);
    bool TemporarySkillCostAvailable(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    );
    BattleTemporarySkillCastOrigin CaptureTemporarySkillOrigin(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    );
    void CaptureCommittedTemporarySkillObservations(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    );
    void CommitTemporarySkillCost(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    );
    bool ExpireSpellReactionStatusesAtTurnStart(
        BattleUnitState unitState,
        BattleEventBatch batch
    );
}
