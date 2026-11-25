using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_quest_tracker_delivery_handoff_scenario_regression : LifecycleTestSceneTree
{
    private const string QuestId = "side_dispatch_delivery";
    private readonly TestHarness _test = new();
    private GameSession _session;
    private WorldMapSystem _world;
    private E2eWait _wait;
    private E2eInputDriver _input;

    private WorldMapRuntimeProxy Proxy => _world._runtime_proxy;
    private GameRuntimeFacade Runtime => _world._runtime;
    private Control Tracker => _world.GetNode<Control>("%QuestTrackerPanel");
    private Label TrackerTitle => _world.GetNode<Label>("%QuestTrackerTitle");
    private Label TrackerObjectives => _world.GetNode<Label>("%QuestTrackerObjectives");
    private QuestJournalWindow Journal => _world.quest_journal_window;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            _input = new E2eInputDriver(this, _wait);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_quest_tracker_handoff/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "Create the isolated tracker test save.");

            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            _test.False(Tracker.Visible, "A new journal has no tracked objective.");

            var provider = Runtime.GetActiveWorldRuntimeData().Settlements
                .OrderBy(settlement => (settlement.Origin - Runtime.GetPlayerCoord()).LengthSquared())
                .Select(settlement => (Settlement: settlement, Service: Runtime.GetSettlementOverviewWindowData(settlement.SettlementId)
                    ?.Services.FirstOrDefault(service => service.InteractionScriptId == "service_contract_board" && service.IsEnabled)))
                .First(choice => choice.Service != null);
            SettlementQuestBoardActionRequest action = OpenBoard(provider.Settlement, provider.Service);
            RequireOk(Proxy.CommandExecuteQuestBoardAction(action), "Accept the authored delivery.");
            CloseBoardAndSettlement();
            _test.True(Tracker.Visible && TrackerTitle.Text.Contains("封缄急件", StringComparison.Ordinal),
                "The tracker names the new active delivery.");
            _test.True(TrackerObjectives.Text.Contains("0/1", StringComparison.Ordinal),
                $"The tracker shows an unfinished objective: {TrackerObjectives.Text}");

            await ToggleTrackerAndTracking();

            var inventory = Runtime.GetPartyWarehouseService();
            inventory.AddItemTyped("sealed_dispatch", 1);
            _test.Eq(inventory.CountItem("sealed_dispatch"), 1, "Seed the delivered item through the warehouse owner.");
            action = OpenBoard(provider.Settlement, provider.Service);
            RequireOk(Proxy.CommandExecuteQuestBoardAction(action), "Submit the authored objective.");
            CloseBoardAndSettlement();
            _test.True(Tracker.Visible && TrackerTitle.Text.Contains("待交付", StringComparison.Ordinal),
                "The tracked quest changes to ready-for-claim after submission.");
            _test.True(TrackerObjectives.Text.Contains("1/1", StringComparison.Ordinal),
                $"Claimable state displays the completed objective: {TrackerObjectives.Text}");
            _test.Eq(Runtime.GetPartyWarehouseService().CountItem("sealed_dispatch"), 0,
                "The real submission consumes the item once.");

            action = OpenBoard(provider.Settlement, provider.Service);
            RequireOk(Proxy.CommandExecuteQuestBoardAction(action), "Claim the authored delivery reward.");
            _test.True(Runtime.GetPartyState().HasCompletedQuest(QuestId), "Claim completes the tracked entry.");
            _test.False(Tracker.Visible, "Completing a tracked quest removes it from the tracker.");
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected quest tracker handoff failure: {exception}");
        }
        finally
        {
            _world?.QueueFree();
            if (_wait != null)
                await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "Remove the isolated tracker test save.");
            RequestTestExit(_test.Finish("Quest tracker delivery handoff scenario regression"));
        }
    }

    private async Task ToggleTrackerAndTracking()
    {
        Button toggle = _world.GetNode<Button>("%QuestTrackerToggleButton");
        Control body = _world.GetNode<Control>("%QuestTrackerBody");
        await _wait.FramesAsync(2);
        await _input.ClickAsync(toggle);
        _test.True(Tracker.Visible && !body.Visible, "Collapse preserves the tracker title and hides its detail controls.");
        await _input.ClickAsync(toggle);
        _test.True(body.Visible, "Expanding restores the objective and the journal shortcut.");

        await _wait.FramesAsync(2);
        await _input.ClickAsync(_world.GetNode<Button>("%QuestTrackerOpenButton"));
        _test.True(Journal.Visible && !Tracker.Visible, "The tracker shortcut opens the journal and hides the overlay.");
        await _wait.FramesAsync(2);
        await _input.ClickAsync(Journal.GetNode<Button>("%TrackButton"));
        await CloseJournal();
        _test.False(Tracker.Visible, "Turning off tracking stops automatic tracking of the same active quest.");

        await _input.ClickAsync(_world.quest_button);
        await _wait.FramesAsync(2);
        await _input.ClickAsync(Journal.GetNode<Button>("%TrackButton"));
        await CloseJournal();
        _test.True(Tracker.Visible && Proxy.GetTrackedQuestEntryTyped()?.QuestId == QuestId,
            "Tracking from the journal restores the selected contract in the world view.");
    }

    private async Task CloseJournal()
    {
        Root.GuiGetFocusOwner()?.ReleaseFocus();
        await _input.TapKeyAsync(Key.J);
        _test.False(Journal.Visible, "The journal shortcut closes the current journal.");
    }

    private SettlementQuestBoardActionRequest OpenBoard(WorldMapSettlementRecordData settlement, SettlementServiceEntryData service)
    {
        if (Runtime.GetPlayerCoord() != settlement.Origin)
        {
            Runtime.SetPlayerCoord(settlement.Origin);
            _test.Eq((Error)Runtime.PersistPlayerCoord(), Error.Ok, "Persist arrival at the real contract provider.");
            string faction = Runtime.GetPlayerFactionId();
            Proxy.GetFogSystem().RebuildVisibilityForFaction(faction,
                new[] { new VisionSourceData("tracker_delivery_provider", settlement.Origin, 4, faction) });
        }

        RequireOk(Proxy.CommandOpenSettlement(settlement.Origin), "Open the generated contract settlement.");
        var action = new SettlementActionRequest(settlement.SettlementId, service.ActionId, service.ActionId,
            Runtime.GetPartyState().main_character_member_id, 0, SettlementSubmissionSource.Settlement);
        RequireOk(Proxy.CommandExecuteSettlementAction(action), "Open the real contract provider.");
        return new SettlementQuestBoardActionRequest(action with { Source = SettlementSubmissionSource.ContractBoard },
            QuestBoardKind.ContractBoard, QuestBoardActionKind.PrimaryAction, QuestId);
    }

    private void CloseBoardAndSettlement()
    {
        RequireOk(Proxy.CommandCloseActiveModal(), "Close the contract board.");
        RequireOk(Proxy.CommandCloseActiveModal(), "Return to the world tracker.");
    }

    private static void RequireOk(RuntimeCommandResult result, string context)
    {
        if (!result.Ok)
            throw new InvalidOperationException($"{context} {result.Message}");
    }
}
