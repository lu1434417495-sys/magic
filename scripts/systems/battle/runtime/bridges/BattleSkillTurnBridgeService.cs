using System.Collections.Generic;
using Godot;

internal sealed class BattleSkillTurnBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleSkillTurnRuntimePort
{
    BattleState IBattleSkillTurnRuntimePort.GetState() => _runtime?.GetState();

    BattleGridService IBattleSkillTurnRuntimePort.GetGridService() => _runtime?.GetGridService();

    BattleDamageResolver IBattleSkillTurnRuntimePort.GetDamageResolver() =>
        _runtime?.GetDamageResolver();

    BattleReportFormatter IBattleSkillTurnRuntimePort.GetReportFormatter() =>
        _runtime?._report_formatter;

    BattleAttackActionCoordinator IBattleSkillTurnRuntimePort.GetAttackActionCoordinator() =>
        _runtime?._attackActionCoordinator;

    BattleStatusCompletionHealingService
        IBattleSkillTurnRuntimePort.GetStatusCompletionHealingService() =>
        _runtime?._statusCompletionHealingService;

    BattleEquipmentAbilityRuntimeService
        IBattleSkillTurnRuntimePort.GetEquipmentAbilityRuntimeService() =>
        _runtime?.GetEquipmentAbilityRuntimeService();

    BattleMovementQueryService
        IBattleSkillTurnRuntimePort.GetForcedWeaponConfusionMovementQuery() =>
        _runtime?.GetForcedWeaponConfusionMovementQuery();

    StringName IBattleSkillTurnRuntimePort.GetBasicAttackSkillId() =>
        _runtime?.GetBasicAttackSkillId() ?? "";

    SkillDefinition IBattleSkillTurnRuntimePort.GetSkillDefinitionTyped(StringName skillId) =>
        _runtime?.GetSkillDefinitionTyped(skillId);

    IReadOnlyDictionary<StringName, SkillDefinition>
        IBattleSkillTurnRuntimePort.GetSkillDefinitionIndexTyped() =>
        _runtime?.GetSkillDefinitionIndexTyped();

    IReadOnlyDictionary<StringName, ItemDefinition>
        IBattleSkillTurnRuntimePort.GetItemDefIndexTyped() =>
        _runtime?.GetItemDefIndexTyped();

    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        IBattleSkillTurnRuntimePort.GetEquipmentAbilityBindingIndexTyped() =>
        _runtime?.GetEquipmentAbilityBindingIndexTyped();

    int IBattleSkillTurnRuntimePort.GetBattleWorldStep() => _runtime?.GetBattleWorldStep() ?? 0;

    int IBattleSkillTurnRuntimePort.GetUnitSkillLevel(
        BattleUnitState unitState,
        StringName skillId
    ) => _runtime?._get_unit_skill_level(unitState, skillId) ?? 0;

    int IBattleSkillTurnRuntimePort.GetUnitStaminaMax(BattleUnitState unitState) =>
        _runtime?._get_unit_stamina_max(unitState) ?? 0;

    string IBattleSkillTurnRuntimePort.GetMisfortuneSkillCastBlockReason(
        BattleUnitState unitState,
        StringName skillId
    ) => _runtime?.GetMisfortuneSkillCastBlockReason(unitState, skillId) ?? "";

    MisfortuneSkillCastResult IBattleSkillTurnRuntimePort.ConsumeMisfortuneSkillCastResult(
        BattleUnitState unitState,
        StringName skillId
    ) => _runtime?.ConsumeMisfortuneSkillCastResult(unitState, skillId) ?? default;

    void IBattleSkillTurnRuntimePort.OnStealthSkillCommitted(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    ) => _runtime?.OnStealthSkillCommitted(activeUnit, skillDefinition, batch);

    void IBattleSkillTurnRuntimePort.RecordActionIssued(
        BattleUnitState unitState,
        StringName commandType,
        int apCost
    ) => _runtime?._record_action_issued(unitState, commandType, apCost);

    void IBattleSkillTurnRuntimePort.AppendChangedUnitId(
        BattleEventBatch batch,
        StringName unitId
    ) => _runtime?._append_changed_unit_id(batch, unitId);

    void IBattleSkillTurnRuntimePort.AppendChangedUnitCoords(
        BattleEventBatch batch,
        BattleUnitState unitState
    ) => _runtime?._append_changed_unit_coords(batch, unitState);

    void IBattleSkillTurnRuntimePort.AppendChangedCoords(
        BattleEventBatch batch,
        IEnumerable<Vector2I> coords
    ) => _runtime?._append_changed_coords_typed(batch, coords);

    void IBattleSkillTurnRuntimePort.SetRuntimeDebuffStatusEffect(
        BattleUnitState unitState,
        StringName statusId,
        int durationTu,
        StringName sourceUnitId,
        int power
    ) =>
        _runtime?._set_runtime_debuff_status_effect(
            unitState,
            statusId,
            durationTu,
            sourceUnitId,
            power
        );

    bool IBattleSkillTurnRuntimePort.ValidateHuntCost(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    ) => _runtime?._skill_orchestrator?.ValidateHuntCost(activeUnit, skillDefinition, batch) != false;

    bool IBattleSkillTurnRuntimePort.CommitBattleResourceCost(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    ) =>
        _runtime?._skill_orchestrator?.CommitBattleResourceCost(
            activeUnit,
            skillDefinition,
            batch
        ) != false;

    void IBattleSkillTurnRuntimePort.CommitHuntCost(BattleUnitState activeUnit) =>
        _runtime?._skill_orchestrator?.CommitHuntCost(activeUnit);

    bool IBattleSkillTurnRuntimePort.TemporarySkillCostAvailable(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    ) =>
        _runtime?._skill_orchestrator?.TemporarySkillCostAvailable(activeUnit, skillDefinition)
        != false;

    BattleTemporarySkillCastOrigin IBattleSkillTurnRuntimePort.CaptureTemporarySkillOrigin(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    ) => _runtime?._skill_orchestrator?.CaptureTemporarySkillOrigin(activeUnit, skillDefinition);

    void IBattleSkillTurnRuntimePort.CaptureCommittedTemporarySkillObservations(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    ) =>
        _runtime?._skill_orchestrator?.CaptureCommittedTemporarySkillObservations(
            activeUnit,
            skillDefinition
        );

    void IBattleSkillTurnRuntimePort.CommitTemporarySkillCost(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    ) => _runtime?._skill_orchestrator?.CommitTemporarySkillCost(activeUnit, skillDefinition);

    bool IBattleSkillTurnRuntimePort.ExpireSpellReactionStatusesAtTurnStart(
        BattleUnitState unitState,
        BattleEventBatch batch
    ) => _runtime?._skill_orchestrator?.ExpireSpellReactionStatusesAtTurnStart(unitState, batch) == true;
}
