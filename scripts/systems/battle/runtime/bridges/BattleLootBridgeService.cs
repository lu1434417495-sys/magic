using System.Collections.Generic;
using Godot;

internal sealed class BattleLootBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleLootRuntimePort
{
    BattleState IBattleLootRuntimePort.GetState() => _runtime?.GetState();

    HashSet<StringName> IBattleLootRuntimePort.GetLootedDefeatedUnitIds() =>
        _runtime?._looted_defeated_unit_ids;

    List<BattleLootEntry> IBattleLootRuntimePort.GetActiveLootEntries() =>
        _runtime?._active_loot_entries;

    BattleCalamityStore IBattleLootRuntimePort.GetCalamityByMemberId() =>
        _runtime?.calamity_by_member_id;

    EnemyTemplateDefinition IBattleLootRuntimePort.GetEnemyTemplateTyped(StringName templateId) =>
        _runtime?.GetEnemyTemplateTyped(templateId);

    IBattleRuntimeCharacterGateway IBattleLootRuntimePort.GetCharacterGatewayTyped() =>
        _runtime?.GetCharacterGatewayTyped();

    BattleEquipmentAbilityOnKillResult IBattleLootRuntimePort.ResolveEquipmentOnKill(
        BattleEquipmentAbilityOnKillContext context
    ) => _runtime?.GetEquipmentAbilityRuntimeService()?.ResolveOnKill(context);

    List<BattleLootEntry> IBattleLootRuntimePort.ApplyEquipmentLootQuantityMultipliers(
        List<BattleLootEntry> lootEntries,
        BattleEquipmentAbilityOnKillResult onKillResult
    ) =>
        _runtime
            ?.GetEquipmentAbilityRuntimeService()
            ?.ApplyLootQuantityMultipliers(lootEntries, onKillResult)
        ?? lootEntries;
}
