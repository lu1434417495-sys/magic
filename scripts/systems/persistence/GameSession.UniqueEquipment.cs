using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class GameSession
{
    private const string NewWorldUniqueEquipmentPoolId = "world_unique_equipment_pool";

    private int InitializeNewWorldUniqueEquipmentPool()
    {
        if (_worldData.ContainsKey(WorldRuntimeSaveSchema.UniqueEquipmentPool))
            return (int)Error.AlreadyExists;

        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets =
            GetContentCatalogTyped().GetGearSetDefinitionsTyped();
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = GetItemDefsTyped();
        IReadOnlyList<(StringName ItemId, ItemDefinition Definition)> registeredItems =
            WorldUniqueEquipmentContentRules.CollectWorldUniqueEquipmentItems(
                gearSets,
                itemDefinitions
            );
        if (registeredItems.Count == 0)
            return (int)Error.InvalidData;

        var instances = new List<EquipmentInstanceState>(registeredItems.Count);
        using var traitRollService = new EquipmentTraitRollService(GetTraitDefsTyped().Values);
        foreach ((StringName memberItemId, ItemDefinition itemDefinition) in registeredItems)
        {
            if (
                memberItemId == ""
                || itemDefinition == null
                || !itemDefinition.IsEquipment()
                || itemDefinition.IsStackable
            )
            {
                return (int)Error.InvalidData;
            }
            StringName instanceId = AllocateNewWorldEquipmentInstanceIdUnchecked();
            if (instanceId == "")
                return (int)Error.InvalidData;
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
                memberItemId,
                instanceId
            );
            if (instance == null || instance.instance_id == "" || instance.item_id == "")
                return (int)Error.InvalidData;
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
