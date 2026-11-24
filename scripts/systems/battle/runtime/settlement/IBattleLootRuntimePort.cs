using System.Collections.Generic;
using Godot;

internal interface IBattleLootRuntimePort
{
    BattleState GetState();
    HashSet<StringName> GetLootedDefeatedUnitIds();
    List<BattleLootEntry> GetActiveLootEntries();
    BattleCalamityStore GetCalamityByMemberId();
    EnemyTemplateDefinition GetEnemyTemplateTyped(StringName templateId);
    IBattleRuntimeCharacterGateway GetCharacterGatewayTyped();
    BattleEquipmentAbilityOnKillResult ResolveEquipmentOnKill(
        BattleEquipmentAbilityOnKillContext context
    );
    List<BattleLootEntry> ApplyEquipmentLootQuantityMultipliers(
        List<BattleLootEntry> lootEntries,
        BattleEquipmentAbilityOnKillResult onKillResult
    );
}
