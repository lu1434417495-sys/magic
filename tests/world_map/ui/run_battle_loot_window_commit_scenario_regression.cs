using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_loot_window_commit_scenario_regression : LifecycleTestSceneTree
{
    private const string SwordId = "bronze_sword";
    private const string OreId = "iron_ore";
    private readonly TestHarness _test = new();
    private GameSession _session;
    private WorldMapSystem _world;
    private E2eWait _wait;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));

            string directory = $"user://test_battle_loot_window_commit/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "Create the isolated save.");
            string saveId = _session.GetActiveSaveId();
            (StringName keepId, StringName discardId) = FillWarehouse();

            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            StringName droppedCap = FinishVictory();
            _world.RenderFromRuntime(false);
            await _wait.UntilAsync(() => _world.battle_loot_settlement_window.IsVisibleInTree(),
                120, "the native battle loot window");
            await CheckCapacityAndRetry(keepId, discardId, droppedCap);

            await ReleaseWorld();
            _test.Eq((Error)_session.LoadSave(saveId), Error.Ok, "Reload the committed loot save.");
            AssertCommittedWarehouse(_session.GetPartyState(), keepId, discardId, droppedCap);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected loot window scenario failure: {exception}");
        }
        finally
        {
            if (_session != null) _session.fail_payload_write = false;
            await ReleaseWorld();
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "Remove the isolated save.");
            RequestTestExit(_test.Finish("Battle loot window commit scenario regression"));
        }
    }

    private (StringName KeepId, StringName DiscardId) FillWarehouse()
    {
        PartyState party = _session.GetPartyState();
        party.warehouse_state = new WarehouseState();
        bool firstMember = true;
        foreach (PartyMemberState member in party.GetMemberStates())
        {
            member.progression.unit_base_attributes.SetAttributeValue(
                PartyWarehouseService.StorageSpaceAttributeId, firstMember ? 2 : 0);
            firstMember = false;
        }

        StringName keepId = _session.AllocateEquipmentInstanceId();
        StringName discardId = _session.AllocateEquipmentInstanceId();
        party.warehouse_state.AddEquipmentInstance(EquipmentInstanceState.CreateInstance(SwordId, keepId));
        party.warehouse_state.AddEquipmentInstance(EquipmentInstanceState.CreateInstance(SwordId, discardId));
        _test.Eq((Error)_session.SetPartyState(party), Error.Ok,
            "Persist two identical swords with different identities in a full warehouse.");
        return (keepId, discardId);
    }

    private StringName FinishVictory()
    {
        GameRuntimeFacade runtime = _world._runtime;
        PartyState party = runtime.GetPartyState();
        PartyMemberState member = party.GetMemberState("player_sword_01");
        var state = new BattleState
        {
            PhaseKind = BattlePhaseKind.BattleEnded,
            timeline = new BattleTimelineState(),
        };
        var hero = new BattleUnitState
        {
            unit_id = "loot_test_hero",
            source_member_id = "player_sword_01",
            faction_id = "player",
            control_mode = "manual",
        }.WithCombatResourcesForTest(hp: 18, mp: 0, isAlive: true);
        hero.SetEquipmentView(member.equipment_state);
        state.SetUnit(hero);
        state.ally_unit_ids.Add(hero.unit_id);
        state.SetPartyBackpackView(party.warehouse_state);
        runtime.PrepareBattleStart(new EncounterAnchorData
        {
            entity_id = "loot_window_encounter",
            display_name = "战利品结算测试",
        });
        runtime.GetBattleRuntime().SetupStateForTests(state);
        runtime.SetRuntimeBattleState(state);

        StringName droppedCap = _session.AllocateEquipmentInstanceId();
        BattleResolutionResult victory = BattleObjectiveTestFactory.CreateEliminationResolution("player");
        victory.battle_id = "loot_window_battle";
        victory.SetLootEntries(new[]
        {
            BattleLootEntry.CreateItem(BattleLootSourceKind.EnemyUnit, "wolf", "狼", "ore", OreId, 3),
            BattleLootEntry.CreateEquipmentInstance(BattleLootSourceKind.EnemyUnit, "wolf", "狼", "cap",
                EquipmentInstanceState.CreateInstance("leather_cap", droppedCap)),
        });
        _test.True(runtime.FinalizeBattleResolution(victory),
            $"Finish the victory through the runtime: {runtime.GetStatusText()}");
        return droppedCap;
    }

    private async Task CheckCapacityAndRetry(StringName keepId, StringName discardId, StringName droppedCap)
    {
        GameRuntimeFacade runtime = _world._runtime;
        BattleLootSettlementWindow window = _world.battle_loot_settlement_window;
        BattleLootSettlementWindowData data = runtime.GetBattleLootSettlementWindowDataTyped();
        int oreIndex = data.PendingEntries.Select((entry, index) => (entry, index))
            .Single(row => row.entry.ItemId == OreId).index;
        int discardIndex = data.WarehouseEntries.Select((entry, index) => (entry, index))
            .Single(row => row.entry.InstanceId == discardId).index;
        _test.Eq(data.UsedSlots, data.Capacity, "The settlement starts with a full warehouse.");
        _test.Eq(data.DefaultTakeEntryIds.Count, 0, "The full warehouse defaults to leaving both drops.");

        var input = new E2eInputDriver(this, _wait);
        await input.ClickAsync(window.GetLootSlotTile(oreIndex));
        await input.ClickAsync(window.toggle_loot_button);
        _test.True(window.GetLootSlotTile(oreIndex).VisualData.IsMarkedPositive,
            "The ore selection reaches the grid.");
        _test.True(window.confirm_button.Disabled, "The runtime preview blocks an over-capacity take.");
        Root.GuiGetFocusOwner()?.ReleaseFocus();
        await input.TapKeyAsync(Key.Enter);
        AssertPendingWarehouse(runtime.GetPartyState(), keepId, discardId, droppedCap);

        await input.ClickAsync(window.GetWarehouseSlotTile(discardIndex));
        await input.ClickAsync(window.toggle_discard_button);
        _test.False(window.confirm_button.Disabled, "Discarding one precise instance makes the selected ore fit.");
        AssertPendingWarehouse(runtime.GetPartyState(), keepId, discardId, droppedCap);

        _session.fail_payload_write = true;
        try
        {
            await input.ClickAsync(window.confirm_button);
            _test.True(runtime.GetStatusText().Contains("保存失败", StringComparison.Ordinal),
                "The submitted UI command reaches the injected persistence failure.");
            AssertPendingWarehouse(runtime.GetPartyState(), keepId, discardId, droppedCap);
            _test.True(window.Visible && !window.confirm_button.Disabled,
                "The same batch remains open with its feasible selection ready to retry.");
            _test.True(window.GetLootSlotTile(oreIndex).VisualData.IsMarkedPositive
                && window.GetWarehouseSlotTile(discardIndex).VisualData.IsMarkedDanger,
                "Refreshing the same batch preserves the take and exact discard choices.");
        }
        finally
        {
            _session.fail_payload_write = false;
        }

        await input.ClickAsync(window.confirm_button);
        _test.False(window.Visible, "The native window closes once the retry commits.");
        AssertCommittedWarehouse(runtime.GetPartyState(), keepId, discardId, droppedCap);
    }

    private void AssertPendingWarehouse(PartyState party, StringName keepId, StringName discardId, StringName droppedCap)
    {
        _test.True(party.HasPendingBattleLoot && party.PendingBattleLoot.Entries.Count == 2,
            "The award remains pending through preview or a rejected commit.");
        _test.True(Holds(party, keepId) && Holds(party, discardId) && !Holds(party, droppedCap),
            "Both original instances remain in the warehouse before a successful commit.");
        _test.Eq(CountOre(party), 0, "Pending ore has not entered the warehouse.");
    }

    private void AssertCommittedWarehouse(PartyState party, StringName keepId, StringName discardId, StringName droppedCap)
    {
        _test.False(party.HasPendingBattleLoot, "The successful commit clears the pending batch.");
        _test.True(Holds(party, keepId) && !Holds(party, discardId) && !Holds(party, droppedCap),
            "Only the marked sword instance was discarded and the unselected cap was left behind.");
        _test.Eq(CountOre(party), 3, "The selected stack is granted once.");
    }

    private static bool Holds(PartyState party, StringName instanceId) =>
        party.warehouse_state.GetNonEmptyEquipmentInstancesTyped().Any(item => item.instance_id == instanceId);

    private static int CountOre(PartyState party) => party.warehouse_state.GetNonEmptyStacksTyped()
        .Where(stack => stack.item_id == OreId).Sum(stack => stack.quantity);

    private async Task ReleaseWorld()
    {
        if (_world == null)
            return;
        _world.QueueFree();
        _world = null;
        await _wait.FramesAsync(2);
    }
}
