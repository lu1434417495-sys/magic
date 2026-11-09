using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class GameSession
{
    private const string NewWorldUniqueEquipmentPoolId = "world_unique_equipment_pool";
    private static readonly IReadOnlyList<StringName> RegisteredWorldUniqueEquipmentSetIds =
        Array.AsReadOnly(
            new StringName[]
            {
                "phoenix_rebirth_set",
                "frost_warden_set",
                "flame_mage_set",
                "silvermoon_ranger_set",
                "storm_walker_set",
                "dawn_paladin_set",
                "iron_bulwark_set",
                "shadow_assassin_set",
                "vipers_kiss_set",
                "dragon_scale_set",
                "death_reaper_set",
                "ancient_emperor_set",
                "star_weaver_11_set",
                "void_walker_set",
                "abyss_gazer_set",
                "lightbringer_set",
                "eternal_apprentice_set",
                "blood_moon_hunter_set",
                "rusted_gear_set",
                "desert_scorpion_set",
                "highland_eagle_set",
                "pirate_captain_set",
                "bounty_hunter_set",
            }
        );

    internal static IReadOnlyList<StringName> GetRegisteredWorldUniqueEquipmentSetIds() =>
        RegisteredWorldUniqueEquipmentSetIds;

    private int InitializeNewWorldUniqueEquipmentPool()
    {
        if (_worldData.ContainsKey(WorldRuntimeSaveSchema.UniqueEquipmentPool))
            return (int)Error.AlreadyExists;

        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets =
            GetContentCatalogTyped().GetGearSetDefinitionsTyped();
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = GetItemDefsTyped();
        var registeredItems = new List<(StringName ItemId, ItemDefinition Definition)>();
        var registeredItemIds = new HashSet<StringName>();
        foreach (StringName setId in RegisteredWorldUniqueEquipmentSetIds)
        {
            if (
                !gearSets.TryGetValue(setId, out GearSetDefinition gearSet)
                || gearSet == null
                || gearSet.MemberItemIds.Count == 0
            )
            {
                return (int)Error.InvalidData;
            }
            int uniqueMembersBefore = registeredItems.Count;
            foreach (StringName memberItemId in gearSet.MemberItemIds)
            {
                if (
                    memberItemId == ""
                    || !registeredItemIds.Add(memberItemId)
                    || !itemDefinitions.TryGetValue(memberItemId, out ItemDefinition itemDefinition)
                    || itemDefinition == null
                    || !itemDefinition.IsEquipment()
                )
                {
                    return (int)Error.InvalidData;
                }
                if (WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(itemDefinition))
                    registeredItems.Add((memberItemId, itemDefinition));
            }
            if (registeredItems.Count == uniqueMembersBefore)
                return (int)Error.InvalidData;
        }

        var instances = new List<EquipmentInstanceState>(registeredItems.Count);
        using var traitRollService = new EquipmentTraitRollService(GetTraitDefsTyped().Values);
        foreach ((StringName memberItemId, ItemDefinition itemDefinition) in registeredItems)
        {
            StringName instanceId = AllocateNewWorldEquipmentInstanceIdUnchecked();
            if (instanceId == "")
                return (int)Error.InvalidData;
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
                memberItemId,
                instanceId
            );
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = EquipmentDurabilityRules.GetDefaultCurrentDurability(
                instance.rarity
            );
            traitRollService.MintWithRolls(instance, itemDefinition);
            instances.Add(instance);
        }

        WorldUniqueEquipmentPoolState pool = WorldUniqueEquipmentPoolState.CreateNew(
            NewWorldUniqueEquipmentPoolId,
            instances
        );
        if (pool == null || pool.RemainingInstanceCount != registeredItems.Count)
            return (int)Error.InvalidData;

        WorldRuntimeData worldData;
        using (GodotProjectionLease<GDictionary> worldDataLease = WorldDataPayloadLease())
            worldData = WorldRuntimeData.FromDictionary(worldDataLease.Value);
        if (worldData == null || worldData.HasUniqueEquipmentPool)
            return (int)Error.InvalidData;
        worldData.SetUniqueEquipmentPool(pool);
        ReplaceWorldDataOwnedPlain(worldData.BuildSaveSnapshotPlain());
        MarkRuntimeStateDirty(SaveDirtyScopeWorldData);
        return (int)Error.Ok;
    }

    private StringName AllocateNewWorldEquipmentInstanceIdUnchecked()
    {
        if (!_worldData.TryGetValue(WorldEquipmentInstanceSerialKey, out object rawSerial))
            return "";
        int serial = rawSerial switch
        {
            int intValue => intValue,
            long longValue when longValue <= int.MaxValue => (int)longValue,
            _ => 0,
        };
        if (serial < 1 || serial == int.MaxValue)
            return "";
        _worldData[WorldEquipmentInstanceSerialKey] = serial + 1;
        MarkRuntimeStateDirty(SaveDirtyScopeWorldData);
        return EquipmentInstanceState.FormatInstanceId(serial);
    }
}
