using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

// 战后战利品结算窗口的一条待领取物品（detached 展示事实，不暴露 definition 或 runtime state）。
internal sealed class BattleLootSettlementEntrySnapshot
{
    public StringName EntryId { get; init; } = "";
    public StringName ItemId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Description { get; init; } = "";
    public string Icon { get; init; } = "";
    public int Quantity { get; init; }
    public bool IsEquipment { get; init; }
    public StringName InstanceId { get; init; } = "";
    public int Rarity { get; init; }
    public int CurrentDurability { get; init; }
    public string OriginLabel { get; init; } = "";
    public bool IsDeathSalvage { get; init; }
    public bool IsWorldUnique { get; init; }
    public StringName ItemCategory { get; init; } = "";
    public bool IsSkillBook { get; init; } = false;
    public StringName GrantedSkillId { get; init; } = "";
    public string GrantedSkillName { get; init; } = "";
    public bool IsStackable { get; init; } = false;
    public int StackLimit { get; init; } = 1;
    public string EquipmentSlotLabel { get; init; } = "";
    public string EquipmentStatsSummary { get; init; } = "";
    public string EquipmentComparisonSummary { get; init; } = "";
}

// 共享仓库中可在结算窗口勾选丢弃的一条物品：装备按实例；堆叠物品按物品合并为一行（丢弃全部数量）。
internal sealed class BattleLootWarehouseEntrySnapshot
{
    public StringName ItemId { get; init; } = "";
    public StringName InstanceId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Description { get; init; } = "";
    public string Icon { get; init; } = "";
    public int Quantity { get; init; }
    public bool IsEquipment { get; init; }
    public int Rarity { get; init; }
    public int CurrentDurability { get; init; }
    public StringName ItemCategory { get; init; } = "";
    public bool IsSkillBook { get; init; } = false;
    public StringName GrantedSkillId { get; init; } = "";
    public string GrantedSkillName { get; init; } = "";
    public bool IsStackable { get; init; } = false;
    public int StackLimit { get; init; } = 1;
    public string EquipmentSlotLabel { get; init; } = "";
    public string EquipmentStatsSummary { get; init; } = "";
    public string EquipmentComparisonSummary { get; init; } = "";
}

internal sealed class BattleLootSettlementPreviewSnapshot
{
    public bool Ok { get; init; }
    public bool Fits { get; init; }
    public int UsedSlotsAfter { get; init; }
    public int Capacity { get; init; }
    public string Message { get; init; } = "";
}

internal sealed class BattleLootSettlementWindowData
{
    public static BattleLootSettlementWindowData Empty { get; } =
        new(false, "", Array.Empty<BattleLootSettlementEntrySnapshot>(), Array.Empty<BattleLootWarehouseEntrySnapshot>(), Array.Empty<StringName>(), 0, 0);

    public BattleLootSettlementWindowData(
        bool available,
        string battleLabel,
        IEnumerable<BattleLootSettlementEntrySnapshot> pendingEntries,
        IEnumerable<BattleLootWarehouseEntrySnapshot> warehouseEntries,
        IEnumerable<StringName> defaultTakeEntryIds,
        int capacity,
        int usedSlots
    )
    {
        Available = available;
        BattleLabel = battleLabel ?? "";
        PendingEntries = new ReadOnlyCollection<BattleLootSettlementEntrySnapshot>(
            new List<BattleLootSettlementEntrySnapshot>(pendingEntries ?? Array.Empty<BattleLootSettlementEntrySnapshot>())
        );
        WarehouseEntries = new ReadOnlyCollection<BattleLootWarehouseEntrySnapshot>(
            new List<BattleLootWarehouseEntrySnapshot>(warehouseEntries ?? Array.Empty<BattleLootWarehouseEntrySnapshot>())
        );
        DefaultTakeEntryIds = new ReadOnlyCollection<StringName>(
            new List<StringName>(defaultTakeEntryIds ?? Array.Empty<StringName>())
        );
        Capacity = capacity;
        UsedSlots = usedSlots;
    }

    public bool Available { get; }
    public string BattleLabel { get; }
    public IReadOnlyList<BattleLootSettlementEntrySnapshot> PendingEntries { get; }
    public IReadOnlyList<BattleLootWarehouseEntrySnapshot> WarehouseEntries { get; }
    public IReadOnlyList<StringName> DefaultTakeEntryIds { get; }
    public int Capacity { get; }
    public int UsedSlots { get; }
}
