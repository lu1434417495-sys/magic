using System;
using System.Collections.Generic;
using Godot;

public static class WorldUniqueEquipmentContentRules
{
    public static readonly StringName WorldUniqueEquipmentTag = "world_unique_equipment";

    public static bool HasWorldUniqueEquipmentTag(ItemDefinition itemDefinition)
    {
        if (itemDefinition == null)
            return false;

        foreach (StringName tag in itemDefinition.Tags)
        {
            if (ProgressionDataUtils.to_string_name(tag) == WorldUniqueEquipmentTag)
                return true;
        }
        return false;
    }

    public static bool IsWorldUniqueEquipment(ItemDefinition itemDefinition)
    {
        if (itemDefinition == null || !itemDefinition.IsEquipment())
            return false;

        return HasWorldUniqueEquipmentTag(itemDefinition);
    }

    public static IReadOnlyList<StringName> CollectWorldUniqueGearSetIds(
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        if (gearSetDefinitions == null || itemDefinitions == null)
            return Array.Empty<StringName>();

        var seenSetIds = new HashSet<StringName>();
        var result = new List<StringName>();
        foreach (GearSetDefinition gearSet in gearSetDefinitions.Values)
        {
            if (gearSet == null || gearSet.GearSetId == "")
                continue;
            bool hasWorldUniqueMember = false;
            foreach (StringName memberItemId in gearSet.MemberItemIds)
            {
                StringName normalizedItemId = ProgressionDataUtils.to_string_name(memberItemId);
                if (
                    normalizedItemId != ""
                    && itemDefinitions.TryGetValue(normalizedItemId, out ItemDefinition itemDefinition)
                    && IsWorldUniqueEquipment(itemDefinition)
                )
                {
                    hasWorldUniqueMember = true;
                    break;
                }
            }
            if (hasWorldUniqueMember && seenSetIds.Add(gearSet.GearSetId))
                result.Add(gearSet.GearSetId);
        }

        result.Sort(
            (left, right) => string.CompareOrdinal(left.ToString(), right.ToString())
        );
        return result.AsReadOnly();
    }

    public static IReadOnlyList<(StringName ItemId, ItemDefinition Definition)> CollectWorldUniqueEquipmentItems(
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        if (itemDefinitions == null)
            return Array.Empty<(StringName ItemId, ItemDefinition Definition)>();

        var result = new List<(StringName ItemId, ItemDefinition Definition)>();
        var seenItemIds = new HashSet<StringName>();

        if (gearSetDefinitions != null)
        {
            var sortedGearSets = new List<GearSetDefinition>();
            foreach (GearSetDefinition gearSet in gearSetDefinitions.Values)
            {
                if (gearSet != null && gearSet.GearSetId != "")
                    sortedGearSets.Add(gearSet);
            }
            sortedGearSets.Sort(
                (left, right) =>
                    string.CompareOrdinal(
                        left.GearSetId.ToString(),
                        right.GearSetId.ToString()
                    )
            );

            foreach (GearSetDefinition gearSet in sortedGearSets)
            {
                foreach (StringName memberItemId in gearSet.MemberItemIds)
                {
                    StringName normalizedItemId = ProgressionDataUtils.to_string_name(memberItemId);
                    if (
                        normalizedItemId == ""
                        || !itemDefinitions.TryGetValue(
                            normalizedItemId,
                            out ItemDefinition itemDefinition
                        )
                        || !IsWorldUniqueEquipment(itemDefinition)
                    )
                    {
                        continue;
                    }
                    if (seenItemIds.Add(normalizedItemId))
                        result.Add((normalizedItemId, itemDefinition));
                }
            }
        }

        var standaloneItems = new List<(StringName ItemId, ItemDefinition Definition)>();
        foreach ((StringName rawItemId, ItemDefinition itemDefinition) in itemDefinitions)
        {
            if (!IsWorldUniqueEquipment(itemDefinition))
                continue;
            StringName normalizedItemId = ProgressionDataUtils.to_string_name(rawItemId);
            if (normalizedItemId == "" && itemDefinition.ItemId != "")
                normalizedItemId = ProgressionDataUtils.to_string_name(itemDefinition.ItemId);
            if (normalizedItemId == "" || seenItemIds.Contains(normalizedItemId))
                continue;
            standaloneItems.Add((normalizedItemId, itemDefinition));
        }

        standaloneItems.Sort(
            (left, right) =>
                string.CompareOrdinal(left.ItemId.ToString(), right.ItemId.ToString())
        );
        foreach ((StringName itemId, ItemDefinition itemDefinition) in standaloneItems)
        {
            if (seenItemIds.Add(itemId))
                result.Add((itemId, itemDefinition));
        }

        return result.AsReadOnly();
    }
}
