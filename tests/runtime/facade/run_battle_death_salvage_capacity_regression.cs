using System.Collections.Generic;
using Godot;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

// F1（docs/reviews/2026-10-17_equipment_architecture_claude_review.md）：
// 非主角阵亡时的装备回收不得让下一场“无消耗”战斗的结算回写失败：
// 遗物进入待领取批次，由战利品结算窗口在容量内确认入库。
public partial class run_battle_death_salvage_capacity_regression : LifecycleTestSceneTree
{
    private const string TestWorldConfig = "test";
    private const string MainMemberId = "player_sword_01";
    private const string AllyMemberId = "ally_guard_01";
    private const string FillerItemId = "bronze_sword";
    private const string UniqueNecklaceItemId = "acc_phoenix_rebirth_necklace";

    // 第三件取自世界唯一池，用来验证溢出的唯一原实例退回隐藏储备池。
    private static readonly (EquipmentSlotKind Slot, string ItemId)[] AllyLoadout =
    {
        (EquipmentSlotKind.Head, "leather_cap"),
        (EquipmentSlotKind.Body, "leather_jerkin"),
        (EquipmentSlotKind.Necklace, UniqueNecklaceItemId),
    };

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestDeathSalvageDoesNotBlockNextBattleWriteback();
        RequestTestExit(_test.Finish("Battle death salvage capacity regression"));
    }

    private void TestDeathSalvageDoesNotBlockNextBattleWriteback()
    {
        GameSession gameSession = CreateTestSession();
        if (gameSession == null)
            return;

        GameRuntimeFacade firstFacade = null;
        GameRuntimeFacade secondFacade = null;
        try
        {
            WorldRuntimeData worldData = ReadSessionWorldData(gameSession);
            WorldUniqueEquipmentPoolState sessionPool = worldData?.UniqueEquipmentPool;
            _test.True(sessionPool != null, "前置：新档应初始化世界唯一装备池。");
            if (sessionPool == null)
                return;
            int poolCountBeforeTake = sessionPool.RemainingInstanceCount;
            _test.True(
                sessionPool.TryTakeReserveByItem(
                    UniqueNecklaceItemId,
                    out EquipmentInstanceState uniqueNecklace
                ),
                "前置：唯一池应能取出凤凰项链原实例。"
            );
            if (uniqueNecklace == null)
                return;
            _test.Eq(
                gameSession.SetWorldData(worldData),
                (int)Error.Ok,
                "前置：取出唯一实例后的世界数据应能写回。"
            );

            PartyState partyState = gameSession.GetPartyState();
            PartyMemberState allyState = BuildPartyMember(AllyMemberId, "护卫");
            var allyInstanceIds = new List<StringName>();
            foreach ((EquipmentSlotKind slotKind, string itemId) in AllyLoadout)
            {
                StringName slotId = EquipmentRules.ToStringName(slotKind);
                EquipmentInstanceState instance = itemId == UniqueNecklaceItemId
                    ? uniqueNecklace
                    : EquipmentInstanceState.CreateInstance(
                        itemId,
                        gameSession.AllocateEquipmentInstanceId()
                    );
                allyInstanceIds.Add(instance.instance_id);
                _test.True(
                    allyState.equipment_state.SetEquippedEntry(
                        slotId,
                        itemId,
                        new[] { slotId },
                        instance
                    ),
                    $"前置：队友应能装备 {itemId}。"
                );
            }
            partyState.SetMemberState(allyState);
            partyState.active_member_ids = new GStringNameArray { MainMemberId, AllyMemberId };
            partyState.reserve_member_ids = new GStringNameArray();
            partyState.main_character_member_id = MainMemberId;

            (int usedBeforeFill, int capacity) = MeasureWarehouse(partyState);
            _test.True(capacity > 1, $"前置：测试队伍应有可用仓库容量，实际 {capacity}。");
            for (int used = usedBeforeFill; used < capacity - 1; used++)
            {
                partyState.warehouse_state.AddEquipmentInstance(
                    EquipmentInstanceState.CreateInstance(
                        FillerItemId,
                        gameSession.AllocateEquipmentInstanceId()
                    )
                );
            }
            (int usedAfterFill, _) = MeasureWarehouse(partyState);
            _test.Eq(usedAfterFill, capacity - 1, "前置：仓库应只剩 1 格空位。");

            int persistError = gameSession.SetPartyState(partyState);
            _test.Eq(persistError, (int)Error.Ok, "前置：带装队友与接近满的仓库应能持久化。");
            if (persistError != (int)Error.Ok)
                return;

            firstFacade = new GameRuntimeFacade();
            firstFacade.Setup(gameSession);
            PartyState firstBattleParty = firstFacade.GetPartyState();
            PrepareBattleResolutionContext(
                firstFacade,
                firstBattleParty,
                new[]
                {
                    BuildAllyUnit("hero_unit", firstBattleParty.GetMemberState(MainMemberId), true, 18),
                    BuildAllyUnit("ally_unit", firstBattleParty.GetMemberState(AllyMemberId), false, 0),
                }
            );
            bool firstFinalized = firstFacade.FinalizeBattleResolution(
                BuildResolutionResult("battle_death_salvage_first")
            );
            _test.True(
                firstFinalized,
                $"前置：队友阵亡的第一场战斗应能完成结算，状态：{firstFacade.GetStatusText()}"
            );

            PartyState afterFirstBattle = firstFacade.GetPartyState();
            PartyMemberState deadAlly = afterFirstBattle.GetMemberState(AllyMemberId);
            _test.True(deadAlly?.is_dead == true, "前置：非主角阵亡后应被标记为真实死亡。");
            _test.Eq(
                deadAlly?.equipment_state?.GetEquippedCount() ?? -1,
                0,
                "阵亡回收后，成员身上不应保留装备。"
            );
            (int usedAfterFinalize, _) = MeasureWarehouse(afterFirstBattle);
            _test.Eq(
                usedAfterFinalize,
                capacity - 1,
                "阵亡回收不应在战斗结算阶段直接入库，共享仓库占用应保持不变。"
            );
            PendingBattleLootState pending = afterFirstBattle.PendingBattleLoot;
            _test.Eq(pending?.Entries.Count ?? -1, AllyLoadout.Length, "阵亡队员的全部装备应进入待领取批次。");
            for (int index = 0; index < (pending?.Entries.Count ?? 0) && index < allyInstanceIds.Count; index++)
            {
                PendingBattleLootEntryState entry = pending.Entries[index];
                _test.True(
                    entry.OriginKind == PendingBattleLootOriginKind.DeathSalvage
                        && entry.OriginId == AllyMemberId
                        && entry.EquipmentInstanceId == allyInstanceIds[index],
                    $"第 {index + 1} 条待领取应是阵亡队员按槽位顺序取下的原实例。"
                );
            }
            _test.Eq(
                firstFacade.GetActiveModalId(),
                "battle_loot",
                "战斗结算后应弹出战利品结算窗口。"
            );

            RuntimeCommandResult settlement = firstFacade.CommandConfirmBattleLootDefaultTyped();
            _test.True(settlement.Ok, $"默认战利品结算应成功，实际：{settlement.Message}");
            PartyState afterSettlement = firstFacade.GetPartyState();
            (int usedAfterSalvage, int capacityAfterSalvage) = MeasureWarehouse(afterSettlement);
            _test.Eq(
                usedAfterSalvage,
                capacityAfterSalvage,
                "默认结算只应填满剩余空位，不得超出共享仓库容量。"
            );
            AssertWarehouseHoldsInstance(afterSettlement, allyInstanceIds[0], true, "第一件（头部）");
            AssertWarehouseHoldsInstance(afterSettlement, allyInstanceIds[1], false, "第二件（身躯）");
            AssertWarehouseHoldsInstance(afterSettlement, allyInstanceIds[2], false, "第三件（项链）");
            _test.False(afterSettlement.HasPendingBattleLoot, "确认结算后待领取批次应清空。");
            WorldUniqueEquipmentPoolState stagedPool =
                ReadSessionWorldData(gameSession)?.UniqueEquipmentPool;
            _test.Eq(
                stagedPool?.RemainingInstanceCount ?? -1,
                poolCountBeforeTake,
                "未拿取的世界唯一原实例应退回唯一池，并随结算写回会话。"
            );
            _test.True(
                PoolContainsInstance(stagedPool, allyInstanceIds[2]),
                "退回唯一池的应是阵亡队员身上的原实例 ID。"
            );

            firstFacade.Dispose();
            firstFacade = null;

            secondFacade = new GameRuntimeFacade();
            secondFacade.Setup(gameSession);
            PartyState secondBattleParty = secondFacade.GetPartyState();
            PrepareBattleResolutionContext(
                secondFacade,
                secondBattleParty,
                new[]
                {
                    BuildAllyUnit("hero_unit", secondBattleParty.GetMemberState(MainMemberId), true, 18),
                }
            );
            bool secondFinalized = secondFacade.FinalizeBattleResolution(
                BuildResolutionResult("battle_death_salvage_second")
            );
            _test.True(
                secondFinalized,
                "阵亡回收后，下一场无消耗战斗应能完成结算；"
                    + $"首场后仓库 used={usedAfterSalvage} capacity={capacityAfterSalvage}，"
                    + $"状态：{secondFacade.GetStatusText()}"
            );
        }
        finally
        {
            secondFacade?.Dispose();
            firstFacade?.Dispose();
            CleanupSession(gameSession);
        }
    }

    private void AssertWarehouseHoldsInstance(
        PartyState partyState,
        StringName instanceId,
        bool expected,
        string label
    )
    {
        bool found = false;
        foreach (
            EquipmentInstanceState instance in partyState.warehouse_state.GetNonEmptyEquipmentInstancesTyped()
        )
        {
            if (instance.instance_id == instanceId)
                found = true;
        }
        _test.Eq(
            found,
            expected,
            expected
                ? $"阵亡回收应按槽位顺序把{label}装备放入剩余空位。"
                : $"放不下的{label}装备不应超容进入共享仓库。"
        );
    }

    private static WorldRuntimeData ReadSessionWorldData(GameSession session)
    {
        using GodotProjectionLease<Godot.Collections.Dictionary> lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }

    private static bool PoolContainsInstance(WorldUniqueEquipmentPoolState pool, StringName instanceId)
    {
        foreach (EquipmentInstanceState instance in pool?.SnapshotInstances()
            ?? System.Array.Empty<EquipmentInstanceState>())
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
            return gameSession;
        CleanupSession(gameSession);
        return null;
    }

    private static void CleanupSession(GameSession gameSession)
    {
        if (gameSession == null)
            return;
        gameSession.ClearPersistedGame();
        gameSession.Free();
    }

    // 与正式开战一致：背包视图复制自当前共享仓库，单位装备视图复制自成员装备。
    private static void PrepareBattleResolutionContext(
        GameRuntimeFacade facade,
        PartyState partyState,
        IEnumerable<BattleUnitState> allyUnits
    )
    {
        BattleState battleState = new()
        {
            phase = "battle_ended",
            timeline = new BattleTimelineState(),
        };
        foreach (BattleUnitState allyUnit in allyUnits)
        {
            battleState.ally_unit_ids.Add(allyUnit.unit_id);
            battleState.SetUnit(allyUnit);
        }
        battleState.SetPartyBackpackView(partyState.warehouse_state);
        EncounterAnchorData encounterAnchor = new()
        {
            entity_id = "test_encounter",
            display_name = "阵亡回收容量测试",
        };
        facade.PrepareBattleStart(encounterAnchor);
        facade.GetBattleRuntime().SetupStateForTests(battleState);
        facade.SetRuntimeBattleState(battleState);
    }

    private static BattleResolutionResult BuildResolutionResult(StringName battleId)
    {
        BattleResolutionResult result =
            BattleObjectiveTestFactory.CreateEliminationResolution("player");
        result.battle_id = battleId;
        return result;
    }

    private static BattleUnitState BuildAllyUnit(
        StringName unitId,
        PartyMemberState memberState,
        bool isAlive,
        int currentHp
    )
    {
        BattleUnitState unit = new BattleUnitState()
        {
            unit_id = unitId,
            source_member_id = memberState.member_id,
            display_name = memberState.member_id.ToString(),
            faction_id = "player",
            control_mode = "manual",
        }.WithCombatResourcesForTest(
            hp: currentHp,
            mp: 0,
            isAlive: isAlive
        );
        unit.SetEquipmentView(memberState.equipment_state);
        return unit;
    }

    private static PartyMemberState BuildPartyMember(StringName memberId, string displayName)
    {
        PartyMemberState memberState = new()
        {
            member_id = memberId,
            display_name = displayName,
            current_hp = 22,
            current_mp = 4,
        };
        memberState.progression.unit_id = memberId;
        memberState.progression.display_name = displayName;
        return memberState;
    }
}
