using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public sealed partial class GameRuntimeFacade : IGameRuntimeWarehousePort
{
    private sealed record WarehouseTransactionSnapshot(
        RuntimeTransaction Transaction,
        RuntimeTransactionRollbackState State,
        StringName SelectedMemberId
    );

    WarehouseCommandContextSnapshot IGameRuntimeWarehousePort.CaptureWarehouseCommandContext() =>
        new(
            _party_state != null,
            _party_warehouse_service != null,
            IsBattleActive(),
            _active_modal_kind
        );

    WarehouseWindowSnapshot IGameRuntimeWarehousePort.CaptureWarehouseWindowSnapshot()
    {
        if (_party_state == null || _party_warehouse_service == null)
            return WarehouseWindowSnapshot.Empty;

        var targetMembers = new List<WarehouseTargetMemberSnapshot>();
        var seenMemberIds = new HashSet<StringName>();
        AppendWarehouseTargetMembers(
            targetMembers,
            seenMemberIds,
            _party_state.active_member_ids,
            "active"
        );
        AppendWarehouseTargetMembers(
            targetMembers,
            seenMemberIds,
            _party_state.reserve_member_ids,
            "reserve"
        );

        GameContentCatalog contentCatalog = GetContentCatalogTyped();
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs =
            contentCatalog?.GetItemDefsTyped()
            ?? new Dictionary<StringName, ItemDefinition>();
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs =
            contentCatalog?.GetTraitDefsTyped()
            ?? new Dictionary<StringName, TraitDefinition>();
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefs =
            contentCatalog?.GetGearSetDefinitionsTyped()
            ?? new Dictionary<StringName, GearSetDefinition>();
        IReadOnlyList<WarehouseInventoryEntry> inventoryEntries =
            _party_warehouse_service.GetInventoryEntriesTyped();
        var warehouseItemIds = new HashSet<StringName>();
        foreach (WarehouseInventoryEntry entry in inventoryEntries)
        {
            if (entry != null && entry.ItemId != "")
                warehouseItemIds.Add(entry.ItemId);
        }

        var entries = new List<WarehouseInventoryEntrySnapshot>(inventoryEntries.Count);
        foreach (WarehouseInventoryEntry entry in inventoryEntries)
        {
            if (entry == null)
                continue;
            ItemDefinition resolvedItemDef =
                entry.ItemDefinition
                ?? (
                    entry.ItemId != ""
                    && itemDefs.TryGetValue(entry.ItemId, out ItemDefinition catalogItemDef)
                        ? catalogItemDef
                        : null
                );
            bool isEquipment =
                entry.HasEquipmentInstance || resolvedItemDef?.IsEquipment() == true;
            WarehouseEquipmentDetailsSnapshot equipmentDetails = isEquipment
                ? EquipmentDisplayProjection.BuildEquipmentDetailsSnapshot(
                    resolvedItemDef,
                    entry.EquipmentInstance,
                    entry.Rarity,
                    traitDefs
                )
                : null;
            IReadOnlyList<WarehouseGearSetSnapshot> gearSets = isEquipment
                ? EquipmentDisplayProjection.BuildGearSetSnapshotsForItem(
                    entry.ItemId,
                    warehouseItemIds,
                    itemDefs,
                    traitDefs,
                    gearSetDefs
                )
                : Array.Empty<WarehouseGearSetSnapshot>();
            entries.Add(
                new WarehouseInventoryEntrySnapshot
                {
                    ItemId = entry.ItemId,
                    DisplayName = entry.DisplayName,
                    Description = ItemTraitDetailText.Compose(
                        entry.Description,
                        resolvedItemDef,
                        traitDefs
                    ),
                    Icon = entry.Icon,
                    Quantity = entry.Quantity,
                    TotalQuantity = entry.TotalQuantity,
                    IsStackable = entry.IsStackable,
                    StackLimit = entry.StackLimit,
                    ItemCategory = entry.ItemCategory,
                    IsSkillBook = entry.IsSkillBook,
                    GrantedSkillId = entry.GrantedSkillId,
                    GrantedSkillName = GetSkillDisplayName(entry.GrantedSkillId),
                    IsPracticeAffixScroll = entry.IsPracticeAffixScroll,
                    GrantedPracticeAffixId = entry.GrantedPracticeAffixId,
                    StorageMode = entry.StorageMode,
                    InstanceId = entry.InstanceId,
                    Rarity = entry.Rarity,
                    CurrentDurability = entry.CurrentDurability,
                    HasEquipmentInstance = entry.HasEquipmentInstance,
                    IsWorldUnique =
                        WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(
                            resolvedItemDef
                        ) || IsWorldUniqueEquipmentItem(entry.ItemId),
                    EquipmentDetails = equipmentDetails,
                    GearSets = gearSets,
                }
            );
        }

        return new WarehouseWindowSnapshot(
            true,
            _party_warehouse_service.GetTotalCapacity(),
            _party_warehouse_service.GetUsedSlots(),
            _party_warehouse_service.GetFreeSlots(),
            _party_warehouse_service.IsOverCapacity(),
            _active_warehouse_entry_label,
            ResolveWarehouseTargetMemberIdInternal(),
            targetMembers,
            entries
        );
    }

    void IGameRuntimeWarehousePort.OpenWarehouse(string entryLabel)
    {
        if (_party_state == null || IsBattleActive())
            return;
        SetRuntimeActiveModalKind(RuntimeModalKind.Warehouse);
        _active_warehouse_entry_label = string.IsNullOrEmpty(entryLabel)
            ? "共享入口"
            : entryLabel;
        if (_party_warehouse_service == null)
            return;
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs =
            _game_session?.GetItemDefsTyped()
            ?? new Dictionary<StringName, ItemDefinition>();
        Func<StringName> allocator = GetEquipmentInstanceIdAllocator();
        _party_warehouse_service.Setup(_party_state, itemDefs, allocator);
    }

    void IGameRuntimeWarehousePort.CloseWarehouseAndPresentPendingReward(string statusMessage)
    {
        SetRuntimeActiveModalKind(RuntimeModalKind.None);
        _active_warehouse_entry_label = "";
        UpdateStatus(statusMessage);
        PresentPendingRewardIfReady();
    }

    void IGameRuntimeWarehousePort.UpdateWarehouseStatus(string message) => UpdateStatus(message);

    WarehouseDiscardMutationResult IGameRuntimeWarehousePort.DiscardOneAndStage(
        StringName itemId,
        StringName instanceId
    )
    {
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        StringName normalizedInstanceId = ProgressionDataUtils.to_string_name(instanceId);
        string itemName = GetItemDisplayName(normalizedItemId);
        bool isWorldUnique = IsWorldUniqueEquipmentItem(normalizedItemId);
        if (isWorldUnique)
        {
            IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions =
                _content_catalog?.GetGearSetDefinitionsTyped();
            if (
                !WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(
                    normalizedItemId,
                    gearSetDefinitions
                )
            )
            {
                return new WarehouseDiscardMutationResult(
                    false,
                    WarehouseDiscardFailureKind.UniqueEquipmentCannotDiscard,
                    normalizedItemId,
                    itemName,
                    0
                );
            }
            if (_world_map_data_context?.RootRuntimeData?.UniqueEquipmentPool == null)
            {
                return new WarehouseDiscardMutationResult(
                    false,
                    WarehouseDiscardFailureKind.UniqueEquipmentReturnFailed,
                    normalizedItemId,
                    itemName,
                    0
                );
            }
        }
        EquipmentInstanceState discardedUniqueInstance =
            isWorldUnique && normalizedInstanceId != ""
                ? _party_warehouse_service?.GetEquipmentInstanceById(
                    normalizedInstanceId,
                    normalizedItemId
                )
                : null;
        WarehouseTransactionSnapshot snapshot = CaptureWarehouseTransactionSnapshot(
            changesWorld: isWorldUnique
        );
        PartyWarehouseService.WarehouseRemoveItemResult result =
            RemoveWarehouseItemOrInstanceInternal(
                _party_warehouse_service,
                normalizedItemId,
                1,
                normalizedInstanceId
            );
        if (result == null || result.RemovedQuantity <= 0)
        {
            return new WarehouseDiscardMutationResult(
                false,
                ToWarehouseDiscardFailureKind(result?.ErrorCode),
                normalizedItemId,
                itemName,
                0
            );
        }
        if (isWorldUnique)
        {
            WorldUniqueEquipmentPoolState pool =
                _world_map_data_context?.RootRuntimeData?.UniqueEquipmentPool;
            if (
                discardedUniqueInstance == null
                || pool == null
                || !pool.TryReturnToReserve(discardedUniqueInstance)
            )
            {
                RollbackWarehouseTransaction(snapshot);
                return new WarehouseDiscardMutationResult(
                    false,
                    WarehouseDiscardFailureKind.UniqueEquipmentReturnFailed,
                    normalizedItemId,
                    itemName,
                    0
                );
            }
        }
        bool staged = (Error)StagePartyStateInternal() == Error.Ok;
        if (staged && isWorldUnique)
        {
            MaterializeActiveWorldStateToRoot();
            staged =
                _game_session != null
                && (Error)_game_session.SetWorldData(
                    BuildRuntimeStateSource().GetWorldDataForCommit()
                ) == Error.Ok;
        }
        if (staged)
        {
            return new WarehouseDiscardMutationResult(
                true,
                WarehouseDiscardFailureKind.None,
                normalizedItemId,
                itemName,
                result.RemovedQuantity
            );
        }
        RollbackWarehouseTransaction(snapshot);
        return new WarehouseDiscardMutationResult(
            false,
            WarehouseDiscardFailureKind.StageFailed,
            normalizedItemId,
            itemName,
            result.RemovedQuantity
        );
    }

    WarehouseDiscardMutationResult IGameRuntimeWarehousePort.DiscardAllAndStage(
        StringName itemId
    )
    {
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        string itemName = GetItemDisplayName(normalizedItemId);
        ItemDefinition itemDef = _party_warehouse_service?.GetItemDef(normalizedItemId);
        if (itemDef != null && itemDef.IsEquipment())
        {
            return new WarehouseDiscardMutationResult(
                false,
                WarehouseDiscardFailureKind.UnsupportedDiscardAllEquipment,
                normalizedItemId,
                itemName,
                0
            );
        }
        int totalQuantity = _party_warehouse_service?.CountItem(normalizedItemId) ?? 0;
        if (totalQuantity <= 0)
        {
            return new WarehouseDiscardMutationResult(
                false,
                WarehouseDiscardFailureKind.MissingStock,
                normalizedItemId,
                itemName,
                0
            );
        }

        WarehouseTransactionSnapshot snapshot = CaptureWarehouseTransactionSnapshot();
        PartyWarehouseService.WarehouseRemoveItemResult result =
            _party_warehouse_service.RemoveItemTyped(normalizedItemId, totalQuantity);
        if (result == null || result.RemovedQuantity <= 0)
        {
            return new WarehouseDiscardMutationResult(
                false,
                ToWarehouseDiscardFailureKind(result?.ErrorCode),
                normalizedItemId,
                itemName,
                0
            );
        }
        if ((Error)StagePartyStateInternal() == Error.Ok)
        {
            return new WarehouseDiscardMutationResult(
                true,
                WarehouseDiscardFailureKind.None,
                normalizedItemId,
                itemName,
                result.RemovedQuantity
            );
        }
        RollbackWarehouseTransaction(snapshot);
        return new WarehouseDiscardMutationResult(
            false,
            WarehouseDiscardFailureKind.StageFailed,
            normalizedItemId,
            itemName,
            result.RemovedQuantity
        );
    }

    WarehouseUseMutationResult IGameRuntimeWarehousePort.UseItemAndStage(
        StringName itemId,
        StringName memberId,
        PartyItemUseService.PartyItemUseOptions options
    )
    {
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        StringName resolvedMemberId = ResolveWarehouseTargetMemberIdInternal(memberId);
        string itemName = GetItemDisplayName(normalizedItemId);
        if (resolvedMemberId == "")
        {
            return BuildWarehouseUseResult(
                false,
                WarehouseUseFailureKind.MissingTargetMember,
                normalizedItemId,
                itemName,
                resolvedMemberId,
                "",
                "",
                "",
                null
            );
        }
        if (_party_item_use_service == null)
        {
            return BuildWarehouseUseResult(
                false,
                WarehouseUseFailureKind.ServiceUnavailable,
                normalizedItemId,
                itemName,
                resolvedMemberId,
                GetMemberDisplayName(resolvedMemberId),
                "",
                "",
                null
            );
        }

        WarehouseTransactionSnapshot snapshot = CaptureWarehouseTransactionSnapshot();
        PartyItemUseService.PartyItemUseResult useResult = _party_item_use_service.UseItemTyped(
            normalizedItemId,
            resolvedMemberId,
            options
        );
        if (useResult == null || !useResult.Success)
        {
            // Learning happens before book removal; a failed removal must undo the
            // learned skill (including any replaced method) and warehouse mutation.
            if (useResult?.Reason == (StringName)"consume_failed")
                RollbackWarehouseTransaction(snapshot);
            return BuildWarehouseUseResult(
                false,
                useResult == null
                    ? WarehouseUseFailureKind.ServiceUnavailable
                    : ToWarehouseUseFailureKind(useResult.Reason),
                normalizedItemId,
                itemName,
                resolvedMemberId,
                GetMemberDisplayName(resolvedMemberId),
                useResult?.SkillId ?? default,
                GetSkillDisplayName(useResult?.SkillId ?? default),
                useResult?.PracticeReplacementStatus,
                useResult?.PracticeAffixId ?? default
            );
        }

        _party_selected_member_id = resolvedMemberId;
        string memberName = GetMemberDisplayName(resolvedMemberId);
        string skillName = GetSkillDisplayName(useResult.SkillId);
        if ((Error)StagePartyStateInternal() == Error.Ok)
        {
            return BuildWarehouseUseResult(
                true,
                WarehouseUseFailureKind.None,
                normalizedItemId,
                itemName,
                resolvedMemberId,
                memberName,
                useResult.SkillId,
                skillName,
                useResult.PracticeReplacementStatus,
                useResult.PracticeAffixId
            );
        }
        RollbackWarehouseTransaction(snapshot);
        return BuildWarehouseUseResult(
            false,
            WarehouseUseFailureKind.StageFailed,
            normalizedItemId,
            itemName,
            resolvedMemberId,
            memberName,
            useResult.SkillId,
            skillName,
            useResult.PracticeReplacementStatus,
            useResult.PracticeAffixId
        );
    }

    WarehouseAddMutationResult IGameRuntimeWarehousePort.AddItemAndStage(
        StringName itemId,
        int quantity
    )
    {
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        string itemName = GetItemDisplayName(normalizedItemId);
        WarehouseTransactionSnapshot snapshot = CaptureWarehouseTransactionSnapshot(
            changesWorld: _party_warehouse_service?.GetItemDef(normalizedItemId)?.IsEquipment() == true
        );
        PartyWarehouseService.WarehouseAddItemResult result =
            _party_warehouse_service?.AddItemTyped(normalizedItemId, quantity);
        if (result == null || result.AddedQuantity <= 0)
        {
            return new WarehouseAddMutationResult(
                false,
                WarehouseAddFailureKind.MutationFailed,
                normalizedItemId,
                itemName,
                0,
                result?.RemainingQuantity ?? quantity
            );
        }
        if ((Error)StagePartyStateInternal() == Error.Ok)
        {
            return new WarehouseAddMutationResult(
                true,
                WarehouseAddFailureKind.None,
                normalizedItemId,
                itemName,
                result.AddedQuantity,
                result.RemainingQuantity
            );
        }
        RollbackWarehouseTransaction(snapshot);
        return new WarehouseAddMutationResult(
            false,
            WarehouseAddFailureKind.StageFailed,
            normalizedItemId,
            itemName,
            result.AddedQuantity,
            result.RemainingQuantity
        );
    }

    private void AppendWarehouseTargetMembers(
        List<WarehouseTargetMemberSnapshot> target,
        HashSet<StringName> seenMemberIds,
        IEnumerable<StringName> memberIds,
        string rosterRole
    )
    {
        if (memberIds == null)
            return;
        foreach (StringName memberId in memberIds)
        {
            if (
                memberId == ""
                || !seenMemberIds.Add(memberId)
                || _party_state?.GetMemberState(memberId) == null
            )
            {
                continue;
            }
            target.Add(
                new WarehouseTargetMemberSnapshot(
                    memberId,
                    GetMemberDisplayName(memberId),
                    rosterRole
                )
            );
        }
    }

    private StringName ResolveWarehouseTargetMemberIdInternal(
        StringName preferredMemberId = default
    )
    {
        if (_party_state == null)
            return "";
        StringName normalizedMemberId = ProgressionDataUtils.to_string_name(preferredMemberId);
        if (
            normalizedMemberId != ""
            && _party_state.GetMemberState(normalizedMemberId) != null
        )
        {
            return normalizedMemberId;
        }
        if (
            _party_selected_member_id != ""
            && _party_state.GetMemberState(_party_selected_member_id) != null
        )
        {
            return _party_selected_member_id;
        }
        if (
            _party_state.leader_member_id != ""
            && _party_state.GetMemberState(_party_state.leader_member_id) != null
        )
        {
            return _party_state.leader_member_id;
        }
        foreach (StringName candidate in _party_state.active_member_ids)
        {
            if (_party_state.GetMemberState(candidate) != null)
                return candidate;
        }
        foreach (StringName candidate in _party_state.reserve_member_ids)
        {
            if (_party_state.GetMemberState(candidate) != null)
                return candidate;
        }
        return "";
    }

    private WarehouseTransactionSnapshot CaptureWarehouseTransactionSnapshot(bool changesWorld = false)
    {
        var transaction = new RuntimeTransaction().MarkPartyChanged();
        if (changesWorld)
            transaction.MarkWorldChanged();
        return new WarehouseTransactionSnapshot(
            transaction,
            RuntimeTransactionRollbackState.Capture(this, transaction),
            _party_selected_member_id
        );
    }

    private void RollbackWarehouseTransaction(WarehouseTransactionSnapshot snapshot)
    {
        if (snapshot == null)
            return;
        snapshot.Transaction.Rollback(this, snapshot.State);
        _party_selected_member_id = snapshot.SelectedMemberId;
    }

    private static PartyWarehouseService.WarehouseRemoveItemResult
        RemoveWarehouseItemOrInstanceInternal(
            PartyWarehouseService warehouseService,
            StringName itemId,
            int quantity,
            StringName instanceId
        )
    {
        StringName normalizedInstanceId = ProgressionDataUtils.to_string_name(instanceId);
        ItemDefinition itemDef = warehouseService?.GetItemDef(itemId);
        if (itemDef != null && itemDef.IsEquipment())
        {
            return warehouseService.RemoveEquipmentInstanceTyped(
                itemId,
                normalizedInstanceId
            );
        }
        return warehouseService?.RemoveItemTyped(itemId, quantity);
    }

    private static WarehouseDiscardFailureKind ToWarehouseDiscardFailureKind(
        string errorCode
    ) =>
        errorCode switch
        {
            "equipment_instance_id_required" =>
                WarehouseDiscardFailureKind.EquipmentInstanceIdRequired,
            "warehouse_missing_instance" =>
                WarehouseDiscardFailureKind.WarehouseMissingInstance,
            "equipment_instance_item_mismatch" =>
                WarehouseDiscardFailureKind.EquipmentInstanceItemMismatch,
            "item_not_equipment" => WarehouseDiscardFailureKind.ItemNotEquipment,
            "item_not_found" => WarehouseDiscardFailureKind.ItemNotFound,
            _ => WarehouseDiscardFailureKind.MutationFailed,
        };

    private static WarehouseUseFailureKind ToWarehouseUseFailureKind(string reason) =>
        reason switch
        {
            "missing_item_def" => WarehouseUseFailureKind.MissingItemDefinition,
            "item_not_usable" => WarehouseUseFailureKind.ItemNotUsable,
            "missing_member" => WarehouseUseFailureKind.MissingMember,
            "missing_inventory" => WarehouseUseFailureKind.MissingInventory,
            "missing_skill_def" => WarehouseUseFailureKind.MissingSkillDefinition,
            "learn_failed" => WarehouseUseFailureKind.LearnFailed,
            "practice_replacement_confirmation_required" =>
                WarehouseUseFailureKind.PracticeReplacementConfirmationRequired,
            "consume_failed" => WarehouseUseFailureKind.ConsumeFailed,
            "unknown_practice_affix" => WarehouseUseFailureKind.UnknownPracticeAffix,
            "practice_affix_not_world_secret" => WarehouseUseFailureKind.UnknownPracticeAffix,
            "affix_already_comprehended" => WarehouseUseFailureKind.AffixAlreadyComprehended,
            "missing_or_dead_member" => WarehouseUseFailureKind.MissingMember,
            "comprehend_failed" => WarehouseUseFailureKind.ComprehendFailed,
            "service_unavailable" => WarehouseUseFailureKind.ServiceUnavailable,
            _ => WarehouseUseFailureKind.Unknown,
        };

    private WarehouseUseMutationResult BuildWarehouseUseResult(
        bool success,
        WarehouseUseFailureKind failureKind,
        StringName itemId,
        string itemName,
        StringName memberId,
        string memberName,
        StringName skillId,
        string skillName,
        PracticeSkillLearnStatus practiceStatus,
        StringName practiceAffixId = default
    ) =>
        new(
            success,
            failureKind,
            itemId,
            itemName,
            memberId,
            memberName,
            skillId,
            skillName,
            practiceStatus != null
                ? GetSkillDisplayName(practiceStatus.ExistingSkillId)
                : "",
            practiceStatus?.PredictedLevel ?? 0,
            practiceAffixId,
            GetPracticeAffixDisplayName(practiceAffixId)
        );

    private string GetPracticeAffixDisplayName(StringName affixId)
    {
        if (affixId == null || affixId == "")
            return "";
        PracticeCatalogDefinition practice = GetContentCatalogTyped()?.GetPracticeDefinitionsTyped();
        return practice != null
            && practice.Affixes.TryGetValue(affixId, out PracticeAffixDefinition affix)
            && affix != null
                ? affix.DisplayName
                : affixId.ToString();
    }
}
