using System.Collections.Generic;
using Godot;

internal interface IBattleUnitFactoryRuntimePort
{
    BattleState GetState();
    StringName GetBasicAttackSkillId();
    IBattleRuntimeCharacterGateway GetCharacterGatewayTyped();
    IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionIndexTyped();
    BattleTerrainGenerator GetTerrainGenerator();
    Dictionary<StringName, ItemDefinition> BuildItemDefIndexSnapshotTyped();
    IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefIndexTyped();
    IReadOnlyDictionary<StringName, TraitDefinition> GetTraitDefIndexTyped();
    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        GetEquipmentAbilityBindingIndexTyped();
    EnemyTemplateDefinition GetEnemyTemplateTyped(StringName templateId);
    BattleContingencySystem GetContingencySystemTyped();
    void ReconcileRangedEquipmentSources(BattleUnitState unitState);
    IReadOnlyList<StringName> ClearTargetMarksForRemovedEquipmentSources(
        BattleState state,
        BattleUnitState unitState
    );
    IReadOnlyList<StringName> ClearSourceBoundStatusesForRemovedEquipmentSources(
        BattleState state,
        BattleUnitState unitState
    );
    void ReconcileEquipmentTemporalState(BattleEventBatch batch);
}
