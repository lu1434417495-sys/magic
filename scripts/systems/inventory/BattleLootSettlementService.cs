using System;
using System.Collections.Generic;
using Godot;

// 战后战利品结算窗口中要丢弃的一条共享仓库物品：装备按实例丢弃；堆叠物品丢弃该物品的全部数量，
// 与仓库窗口的“丢弃此装备”/“全部丢弃”语义一致。
internal readonly struct BattleLootDiscardRef
{
    internal BattleLootDiscardRef(StringName itemId, StringName instanceId)
    {
        ItemId = ProgressionDataUtils.to_string_name(itemId);
        InstanceId = ProgressionDataUtils.to_string_name(instanceId);
    }

    internal StringName ItemId { get; }
    internal StringName InstanceId { get; }
    internal bool IsEquipmentInstance => InstanceId != "";
}

internal sealed class BattleLootSettlementOutcome
{
    private BattleLootSettlementOutcome(
        bool ok,
        string errorCode,
        int usedSlotsAfter,
        int capacity,
        IReadOnlyList<PendingBattleLootEntryState> takenEntries,
        IReadOnlyList<PendingBattleLootEntryState> leftEntries,
        int discardedCount,
        IReadOnlyList<EquipmentInstanceState> discardedEquipmentInstances
    )
    {
        Ok = ok;
        ErrorCode = errorCode ?? "";
        UsedSlotsAfter = usedSlotsAfter;
        Capacity = capacity;
        TakenEntries = takenEntries ?? Array.Empty<PendingBattleLootEntryState>();
        LeftEntries = leftEntries ?? Array.Empty<PendingBattleLootEntryState>();
        DiscardedCount = discardedCount;
        DiscardedEquipmentInstances =
            discardedEquipmentInstances ?? Array.Empty<EquipmentInstanceState>();
    }

    internal bool Ok { get; }
    internal string ErrorCode { get; }
    internal int UsedSlotsAfter { get; }
    internal int Capacity { get; }
    internal bool Fits => Ok && UsedSlotsAfter <= Capacity;
    internal IReadOnlyList<PendingBattleLootEntryState> TakenEntries { get; }
    internal IReadOnlyList<PendingBattleLootEntryState> LeftEntries { get; }
    internal int DiscardedCount { get; }
    internal IReadOnlyList<EquipmentInstanceState> DiscardedEquipmentInstances { get; }

    internal static BattleLootSettlementOutcome Failure(string errorCode, int capacity = 0) =>
        new(false, errorCode, 0, capacity, null, null, 0, null);

    internal static BattleLootSettlementOutcome Success(
        int usedSlotsAfter,
        int capacity,
        IReadOnlyList<PendingBattleLootEntryState> takenEntries,
        IReadOnlyList<PendingBattleLootEntryState> leftEntries,
        int discardedCount,
        IReadOnlyList<EquipmentInstanceState> discardedEquipmentInstances = null
    ) => new(
        true,
        "",
        usedSlotsAfter,
        capacity,
        takenEntries,
        leftEntries,
        discardedCount,
        discardedEquipmentInstances
    );
}

// 战后结算的纯规则：丢弃→按待领取顺序入库，堆叠/装备的占格、合并与唯一装备规则全部复用 PartyWarehouseService。
// 预览在不受容量限制的副本上模拟，得到确认后的精确占用；正式应用要求预览不超容，失败时由调用方恢复事务快照。
internal static class BattleLootSettlementService
{
    internal const string ErrorUnknownEntry = "battle_loot_unknown_entry";
    internal const string ErrorDiscardMissing = "battle_loot_discard_missing";
    internal const string ErrorDiscardUniqueProtected = "battle_loot_discard_unique_protected";
    internal const string ErrorCapacityExceeded = "battle_loot_capacity_exceeded";
    internal const string ErrorWarehouseRejected = "battle_loot_warehouse_rejected";
    internal const string ErrorNoPendingLoot = "battle_loot_not_pending";

    internal static BattleLootSettlementOutcome Preview(
        PartyState partyState,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        PendingBattleLootState pending,
        IReadOnlyCollection<StringName> takeEntryIds,
        IReadOnlyList<BattleLootDiscardRef> discards,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions = null
    )
    {
        if (partyState == null || pending == null)
            return BattleLootSettlementOutcome.Failure(ErrorNoPendingLoot);
        int capacity = MeasureCapacity(partyState, itemDefinitions);
        using var simulation = new PartyWarehouseService();
        simulation.SetupUnboundedStaging(itemDefinitions, null, null, partyState.warehouse_state);
        BattleLootSettlementOutcome applied = ApplyTo(
            simulation,
            pending,
            takeEntryIds,
            discards,
            capacity,
            gearSetDefinitions
        );
        if (!applied.Ok)
            return applied;
        return BattleLootSettlementOutcome.Success(
            simulation.GetUsedSlots(),
            capacity,
            applied.TakenEntries,
            applied.LeftEntries,
            applied.DiscardedCount,
            applied.DiscardedEquipmentInstances
        );
    }

    // 按待领取顺序贪心：每一条在已选基础上仍放得下就选中，否则跳过、继续尝试后面的条目，
    // 与旧的“按掉落顺序入库、放不下的放弃”结果一致。
    internal static IReadOnlyList<StringName> BuildDefaultSelection(
        PartyState partyState,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        PendingBattleLootState pending
    )
    {
        var selected = new List<StringName>();
        if (partyState == null || pending == null)
            return selected;
        foreach (PendingBattleLootEntryState entry in pending.Entries)
        {
            var candidate = new List<StringName>(selected) { entry.EntryId };
            BattleLootSettlementOutcome preview = Preview(
                partyState,
                itemDefinitions,
                pending,
                candidate,
                Array.Empty<BattleLootDiscardRef>()
            );
            if (preview.Fits)
                selected.Add(entry.EntryId);
        }
        return selected;
    }

    // 在正式仓库服务上应用；调用方须先确认预览不超容，并持有失败时的事务快照。
    internal static BattleLootSettlementOutcome Apply(
        PartyWarehouseService warehouse,
        PendingBattleLootState pending,
        IReadOnlyCollection<StringName> takeEntryIds,
        IReadOnlyList<BattleLootDiscardRef> discards,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions = null
    )
    {
        if (warehouse == null || pending == null)
            return BattleLootSettlementOutcome.Failure(ErrorNoPendingLoot);
        int capacity = warehouse.GetTotalCapacity();
        BattleLootSettlementOutcome applied = ApplyTo(
            warehouse,
            pending,
            takeEntryIds,
            discards,
            capacity,
            gearSetDefinitions
        );
        if (!applied.Ok)
            return applied;
        int usedAfter = warehouse.GetUsedSlots();
        if (usedAfter > capacity)
            return BattleLootSettlementOutcome.Failure(ErrorCapacityExceeded, capacity);
        return BattleLootSettlementOutcome.Success(
            usedAfter,
            capacity,
            applied.TakenEntries,
            applied.LeftEntries,
            applied.DiscardedCount,
            applied.DiscardedEquipmentInstances
        );
    }

    private static BattleLootSettlementOutcome ApplyTo(
        PartyWarehouseService warehouse,
        PendingBattleLootState pending,
        IReadOnlyCollection<StringName> takeEntryIds,
        IReadOnlyList<BattleLootDiscardRef> discards,
        int capacity,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions
    )
    {
        var takeSet = new HashSet<StringName>();
        foreach (StringName rawId in takeEntryIds ?? Array.Empty<StringName>())
        {
            StringName entryId = ProgressionDataUtils.to_string_name(rawId);
            if (pending.FindEntry(entryId) == null)
                return BattleLootSettlementOutcome.Failure(ErrorUnknownEntry, capacity);
            takeSet.Add(entryId);
        }

        int discardedCount = 0;
        var discardedEquipmentInstances = new List<EquipmentInstanceState>();
        foreach (BattleLootDiscardRef discard in discards ?? Array.Empty<BattleLootDiscardRef>())
        {
            if (discard.IsEquipmentInstance)
            {
                ItemDefinition itemDefinition = warehouse.GetItemDef(discard.ItemId);
                if (
                    WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(itemDefinition)
                    && gearSetDefinitions != null
                    && !WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(
                        discard.ItemId,
                        gearSetDefinitions
                    )
                )
                {
                    return BattleLootSettlementOutcome.Failure(ErrorDiscardUniqueProtected, capacity);
                }
                EquipmentInstanceState existingInstance = warehouse.GetEquipmentInstanceById(
                    discard.InstanceId,
                    discard.ItemId
                );
                int removed = warehouse.RemoveEquipmentInstanceTyped(
                    discard.ItemId,
                    discard.InstanceId
                ).RemovedQuantity;
                if (removed <= 0)
                    return BattleLootSettlementOutcome.Failure(ErrorDiscardMissing, capacity);
                if (existingInstance != null)
                    discardedEquipmentInstances.Add(existingInstance);
            }
            else
            {
                int removed = RemoveAllStacks(warehouse, discard.ItemId);
                if (removed <= 0)
                    return BattleLootSettlementOutcome.Failure(ErrorDiscardMissing, capacity);
            }
            discardedCount++;
        }

        var taken = new List<PendingBattleLootEntryState>();
        var left = new List<PendingBattleLootEntryState>();
        foreach (PendingBattleLootEntryState entry in pending.Entries)
        {
            if (!takeSet.Contains(entry.EntryId))
            {
                left.Add(entry);
                continue;
            }
            bool added = entry.IsEquipmentInstance
                ? warehouse.AddEquipmentInstanceTyped(entry.DuplicateEquipmentInstance()).AddedQuantity == 1
                : warehouse.AddItemTyped(entry.ItemId, entry.Quantity).RemainingQuantity == 0;
            if (!added)
                return BattleLootSettlementOutcome.Failure(ErrorWarehouseRejected, capacity);
            taken.Add(entry);
        }
        return BattleLootSettlementOutcome.Success(
            0,
            capacity,
            taken,
            left,
            discardedCount,
            discardedEquipmentInstances.Count > 0
                ? discardedEquipmentInstances.AsReadOnly()
                : Array.Empty<EquipmentInstanceState>()
        );
    }

    private static int RemoveAllStacks(PartyWarehouseService warehouse, StringName itemId)
    {
        ItemDefinition itemDefinition = warehouse.GetItemDef(itemId);
        if (itemDefinition == null || itemDefinition.IsEquipment())
            return 0;
        int quantity = warehouse.CountItem(itemId);
        return quantity > 0 ? warehouse.RemoveItemTyped(itemId, quantity).RemovedQuantity : 0;
    }

    private static int MeasureCapacity(
        PartyState partyState,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        using var capacityService = new PartyWarehouseService();
        capacityService.Setup(partyState, itemDefinitions);
        return capacityService.GetTotalCapacity();
    }
}
