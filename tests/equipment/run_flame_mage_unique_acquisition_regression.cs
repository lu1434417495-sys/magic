using System;
using System.Collections.Generic;
using Godot;

public partial class run_flame_mage_unique_acquisition_regression : LifecycleTestSceneTree
{
    private const string TestWorldConfig = "test";
    private static readonly StringName FlameMageSetId = "flame_mage_set";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        RunCase("new-save", TestNewSaveSeedsOnlyRegisteredSets);
        RunCase("explicit-drop", TestExplicitDropReturnsOverflowAndDoesNotDuplicate);
        RequestTestExit(_test.Finish("Flame Mage unique acquisition regression"));
    }

    private void RunCase(string name, Action test)
    {
        try
        {
            test?.Invoke();
        }
        catch (Exception exception)
        {
            _test.Fail($"{name} threw {exception.GetType().Name}: {exception.Message}\n{exception.StackTrace}");
        }
    }

    private void TestNewSaveSeedsOnlyRegisteredSets()
    {
        IReadOnlyList<StringName> registeredSetIds =
            GameSessionTestFactory.GetProcessSnapshot().WorldUniqueGearSetIds;
        _test.True(Contains(registeredSetIds, FlameMageSetId), "世界唯一装备初始化注册表应包含灰烬之环。");

        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            session.SetRandomStartingSkillSelectorForTests(_ => "mage_arcane_missile");
            Error createError = (Error)session.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "CreateNewSave 应完成当前全部已注册套装的唯一池初始化。");
            if (createError != Error.Ok)
                return;

            WorldUniqueEquipmentPoolState pool = ReadSessionWorldData(session)?.UniqueEquipmentPool;
            _test.True(pool != null, "新存档应拥有世界唯一装备池。");
            if (pool == null)
                return;
            _test.Eq(pool.PoolId, "world_unique_equipment_pool", "新档池应使用通用 pool_id。");
            int expectedPoolCount = CountRegisteredMembers(session, registeredSetIds);
            _test.Eq(pool.RemainingInstanceCount, expectedPoolCount, "新档池应恰好包含当前全部已注册套装成员。");

            GearSetDefinition flameSet = session
                .GetContentCatalogTyped()
                .GetGearSetDefinitionsTyped()[FlameMageSetId];
            var expectedItems = new HashSet<StringName>(flameSet.MemberItemIds);
            var actualItems = new HashSet<StringName>();
            var instanceIds = new HashSet<StringName>();
            using var traitRollService = new EquipmentTraitRollService(
                session.GetTraitDefsTyped().Values
            );
            foreach (EquipmentInstanceState instance in pool.SnapshotInstances())
            {
                instanceIds.Add(instance.instance_id);
                if (!expectedItems.Contains(instance.item_id))
                    continue;
                actualItems.Add(instance.item_id);
                _test.Eq(
                    instance.rarity,
                    (int)EquipmentInstanceState.RarityTier.LEGENDARY,
                    $"{instance.item_id} 应以传奇稀有度初始化。"
                );
                _test.Eq(
                    instance.current_durability,
                    200,
                    $"{instance.item_id} 应固定为传奇200耐久。"
                );
                _test.True(
                    traitRollService.ValidateRehydrated(instance),
                    $"{instance.item_id} 的装备 trait 应可重载。"
                );
            }
            _test.Eq(actualItems.Count, flameSet.MemberItemIds.Count, "唯一池应覆盖灰烬之环全部不同成员。");
            _test.Eq(instanceIds.Count, expectedPoolCount, "全部已注册套装实例 ID 应全局唯一。");
            foreach (StringName memberItemId in expectedItems)
                _test.True(actualItems.Contains(memberItemId), $"唯一池缺少灰烬成员 {memberItemId}。");

            AssertOldSaveShapeDoesNotBackfill(session);
        }
        finally
        {
            CleanupSession(session);
        }
    }

    private void TestExplicitDropReturnsOverflowAndDoesNotDuplicate()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        GameRuntimeFacade runtime = null;
        try
        {
            Error createError = (Error)session.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "显式掉落回归前置应能创建新档。");
            if (createError != Error.Ok)
                return;

            int expectedPoolCount = CountRegisteredMembers(
                session,
                session.GetContentCatalogTyped().GetWorldUniqueGearSetIdsTyped()
            );

            SetPersistableMainCharacterProfessionRank(session.GetPartyState(), 12);
            EnsureWarehouseCapacity(session.GetPartyState(), 0);
            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            runtime._equipment_drop_service?.Dispose();
            var countingDropService = new CountingEquipmentDropService();
            runtime._equipment_drop_service = countingDropService;

            WorldUniqueEquipmentPoolState pool = runtime
                .GetActiveWorldRuntimeData()
                ?.UniqueEquipmentPool;
            GearSetDefinition flameSet = session
                .GetContentCatalogTyped()
                .GetGearSetDefinitionsTyped()[FlameMageSetId];
            StringName flameItemId = flameSet.MemberItemIds[0];
            EquipmentInstanceState seeded = FindPoolInstanceByItem(pool, flameItemId);
            _test.True(seeded != null, "显式掉落前唯一池应包含目标灰烬实例。");
            if (seeded == null)
                return;

            BattleResolutionResult overflowResolution = BuildRandomEquipmentResolution(flameItemId);
            GameRuntimeBattleLootCommitService.BattleLootCommitResult overflowCommit =
                BattleLootSettlementTestSteps.StageAndConfirmDefault(runtime, overflowResolution, out RuntimeCommandResult overflowSettlement);
            _test.True(overflowCommit.Ok, "仓库无容量时唯一装备应进入正式 overflow 路径。");
            _test.Eq(overflowCommit.CommittedItemCount, 1, "仓库无容量时灰烬实例仍应先进入战后暂存。");
            _test.True(overflowSettlement?.Ok == true, "仓库无容量时默认战利品结算应成功并放弃该实例。");
            _test.Eq(pool.RemainingInstanceCount, expectedPoolCount, "overflow 应把灰烬原实例退回 reserve。");
            _test.True(
                FindPoolInstanceByItem(pool, flameItemId)?.instance_id == seeded.instance_id,
                "overflow 回池后应保持原 instance_id。"
            );
            _test.Eq(
                countingDropService.RollItemInstancesCallCount,
                0,
                "显式灰烬请求不得调用普通装备生成器。"
            );

            EnsureWarehouseCapacity(session.GetPartyState(), 30);
            BattleResolutionResult acquireResolution = BuildRandomEquipmentResolution(flameItemId);
            GameRuntimeBattleLootCommitService.BattleLootCommitResult acquireCommit =
                BattleLootSettlementTestSteps.StageAndConfirmDefault(runtime, acquireResolution, out _);
            _test.True(acquireCommit.Ok, "有容量时应取得唯一池中的灰烬原实例。");
            _test.Eq(acquireCommit.CommittedItemCount, 1, "有容量时应提交一件灰烬装备。");
            _test.Eq(pool.RemainingInstanceCount, expectedPoolCount - 1, "成功获取后唯一池应只减少一件。");
            EquipmentInstanceState acquired = FindWarehouseInstance(
                session.GetPartyState().warehouse_state,
                seeded.instance_id
            );
            _test.True(acquired != null, "共享仓库应收到初始化时的灰烬实例。");
            _test.Eq(acquired?.item_id ?? new StringName(""), flameItemId, "获取的 item_id 应保持。");

            BattleResolutionResult unavailableResolution = BuildRandomEquipmentResolution(flameItemId);
            GameRuntimeBattleLootCommitService.BattleLootCommitResult unavailableCommit =
                BattleLootSettlementTestSteps.StageAndConfirmDefault(runtime, unavailableResolution, out _);
            _test.True(unavailableCommit.Ok, "显式灰烬缺货应以无掉落方式 fail closed。");
            _test.Eq(unavailableCommit.CommittedItemCount, 0, "显式缺货不得提交复制品。");
            _test.Eq(pool.RemainingInstanceCount, expectedPoolCount - 1, "显式缺货不得继续消耗唯一池。");
            _test.Eq(
                CountWarehouseInstancesByItem(session.GetPartyState().warehouse_state, flameItemId),
                1,
                "显式缺货不得向仓库增加同 item_id 的复制品。"
            );
            _test.Eq(
                countingDropService.RollItemInstancesCallCount,
                0,
                "显式灰烬缺货也不得回退到普通装备生成器。"
            );
        }
        finally
        {
            runtime?.Dispose();
            CleanupSession(session);
        }
    }

    private static BattleResolutionResult BuildRandomEquipmentResolution(StringName itemId)
    {
        BattleResolutionResult result = BattleObjectiveTestFactory.CreateEliminationResolution("player");
        result.SetLootEntries(
            new[]
            {
                BattleLootEntry.CreateRandomEquipment(
                    BattleLootSourceKind.EnemyUnit,
                    "flame_mage_unique_enemy",
                    "灰烬唯一掉落测试敌人",
                    "flame_mage_unique_drop",
                    itemId,
                    1,
                    0
                ),
            }
        );
        return result;
    }

    private void AssertOldSaveShapeDoesNotBackfill(GameSession session)
    {
        string saveId = session.GetActiveSaveId();
        Dictionary<string, object> oldWorld = RuntimePlainPayload.CloneDictionary(
            session.GetWorldDataSnapshotPlain()
        );
        oldWorld.Remove(WorldRuntimeSaveSchema.UniqueEquipmentPool);
        using (GodotProjectionLease<Godot.Collections.Dictionary> oldWorldLease =
            RuntimePlainPayload.ProjectDictionaryLease(
                oldWorld,
                "flame-mage-old-world-shape",
                LifetimeDomain.Request,
                "run_flame_mage_unique_acquisition_regression.old_world"
            ))
        {
            _test.Eq(
                (Error)session.SetWorldData(oldWorldLease.Value),
                Error.Ok,
                "缺少可选 unique_equipment_pool 的旧 world_data 仍应合法。"
            );
        }
        _test.Eq(
            (Error)session.CommitRuntimeState("flame_mage_old_shape_test"),
            Error.Ok,
            "旧形状 world_data 应可持久化。"
        );
        session.UnloadActiveWorld();
        _test.Eq((Error)session.LoadSave(saveId), Error.Ok, "旧形状存档应可重新加载。");
        _test.False(
            ReadSessionWorldData(session)?.HasUniqueEquipmentPool ?? true,
            "LoadSave 不得给旧存档补发灰烬之环或其他已注册唯一套装。"
        );
    }

    private static int CountRegisteredMembers(
        GameSession session,
        IReadOnlyList<StringName> registeredSetIds
    )
    {
        IReadOnlyDictionary<StringName, GearSetDefinition> sets = session
            .GetContentCatalogTyped()
            .GetGearSetDefinitionsTyped();
        IReadOnlyDictionary<StringName, ItemDefinition> items = session.GetItemDefsTyped();
        int total = 0;
        foreach (StringName setId in registeredSetIds)
        {
            if (!sets.TryGetValue(setId, out GearSetDefinition set))
                throw new InvalidOperationException($"Registered unique set {setId} is missing from the content catalog.");
            foreach (StringName itemId in set.MemberItemIds)
            {
                if (!items.TryGetValue(itemId, out ItemDefinition item))
                    throw new InvalidOperationException(
                        $"Registered unique set {setId} references missing item {itemId}."
                    );
                if (WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(item))
                    total++;
            }
        }
        return total;
    }

    private static bool Contains(IReadOnlyList<StringName> values, StringName expected)
    {
        foreach (StringName value in values)
        {
            if (value == expected)
                return true;
        }
        return false;
    }

    private static WorldRuntimeData ReadSessionWorldData(GameSession session)
    {
        using GodotProjectionLease<Godot.Collections.Dictionary> lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }

    private static EquipmentInstanceState FindPoolInstanceByItem(
        WorldUniqueEquipmentPoolState pool,
        StringName itemId
    )
    {
        foreach (EquipmentInstanceState instance in pool?.SnapshotInstances()
            ?? Array.Empty<EquipmentInstanceState>())
        {
            if (instance?.item_id == itemId)
                return instance;
        }
        return null;
    }

    private static EquipmentInstanceState FindWarehouseInstance(
        WarehouseState warehouse,
        StringName instanceId
    )
    {
        foreach (EquipmentInstanceState instance in warehouse?.GetNonEmptyEquipmentInstancesTyped()
            ?? Array.Empty<EquipmentInstanceState>())
        {
            if (instance?.instance_id == instanceId)
                return instance;
        }
        return null;
    }

    private static int CountWarehouseInstancesByItem(WarehouseState warehouse, StringName itemId)
    {
        int count = 0;
        foreach (EquipmentInstanceState instance in warehouse?.GetNonEmptyEquipmentInstancesTyped()
            ?? Array.Empty<EquipmentInstanceState>())
        {
            if (instance?.item_id == itemId)
                count++;
        }
        return count;
    }

    private static void SetPersistableMainCharacterProfessionRank(PartyState party, int targetRank)
    {
        PartyMemberState main = party?.GetMemberState(party.GetResolvedMainCharacterMemberId());
        UnitProgress progress = main?.progression;
        if (progress == null)
            return;
        UnitProfessionProgress profession = null;
        foreach (UnitProfessionProgress existing in progress.ProfessionsTyped.Values)
        {
            profession = existing;
            break;
        }
        if (profession == null)
        {
            profession = new UnitProfessionProgress { profession_id = "warrior", rank = 0 };
            progress.SetProfessionProgress(profession);
        }
        while (profession.rank < targetRank)
        {
            int nextRank = profession.rank + 1;
            StringName triggerSkill = $"test_rank_trigger_{profession.profession_id}_{nextRank}";
            var record = new ProfessionPromotionRecord
            {
                new_rank = nextRank,
                growth_trigger_skill_id = triggerSkill,
                growth_trigger_level = 1,
            };
            record.qualifier_skill_ids.Add(triggerSkill);
            if (!progress.TryAppendPromotionRecord(profession.profession_id, record))
                throw new InvalidOperationException($"Failed to append promotion record to rank {nextRank}.");
            progress.character_level++;
        }
    }

    private static void EnsureWarehouseCapacity(PartyState party, int capacity)
    {
        if (party == null)
            return;
        bool assigned = false;
        foreach (PartyMemberState member in party.GetMemberStates())
        {
            UnitBaseAttributes attributes = member?.progression?.unit_base_attributes;
            if (attributes == null)
                continue;
            attributes.custom_stats[PartyWarehouseService.StorageSpaceAttributeId] = assigned
                ? 0
                : Mathf.Max(capacity, 0);
            assigned = true;
        }
    }

    private static void CleanupSession(GameSession session)
    {
        if (session == null)
            return;
        if (session.HasActiveWorld())
            session.UnloadActiveWorld();
        session.ClearPersistedGame();
        session.Dispose();
    }

    private sealed class CountingEquipmentDropService : EquipmentDropService
    {
        internal int RollItemInstancesCallCount { get; private set; }

        public override List<EquipmentInstanceState> RollItemInstances(
            StringName itemId,
            int quantity,
            int dropLuck
        )
        {
            RollItemInstancesCallCount++;
            return base.RollItemInstances(itemId, quantity, dropLuck);
        }
    }
}
