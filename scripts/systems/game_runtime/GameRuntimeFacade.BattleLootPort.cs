using System;
using System.Collections.Generic;
using Godot;

public sealed partial class GameRuntimeFacade : IGameRuntimeBattleLootCommitPort
{
    private Func<int, int, int> _uniqueEquipmentDropRollRangeForTesting;
    // 战后掉落先铸造进无容量上限的暂存仓库，再整理为待领取批次交给结算窗口；不直接写共享仓库。
    private PartyWarehouseService _battle_loot_staging_service;

    internal void SetUniqueEquipmentDropRollRangeForTesting(
        Func<int, int, int> rollRange
    ) => _uniqueEquipmentDropRollRangeForTesting = rollRange;

    private sealed class BattleLootCommitCheckpoint : IBattleLootCommitCheckpoint
    {
        internal WarehouseState WarehouseState { get; }
        internal IReadOnlyDictionary<StringName, bool> FateRunFlags { get; }
        internal bool HadUniqueEquipmentPool { get; }
        internal WorldUniqueEquipmentPoolState UniqueEquipmentPool { get; }

        internal BattleLootCommitCheckpoint(
            WarehouseState warehouseState,
            IReadOnlyDictionary<StringName, bool> fateRunFlags,
            WorldUniqueEquipmentPoolState uniqueEquipmentPool
        )
        {
            WarehouseState = warehouseState?.DuplicateState();
            FateRunFlags =
                fateRunFlags
                ?? new Dictionary<StringName, bool>();
            HadUniqueEquipmentPool = uniqueEquipmentPool != null;
            UniqueEquipmentPool = uniqueEquipmentPool?.DuplicateState();
        }
    }

    bool IGameRuntimeBattleLootCommitPort.TryPrepareBattleLootCommit()
    {
        if (_party_state == null || _game_session == null)
            return false;

        SetupBattleLootStaging(null);
        return true;
    }

    private void SetupBattleLootStaging(WarehouseState stagingState)
    {
        _battle_loot_staging_service ??= new PartyWarehouseService();
        _battle_loot_staging_service.SetupUnboundedStaging(
            _game_session?.GetItemDefsTyped(),
            GetEquipmentInstanceIdAllocator(),
            GetEquipmentTraitRollService(),
            stagingState
        );
    }

    // 取走本场暂存的掉落并清空暂存；没有暂存时返回空仓库状态。
    internal WarehouseState TakeStagedBattleLoot()
    {
        WarehouseState staged =
            _battle_loot_staging_service?.DuplicateStagingState() ?? new WarehouseState();
        _battle_loot_staging_service?.Dispose();
        _battle_loot_staging_service = null;
        return staged;
    }

    IBattleLootCommitCheckpoint
        IGameRuntimeBattleLootCommitPort.CaptureBattleLootCommitCheckpoint()
    {
        return new BattleLootCommitCheckpoint(
            _battle_loot_staging_service?.DuplicateStagingState(),
            _party_state?.CaptureFateRunFlagsTyped(),
            _world_map_data_context?.RootRuntimeData?.UniqueEquipmentPool
        );
    }

    void IGameRuntimeBattleLootCommitPort.RestoreBattleLootCommitCheckpoint(
        IBattleLootCommitCheckpoint checkpoint
    )
    {
        if (
            checkpoint is not BattleLootCommitCheckpoint typedCheckpoint
            || _party_state == null
        )
            return;

        _party_state.ApplyFateRunFlagsTyped(typedCheckpoint.FateRunFlags);
        _world_map_data_context?.RootRuntimeData?.RestoreUniqueEquipmentPool(
            typedCheckpoint.HadUniqueEquipmentPool,
            typedCheckpoint.UniqueEquipmentPool
        );
        SetupBattleLootStaging(typedCheckpoint.WarehouseState);
    }

    BattleLootItemDefinitionKind
        IGameRuntimeBattleLootCommitPort.ResolveBattleLootItemDefinitionKind(
            StringName itemId
        )
    {
        if (
            _game_session == null
            || !_game_session.GetItemDefsTyped().TryGetValue(itemId, out ItemDefinition itemDef)
            || itemDef == null
        )
            return BattleLootItemDefinitionKind.Missing;
        return itemDef.IsEquipment()
            ? BattleLootItemDefinitionKind.Equipment
            : BattleLootItemDefinitionKind.NonEquipment;
    }

    BattleLootWarehouseAddResult IGameRuntimeBattleLootCommitPort.AddBattleLootItem(
        StringName itemId,
        int quantity
    )
    {
        if (_battle_loot_staging_service == null)
            return BattleLootWarehouseAddResult.Unavailable(quantity);
        var result = _battle_loot_staging_service.AddItemTyped(itemId, quantity);
        return new BattleLootWarehouseAddResult(
            result.ItemFound,
            result.IsEquipment,
            result.AddedQuantity,
            result.RemainingQuantity
        );
    }

    BattleLootWarehouseAddResult
        IGameRuntimeBattleLootCommitPort.AddBattleLootEquipmentInstance(
            EquipmentInstanceState equipmentInstance
        )
    {
        if (_battle_loot_staging_service == null)
            return BattleLootWarehouseAddResult.Unavailable(1);
        var result = _battle_loot_staging_service.AddEquipmentInstanceTyped(equipmentInstance);
        return new BattleLootWarehouseAddResult(
            result.ItemFound,
            result.IsEquipment,
            result.AddedQuantity,
            result.RemainingQuantity
        );
    }

    bool IGameRuntimeBattleLootCommitPort.TryRollBattleLootEquipment(
        StringName itemId,
        int quantity,
        int dropLuck,
        out IReadOnlyList<EquipmentInstanceState> rolledInstances
    )
    {
        var resolved = new List<EquipmentInstanceState>();
        int ordinaryQuantity = 0;
        for (int index = 0; index < Mathf.Max(quantity, 0); index++)
        {
            WorldUniqueEquipmentDropTakeKind takeKind = TryTakeUniqueEquipmentForRandomDrop(
                itemId,
                out EquipmentInstanceState uniqueInstance
            );
            if (takeKind == WorldUniqueEquipmentDropTakeKind.Taken)
            {
                resolved.Add(uniqueInstance);
                continue;
            }
            if (takeKind == WorldUniqueEquipmentDropTakeKind.NotSelected)
                ordinaryQuantity++;
        }
        if (ordinaryQuantity > 0)
        {
            if (_equipment_drop_service == null)
            {
                rolledInstances = System.Array.Empty<EquipmentInstanceState>();
                return false;
            }
            resolved.AddRange(
                _equipment_drop_service.RollItemInstances(
                    itemId,
                    ordinaryQuantity,
                    dropLuck
                )
            );
        }
        rolledInstances = resolved.AsReadOnly();
        return true;
    }

    bool IGameRuntimeBattleLootCommitPort.TryReturnUniqueWorldEquipmentLoot(
        EquipmentInstanceState equipmentInstance
    )
    {
        if (!IsWorldUniqueEquipmentItem(equipmentInstance?.item_id ?? new StringName("")))
            return false;
        WorldUniqueEquipmentPoolState pool =
            _world_map_data_context?.RootRuntimeData?.UniqueEquipmentPool;
        return pool?.TryReturnToReserve(equipmentInstance) ?? false;
    }

    bool IGameRuntimeBattleLootCommitPort.IsUniqueWorldEquipmentItem(StringName itemId) =>
        IsWorldUniqueEquipmentItem(itemId);

    private WorldUniqueEquipmentDropTakeKind TryTakeUniqueEquipmentForRandomDrop(
        StringName requestedItemId,
        out EquipmentInstanceState instance
    )
    {
        instance = null;
        WorldUniqueEquipmentPoolState pool =
            _world_map_data_context?.RootRuntimeData?.UniqueEquipmentPool;
        if (IsWorldUniqueEquipmentItem(requestedItemId))
        {
            return CanAcquireWorldUniqueEquipment(requestedItemId)
                && pool != null
                && pool.TryTakeReserveByItem(requestedItemId, out instance)
                ? WorldUniqueEquipmentDropTakeKind.Taken
                : WorldUniqueEquipmentDropTakeKind.UniqueUnavailable;
        }
        IReadOnlyDictionary<StringName, QuestDefinition> questDefs =
            _content_catalog?.GetQuestDefsTyped();
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates =
            _content_catalog?.GetEnemyTemplateDefinitions();
        int dropChancePercent =
            WorldUniqueEquipmentAcquisitionRules.ResolveBattleRandomDropChancePercent(
                _party_state,
                questDefs,
                enemyTemplates
            );
        if (
            pool == null
            || dropChancePercent <= 0
            || RollUniqueEquipmentDropRange(1, 100) > dropChancePercent
        )
        {
            return WorldUniqueEquipmentDropTakeKind.NotSelected;
        }
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets =
            _content_catalog?.GetGearSetDefinitionsTyped();
        IReadOnlyDictionary<StringName, int> ownedCounts =
            WorldUniqueEquipmentAcquisitionRules.ComputeOwnedSetPieceCounts(
                _party_state,
                gearSets
            );
        return pool.TryTakeRandomReserve(
            RollUniqueEquipmentDropRange,
            candidate => CanAcquireWorldUniqueEquipment(candidate.item_id, randomSelection: true),
            candidate =>
                WorldUniqueEquipmentAcquisitionRules.ComputeSelectionWeight(
                    candidate.item_id,
                    gearSets,
                    ownedCounts
                ),
            out instance
        )
            ? WorldUniqueEquipmentDropTakeKind.Taken
            : WorldUniqueEquipmentDropTakeKind.NotSelected;
    }

    private bool CanAcquireWorldUniqueEquipment(StringName itemId, bool randomSelection = false)
    {
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets =
            _content_catalog?.GetGearSetDefinitionsTyped();
        IReadOnlyDictionary<StringName, QuestDefinition> questDefs =
            _content_catalog?.GetQuestDefsTyped();
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates =
            _content_catalog?.GetEnemyTemplateDefinitions();
        return (
                !randomSelection
                || WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(itemId, gearSets)
            )
            && WorldUniqueEquipmentAcquisitionRules.Evaluate(
                itemId,
                _party_state,
                gearSets,
                questDefs,
                enemyTemplates
            ).Satisfied;
    }

    private bool IsWorldUniqueEquipmentItem(StringName itemId)
    {
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions =
            _content_catalog?.GetItemDefsTyped();
        if (itemDefinitions == null)
            return false;
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        return normalizedItemId != ""
            && itemDefinitions.TryGetValue(normalizedItemId, out ItemDefinition itemDefinition)
            && WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(itemDefinition);
    }

    private int RollUniqueEquipmentDropRange(int minInclusive, int maxInclusive) =>
        _uniqueEquipmentDropRollRangeForTesting != null
            ? _uniqueEquipmentDropRollRangeForTesting(minInclusive, maxInclusive)
            : TrueRandomSeedService.RandiRange(minInclusive, maxInclusive);

    bool IGameRuntimeBattleLootCommitPort.GetBattleLootFateRunFlag(StringName flagId) =>
        _party_state?.GetFateRunFlag(flagId, false) ?? false;

    void IGameRuntimeBattleLootCommitPort.SetBattleLootFateRunFlag(StringName flagId)
    {
        _party_state?.SetFateRunFlag(flagId, true);
    }

    void IGameRuntimeBattleLootCommitPort.ClearBattleLootFateRunFlag(StringName flagId)
    {
        _party_state?.ClearFateRunFlag(flagId);
    }

    string IGameRuntimeBattleLootCommitPort.FormatBattleLootFactionLabel(
        string factionId
    ) => FormatFactionLabel(factionId);

    string IGameRuntimeBattleLootCommitPort.GetBattleLootItemDisplayName(
        StringName itemId
    ) => GetItemDisplayName(itemId);
}
