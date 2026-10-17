using System;
using System.Collections.Generic;
using Godot;

// Partial slice of GameRuntimeFacade — 战后战利品结算：暂存掉落与阵亡回收整理为待领取批次，
// 结算窗口预览、默认选择与确认事务。规则在 BattleLootSettlementService，本文件只做编排。
public sealed partial class GameRuntimeFacade
{
    private const string BattleLootOriginLabel = "战斗掉落";

    // 胜利一律生成批次（即使为空也要弹窗总览）；非胜利只在有阵亡回收时生成。返回空串表示成功。
    internal string StagePendingBattleLoot(
        string battleName,
        BattleOutcomeKind outcome,
        IReadOnlyList<BattleDeathCommitResult> deathCommitResults
    )
    {
        WarehouseState staged = TakeStagedBattleLoot();
        var entries = new List<PendingBattleLootEntryState>();
        int stackOrdinal = 0;
        foreach (WarehouseStackState stack in staged.GetNonEmptyStacksTyped())
        {
            stackOrdinal++;
            entries.Add(
                PendingBattleLootEntryState.CreateStack(
                    $"loot_stack_{stackOrdinal:D2}",
                    PendingBattleLootOriginKind.BattleLoot,
                    "",
                    BattleLootOriginLabel,
                    stack.item_id,
                    stack.quantity
                )
            );
        }
        foreach (EquipmentInstanceState instance in staged.GetNonEmptyEquipmentInstancesTyped())
        {
            entries.Add(
                PendingBattleLootEntryState.CreateEquipment(
                    $"loot_{instance.instance_id}",
                    PendingBattleLootOriginKind.BattleLoot,
                    "",
                    BattleLootOriginLabel,
                    instance
                )
            );
        }
        foreach (
            BattleDeathCommitResult deathResult in deathCommitResults
                ?? Array.Empty<BattleDeathCommitResult>()
        )
        {
            if (deathResult == null || deathResult.SalvagedInstances.Count == 0)
                continue;
            string memberLabel = GetMemberDisplayNameInternal(deathResult.MemberId);
            if (string.IsNullOrEmpty(memberLabel))
                memberLabel = deathResult.MemberId.ToString();
            foreach (EquipmentInstanceState instance in deathResult.SalvagedInstances)
            {
                entries.Add(
                    PendingBattleLootEntryState.CreateEquipment(
                        $"salvage_{instance.instance_id}",
                        PendingBattleLootOriginKind.DeathSalvage,
                        deathResult.MemberId,
                        $"阵亡队员 {memberLabel} 的遗物",
                        instance
                    )
                );
            }
        }
        if (entries.Contains(null))
            return "pending_battle_loot_invalid_entry";
        if (outcome != BattleOutcomeKind.PlayerSuccess && entries.Count == 0)
            return "";
        if (_party_state == null)
            return "pending_battle_loot_missing_party";
        if (_party_state.HasPendingBattleLoot)
            return "pending_battle_loot_already_present";
        PendingBattleLootState pending = PendingBattleLootState.Create(battleName, entries);
        if (pending == null)
            return "pending_battle_loot_invalid_batch";
        _party_state.SetPendingBattleLoot(pending);
        return "";
    }

    internal bool HasPendingBattleLoot() => _party_state?.HasPendingBattleLoot ?? false;

    BattleLootSettlementWindowData IGameRuntimeSnapshotSource.GetBattleLootSettlementWindowDataTyped() =>
        GetBattleLootSettlementWindowDataTyped();

    internal BattleLootSettlementWindowData GetBattleLootSettlementWindowDataTyped()
    {
        PendingBattleLootState pending = _party_state?.PendingBattleLoot;
        if (pending == null || _party_warehouse_service == null)
            return BattleLootSettlementWindowData.Empty;
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = GetBattleLootItemDefinitions();
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs =
            GetContentCatalogTyped()?.GetTraitDefsTyped()
            ?? new Dictionary<StringName, TraitDefinition>();

        var pendingEntries = new List<BattleLootSettlementEntrySnapshot>();
        foreach (PendingBattleLootEntryState entry in pending.Entries)
        {
            itemDefs.TryGetValue(entry.ItemId, out ItemDefinition itemDef);
            EquipmentInstanceState instance = entry.DuplicateEquipmentInstance();
            pendingEntries.Add(
                new BattleLootSettlementEntrySnapshot
                {
                    EntryId = entry.EntryId,
                    ItemId = entry.ItemId,
                    DisplayName = GetItemDisplayName(entry.ItemId),
                    Description = BuildBattleLootItemDescription(itemDef, instance, traitDefs),
                    Icon = itemDef?.IconAssetId ?? "",
                    Quantity = entry.Quantity,
                    IsEquipment = entry.IsEquipmentInstance,
                    InstanceId = entry.EquipmentInstanceId,
                    Rarity = instance?.rarity ?? 0,
                    CurrentDurability = instance?.current_durability ?? 0,
                    OriginLabel = entry.OriginLabel,
                    IsDeathSalvage = entry.OriginKind == PendingBattleLootOriginKind.DeathSalvage,
                    IsWorldUnique = IsRegisteredUniqueEquipmentMember(entry.ItemId),
                }
            );
        }

        var warehouseEntries = new List<BattleLootWarehouseEntrySnapshot>();
        var stackRows = new Dictionary<StringName, int>();
        foreach (WarehouseInventoryEntry entry in _party_warehouse_service.GetInventoryEntriesTyped())
        {
            if (!entry.HasEquipmentInstance && stackRows.TryGetValue(entry.ItemId, out _))
                continue;
            if (!entry.HasEquipmentInstance)
                stackRows[entry.ItemId] = warehouseEntries.Count;
            EquipmentInstanceState instance = entry.HasEquipmentInstance
                ? _party_warehouse_service.GetEquipmentInstanceById(entry.InstanceId, entry.ItemId)
                : null;
            warehouseEntries.Add(
                new BattleLootWarehouseEntrySnapshot
                {
                    ItemId = entry.ItemId,
                    InstanceId = entry.HasEquipmentInstance ? entry.InstanceId : new StringName(""),
                    DisplayName = entry.DisplayName,
                    Description = BuildBattleLootItemDescription(entry.ItemDefinition, instance, traitDefs),
                    Icon = entry.Icon,
                    Quantity = entry.HasEquipmentInstance ? 1 : entry.TotalQuantity,
                    IsEquipment = entry.HasEquipmentInstance,
                    Rarity = entry.Rarity,
                    CurrentDurability = entry.CurrentDurability,
                }
            );
        }

        return new BattleLootSettlementWindowData(
            true,
            pending.BattleLabel,
            pendingEntries,
            warehouseEntries,
            BattleLootSettlementService.BuildDefaultSelection(_party_state, itemDefs, pending),
            _party_warehouse_service.GetTotalCapacity(),
            _party_warehouse_service.GetUsedSlots()
        );
    }

    internal BattleLootSettlementPreviewSnapshot PreviewBattleLootSettlementTyped(
        IReadOnlyCollection<StringName> takeEntryIds,
        IReadOnlyList<BattleLootDiscardRef> discards
    )
    {
        BattleLootSettlementOutcome preview = BattleLootSettlementService.Preview(
            _party_state,
            GetBattleLootItemDefinitions(),
            _party_state?.PendingBattleLoot,
            takeEntryIds,
            discards
        );
        return new BattleLootSettlementPreviewSnapshot
        {
            Ok = preview.Ok,
            Fits = preview.Fits,
            UsedSlotsAfter = preview.UsedSlotsAfter,
            Capacity = preview.Capacity,
            Message = BuildBattleLootPreviewMessage(preview),
        };
    }

    internal RuntimeCommandResult CommandConfirmBattleLootDefaultTyped()
    {
        PendingBattleLootState pending = _party_state?.PendingBattleLoot;
        if (pending == null)
            return BuildCommandErrorResult("当前没有待结算的战利品。", RuntimeCommandCode.InvalidState);
        return CommandConfirmBattleLootTyped(
            BattleLootSettlementService.BuildDefaultSelection(
                _party_state,
                GetBattleLootItemDefinitions(),
                pending
            ),
            Array.Empty<BattleLootDiscardRef>()
        );
    }

    internal RuntimeCommandResult CommandConfirmBattleLootTyped(
        IReadOnlyCollection<StringName> takeEntryIds,
        IReadOnlyList<BattleLootDiscardRef> discards
    )
    {
        PendingBattleLootState pending = _party_state?.PendingBattleLoot;
        if (pending == null || _party_warehouse_service == null)
            return BuildCommandErrorResult("当前没有待结算的战利品。", RuntimeCommandCode.InvalidState);
        if (IsBattleActive())
            return BuildCommandErrorResult("战斗进行中不能结算战利品。", RuntimeCommandCode.InvalidState);

        BattleLootSettlementOutcome preview = BattleLootSettlementService.Preview(
            _party_state,
            GetBattleLootItemDefinitions(),
            pending,
            takeEntryIds,
            discards
        );
        if (!preview.Fits)
            return BuildCommandErrorResult(BuildBattleLootPreviewMessage(preview), RuntimeCommandCode.InvalidState);

        RuntimeTransaction transaction = new RuntimeTransaction()
            .MarkPartyChanged()
            .MarkWorldChanged();
        RuntimeTransactionRollbackState rollbackState =
            RuntimeTransactionRollbackState.Capture(this, transaction);
        BattleLootSettlementOutcome outcome = BattleLootSettlementService.Apply(
            _party_warehouse_service,
            pending,
            takeEntryIds,
            discards
        );
        if (!outcome.Ok)
        {
            transaction.Rollback(this, rollbackState);
            SyncPartyStateServices();
            return BuildCommandErrorResult(BuildBattleLootPreviewMessage(outcome), RuntimeCommandCode.InvalidState);
        }
        // 未拿取的世界唯一原实例与随机掉落 overflow 一致退回隐藏储备池，其余直接放弃。
        foreach (PendingBattleLootEntryState left in outcome.LeftEntries)
        {
            if (left.IsEquipmentInstance)
                ((IGameRuntimeBattleLootCommitPort)this).TryReturnUniqueWorldEquipmentLoot(
                    left.DuplicateEquipmentInstance()
                );
        }
        _party_state.ClearPendingBattleLoot();

        RuntimeCommitResult commitResult = CommitRuntimeTransaction(
            transaction,
            "battle_loot_settlement"
        );
        if (!commitResult.Ok)
        {
            transaction.Rollback(this, rollbackState);
            SyncPartyStateServices();
            return BuildCommandErrorResult(
                "战利品结算保存失败，已回滚，可重新确认。",
                RuntimeCommandCode.PersistenceFailure
            );
        }

        SetRuntimeActiveModalKind(RuntimeModalKind.None);
        UpdateStatusInternal(
            $"战利品结算完成：带走 {outcome.TakenEntries.Count} 项，放弃 {outcome.LeftEntries.Count} 项，"
                + $"丢弃仓库物品 {outcome.DiscardedCount} 项。"
        );
        PresentPendingRewardIfReady();
        return BuildCommandOkResult();
    }

    private IReadOnlyDictionary<StringName, ItemDefinition> GetBattleLootItemDefinitions() =>
        GetContentCatalogTyped()?.GetItemDefsTyped()
        ?? new Dictionary<StringName, ItemDefinition>();

    private static string BuildBattleLootItemDescription(
        ItemDefinition itemDefinition,
        EquipmentInstanceState instance,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs
    )
    {
        string description = ItemTraitDetailText.Compose(
            itemDefinition?.Description ?? "",
            itemDefinition,
            traitDefs
        );
        if (instance == null || instance.trait_instances == null || instance.trait_instances.Count == 0)
            return description;
        var rolled = new List<string>();
        foreach (TraitInstanceState trait in instance.trait_instances)
        {
            if (trait == null)
                continue;
            rolled.Add(
                traitDefs.TryGetValue(trait.trait_id, out TraitDefinition traitDef)
                    && !string.IsNullOrEmpty(traitDef.DisplayName)
                    ? traitDef.DisplayName
                    : trait.trait_id.ToString()
            );
        }
        if (rolled.Count == 0)
            return description;
        string rolledLine = $"随机词条：{string.Join("、", rolled)}";
        return string.IsNullOrEmpty(description) ? rolledLine : $"{description}\n\n{rolledLine}";
    }

    private static string BuildBattleLootPreviewMessage(BattleLootSettlementOutcome outcome)
    {
        if (outcome == null)
            return "战利品结算不可用。";
        if (!outcome.Ok)
        {
            return outcome.ErrorCode switch
            {
                BattleLootSettlementService.ErrorNoPendingLoot => "当前没有待结算的战利品。",
                BattleLootSettlementService.ErrorUnknownEntry => "选择中包含不存在的战利品条目。",
                BattleLootSettlementService.ErrorDiscardMissing => "要丢弃的仓库物品已不存在。",
                BattleLootSettlementService.ErrorCapacityExceeded => "共享仓库空间不足。",
                _ => "所选物品无法放入共享仓库。",
            };
        }
        if (!outcome.Fits)
            return $"共享仓库空间不足：确认后需要 {outcome.UsedSlotsAfter} 格，容量 {outcome.Capacity} 格。请少拿一些或丢弃仓库物品。";
        return $"确认后共享仓库占用 {outcome.UsedSlotsAfter}/{outcome.Capacity} 格。";
    }
}
