using System;
using System.Collections.Generic;
using Godot;

public partial class run_silvermoon_unique_acquisition_regression : LifecycleTestSceneTree
{
    private const string TestWorldConfig = "test";
    private static readonly StringName SetId = "silvermoon_ranger_set";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        RunCase("new-save", TestNewSaveSeedsSilvermoonSet);
        RunCase("battle-loot-round-trip", TestBattleLootTransferPersistsAndDoesNotDuplicate);
        RequestTestExit(_test.Finish("Silvermoon Ranger unique acquisition regression"));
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

    private void TestNewSaveSeedsSilvermoonSet()
    {
        IReadOnlyList<StringName> registered = GameSessionTestFactory.GetProcessSnapshot().WorldUniqueGearSetIds;
        _test.True(Contains(registered, SetId), "世界唯一装备注册表应包含银月游侠。");

        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            session.SetRandomStartingSkillSelectorForTests(_ => "archer_aimed_shot");
            Error createError = (Error)session.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "创建新档应完成银月唯一池初始化。");
            if (createError != Error.Ok)
                return;

            WorldRuntimeData world = ReadSessionWorldData(session);
            WorldUniqueEquipmentPoolState pool = world?.UniqueEquipmentPool;
            _test.True(pool != null, "新档应拥有世界唯一装备池。");
            if (pool == null)
                return;

            GearSetDefinition set = session.GetContentCatalogTyped().GetGearSetDefinitionsTyped()[SetId];
            var expected = new HashSet<StringName>(set.MemberItemIds);
            var actual = new HashSet<StringName>();
            var instances = new HashSet<StringName>();
            using var rolls = new EquipmentTraitRollService(session.GetTraitDefsTyped().Values);
            foreach (EquipmentInstanceState instance in pool.SnapshotInstances())
            {
                if (!expected.Contains(instance.item_id))
                    continue;
                actual.Add(instance.item_id);
                _test.True(instances.Add(instance.instance_id), $"银月实例 ID {instance.instance_id} 不得重复。");
                _test.Eq(instance.rarity, (int)EquipmentInstanceState.RarityTier.LEGENDARY, $"{instance.item_id} 应为传奇稀有度。");
                _test.Eq(instance.current_durability, 200, $"{instance.item_id} 应为传奇 200 耐久。");
                _test.True(rolls.ValidateRehydrated(instance), $"{instance.item_id} 的装备 trait 应可重载。");
            }
            _test.Eq(actual.Count, 10, "唯一池应覆盖银月游侠全部十件成员。");
        }
        finally
        {
            CleanupSession(session);
        }
    }

    private void TestBattleLootTransferPersistsAndDoesNotDuplicate()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        GameRuntimeFacade runtime = null;
        try
        {
            session.SetRandomStartingSkillSelectorForTests(_ => "archer_aimed_shot");
            Error createError = (Error)session.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "战利品回归前置应能创建隔离新档。");
            if (createError != Error.Ok)
                return;

            string saveId = session.GetActiveSaveId();
            SetPersistableMainCharacterProfessionRank(session.GetPartyState(), 12);
            EnsureWarehouseCapacity(session.GetPartyState(), 30);
            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            runtime._equipment_drop_service?.Dispose();
            var countingDropService = new CountingEquipmentDropService();
            runtime._equipment_drop_service = countingDropService;

            WorldUniqueEquipmentPoolState pool = runtime
                .GetActiveWorldRuntimeData()
                ?.UniqueEquipmentPool;
            _test.True(pool != null, "正式 runtime 应装载新档唯一装备池。");
            if (pool == null)
                return;

            GearSetDefinition set = session.GetContentCatalogTyped().GetGearSetDefinitionsTyped()[SetId];
            StringName itemId = set.MemberItemIds[0];
            EquipmentInstanceState seeded = FindPoolInstanceByItem(pool, itemId);
            _test.True(seeded != null, "战利品提交前 reserve 应包含目标银月原实例。");
            if (seeded == null)
                return;

            EquipmentInstanceState expected = seeded.DuplicateState();
            int initialPoolCount = pool.RemainingInstanceCount;
            BattleResolutionResult firstResolution = BuildRandomEquipmentResolution(itemId);
            GameRuntimeBattleLootCommitService.BattleLootCommitResult firstCommit =
                BattleLootSettlementTestSteps.StageAndConfirmDefault(runtime, firstResolution, out _);
            _test.True(firstCommit.Ok, "银月唯一装备的正式战利品提交应成功。");
            _test.Eq(firstCommit.CommittedItemCount, 1, "首次请求应提交一件 reserve 原实例。");
            _test.Eq(pool.RemainingInstanceCount, initialPoolCount - 1, "首次提交应只消费一个 reserve 实例。");

            EquipmentInstanceState acquired = FindWarehouseInstance(
                session.GetPartyState().warehouse_state,
                expected.instance_id
            );
            AssertSameEquipmentInstance(expected, acquired, "战利品提交");
            _test.Eq(
                firstResolution.loot_entries.Count == 1
                    ? firstResolution.loot_entries[0].EquipmentInstance?.instance_id
                        ?? new StringName("")
                    : new StringName(""),
                expected.instance_id,
                "战利品结果与仓库应引用同一个 reserve instance_id。"
            );

            BattleResolutionResult repeatResolution = BuildRandomEquipmentResolution(itemId);
            GameRuntimeBattleLootCommitService.BattleLootCommitResult repeatCommit =
                BattleLootSettlementTestSteps.StageAndConfirmDefault(runtime, repeatResolution, out _);
            _test.True(repeatCommit.Ok, "同一银月成员重复请求应以无掉落方式完成。");
            _test.Eq(repeatCommit.CommittedItemCount, 0, "reserve 缺货时不得提交复制品。");
            _test.Eq(pool.RemainingInstanceCount, initialPoolCount - 1, "重复请求不得继续消费唯一池。");
            _test.Eq(
                CountWarehouseInstancesByItem(session.GetPartyState().warehouse_state, itemId),
                1,
                "重复请求后仓库仍只能有一个同 item_id 银月实例。"
            );
            _test.Eq(
                countingDropService.RollItemInstancesCallCount,
                0,
                "银月成员命中或缺货均不得回退到普通装备生成器。"
            );

            _test.Eq(
                (Error)session.CommitRuntimeState("silvermoon_unique_battle_loot_round_trip"),
                Error.Ok,
                "战利品获取状态应可提交到隔离存档。"
            );
            runtime.Dispose();
            runtime = null;
            session.UnloadActiveWorld();
            _test.Eq((Error)session.LoadSave(saveId), Error.Ok, "银月战利品存档应可重新加载。");

            EquipmentInstanceState reloaded = FindWarehouseInstance(
                session.GetPartyState().warehouse_state,
                expected.instance_id
            );
            AssertSameEquipmentInstance(expected, reloaded, "存档重载");
            WorldUniqueEquipmentPoolState reloadedPool = ReadSessionWorldData(session)
                ?.UniqueEquipmentPool;
            _test.True(
                FindPoolInstanceByItem(reloadedPool, itemId) == null,
                "重载后已入仓的银月实例不得重新出现在 reserve。"
            );
            _test.Eq(
                reloadedPool?.RemainingInstanceCount ?? -1,
                initialPoolCount - 1,
                "重载后唯一池计数应保持首次获取后的值。"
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
                    "silvermoon_unique_enemy",
                    "银月唯一掉落测试敌人",
                    "silvermoon_unique_drop",
                    itemId,
                    1,
                    0
                ),
            }
        );
        return result;
    }

    private static bool Contains(IReadOnlyList<StringName> values, StringName expected)
    {
        foreach (StringName value in values)
            if (value == expected)
                return true;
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

    private void AssertSameEquipmentInstance(
        EquipmentInstanceState expected,
        EquipmentInstanceState actual,
        string context
    )
    {
        _test.True(expected != null, $"{context}：expected 实例不能为空。");
        _test.True(actual != null, $"{context}：actual 实例不能为空。");
        if (expected == null || actual == null)
            return;
        _test.Eq(actual.instance_id, expected.instance_id, $"{context}：instance_id 应保持。");
        _test.Eq(actual.item_id, expected.item_id, $"{context}：item_id 应保持。");
        _test.Eq(actual.rarity, expected.rarity, $"{context}：rarity 应保持。");
        _test.Eq(
            actual.current_durability,
            expected.current_durability,
            $"{context}：current_durability 应保持。"
        );
        _test.Eq(actual.trait_instances.Count, expected.trait_instances.Count, $"{context}：trait 数量应保持。");
        int traitCount = Math.Min(actual.trait_instances.Count, expected.trait_instances.Count);
        for (int index = 0; index < traitCount; index++)
        {
            TraitInstanceState expectedTrait = expected.trait_instances[index];
            TraitInstanceState actualTrait = actual.trait_instances[index];
            _test.True(actualTrait != null && expectedTrait != null, $"{context}：trait[{index}] 不能为空。");
            if (actualTrait == null || expectedTrait == null)
                continue;
            _test.Eq(actualTrait.trait_instance_id, expectedTrait.trait_instance_id, $"{context}：trait[{index}] instance id 应保持。");
            _test.Eq(actualTrait.trait_id, expectedTrait.trait_id, $"{context}：trait[{index}] id 应保持。");
            _test.Eq(actualTrait.rank, expectedTrait.rank, $"{context}：trait[{index}] rank 应保持。");
            _test.Eq(actualTrait.stacks, expectedTrait.stacks, $"{context}：trait[{index}] stacks 应保持。");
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
