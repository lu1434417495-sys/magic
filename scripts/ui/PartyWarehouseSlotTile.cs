using System;
using Godot;

public partial class PartyWarehouseSlotTile : ItemSlotTile
{
    new internal event Action<PartyWarehouseSlotTile, int> SlotHovered;
    new internal event Action<PartyWarehouseSlotTile, int> SlotUnhovered;

    internal WarehouseInventoryEntrySnapshot Entry { get; private set; }

    internal static PartyWarehouseSlotTile CreateEmpty()
    {
        var tile = new PartyWarehouseSlotTile();
        tile.Entry = null;
        tile.InitializeEmptyTile();
        tile.Name = "WarehouseSlotEmpty";
        return tile;
    }

    internal static PartyWarehouseSlotTile CreateOccupied(
        int entryIndex,
        WarehouseInventoryEntrySnapshot entry,
        Texture2D iconTexture,
        bool isSelected
    )
    {
        var tile = new PartyWarehouseSlotTile();
        tile.Entry = entry;
        bool isEquipment = entry != null && IsEquipmentEntry(entry);
        bool isSkillBook = entry != null && IsSkillBookEntry(entry);
        bool isWorldUnique = entry != null && entry.IsWorldUnique;
        int quantity = entry?.Quantity ?? 0;
        bool showQuantity = entry != null && (entry.IsStackable || quantity > 1);
        ItemSlotBadgeData? topLeftBadge = isWorldUnique
            ? CreateGoldBadge("唯")
            : isSkillBook
                ? CreateSkillBookBadge()
                : null;
        tile.InitializeOccupiedTile(
            new ItemSlotVisualData
            {
                EntryIndex = entryIndex,
                DisplayName = entry?.DisplayName ?? "",
                IconTexture = iconTexture,
                Rarity = entry?.Rarity ?? 0,
                IsEquipment = isEquipment,
                IsSkillBook = isSkillBook,
                ItemCategory = entry?.ItemCategory ?? "",
                Quantity = quantity,
                ShowQuantity = showQuantity,
                ShowDurabilityStrip = entry != null && entry.HasEquipmentInstance,
                IsWorldUnique = isWorldUnique,
                TopLeftBadge = topLeftBadge,
            },
            isSelected
        );
        tile.Name = $"WarehouseSlot_{entryIndex}";
        return tile;
    }

    internal static Color GetEntryAccentColor(WarehouseInventoryEntrySnapshot entry)
    {
        if (entry == null)
            return GetRarityAccentColor(0, false, false);

        return GetRarityAccentColor(
            entry.Rarity,
            IsEquipmentEntry(entry),
            IsSkillBookEntry(entry),
            entry.IsWorldUnique
        );
    }

    internal static string GetCategoryDisplayName(WarehouseInventoryEntrySnapshot entry)
    {
        if (entry == null)
            return "物品";

        return GetCategoryDisplayName(
            IsEquipmentEntry(entry),
            IsSkillBookEntry(entry),
            entry.ItemCategory
        );
    }

    public override void _ExitTree()
    {
        if (IsQueuedForDeletion())
        {
            SlotHovered = null;
            SlotUnhovered = null;
            Entry = null;
        }
        base._ExitTree();
    }

    protected override void NotifySlotHovered()
    {
        base.NotifySlotHovered();
        SlotHovered?.Invoke(this, EntryIndex);
    }

    protected override void NotifySlotUnhovered()
    {
        base.NotifySlotUnhovered();
        SlotUnhovered?.Invoke(this, EntryIndex);
    }

    private static bool IsEquipmentEntry(WarehouseInventoryEntrySnapshot entry) =>
        entry.HasEquipmentInstance || entry.ItemCategory == (StringName)"equipment";

    private static bool IsSkillBookEntry(WarehouseInventoryEntrySnapshot entry) =>
        entry.IsSkillBook || entry.ItemCategory == (StringName)"skill_book";
}
