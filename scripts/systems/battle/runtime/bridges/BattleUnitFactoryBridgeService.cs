using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleUnitFactoryBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleUnitFactoryRuntimePort
{
    BattleState IBattleUnitFactoryRuntimePort.GetState() => _runtime?.GetState();

    StringName IBattleUnitFactoryRuntimePort.GetBasicAttackSkillId() =>
        _runtime?.GetBasicAttackSkillId() ?? "";

    IBattleRuntimeCharacterGateway IBattleUnitFactoryRuntimePort.GetCharacterGatewayTyped() =>
        _runtime?.GetCharacterGatewayTyped();

    IReadOnlyDictionary<StringName, SkillDefinition>
        IBattleUnitFactoryRuntimePort.GetSkillDefinitionIndexTyped() =>
        _runtime?.GetSkillDefinitionIndexTyped();

    BattleTerrainGenerator IBattleUnitFactoryRuntimePort.GetTerrainGenerator() =>
        _runtime?.GetTerrainGenerator();

    Dictionary<StringName, ItemDefinition>
        IBattleUnitFactoryRuntimePort.BuildItemDefIndexSnapshotTyped() =>
        _runtime?.BuildItemDefIndexSnapshotTyped();

    IReadOnlyDictionary<StringName, ItemDefinition>
        IBattleUnitFactoryRuntimePort.GetItemDefIndexTyped() =>
        _runtime?.GetItemDefIndexTyped();

    IReadOnlyDictionary<StringName, TraitDefinition>
        IBattleUnitFactoryRuntimePort.GetTraitDefIndexTyped() =>
        _runtime?.GetTraitDefIndexTyped();

    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        IBattleUnitFactoryRuntimePort.GetEquipmentAbilityBindingIndexTyped() =>
        _runtime?.GetEquipmentAbilityBindingIndexTyped();

    EnemyTemplateDefinition IBattleUnitFactoryRuntimePort.GetEnemyTemplateTyped(
        StringName templateId
    ) => _runtime?.GetEnemyTemplateTyped(templateId);

    BattleContingencySystem IBattleUnitFactoryRuntimePort.GetContingencySystemTyped() =>
        _runtime?.GetContingencySystemTyped();

    void IBattleUnitFactoryRuntimePort.ReconcileRangedEquipmentSources(BattleUnitState unitState) =>
        _runtime?._equipmentRangedRuntimeService?.ReconcileActiveSources(unitState);

    IReadOnlyList<StringName>
        IBattleUnitFactoryRuntimePort.ClearTargetMarksForRemovedEquipmentSources(
            BattleState state,
            BattleUnitState unitState
        ) =>
        _runtime
            ?.GetEquipmentAbilityRuntimeService()
            ?.ClearTargetMarksForRemovedEquipmentSources(state, unitState)
        ?? Array.Empty<StringName>();

    IReadOnlyList<StringName>
        IBattleUnitFactoryRuntimePort.ClearSourceBoundStatusesForRemovedEquipmentSources(
            BattleState state,
            BattleUnitState unitState
        ) =>
        _runtime
            ?.GetEquipmentAbilityRuntimeService()
            ?.ClearSourceBoundStatusesForRemovedEquipmentSources(state, unitState)
        ?? Array.Empty<StringName>();

    void IBattleUnitFactoryRuntimePort.ReconcileEquipmentTemporalState(BattleEventBatch batch) =>
        _runtime?.ReconcileEquipmentTemporalState(batch);
}
