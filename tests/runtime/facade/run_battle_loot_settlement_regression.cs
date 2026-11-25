using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

// 战后战利品结算窗口（docs/proposals/inventory/battle_loot_settlement_window.md）：
// 胜利后掉落进入持久化的待领取批次，玩家确认时才按共享仓库容量入库。
public partial class run_battle_loot_settlement_regression : LifecycleTestSceneTree
{
    private const string TestWorldConfig = "test";
    private const string MainMemberId = "player_sword_01";
    private const string FillerItemId = "bronze_sword";
    private const string StackItemId = "iron_ore";
    private const string EquipmentItemId = "leather_cap";
    private const string UniqueItemId = "acc_phoenix_rebirth_necklace";

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestRitualForcedSettlementAndPersistenceRetry();
        TestSelectionCapacityDiscardAndReload();
        TestDefaultSettlementReturnsLeftUniqueAndRollsBackOnPersistFailure();
        TestEquipmentComparisonAndSelectedLootAcrossReload();
        RequestTestExit(_test.Finish("Battle loot settlement regression"));
    }

    private void TestEquipmentComparisonAndSelectedLootAcrossReload()
    {
        GameSession session = CreateTestSession();
        if (session == null)
            return;
        GameRuntimeFacade facade = null;
        try
        {
            PartyState party = session.GetPartyState();
            EquipmentState equipped = party.GetMemberState(MainMemberId).equipment_state;
            EquipmentInstanceState sword = EquipmentInstanceState.CreateInstance(
                "bronze_sword", session.AllocateEquipmentInstanceId());
            EquipmentInstanceState cap = EquipmentInstanceState.CreateInstance(
                "leather_cap", session.AllocateEquipmentInstanceId());
            _test.True(equipped.SetEquippedEntry("main_hand", sword.item_id, new StringName[] { "main_hand" }, sword),
                "预置的短剑应装备在主手。");
            _test.True(equipped.SetEquippedEntry("head", cap.item_id, new StringName[] { "head" }, cap),
                "预置的皮革护帽应装备在头部。");
            equipped.ClearSlot("body");
            _test.Eq(session.SetPartyState(party), (int)Error.Ok, "装备对比需要合法的当前队伍存档。");

            EquipmentInstanceState bowDrop = EquipmentInstanceState.CreateInstance(
                "ash_longbow", session.AllocateEquipmentInstanceId());
            bowDrop.rarity = sword.rarity + 1;
            EquipmentInstanceState capDrop = EquipmentInstanceState.CreateInstance(
                "leather_cap", session.AllocateEquipmentInstanceId());
            EquipmentInstanceState armorDrop = EquipmentInstanceState.CreateInstance(
                "leather_jerkin", session.AllocateEquipmentInstanceId());
            BattleLootEntry[] drops = new[] { bowDrop, capDrop, armorDrop }
                .Select(instance => BattleLootEntry.CreateEquipmentInstance(
                    BattleLootSourceKind.EnemyUnit, "enemy_wolf", "狼", instance.instance_id, instance))
                .ToArray();

            facade = new GameRuntimeFacade();
            facade.Setup(session);
            _test.True(FinalizeVictoryWithLoot(facade, drops), $"装备掉落应形成待领取批次：{facade.GetStatusText()}");
            BattleLootSettlementWindowData window = facade.GetBattleLootSettlementWindowDataTyped();
            _test.True(window.Available, "结算窗口应提供可展示的待领取装备。");

            BattleLootSettlementEntrySnapshot bow = window.PendingEntries.Single(entry => entry.InstanceId == bowDrop.instance_id);
            BattleLootSettlementEntrySnapshot matchingCap = window.PendingEntries.Single(entry => entry.InstanceId == capDrop.instance_id);
            BattleLootSettlementEntrySnapshot emptySlot = window.PendingEntries.Single(entry => entry.InstanceId == armorDrop.instance_id);
            _test.True(bow.EquipmentStatsSummary.Contains("射程 4格"), "长弓条目应显示正式武器射程。");
            _test.True(bow.EquipmentComparisonSummary.Contains("品质 +1") && bow.EquipmentComparisonSummary.Contains("射程 +3"),
                "对比主手短剑时应显示品质和射程的增量。");
            _test.True(matchingCap.EquipmentComparisonSummary.Contains("属性相近"), "等品质同款护帽应显示属性相近。");
            _test.True(emptySlot.EquipmentComparisonSummary.Contains("当前空槽"), "当前无护甲时应明确展示空槽。");
            _test.False(WarehouseHoldsInstance(facade.GetPartyState(), bowDrop.instance_id), "查看装备差异不能提前入库。");

            RuntimeCommandResult claimed = facade.CommandConfirmBattleLootTyped(
                new[] { bow.EntryId }, System.Array.Empty<BattleLootDiscardRef>());
            _test.True(claimed.Ok, $"应能只领取选中的长弓：{claimed.Message}");
            PartyState settled = facade.GetPartyState();
            _test.True(WarehouseHoldsInstance(settled, bowDrop.instance_id), "被选中的长弓应以原实例入库。");
            _test.False(WarehouseHoldsInstance(settled, capDrop.instance_id), "未选中的护帽不应入库。");
            _test.False(WarehouseHoldsInstance(settled, armorDrop.instance_id), "未选中的护甲不应入库。");
            _test.Eq(settled.GetMemberState(MainMemberId).equipment_state.GetEquippedInstanceId("main_hand"),
                sword.instance_id, "领取对比物品不会替换原有的已装备实例。");
            _test.False(facade.GetBattleLootSettlementWindowDataTyped().Available, "领取后结算窗口应关闭。");

            string saveId = session.GetActiveSaveId();
            facade.Dispose();
            facade = null;
            _test.Eq(session.LoadSave(saveId), (int)Error.Ok, "装备领取结果应能通过正式存档恢复。");
            PartyState reloaded = session.GetPartyState();
            _test.True(WarehouseHoldsInstance(reloaded, bowDrop.instance_id), "重新载入应保留已领取的长弓实例。");
            _test.Eq(reloaded.GetMemberState(MainMemberId).equipment_state.GetEquippedInstanceId("main_hand"),
                sword.instance_id, "重新载入应保留对比时的原装备实例。");
            _test.False(reloaded.HasPendingBattleLoot, "重新载入不应重复恢复已经确认的批次。");
        }
        finally
        {
            facade?.Dispose();
            CleanupSession(session);
        }
    }

    private void TestSelectionCapacityDiscardAndReload()
    {
        GameSession gameSession = CreateTestSession();
        if (gameSession == null)
            return;
        GameRuntimeFacade facade = null;
        GameSession reloadedSession = null;
        GameRuntimeFacade reloadedFacade = null;
        try
        {
            List<StringName> fillerIds = FillWarehouseToOneFreeSlot(gameSession, out int capacity);
            facade = new GameRuntimeFacade();
            facade.Setup(gameSession);
            facade.SetUniqueEquipmentDropRollRangeForTesting((_, max) => max);
            int poolCountBefore = facade.GetActiveWorldRuntimeData()?.UniqueEquipmentPool?.RemainingInstanceCount ?? -1;

            bool finalized = FinalizeVictoryWithLoot(facade, gameSession, out StringName equipmentInstanceId);
            _test.True(finalized, $"带掉落的胜利应能完成结算，状态：{facade.GetStatusText()}");
            PartyState party = facade.GetPartyState();
            _test.Eq(MeasureWarehouse(party).Used, capacity - 1, "掉落不应在战斗结算阶段直接进入共享仓库。");
            PendingBattleLootState pending = party.PendingBattleLoot;
            _test.Eq(pending?.Entries.Count ?? -1, 3, "胜利掉落应整理为三条待领取：堆叠、普通装备与唯一装备。");
            _test.Eq(facade.GetActiveModalId(), "battle_loot", "胜利结算后应弹出战利品结算窗口。");
            _test.Eq(
                facade.GetActiveWorldRuntimeData()?.UniqueEquipmentPool?.RemainingInstanceCount ?? -1,
                poolCountBefore - 1,
                "唯一装备掉落应在结算阶段从唯一池取出并放入待领取批次。"
            );
            List<StringName> allEntryIds = EntryIds(pending);
            StringName uniqueInstanceId = FindEntryInstanceId(pending, UniqueItemId);

            var notifications = new List<string>();
            BeginBattleWhilePending(facade, notifications);
            _test.True(
                notifications.Count == 1 && notifications[0] == "failed",
                "存在待领取战利品时不得开始新的战斗。"
            );
            _test.True(
                facade.GetStatusText().Contains("战利品结算"),
                $"开战被拒时应提示先完成战利品结算，实际：{facade.GetStatusText()}"
            );
            _test.Eq(facade.GetActiveModalId(), "battle_loot", "开战被拒不应关闭战利品结算窗口。");

            reloadedSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            int loadError = reloadedSession.LoadSave(gameSession.GetActiveSaveId());
            _test.Eq(loadError, (int)Error.Ok, "带待领取批次的存档应能重新加载。");
            PendingBattleLootState reloadedPending = reloadedSession.GetPartyState()?.PendingBattleLoot;
            _test.Eq(reloadedPending?.Entries.Count ?? -1, 3, "读档后待领取批次应完整保留。");
            _test.Eq(
                FindEntryInstanceId(reloadedPending, UniqueItemId),
                uniqueInstanceId,
                "读档后唯一装备应保持原 instance_id。"
            );
            reloadedFacade = new GameRuntimeFacade();
            reloadedFacade.Setup(reloadedSession);
            reloadedFacade.PresentPendingRewardIfReady();
            _test.Eq(reloadedFacade.GetActiveModalId(), "battle_loot", "读档后应重新弹出战利品结算窗口。");
            reloadedFacade.Dispose();
            reloadedFacade = null;

            BattleLootSettlementPreviewSnapshot overPreview =
                facade.PreviewBattleLootSettlementTyped(allEntryIds, System.Array.Empty<BattleLootDiscardRef>());
            _test.True(overPreview.Ok && !overPreview.Fits, "只剩 1 格时全拿三条应预览为超容。");
            _test.Eq(overPreview.UsedSlotsAfter, capacity + 2, "超容预览应给出确认后的精确占用。");

            RuntimeCommandResult rejected =
                facade.CommandConfirmBattleLootTyped(allEntryIds, System.Array.Empty<BattleLootDiscardRef>());
            _test.False(rejected.Ok, "超容选择应被拒绝。");
            PartyState afterReject = facade.GetPartyState();
            _test.Eq(MeasureWarehouse(afterReject).Used, capacity - 1, "超容拒绝不得部分入库。");
            _test.True(afterReject.HasPendingBattleLoot, "超容拒绝后待领取批次应保留。");

            var discards = new[]
            {
                new BattleLootDiscardRef(FillerItemId, fillerIds[0]),
                new BattleLootDiscardRef(FillerItemId, fillerIds[1]),
            };
            BattleLootSettlementPreviewSnapshot fitPreview =
                facade.PreviewBattleLootSettlementTyped(allEntryIds, discards);
            _test.True(fitPreview.Fits, $"丢弃两件仓库装备后应能全部带走：{fitPreview.Message}");
            RuntimeCommandResult accepted = facade.CommandConfirmBattleLootTyped(allEntryIds, discards);
            _test.True(accepted.Ok, $"丢弃腾位后的结算应成功：{accepted.Message}");
            PartyState settled = facade.GetPartyState();
            _test.Eq(MeasureWarehouse(settled).Used, capacity, "全部带走后仓库应正好满。");
            _test.False(WarehouseHoldsInstance(settled, fillerIds[0]), "勾选丢弃的仓库装备应被移除。");
            _test.True(WarehouseHoldsInstance(settled, equipmentInstanceId), "普通装备应以原实例入库。");
            _test.True(WarehouseHoldsInstance(settled, uniqueInstanceId), "唯一装备应以原实例入库。");
            _test.Eq(CountStack(settled, StackItemId), 5, "堆叠掉落应按数量入库。");
            _test.False(settled.HasPendingBattleLoot, "确认后待领取批次应清空。");
            _test.Eq(facade.GetActiveModalId(), "", "确认后应关闭战利品结算窗口。");
        }
        finally
        {
            reloadedFacade?.Dispose();
            facade?.Dispose();
            CleanupSession(reloadedSession);
            CleanupSession(gameSession);
        }
    }

    private void TestDefaultSettlementReturnsLeftUniqueAndRollsBackOnPersistFailure()
    {
        GameSession gameSession = CreateTestSession();
        if (gameSession == null)
            return;
        GameRuntimeFacade facade = null;
        try
        {
            FillWarehouseToOneFreeSlot(gameSession, out int capacity);
            facade = new GameRuntimeFacade();
            facade.Setup(gameSession);
            facade.SetUniqueEquipmentDropRollRangeForTesting((_, max) => max);
            WorldUniqueEquipmentPoolState pool = facade.GetActiveWorldRuntimeData()?.UniqueEquipmentPool;
            int poolCountBefore = pool?.RemainingInstanceCount ?? -1;

            _test.True(
                FinalizeVictoryWithLoot(facade, gameSession, out _),
                $"前置：带掉落的胜利应能完成结算，状态：{facade.GetStatusText()}"
            );
            StringName uniqueInstanceId = FindEntryInstanceId(facade.GetPartyState().PendingBattleLoot, UniqueItemId);

            gameSession.fail_payload_write = true;
            RuntimeCommandResult failed = facade.CommandConfirmBattleLootDefaultTyped();
            gameSession.fail_payload_write = false;
            _test.False(failed.Ok, "存档写入失败时结算应失败。");
            PartyState afterFailure = facade.GetPartyState();
            _test.True(afterFailure.HasPendingBattleLoot, "存档失败回滚后待领取批次应保留，可重新确认。");
            _test.Eq(MeasureWarehouse(afterFailure).Used, capacity - 1, "存档失败回滚后仓库不应变化。");
            _test.Eq(
                facade.GetActiveWorldRuntimeData()?.UniqueEquipmentPool?.RemainingInstanceCount ?? -1,
                poolCountBefore - 1,
                "存档失败回滚后唯一装备不应提前退回唯一池。"
            );

            RuntimeCommandResult settled = facade.CommandConfirmBattleLootDefaultTyped();
            _test.True(settled.Ok, $"默认结算应成功：{settled.Message}");
            PartyState after = facade.GetPartyState();
            _test.Eq(MeasureWarehouse(after).Used, capacity, "默认选择应按顺序填满剩余空位。");
            _test.Eq(CountStack(after, StackItemId), 5, "默认选择应先拿第一条（堆叠）。");
            _test.False(WarehouseHoldsInstance(after, uniqueInstanceId), "放不下的唯一装备不应入库。");
            WorldUniqueEquipmentPoolState poolAfter = facade.GetActiveWorldRuntimeData()?.UniqueEquipmentPool;
            _test.Eq(poolAfter?.RemainingInstanceCount ?? -1, poolCountBefore, "未拿取的唯一原实例应退回唯一池。");
            _test.True(PoolContainsInstance(poolAfter, uniqueInstanceId), "退回唯一池的应是原 instance_id。");
        }
        finally
        {
            gameSession.fail_payload_write = false;
            facade?.Dispose();
            CleanupSession(gameSession);
        }
    }

    private void TestRitualForcedSettlementAndPersistenceRetry()
    {
        GameSession session = CreateTestSession();
        if (session == null) return;
        GameRuntimeFacade facade = null;
        try
        {
            facade = new GameRuntimeFacade();
            facade.Setup(session);
            PartyState party = facade.GetPartyState();
            var state = new BattleState { phase = "battle_ended", timeline = new BattleTimelineState() };
            var hero = BattleTestFixture.BuildUnit("ritual_owner", "player", Vector2I.Zero);
            hero.source_member_id = MainMemberId;
            hero.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
            hero.SetCurrentHp(100);
            hero.SetEquipmentView(party.GetMemberState(MainMemberId).equipment_state);
            state.SetUnit(hero);
            state.ally_unit_ids.Add(hero.unit_id);
            state.SetPartyBackpackView(party.warehouse_state);
            facade.PrepareBattleStart(new EncounterAnchorData { entity_id = "ritual_end_test", display_name = "仪式结算测试" });
            facade.GetBattleRuntime().SetupStateForTests(state);
            facade.SetRuntimeBattleState(state);
            hero.EquipmentRitualState = new BattleEquipmentRitualState
            {
                Phase = BattleEquipmentRitualPhase.Active, Token = "ritual-end-test", ExpiresAtTu = 300,
                FrozenSaveAbilityValue = 10, FrozenSaveAbilityModifier = 0, FrozenSaveBonus = 0,
                Profile = new EquipmentRitualProfileDefinition
                {
                    OrdinaryAttackSkillId = "equipment_abyss_gazer_tentacle",
                    EndSaveAbility = "constitution", EndSaveDc = 15, HpMaxPenalty = 10,
                },
            };
            BattleResolutionResult result = BattleObjectiveTestFactory.CreateEliminationResolution("player");
            result.battle_id = "ritual_finalization_retry";
            // Seed 1 begins with a natural 6, so the real frozen Con DC15 end save fails.
            TrueRandomSeedService.ConfigureDeterministicForTests(1);
            session.fail_payload_write = true;
            bool first = facade.FinalizeBattleResolution(result);
            _test.False(first, "持久化失败应保留可重试的战后结算。");
            _test.Eq(hero.EquipmentRitualState.Phase, BattleEquipmentRitualPhase.Settled,
                "即使持久化失败，战斗结束也必须已经强制完成仪式结算。");
            _test.Eq(hero.PersistentHpMaxPenalty, 10, "强制结束必须通过真实Con失败产生余痕。");
            _test.Eq(hero.attribute_snapshot.GetValue(AttributeService.HP_MAX), 90, "仪式结束只扣一次生命上限。");
            _test.Eq(facade.GetPartyState().GetMemberState(MainMemberId).progression.PersistentHpMaxPenalty, 0,
                "持久化失败应回滚正式角色余痕写回。");
            session.fail_payload_write = false;
            bool retry = facade.FinalizeBattleResolution(result);
            _test.True(retry, $"同一战后结算应能重试成功：{facade.GetStatusText()}");
            _test.Eq(facade.GetPartyState().GetMemberState(MainMemberId).progression.PersistentHpMaxPenalty, 10,
                "仪式强制settle必须先于正式writeback，重试应发布该余痕。");
            _test.Eq(hero.attribute_snapshot.GetValue(AttributeService.HP_MAX), 90, "重试不能再次扣除生命上限。");
        }
        finally
        {
            TrueRandomSeedService.ClearDeterministicForTests();
            if (session != null) session.fail_payload_write = false;
            facade?.Dispose();
            CleanupSession(session);
        }
    }

    private bool FinalizeVictoryWithLoot(
        GameRuntimeFacade facade,
        GameSession gameSession,
        out StringName equipmentInstanceId
    )
    {
        equipmentInstanceId = gameSession.AllocateEquipmentInstanceId();
        return FinalizeVictoryWithLoot(facade, new[]
        {
            BattleLootEntry.CreateItem(BattleLootSourceKind.EnemyUnit, "enemy_wolf", "狼", "drop_ore", StackItemId, 5),
            BattleLootEntry.CreateEquipmentInstance(
                BattleLootSourceKind.EnemyUnit,
                "enemy_wolf",
                "狼",
                "drop_cap",
                EquipmentInstanceState.CreateInstance(EquipmentItemId, equipmentInstanceId)
            ),
            BattleLootEntry.CreateRandomEquipment(BattleLootSourceKind.EnemyUnit, "enemy_wolf", "狼", "drop_unique", UniqueItemId, 1, 0),
        });
    }

    private static bool FinalizeVictoryWithLoot(GameRuntimeFacade facade, IReadOnlyList<BattleLootEntry> drops)
    {
        PartyState party = facade.GetPartyState();
        BattleState battleState = new()
        {
            phase = "battle_ended",
            timeline = new BattleTimelineState(),
        };
        BattleUnitState hero = new BattleUnitState()
        {
            unit_id = "hero_unit",
            source_member_id = MainMemberId,
            display_name = MainMemberId,
            faction_id = "player",
            control_mode = "manual",
        }.WithCombatResourcesForTest(hp: 18, mp: 0, isAlive: true);
        hero.SetEquipmentView(party.GetMemberState(MainMemberId).equipment_state);
        battleState.ally_unit_ids.Add(hero.unit_id);
        battleState.SetUnit(hero);
        battleState.SetPartyBackpackView(party.warehouse_state);
        facade.PrepareBattleStart(new EncounterAnchorData { entity_id = "test_encounter", display_name = "战利品结算测试" });
        facade.GetBattleRuntime().SetupStateForTests(battleState);
        facade.SetRuntimeBattleState(battleState);

        BattleResolutionResult result = BattleObjectiveTestFactory.CreateEliminationResolution("player");
        result.battle_id = "battle_loot_settlement_test";
        result.SetLootEntries(drops);
        return facade.FinalizeBattleResolution(result);
    }

    private static void BeginBattleWhilePending(GameRuntimeFacade facade, List<string> notifications)
    {
        StringName state = facade.BeginBattleStart(
            new EncounterAnchorData { entity_id = "next_encounter", display_name = "下一场遭遇" },
            1,
            new GDictionary()
        );
        notifications.Add(state.ToString());
    }

    private List<StringName> FillWarehouseToOneFreeSlot(GameSession gameSession, out int capacity)
    {
        PartyState party = gameSession.GetPartyState();
        party.warehouse_state = new WarehouseState();
        (_, capacity) = MeasureWarehouse(party);
        var fillerIds = new List<StringName>();
        for (int index = 0; index < capacity - 1; index++)
        {
            StringName id = gameSession.AllocateEquipmentInstanceId();
            fillerIds.Add(id);
            party.warehouse_state.AddEquipmentInstance(EquipmentInstanceState.CreateInstance(FillerItemId, id));
        }
        _test.True(capacity >= 3, $"前置：测试队伍仓库容量至少 3 格，实际 {capacity}。");
        _test.Eq(gameSession.SetPartyState(party), (int)Error.Ok, "前置：接近满的仓库应能写回会话。");
        return fillerIds;
    }

    private static List<StringName> EntryIds(PendingBattleLootState pending)
    {
        var ids = new List<StringName>();
        foreach (PendingBattleLootEntryState entry in pending?.Entries ?? System.Array.Empty<PendingBattleLootEntryState>())
            ids.Add(entry.EntryId);
        return ids;
    }

    private static StringName FindEntryInstanceId(PendingBattleLootState pending, StringName itemId)
    {
        foreach (PendingBattleLootEntryState entry in pending?.Entries ?? System.Array.Empty<PendingBattleLootEntryState>())
        {
            if (entry.ItemId == itemId && entry.IsEquipmentInstance)
                return entry.EquipmentInstanceId;
        }
        return "";
    }

    private static bool WarehouseHoldsInstance(PartyState party, StringName instanceId)
    {
        foreach (EquipmentInstanceState instance in party.warehouse_state.GetNonEmptyEquipmentInstancesTyped())
        {
            if (instance.instance_id == instanceId)
                return true;
        }
        return false;
    }

    private static int CountStack(PartyState party, StringName itemId)
    {
        int total = 0;
        foreach (WarehouseStackState stack in party.warehouse_state.GetNonEmptyStacksTyped())
        {
            if (stack.item_id == itemId)
                total += stack.quantity;
        }
        return total;
    }

    private static bool PoolContainsInstance(WorldUniqueEquipmentPoolState pool, StringName instanceId)
    {
        foreach (EquipmentInstanceState instance in pool?.SnapshotInstances() ?? System.Array.Empty<EquipmentInstanceState>())
        {
            if (instance?.instance_id == instanceId)
                return true;
        }
        return false;
    }

    private static (int Used, int Capacity) MeasureWarehouse(PartyState partyState)
    {
        using var warehouse = new PartyWarehouseService();
        warehouse.Setup(partyState);
        return (warehouse.GetUsedSlots(), warehouse.GetTotalCapacity());
    }

    private GameSession CreateTestSession()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        gameSession.ClearPersistedGame();
        int createError = gameSession.CreateNewSave(TestWorldConfig);
        _test.Eq(createError, (int)Error.Ok, "测试会话应能创建测试世界存档。");
        if (createError == (int)Error.Ok)
        {
            PartyState party = gameSession.GetPartyState();
            SetPersistableMainCharacterProfessionRank(party, 12);
            _test.Eq(gameSession.SetPartyState(party), (int)Error.Ok, "测试会话应能写回满足唯一装备门槛的主角职阶。");
            return gameSession;
        }
        CleanupSession(gameSession);
        return null;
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
                throw new System.InvalidOperationException($"Failed to append promotion record to rank {nextRank}.");
            progress.character_level++;
        }
    }

    private static void CleanupSession(GameSession gameSession)
    {
        if (gameSession == null)
            return;
        gameSession.ClearPersistedGame();
        gameSession.Free();
    }
}
