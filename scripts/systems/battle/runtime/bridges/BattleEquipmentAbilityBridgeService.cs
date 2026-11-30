using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentAbilityBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleEquipmentAbilityRuntimePort
{
    BattleState IBattleEquipmentAbilityRuntimePort.GetState() => _runtime?.GetState();

    BattleGridService IBattleEquipmentAbilityRuntimePort.GetGridService() =>
        _runtime?.GetGridService();

    BattleDamageResolver IBattleEquipmentAbilityRuntimePort.GetDamageResolver() =>
        _runtime?.GetDamageResolver();

    BattleAttackCheckPolicyService
        IBattleEquipmentAbilityRuntimePort.GetAttackCheckPolicyService() =>
        _runtime?.GetAttackCheckPolicyService();

    BattleLayeredBarrierService IBattleEquipmentAbilityRuntimePort.GetLayeredBarrierService() =>
        _runtime?._layered_barrier_service;

    BattleTerrainEffectSystem IBattleEquipmentAbilityRuntimePort.GetTerrainEffectSystem() =>
        _runtime?._terrain_effect_system;

    BattleDelayedAreaEffectSystem
        IBattleEquipmentAbilityRuntimePort.GetDelayedAreaEffectSystem() =>
        _runtime?._delayed_area_effect_system;

    BattleUnitFactory IBattleEquipmentAbilityRuntimePort.GetUnitFactory() =>
        _runtime?._unit_factory;

    BattleTargetCollectionService
        IBattleEquipmentAbilityRuntimePort.GetTargetCollectionService() =>
        _runtime?._target_collection_service;

    BattleReportFormatter IBattleEquipmentAbilityRuntimePort.GetReportFormatter() =>
        _runtime?._report_formatter;

    BattleSkillResolutionRules IBattleEquipmentAbilityRuntimePort.GetSkillResolutionRules() =>
        _runtime?._skill_resolution_rules;

    BattleAttackActionCoordinator
        IBattleEquipmentAbilityRuntimePort.GetAttackActionCoordinator() =>
        _runtime?._attackActionCoordinator;

    BattleEffectExecutionContextService
        IBattleEquipmentAbilityRuntimePort.EffectExecutionContext =>
        _runtime?.EffectExecutionContext;

    BattleImmediateWeaponAttackService
        IBattleEquipmentAbilityRuntimePort.GetImmediateWeaponAttackService() =>
        _runtime?.GetImmediateWeaponAttackService();

    BattleEquipmentRitualRuntime IBattleEquipmentAbilityRuntimePort.GetEquipmentRitualRuntime() =>
        _runtime?.GetEquipmentRitualRuntime();

    BattleEventBatch IBattleEquipmentAbilityRuntimePort.CurrentEquipmentEventBatch =>
        _runtime?.CurrentEquipmentEventBatch;

    StringName IBattleEquipmentAbilityRuntimePort.GetBasicAttackSkillId() =>
        _runtime?.GetBasicAttackSkillId() ?? "";

    int IBattleEquipmentAbilityRuntimePort.GetBattleWorldStep() =>
        _runtime?.GetBattleWorldStep() ?? -1;

    SkillDefinition IBattleEquipmentAbilityRuntimePort.GetSkillDefinitionTyped(
        StringName skillId
    ) => _runtime?.GetSkillDefinitionTyped(skillId);

    IReadOnlyDictionary<StringName, ItemDefinition>
        IBattleEquipmentAbilityRuntimePort.GetItemDefIndexTyped() =>
        _runtime?.GetItemDefIndexTyped();

    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        IBattleEquipmentAbilityRuntimePort.GetEquipmentAbilityBindingIndexTyped() =>
        _runtime?.GetEquipmentAbilityBindingIndexTyped();

    BattleEquipmentAbilityRuntimeService.ActiveBindingIndex
        IBattleEquipmentAbilityRuntimePort.GetActiveEquipmentBindingIndexTyped() =>
        _runtime?.GetActiveEquipmentBindingIndexTyped();

    void IBattleEquipmentAbilityRuntimePort.AppendDamageResultLogLines(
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

    void IBattleEquipmentAbilityRuntimePort.BindGrantedEquipmentStatusLifetimes(
        BattleEquipmentAbilityGrantedSkillUsedContext context
    ) => _runtime?.BindGrantedEquipmentStatusLifetimes(context);

    void IBattleEquipmentAbilityRuntimePort.HandleUnitDefeatedByRuntimeEffect(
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

    int IBattleEquipmentAbilityRuntimePort.IncrementTerrainEffectNonce() =>
        _runtime?.IncrementTerrainEffectNonce() ?? 0;

    void IBattleEquipmentAbilityRuntimePort.MarkAppliedStatusesForTurnTiming(
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> statusEffectIds
    ) => _runtime?.MarkAppliedStatusesForTurnTiming(targetUnit, statusEffectIds);

    void IBattleEquipmentAbilityRuntimePort.OnEquipmentTemporalGrantedSkill(
        BattleEquipmentAbilityGrantedSkillUsedContext context
    ) => _runtime?.OnEquipmentTemporalGrantedSkill(context);

    void IBattleEquipmentAbilityRuntimePort.RemoveSummonedUnitFromBattle(
        BattleUnitState unitState,
        BattleEventBatch batch,
        string logLine
    ) => _runtime?.RemoveSummonedUnitFromBattle(unitState, batch, logLine);
}
