using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_stagecoach_route_commit_scenario_regression : LifecycleTestSceneTree
{
    private const string StagecoachService = "service_stagecoach";
    private readonly TestHarness _test = new();
    private GameSession _session;
    private WorldMapSystem _world;
    private E2eWait _wait;
    private E2eInputDriver _input;

    private GameRuntimeFacade Runtime => _world._runtime;
    private WorldMapRuntimeProxy Proxy => _world._runtime_proxy;
    private ShopWindow Routes => _world.stagecoach_service_modal;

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
            string directory = $"user://test_stagecoach_route_commit/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "Create the isolated route test save.");
            string saveId = _session.GetActiveSaveId();

            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);

            var settlements = Runtime.GetActiveWorldRuntimeData().Settlements;
            WorldMapSettlementRecordData origin = settlements.FirstOrDefault(settlement =>
                Runtime.GetSettlementOverviewWindowData(settlement.SettlementId)?.Services.Any(service =>
                    service.IsEnabled && service.InteractionScriptId == StagecoachService) == true)
                ?? throw new InvalidOperationException("The authored test world has no usable stagecoach service.");
            WorldMapSettlementRecordData[] undiscovered = settlements
                .Where(settlement => settlement.SettlementId != origin.SettlementId
                    && !Runtime.IsSettlementVisited(settlement.SettlementId))
                .OrderBy(settlement => Fare(origin, settlement)).ToArray();
            WorldMapSettlementRecordData near = undiscovered.First();
            WorldMapSettlementRecordData far = undiscovered.Last();
            int fare = Fare(origin, near);
            _test.True(Fare(origin, far) > fare, "The generated destinations have different fares.");

            Runtime.GetPartyState().SetGold(fare);
            _test.Eq((Error)Runtime.PersistPartyState(), Error.Ok, "The test party can pay exactly the short fare.");
            await VerifyUndiscoveredRouteIsUnavailable(origin, near);
            await VisitAndClose(near);
            await VisitAndClose(far);
            await OpenSettlement(origin);
            await OpenStagecoach(origin);
            await TravelWithRetry(origin, near, far, fare);

            await ReleaseWorld();
            _test.Eq((Error)_session.LoadSave(saveId), Error.Ok, "Reload the completed journey.");
            _test.Eq(_session.GetPlayerCoord(), near.Origin, "The save reloads at the purchased destination.");
            _test.Eq(_session.GetPartyState().GetGold(), 0, "The save charges the fare exactly once.");
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected stagecoach route failure: {exception}");
        }
        finally
        {
            if (_session != null)
                _session.fail_payload_write = false;
            await ReleaseWorld();
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "Remove the isolated route test save.");
            RequestTestExit(_test.Finish("Stagecoach route commit scenario regression"));
        }
    }

    private async Task VerifyUndiscoveredRouteIsUnavailable(WorldMapSettlementRecordData origin,
        WorldMapSettlementRecordData destination)
    {
        _test.False(Proxy.CommandStagecoachTravel(destination.SettlementId).Ok,
            "The route cannot be submitted with the service closed.");
        await OpenSettlement(origin);
        await OpenStagecoach(origin);
        _test.False(Proxy.GetStagecoachWindowDataTyped().Entries.Any(entry => IsRoute(entry, destination)),
            "The route list omits settlements the party has not visited.");
        _test.False(Proxy.CommandStagecoachTravel(destination.SettlementId).Ok,
            "A typed request cannot bypass discovery by submitting an unlisted destination.");
        _test.Eq(Runtime.GetPlayerCoord(), origin.Origin, "Rejecting the undiscovered route keeps the party at the origin.");
        await _input.ClickAsync(Routes.cancel_button);
        _test.True(!Routes.Visible && _world.settlement_window.Visible,
            "Returning from the route list restores origin services.");
        await _input.ClickAsync(_world.settlement_window.close_button);
    }

    private async Task TravelWithRetry(WorldMapSettlementRecordData origin, WorldMapSettlementRecordData near,
        WorldMapSettlementRecordData far, int fare)
    {
        SettlementServiceWindowEntryData expensive = await SelectRoute(far);
        _test.True(!expensive.IsEnabled && Routes.confirm_button.Disabled
            && Routes.details_label.Text.Contains("金币不足", StringComparison.Ordinal),
            "A visited route with an unaffordable fare is visible with confirmation disabled.");
        _test.False(Proxy.CommandStagecoachTravel(far.SettlementId).Ok,
            "A typed submission also rejects a fare the party cannot pay.");
        _test.Eq(Runtime.GetPartyState().GetGold(), fare, "Rejected routes do not charge a fare.");

        SettlementServiceWindowEntryData shortRoute = await SelectRoute(near);
        _test.True(shortRoute.IsEnabled && !Routes.confirm_button.Disabled && Routes.cost_label.Text == $"路费 {fare} 金",
            "The affordable route shows the exact fare and is available for confirmation.");
        _session.fail_payload_write = true;
        try
        {
            await _input.ClickAsync(Routes.confirm_button);
            _test.True(Runtime.GetStatusText().Contains("已回滚", StringComparison.Ordinal),
                "Submitting through the route dialog reaches the failed-save path.");
            _test.Eq(Runtime.GetPlayerCoord(), origin.Origin, "Failed persistence restores the origin coordinate.");
            _test.Eq(Runtime.GetActiveSettlementId(), origin.SettlementId, "Failed persistence restores the origin context.");
            _test.Eq(Runtime.GetPartyState().GetGold(), fare, "Failed persistence refunds the fare.");
            _test.True(Routes.Visible && Runtime.GetActiveModalKind() == RuntimeModalKind.Stagecoach,
                "Failed persistence restores the route dialog for retry.");
        }
        finally
        {
            _session.fail_payload_write = false;
        }

        await SelectRoute(near);
        await _input.ClickAsync(Routes.confirm_button);
        _test.True(!Routes.Visible && _world.settlement_window.Visible,
            "A committed route closes the dialog and shows destination services.");
        _test.Eq(Runtime.GetActiveSettlementId(), near.SettlementId, "The selected destination owns the new settlement window.");
        _test.Eq(Runtime.GetPlayerCoord(), near.Origin, "A committed route advances the physical party coordinate.");
        _test.Eq(Runtime.GetSelectedCoord(), near.Origin, "The selected map coordinate follows the party.");
        _test.Eq(Runtime.GetPartyState().GetGold(), 0, "The exact-balance route spends the fare once.");
    }

    private async Task VisitAndClose(WorldMapSettlementRecordData settlement)
    {
        await OpenSettlement(settlement);
        _test.True(Runtime.IsSettlementVisited(settlement.SettlementId), "Entering a generated settlement marks it discovered.");
        await _input.ClickAsync(_world.settlement_window.close_button);
    }

    private async Task OpenSettlement(WorldMapSettlementRecordData settlement)
    {
        // Travel to the fixture's entry location directly, then use the actual admission command.
        Runtime.SetPlayerCoord(settlement.Origin);
        _test.Eq((Error)Runtime.PersistPlayerCoord(), Error.Ok, "Persist the test party's arrival.");
        string faction = Runtime.GetPlayerFactionId();
        Proxy.GetFogSystem().RebuildVisibilityForFaction(faction,
            new[] { new VisionSourceData("stagecoach_route_reader", settlement.Origin, 4, faction) });
        RuntimeCommandResult open = Proxy.CommandOpenSettlement(settlement.Origin);
        if (!open.Ok)
            throw new InvalidOperationException($"Open {settlement.SettlementId}: {open.Message}");
        await _wait.FramesAsync(2);
    }

    private async Task OpenStagecoach(WorldMapSettlementRecordData settlement)
    {
        int serviceIndex = Runtime.GetSettlementOverviewWindowData(settlement.SettlementId).Services
            .Select((service, index) => (service, index))
            .Single(row => row.service.InteractionScriptId == StagecoachService).index;
        VBoxContainer services = _world.settlement_window.services_container;
        Button entry = services.GetChild<Button>(serviceIndex);
        ((ScrollContainer)services.GetParent()).EnsureControlVisible(entry);
        await _wait.NextFrameAsync();
        await _input.ClickAsync(entry);
        if (!Routes.Visible)
            throw new InvalidOperationException($"Stagecoach route dialog did not open: {Runtime.GetStatusText()}");
        _test.Eq(Proxy.GetStagecoachWindowDataTyped().SettlementId.ToString(), settlement.SettlementId,
            "The native route dialog belongs to the selected settlement.");
    }

    private async Task<SettlementServiceWindowEntryData> SelectRoute(WorldMapSettlementRecordData destination)
    {
        await _wait.FramesAsync(2);
        var row = Proxy.GetStagecoachWindowDataTyped().Entries.Select((entry, index) => (entry, index))
            .Single(candidate => IsRoute(candidate.entry, destination));
        await _input.ClickAtAsync(Routes.entry_list, Routes.entry_list.GetItemRect(row.index).GetCenter());
        _test.Eq(Routes.SelectedEntryIndex, row.index, "The real list click selects the stable destination row.");
        return row.entry;
    }

    private static bool IsRoute(SettlementServiceWindowEntryData entry, WorldMapSettlementRecordData destination) =>
        entry.Selection is SettlementStagecoachSelectionData route && route.TargetSettlementId == destination.SettlementId;

    private static int Fare(WorldMapSettlementRecordData origin, WorldMapSettlementRecordData destination)
    {
        Vector2I delta = destination.Origin - origin.Origin;
        return (Math.Abs(delta.X) + Math.Abs(delta.Y)) * GameRuntimeSettlementCommandHandler.STAGECOACH_COST_PER_STEP;
    }

    private async Task ReleaseWorld()
    {
        if (_world == null)
            return;
        _world.QueueFree();
        _world = null;
        await _wait.FramesAsync(2);
    }
}
