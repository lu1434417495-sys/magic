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
            StringName grantedSkillId =
                itemDef != null && itemDef.GrantedSkillId != null
                    ? itemDef.GrantedSkillId
                    : (StringName)"";
            string grantedSkillName =
                grantedSkillId != (StringName)""
                    ? GetSkillDisplayName(grantedSkillId)
                    : "";
            bool isSkillBook =
                itemDef?.CategoryKind == ItemCategoryKind.SkillBook
                || grantedSkillId != (StringName)"";
            string equipmentSlotLabel = entry.IsEquipmentInstance
                ? FormatBattleLootEquipmentSlotLabel(itemDef)
                : "";
            string equipmentStatsSummary = entry.IsEquipmentInstance
                ? FormatBattleLootEquipmentStatsSummary(itemDef)
                : "";
            string equipmentComparisonSummary = entry.IsEquipmentInstance
                ? BuildBattleLootEquipmentComparisonSummary(itemDef, instance, itemDefs)
                : "";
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
                    IsWorldUnique = IsWorldUniqueEquipmentItem(entry.ItemId),
                    ItemCategory = itemDef != null ? itemDef.GetItemCategoryNormalized() : (StringName)"",
                    IsSkillBook = isSkillBook,
                    GrantedSkillId = grantedSkillId,
                    GrantedSkillName = grantedSkillName,
                    IsStackable = itemDef?.IsStackable ?? false,
                    StackLimit = itemDef?.GetEffectiveMaxStack() ?? 1,
                    EquipmentSlotLabel = equipmentSlotLabel,
                    EquipmentStatsSummary = equipmentStatsSummary,
                    EquipmentComparisonSummary = equipmentComparisonSummary,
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
            StringName grantedSkillId = entry.GrantedSkillId ?? (StringName)"";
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
                    ItemCategory = entry.ItemCategory ?? (StringName)"",
                    IsSkillBook = entry.IsSkillBook,
                    GrantedSkillId = grantedSkillId,
                    GrantedSkillName = grantedSkillId != (StringName)""
                        ? GetSkillDisplayName(grantedSkillId)
                        : "",
                    IsStackable = entry.IsStackable,
                    StackLimit = entry.StackLimit,
                    EquipmentSlotLabel = entry.HasEquipmentInstance
                        ? FormatBattleLootEquipmentSlotLabel(entry.ItemDefinition)
                        : "",
                    EquipmentStatsSummary = entry.HasEquipmentInstance
                        ? FormatBattleLootEquipmentStatsSummary(entry.ItemDefinition)
                        : "",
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
            discards,
            _content_catalog?.GetGearSetDefinitionsTyped()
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

        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions =
            _content_catalog?.GetGearSetDefinitionsTyped();
        BattleLootSettlementOutcome preview = BattleLootSettlementService.Preview(
            _party_state,
            GetBattleLootItemDefinitions(),
            pending,
            takeEntryIds,
            discards,
            gearSetDefinitions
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
            discards,
            gearSetDefinitions
        );
        if (!outcome.Ok)
        {
            transaction.Rollback(this, rollbackState);
            SyncPartyStateServices();
            return BuildCommandErrorResult(BuildBattleLootPreviewMessage(outcome), RuntimeCommandCode.InvalidState);
        }
        // 丢弃的已持有世界唯一原实例同样退回隐藏储备池；若当前世界没有池或退回失败则回滚，禁止永久销毁唯一实例。
        foreach (EquipmentInstanceState discarded in outcome.DiscardedEquipmentInstances)
        {
            if (discarded == null || !IsWorldUniqueEquipmentItem(discarded.item_id))
                continue;
            if (!((IGameRuntimeBattleLootCommitPort)this).TryReturnUniqueWorldEquipmentLoot(discarded))
            {
                transaction.Rollback(this, rollbackState);
                SyncPartyStateServices();
                return BuildCommandErrorResult(
                    "世界唯一装备无法退回储备池，本次丢弃已回滚。",
                    RuntimeCommandCode.InvalidState
                );
            }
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
                BattleLootSettlementService.ErrorDiscardUniqueProtected => "专属获取的世界唯一装备不能丢弃，可在据点商店出售并保留回购。",
                BattleLootSettlementService.ErrorCapacityExceeded => "共享仓库空间不足。",
                _ => "所选物品无法放入共享仓库。",
            };
        }
        if (!outcome.Fits)
            return $"共享仓库空间不足：确认后需要 {outcome.UsedSlotsAfter} 格，容量 {outcome.Capacity} 格。请少拿一些或丢弃仓库物品。";
        return $"确认后共享仓库占用 {outcome.UsedSlotsAfter}/{outcome.Capacity} 格。";
    }

    private static string FormatBattleLootEquipmentSlotLabel(ItemDefinition itemDef)
    {
        if (itemDef == null)
            return "";
        List<StringName> slotIds = itemDef.GetEquipmentSlotIdsTyped();
        if (slotIds.Count == 0)
            return "";
        var labels = new List<string>(slotIds.Count);
        foreach (StringName slotId in slotIds)
        {
            string label = EquipmentRules.GetSlotLabel(slotId);
            if (!string.IsNullOrWhiteSpace(label) && !labels.Contains(label))
                labels.Add(label);
        }
        return string.Join("/", labels);
    }

    private static string FormatBattleLootEquipmentStatsSummary(ItemDefinition itemDef)
    {
        if (itemDef == null)
            return "";
        var parts = new List<string>();
        if (itemDef.IsWeapon() && itemDef.WeaponProfile != null)
        {
            string oneHand = itemDef.WeaponProfile.OneHandedDice?.ToRollLabel() ?? "";
            string twoHand = itemDef.WeaponProfile.TwoHandedDice?.ToRollLabel() ?? "";
            if (!string.IsNullOrEmpty(oneHand) && !string.IsNullOrEmpty(twoHand) && oneHand != twoHand)
                parts.Add($"伤害 {oneHand}/双手{twoHand}");
            else if (!string.IsNullOrEmpty(oneHand))
                parts.Add($"伤害 {oneHand}");
            else if (!string.IsNullOrEmpty(twoHand))
                parts.Add($"双手伤害 {twoHand}");
            int range = itemDef.GetWeaponAttackRange();
            if (range > 0)
                parts.Add($"射程 {range}格");
        }
        foreach (AttributeModifierDefinition modifier in itemDef.AttributeModifiers)
        {
            if (modifier == null || modifier.Value == 0)
                continue;
            string attrLabel = CharacterAttributeDisplayText.GetLabel(modifier.AttributeId);
            string sign = modifier.Value > 0 ? "+" : "";
            string suffix = modifier.IsPercent() ? "%" : "";
            parts.Add($"{attrLabel} {sign}{modifier.Value}{suffix}");
            if (parts.Count >= 5)
                break;
        }
        if (itemDef.IsArmor() && itemDef.GetMaxDexBonus() >= 0 && parts.Count < 5)
            parts.Add($"敏捷上限 +{itemDef.GetMaxDexBonus()}");
        return string.Join(" · ", parts);
    }

    private string BuildBattleLootEquipmentComparisonSummary(
        ItemDefinition candidateDef,
        EquipmentInstanceState candidateInstance,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs
    )
    {
        if (_party_state == null || candidateDef == null)
            return "";
        List<StringName> candidateSlots = candidateDef.GetEquipmentSlotIdsTyped();
        if (candidateSlots.Count == 0)
            return "";

        List<PartyMemberState> members = CollectLivingComparisonMembers();
        if (members.Count == 0)
            return "";

        var lines = new List<string>();
        int candidateRarity = candidateInstance?.rarity ?? 0;
        foreach (PartyMemberState member in members)
        {
            if (lines.Count >= 2)
                break;
            string memberName = string.IsNullOrWhiteSpace(member.display_name)
                ? member.member_id.ToString()
                : member.display_name.Trim();
            EquipmentState equipmentState = member.equipment_state;
            if (equipmentState == null)
                continue;

            // 优先匹配首个空槽或首个已装备槽位，提供紧凑直观的装备对比。
            StringName targetSlot = candidateSlots[0];
            EquipmentEntryState matchedEntry = null;
            bool foundEmptySlot = false;
            foreach (StringName slotId in candidateSlots)
            {
                EquipmentEntryState entryInSlot = equipmentState.GetEntryForSlot(slotId);
                if (entryInSlot == null || entryInSlot.item_id == "")
                {
                    targetSlot = slotId;
                    matchedEntry = null;
                    foundEmptySlot = true;
                    break;
                }
                if (matchedEntry == null)
                {
                    targetSlot = slotId;
                    matchedEntry = entryInSlot;
                }
            }

            string slotLabel = EquipmentRules.GetSlotLabel(targetSlot);
            if (foundEmptySlot || matchedEntry == null)
            {
                lines.Add($"对比 {memberName}（{slotLabel}）：当前空槽（可直接装备）");
                continue;
            }

            itemDefs.TryGetValue(matchedEntry.item_id, out ItemDefinition equippedDef);
            EquipmentInstanceState equippedInstance = matchedEntry.GetEquipmentInstance();
            string equippedName = equippedDef != null && !string.IsNullOrWhiteSpace(equippedDef.DisplayName)
                ? equippedDef.DisplayName
                : GetItemDisplayName(matchedEntry.item_id);
            int equippedRarity = equippedInstance?.rarity ?? 0;
            string diffText = FormatEquipmentComparisonDiffs(
                candidateDef,
                candidateRarity,
                equippedDef,
                equippedRarity
            );
            lines.Add(
                string.IsNullOrEmpty(diffText)
                    ? $"对比 {memberName}（{slotLabel}）：当前「{equippedName}」（属性相近）"
                    : $"对比 {memberName}（{slotLabel}）：当前「{equippedName}」 | {diffText}"
            );
        }

        return string.Join("\n", lines);
    }

    private List<PartyMemberState> CollectLivingComparisonMembers()
    {
        var result = new List<PartyMemberState>();
        var seen = new HashSet<StringName>();

        void TryAdd(StringName memberId)
        {
            if (memberId == "" || !seen.Add(memberId))
                return;
            PartyMemberState member = _party_state?.GetMemberState(memberId);
            if (member != null && !member.is_dead)
                result.Add(member);
        }

        if (_party_state != null)
        {
            TryAdd(_party_state.leader_member_id);
            TryAdd(_party_state.main_character_member_id);
            if (_party_state.active_member_ids != null)
            {
                foreach (StringName memberId in _party_state.active_member_ids)
                    TryAdd(memberId);
            }
            if (result.Count == 0)
            {
                foreach (PartyMemberState member in _party_state.GetMemberStates())
                {
                    if (member != null && !member.is_dead && seen.Add(member.member_id))
                        result.Add(member);
                }
            }
        }
        return result;
    }

    private static string FormatEquipmentComparisonDiffs(
        ItemDefinition candidateDef,
        int candidateRarity,
        ItemDefinition equippedDef,
        int equippedRarity
    )
    {
        var diffs = new List<string>();
        int rarityDelta = candidateRarity - equippedRarity;
        if (rarityDelta != 0)
            diffs.Add($"品质 {(rarityDelta > 0 ? "+" : "")}{rarityDelta}");

        if (candidateDef != null && equippedDef != null)
        {
            if (candidateDef.IsWeapon() && equippedDef.IsWeapon())
            {
                string candDice =
                    candidateDef.WeaponProfile?.OneHandedDice?.ToRollLabel()
                    ?? candidateDef.WeaponProfile?.TwoHandedDice?.ToRollLabel()
                    ?? "";
                string eqDice =
                    equippedDef.WeaponProfile?.OneHandedDice?.ToRollLabel()
                    ?? equippedDef.WeaponProfile?.TwoHandedDice?.ToRollLabel()
                    ?? "";
                if (!string.IsNullOrEmpty(candDice) && !string.IsNullOrEmpty(eqDice) && candDice != eqDice)
                    diffs.Add($"伤害 {eqDice}→{candDice}");
                int rangeDelta = candidateDef.GetWeaponAttackRange() - equippedDef.GetWeaponAttackRange();
                if (rangeDelta != 0)
                    diffs.Add($"射程 {(rangeDelta > 0 ? "+" : "")}{rangeDelta}");
            }

            var attrOrder = new List<(StringName AttrId, bool IsPercent)>();
            var attrTotals = new Dictionary<(StringName AttrId, bool IsPercent), int>();

            void Accumulate(ItemDefinition def, int sign)
            {
                foreach (AttributeModifierDefinition mod in def.AttributeModifiers)
                {
                    if (mod == null || mod.Value == 0)
                        continue;
                    var key = (mod.AttributeId, mod.IsPercent());
                    if (!attrTotals.ContainsKey(key))
                    {
                        attrTotals[key] = 0;
                        attrOrder.Add(key);
                    }
                    attrTotals[key] += sign * mod.Value;
                }
            }

            Accumulate(candidateDef, +1);
            Accumulate(equippedDef, -1);

            foreach ((StringName attrId, bool isPercent) key in attrOrder)
            {
                int delta = attrTotals[key];
                if (delta == 0)
                    continue;
                string label = CharacterAttributeDisplayText.GetLabel(key.attrId);
                string sign = delta > 0 ? "+" : "";
                string suffix = key.isPercent ? "%" : "";
                diffs.Add($"{label} {sign}{delta}{suffix}");
                if (diffs.Count >= 4)
                    break;
            }
        }
        return string.Join("，", diffs);
    }
}
