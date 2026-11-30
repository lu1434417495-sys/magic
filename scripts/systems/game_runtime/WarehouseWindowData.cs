using System;
using System.Collections.Generic;
using PlainDictionary = System.Collections.Generic.Dictionary<string, object>;
using PlainList = System.Collections.Generic.List<object>;

// Detached window input for PartyWarehouseWindow. Presentation text lives here instead of
// inside WarehouseWindowSnapshot so the warehouse domain snapshot stays free of UI copy.
internal sealed record WarehouseWindowData(
    string Title,
    string Meta,
    string SummaryText,
    string StatusText,
    WarehouseWindowSnapshot Snapshot
)
{
    internal static WarehouseWindowData Empty { get; } =
        new("共享仓库", "", "", "", WarehouseWindowSnapshot.Empty);

    // The plain snapshot is the stable headless surface; it is projected one way from this
    // typed owner and must never be parsed back into window state.
    internal IReadOnlyDictionary<string, object> BuildSnapshotPlain()
    {
        if (Snapshot == null || !Snapshot.Available)
            return new PlainDictionary(StringComparer.Ordinal);

        var entries = new PlainList();
        foreach (WarehouseInventoryEntrySnapshot entry in Snapshot.Entries)
            entries.Add(BuildEntrySnapshotPlain(entry));

        var targetMembers = new PlainList();
        foreach (WarehouseTargetMemberSnapshot member in Snapshot.TargetMembers)
        {
            targetMembers.Add(
                new PlainDictionary(StringComparer.Ordinal)
                {
                    ["member_id"] = member.MemberId.ToString(),
                    ["display_name"] = member.DisplayName,
                    ["roster_role"] = member.RosterRole,
                }
            );
        }

        return new PlainDictionary(StringComparer.Ordinal)
        {
            ["title"] = Title,
            ["meta"] = Meta,
            ["summary_text"] = SummaryText,
            ["status_text"] = StatusText,
            ["target_members"] = targetMembers,
            ["default_target_member_id"] = Snapshot.DefaultTargetMemberId.ToString(),
            ["entries"] = entries,
        };
    }

    private static IReadOnlyDictionary<string, object> BuildEntrySnapshotPlain(
        WarehouseInventoryEntrySnapshot entry
    )
    {
        if (entry == null)
            return new PlainDictionary(StringComparer.Ordinal);
        var result = new PlainDictionary(StringComparer.Ordinal)
        {
            ["item_id"] = entry.ItemId.ToString(),
            ["display_name"] = entry.DisplayName,
            ["description"] = entry.Description,
            ["icon"] = entry.Icon,
            ["quantity"] = entry.Quantity,
            ["total_quantity"] = entry.TotalQuantity,
            ["is_stackable"] = entry.IsStackable,
            ["stack_limit"] = entry.StackLimit,
            ["item_category"] = entry.ItemCategory.ToString(),
            ["is_skill_book"] = entry.IsSkillBook,
            ["granted_skill_id"] = entry.GrantedSkillId.ToString(),
            ["granted_skill_name"] = entry.GrantedSkillName,
            ["is_practice_affix_scroll"] = entry.IsPracticeAffixScroll,
            ["granted_practice_affix_id"] = entry.GrantedPracticeAffixId.ToString(),
            ["storage_mode"] = entry.StorageMode.ToString(),
            ["is_world_unique"] = entry.IsWorldUnique,
        };
        if (entry.HasEquipmentInstance)
        {
            result["instance_id"] = entry.InstanceId.ToString();
            result["rarity"] = entry.Rarity;
            result["current_durability"] = entry.CurrentDurability;
        }
        if (entry.GearSets != null && entry.GearSets.Count > 0)
        {
            var gearSets = new PlainList(entry.GearSets.Count);
            foreach (WarehouseGearSetSnapshot gearSet in entry.GearSets)
            {
                if (gearSet == null)
                    continue;
                gearSets.Add(BuildGearSetSnapshotPlain(gearSet));
            }
            if (gearSets.Count > 0)
                result["gear_sets"] = gearSets;
        }
        return result;
    }

    private static IReadOnlyDictionary<string, object> BuildGearSetSnapshotPlain(
        WarehouseGearSetSnapshot gearSet
    )
    {
        var members = new PlainList();
        if (gearSet.Members != null)
        {
            foreach (WarehouseGearSetMemberSnapshot member in gearSet.Members)
            {
                if (member == null)
                    continue;
                members.Add(
                    new PlainDictionary(StringComparer.Ordinal)
                    {
                        ["item_id"] = member.ItemId?.ToString() ?? "",
                        ["display_name"] = member.DisplayName ?? "",
                        ["slot_label"] = member.SlotLabel ?? "",
                        ["is_current_item"] = member.IsCurrentItem,
                        ["is_owned_in_warehouse"] = member.IsOwnedInWarehouse,
                    }
                );
            }
        }

        var thresholds = new PlainList();
        if (gearSet.Thresholds != null)
        {
            foreach (WarehouseGearSetThresholdSnapshot threshold in gearSet.Thresholds)
            {
                if (threshold == null)
                    continue;
                thresholds.Add(
                    new PlainDictionary(StringComparer.Ordinal)
                    {
                        ["threshold_id"] = threshold.ThresholdId?.ToString() ?? "",
                        ["required_piece_count"] = threshold.RequiredPieceCount,
                        ["display_name"] = threshold.DisplayName ?? "",
                        ["description"] = threshold.Description ?? "",
                        ["mandatory_member_display_names"] = ToPlainStringList(
                            threshold.MandatoryMemberDisplayNames
                        ),
                        ["attribute_modifier_labels"] = ToPlainStringList(
                            threshold.AttributeModifierLabels
                        ),
                        ["granted_trait_descriptions"] = ToPlainStringList(
                            threshold.GrantedTraitDescriptions
                        ),
                    }
                );
            }
        }

        return new PlainDictionary(StringComparer.Ordinal)
        {
            ["gear_set_id"] = gearSet.GearSetId?.ToString() ?? "",
            ["display_name"] = gearSet.DisplayName ?? "",
            ["description"] = gearSet.Description ?? "",
            ["total_piece_count"] = gearSet.TotalPieceCount,
            ["owned_in_warehouse_piece_count"] = gearSet.OwnedInWarehousePieceCount,
            ["members"] = members,
            ["thresholds"] = thresholds,
        };
    }

    private static PlainList ToPlainStringList(IReadOnlyList<string> values)
    {
        var result = new PlainList();
        if (values == null)
            return result;
        foreach (string value in values)
            result.Add(value ?? "");
        return result;
    }
}
