using System;
using System.Collections.Generic;
using Godot;

internal static class EquipmentDisplayProjection
{
    private static readonly StringName EquipmentTypeWeapon = "weapon";
    private static readonly StringName EquipmentTypeArmor = "armor";
    private static readonly StringName EquipmentTypeAccessory = "accessory";
    private static readonly StringName WeaponPropertyFinesse = "finesse";
    private static readonly StringName WeaponPropertyLight = "light";
    private static readonly StringName WeaponPropertyReach = "reach";
    private static readonly StringName WeaponPropertyThrown = "thrown";
    private static readonly StringName WeaponPropertyTwoHanded = "two_handed";
    private static readonly StringName WeaponPropertyVersatile = "versatile";

    internal static string BuildWeaponDamageLabel(ItemDefinition itemDef)
    {
        WeaponProfileDefinition profile = itemDef?.WeaponProfile;
        if (profile == null)
            return "";
        var parts = new List<string>();
        if (profile.OneHandedDice != null)
            parts.Add(profile.OneHandedDice.ToRollLabel());
        if (profile.TwoHandedDice != null)
        {
            string twoHanded = profile.TwoHandedDice.ToRollLabel();
            if (parts.Count == 0 || parts[0] != twoHanded)
                parts.Add(twoHanded);
        }
        return string.Join(" \\ ", parts);
    }

    internal static IReadOnlyList<string> BuildWeaponPropertyLabels(ItemDefinition itemDef)
    {
        WeaponProfileDefinition profile = itemDef?.WeaponProfile;
        if (profile == null)
            return Array.Empty<string>();
        var labels = new List<string>();
        foreach (StringName property in profile.GetPropertiesTyped())
        {
            string label = GetWeaponPropertyLabel(property);
            if (!string.IsNullOrEmpty(label))
                labels.Add(label);
        }
        return labels.Count == 0 ? Array.Empty<string>() : Array.AsReadOnly(labels.ToArray());
    }

    internal static string GetEquipmentTypeLabel(StringName equipmentTypeId)
    {
        StringName normalized = ProgressionDataUtils.to_string_name(equipmentTypeId);
        if (normalized == EquipmentTypeWeapon)
            return "武器";
        if (normalized == EquipmentTypeArmor)
            return "防具";
        if (normalized == EquipmentTypeAccessory)
            return "饰品";
        return "";
    }

    internal static IReadOnlyList<string> BuildAttributeModifierLabels(
        IReadOnlyList<AttributeModifierDefinition> modifiers,
        int rank = 1
    )
    {
        if (modifiers == null || modifiers.Count == 0)
            return Array.Empty<string>();
        var labels = new List<string>();
        foreach (AttributeModifierDefinition modifier in modifiers)
        {
            if (modifier == null)
                continue;
            StringName attributeId = ProgressionDataUtils.to_string_name(modifier.AttributeId);
            int value = modifier.GetValueForRank(rank);
            if (attributeId == "" || value == 0)
                continue;
            string suffix = modifier.IsPercent() ? "%" : "";
            labels.Add($"{CharacterAttributeDisplayText.GetLabel(attributeId)} {value:+0;-0;0}{suffix}");
        }
        return labels.Count == 0 ? Array.Empty<string>() : Array.AsReadOnly(labels.ToArray());
    }

    internal static WarehouseEquipmentDetailsSnapshot BuildEquipmentDetailsSnapshot(
        ItemDefinition itemDef,
        EquipmentInstanceState instance,
        int fallbackRarity,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs
    )
    {
        var allowedSlotLabels = new List<string>();
        if (itemDef != null)
        {
            foreach (StringName slotId in itemDef.GetEquipmentSlotIdsTyped())
            {
                string label = EquipmentRules.GetSlotLabel(slotId);
                if (!string.IsNullOrWhiteSpace(label))
                    allowedSlotLabels.Add(label.Trim());
            }
        }

        int resolvedRarity = instance != null ? instance.rarity : fallbackRarity;
        int maxDurability = Math.Max(
            EquipmentDurabilityRules.GetMaxDurabilityForRarity(resolvedRarity),
            1
        );

        var fixedTraits = new List<WarehouseEquipmentTraitSnapshot>();
        if (itemDef != null && traitDefs != null)
        {
            foreach (StringName traitId in itemDef.GetTraitIdsTyped())
            {
                if (
                    traitId == ""
                    || !traitDefs.TryGetValue(traitId, out TraitDefinition traitDef)
                    || traitDef == null
                    || string.IsNullOrWhiteSpace(traitDef.DisplayName)
                )
                {
                    continue;
                }
                fixedTraits.Add(
                    new WarehouseEquipmentTraitSnapshot(
                        traitId,
                        traitDef.DisplayName.Trim(),
                        (traitDef.Description ?? "").Trim()
                    )
                );
            }
        }

        var randomAffixes = new List<WarehouseEquipmentAffixSnapshot>();
        if (instance?.trait_instances != null)
        {
            foreach (TraitInstanceState trait in instance.trait_instances)
            {
                if (trait == null)
                    continue;
                StringName traitId = ProgressionDataUtils.to_string_name(trait.trait_id);
                TraitDefinition definition = null;
                if (traitId != "" && traitDefs != null)
                    traitDefs.TryGetValue(traitId, out definition);
                string affixName = !string.IsNullOrWhiteSpace(definition?.DisplayName)
                    ? definition.DisplayName.Trim()
                    : traitId.ToString();
                string affixDesc = (definition?.Description ?? "").Trim();
                string rollsText = CharacterTraitDisplayText.FormatRollValues(
                    TraitInstanceState.NormalizeRollValues(trait.roll_values)
                );
                randomAffixes.Add(
                    new WarehouseEquipmentAffixSnapshot(
                        traitId,
                        affixName,
                        affixDesc,
                        trait.rank,
                        trait.stacks,
                        rollsText
                    )
                );
            }
        }

        return new WarehouseEquipmentDetailsSnapshot
        {
            EquipmentTypeLabel = itemDef != null
                ? GetEquipmentTypeLabel(itemDef.GetEquipmentTypeIdNormalized())
                : "",
            AllowedSlotLabels = allowedSlotLabels.Count == 0
                ? Array.Empty<string>()
                : Array.AsReadOnly(allowedSlotLabels.ToArray()),
            MaxDurability = maxDurability,
            WeaponDamageLabel = BuildWeaponDamageLabel(itemDef),
            WeaponPropertyLabels = BuildWeaponPropertyLabels(itemDef),
            IsArmor = itemDef != null && itemDef.IsArmor(),
            MaxDexBonus = itemDef != null ? itemDef.GetMaxDexBonus() : -1,
            AttributeModifierLabels = BuildAttributeModifierLabels(itemDef?.AttributeModifiers),
            FixedTraits = fixedTraits.Count == 0
                ? Array.Empty<WarehouseEquipmentTraitSnapshot>()
                : Array.AsReadOnly(fixedTraits.ToArray()),
            RandomAffixes = randomAffixes.Count == 0
                ? Array.Empty<WarehouseEquipmentAffixSnapshot>()
                : Array.AsReadOnly(randomAffixes.ToArray()),
            BaseDescription = (itemDef?.Description ?? "").Trim(),
        };
    }

    internal static IReadOnlyList<WarehouseGearSetSnapshot> BuildGearSetSnapshotsForItem(
        StringName itemId,
        IReadOnlySet<StringName> warehouseItemIds,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefs
    )
    {
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        if (normalizedItemId == "" || gearSetDefs == null || gearSetDefs.Count == 0)
            return Array.Empty<WarehouseGearSetSnapshot>();

        var matchingSets = new List<GearSetDefinition>();
        foreach (GearSetDefinition setDef in gearSetDefs.Values)
        {
            if (setDef == null || setDef.MemberItemIds == null)
                continue;
            bool containsItem = false;
            foreach (StringName memberId in setDef.MemberItemIds)
            {
                if (ProgressionDataUtils.to_string_name(memberId) == normalizedItemId)
                {
                    containsItem = true;
                    break;
                }
            }
            if (containsItem)
                matchingSets.Add(setDef);
        }

        if (matchingSets.Count == 0)
            return Array.Empty<WarehouseGearSetSnapshot>();

        matchingSets.Sort(
            (left, right) =>
                string.CompareOrdinal(
                    left.GearSetId?.ToString() ?? "",
                    right.GearSetId?.ToString() ?? ""
                )
        );

        var snapshots = new List<WarehouseGearSetSnapshot>(matchingSets.Count);
        foreach (GearSetDefinition setDef in matchingSets)
        {
            var members = new List<WarehouseGearSetMemberSnapshot>(setDef.MemberItemIds.Count);
            var ownedDistinctMemberIds = new HashSet<StringName>();
            foreach (StringName rawMemberId in setDef.MemberItemIds)
            {
                StringName memberId = ProgressionDataUtils.to_string_name(rawMemberId);
                ItemDefinition memberDef = ResolveItemDefinition(memberId, itemDefs);
                string memberName = ResolveItemDisplayName(memberId, memberDef);
                string primarySlotLabel = ResolvePrimarySlotLabel(memberDef);
                bool isCurrentItem = memberId == normalizedItemId;
                bool isOwnedInWarehouse =
                    memberId != ""
                    && warehouseItemIds != null
                    && warehouseItemIds.Contains(memberId);
                if (isOwnedInWarehouse)
                    ownedDistinctMemberIds.Add(memberId);
                members.Add(
                    new WarehouseGearSetMemberSnapshot(
                        memberId,
                        memberName,
                        primarySlotLabel,
                        isCurrentItem,
                        isOwnedInWarehouse
                    )
                );
            }

            var indexedThresholds = new List<(GearSetThresholdDefinition Threshold, int Index)>();
            if (setDef.Thresholds != null)
            {
                for (int index = 0; index < setDef.Thresholds.Count; index++)
                {
                    GearSetThresholdDefinition threshold = setDef.Thresholds[index];
                    if (threshold != null)
                        indexedThresholds.Add((threshold, index));
                }
            }
            indexedThresholds.Sort(
                (left, right) =>
                {
                    int byCount = left.Threshold.RequiredPieceCount.CompareTo(
                        right.Threshold.RequiredPieceCount
                    );
                    return byCount != 0 ? byCount : left.Index.CompareTo(right.Index);
                }
            );

            var thresholds = new List<WarehouseGearSetThresholdSnapshot>(indexedThresholds.Count);
            foreach ((GearSetThresholdDefinition threshold, _) in indexedThresholds)
            {
                var mandatoryNames = new List<string>();
                if (threshold.MandatoryMemberItemIds != null)
                {
                    foreach (StringName rawMandatoryId in threshold.MandatoryMemberItemIds)
                    {
                        StringName mandatoryId = ProgressionDataUtils.to_string_name(rawMandatoryId);
                        if (mandatoryId == "")
                            continue;
                        mandatoryNames.Add(
                            ResolveItemDisplayName(
                                mandatoryId,
                                ResolveItemDefinition(mandatoryId, itemDefs)
                            )
                        );
                    }
                }

                IReadOnlyList<string> modifierLabels = BuildAttributeModifierLabels(
                    threshold.AttributeModifiers
                );

                var grantedTraitDescriptions = new List<string>();
                var seenTraitDescriptions = new HashSet<string>(StringComparer.Ordinal);
                if (threshold.GrantedTraitIds != null && traitDefs != null)
                {
                    foreach (StringName rawTraitId in threshold.GrantedTraitIds)
                    {
                        StringName traitId = ProgressionDataUtils.to_string_name(rawTraitId);
                        if (
                            traitId == ""
                            || !traitDefs.TryGetValue(traitId, out TraitDefinition traitDef)
                            || traitDef == null
                        )
                        {
                            continue;
                        }
                        string desc = (traitDef.Description ?? "").Trim();
                        string name = (traitDef.DisplayName ?? "").Trim();
                        string text = desc.Length > 0 ? desc : name;
                        if (text.Length > 0 && seenTraitDescriptions.Add(text))
                            grantedTraitDescriptions.Add(text);
                    }
                }

                StringName thresholdId = ProgressionDataUtils.to_string_name(threshold.ThresholdId);
                string thresholdDisplayName = !string.IsNullOrWhiteSpace(threshold.DisplayName)
                    ? threshold.DisplayName.Trim()
                    : thresholdId.ToString();

                thresholds.Add(
                    new WarehouseGearSetThresholdSnapshot(
                        thresholdId,
                        threshold.RequiredPieceCount,
                        thresholdDisplayName,
                        (threshold.Description ?? "").Trim(),
                        mandatoryNames.Count == 0
                            ? Array.Empty<string>()
                            : Array.AsReadOnly(mandatoryNames.ToArray()),
                        modifierLabels,
                        grantedTraitDescriptions.Count == 0
                            ? Array.Empty<string>()
                            : Array.AsReadOnly(grantedTraitDescriptions.ToArray())
                    )
                );
            }

            StringName gearSetId = ProgressionDataUtils.to_string_name(setDef.GearSetId);
            string setDisplayName = !string.IsNullOrWhiteSpace(setDef.DisplayName)
                ? setDef.DisplayName.Trim()
                : gearSetId.ToString();

            snapshots.Add(
                new WarehouseGearSetSnapshot
                {
                    GearSetId = gearSetId,
                    DisplayName = setDisplayName,
                    Description = (setDef.Description ?? "").Trim(),
                    TotalPieceCount = setDef.MemberItemIds.Count,
                    OwnedInWarehousePieceCount = ownedDistinctMemberIds.Count,
                    Members = members.Count == 0
                        ? Array.Empty<WarehouseGearSetMemberSnapshot>()
                        : Array.AsReadOnly(members.ToArray()),
                    Thresholds = thresholds.Count == 0
                        ? Array.Empty<WarehouseGearSetThresholdSnapshot>()
                        : Array.AsReadOnly(thresholds.ToArray()),
                }
            );
        }

        return Array.AsReadOnly(snapshots.ToArray());
    }

    private static string GetWeaponPropertyLabel(StringName property)
    {
        StringName normalized = ProgressionDataUtils.to_string_name(property);
        if (normalized == WeaponPropertyFinesse)
            return "灵巧";
        if (normalized == WeaponPropertyLight)
            return "轻型";
        if (normalized == WeaponPropertyReach)
            return "触及";
        if (normalized == WeaponPropertyThrown)
            return "投掷";
        if (normalized == WeaponPropertyTwoHanded)
            return "双手";
        if (normalized == WeaponPropertyVersatile)
            return "多用";
        return "";
    }

    private static ItemDefinition ResolveItemDefinition(
        StringName itemId,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs
    )
    {
        return itemId != ""
            && itemDefs != null
            && itemDefs.TryGetValue(itemId, out ItemDefinition itemDef)
            ? itemDef
            : null;
    }

    private static string ResolveItemDisplayName(StringName itemId, ItemDefinition itemDef)
    {
        if (itemDef != null && !string.IsNullOrWhiteSpace(itemDef.DisplayName))
            return itemDef.DisplayName.Trim();
        return itemId.ToString();
    }

    private static string ResolvePrimarySlotLabel(ItemDefinition itemDef)
    {
        if (itemDef == null)
            return "";
        List<StringName> slotIds = itemDef.GetEquipmentSlotIdsTyped();
        return slotIds.Count > 0 ? EquipmentRules.GetSlotLabel(slotIds[0]) : "";
    }
}
