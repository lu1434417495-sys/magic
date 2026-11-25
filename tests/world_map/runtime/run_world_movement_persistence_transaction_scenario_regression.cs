using System;
using Godot;

// A production headless journey over the map boundary: modal guard -> normal movement ->
// canonical flush -> reload. This protects the proxy/facade/session ownership handoff.
public partial class run_world_movement_persistence_transaction_scenario_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameTextCommandRunner runner = new();
        WorldMapRuntimeProxy proxy = new();
        try
        {
            runner.initialize();
            using GameTextCommandResult created = runner.ExecuteLine("game new test");
            _test.True(created.ok, $"Production test world should be created: {created.message}");

            HeadlessGameTestSession headless = runner.GetSession();
            GameSession session = headless?.GetGameSessionTyped();
            GameRuntimeFacade runtime = headless?.GetRuntimeFacadeTyped();
            _test.True(session != null && runtime != null, "Scenario requires the production session and runtime facade.");
            if (session == null || runtime == null)
                return;

            proxy.Setup(runtime);
            Vector2I start = proxy.GetPlayerCoord();
            Vector2I direction = FindPlainWalkableDirection(runtime, proxy, start);
            _test.True(direction != Vector2I.Zero, "Test world should provide a neighboring plain walkable cell.");
            if (direction == Vector2I.Zero)
                return;

            AssertSettlementModalBlocksMovement(proxy, runtime, start, direction);
            AssertMovementFlushesAndReloads(proxy, runtime, session, runner, start, direction);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            proxy.Dispose();
            runner.Dispose(true);
            RequestTestExit(_test.Finish("World movement persistence transaction scenario regression"));
        }
    }

    private void AssertSettlementModalBlocksMovement(
        WorldMapRuntimeProxy proxy,
        GameRuntimeFacade runtime,
        Vector2I start,
        Vector2I direction
    )
    {
        RuntimeCommandResult opened = proxy.CommandOpenSettlement(start);
        _test.True(opened.Ok, $"Starting settlement should open before modal guard check. message={opened.Message}");
        _test.Eq(runtime.GetActiveModalKind(), RuntimeModalKind.Settlement, "Opening the start cell should establish settlement modal state.");

        int stepBefore = runtime.GetWorldStep();
        RuntimeCommandResult denied = proxy.CommandWorldMove(direction, 1);
        _test.False(denied.Ok, "World movement must be denied while a settlement modal is open.");
        _test.Eq(denied.Code, RuntimeCommandCode.Failed, "Modal-blocked movement should preserve the command failure code.");
        _test.Eq(proxy.GetPlayerCoord(), start, "Modal-blocked movement must not drift player coordinates.");
        _test.Eq(proxy.GetSelectedCoord(), start, "Modal-blocked movement must not drift selected coordinates.");
        _test.Eq(runtime.GetWorldStep(), stepBefore, "Modal-blocked movement must not advance world time.");

        RuntimeCommandResult closed = proxy.CommandCloseActiveModal();
        _test.True(closed.Ok, $"Closing the settlement modal should succeed. message={closed.Message}");
        _test.Eq(runtime.GetActiveModalKind(), RuntimeModalKind.None, "Closing the modal should restore field movement eligibility.");
    }

    private void AssertMovementFlushesAndReloads(
        WorldMapRuntimeProxy proxy,
        GameRuntimeFacade runtime,
        GameSession session,
        GameTextCommandRunner runner,
        Vector2I start,
        Vector2I direction
    )
    {
        int stepBefore = runtime.GetWorldStep();
        Vector2I target = start + direction;
        RuntimeCommandResult moved = proxy.CommandWorldMove(direction, 1);
        _test.True(moved.Ok, $"Proxy world move should delegate to the canonical facade path. message={moved.Message}");
        _test.Eq(proxy.GetPlayerCoord(), target, "Normal movement should update the proxy-visible player coordinate.");
        _test.Eq(proxy.GetSelectedCoord(), target, "Normal movement should update the selected coordinate with the player.");
        _test.Eq(runtime.GetWorldStep(), stepBefore + 1, "Normal movement should advance world time exactly one step.");
        _test.Eq(session.GetPlayerCoord(), target, "Normal movement should stage the player coordinate in the session owner.");
        _test.True(session.HasPendingSave(), "Normal movement should stage a deferred save rather than losing the world change.");

        _test.Eq((Error)runtime.FlushCanonicalRuntimeState("world_movement_proxy_scenario"), Error.Ok, "Canonical runtime flush should persist the moved player and world-time state together.");
        _test.False(session.HasPendingSave(), "Successful canonical flush should clear the staged-save marker.");
        using GameTextCommandResult loaded = runner.ExecuteLine($"game load {session.GetActiveSaveId()}");
        _test.True(loaded.ok, $"Reloading the flushed save should succeed: {loaded.message}");
        GameRuntimeFacade reloaded = runner.GetSession().GetRuntimeFacadeTyped();
        _test.Eq(reloaded.GetPlayerCoord(), target, "Reload should preserve the proxy-driven player coordinate.");
        _test.Eq(reloaded.GetWorldStep(), stepBefore + 1, "Reload should preserve the world step advanced by movement.");
    }

    private static Vector2I FindPlainWalkableDirection(
        GameRuntimeFacade runtime,
        WorldMapRuntimeProxy proxy,
        Vector2I start
    )
    {
        WorldMapGridSystem grid = proxy.GetGridSystem();
        foreach (Vector2I direction in new[] { Vector2I.Right, Vector2I.Left, Vector2I.Down, Vector2I.Up })
        {
            Vector2I target = start + direction;
            if (!grid.IsCellWalkable(target))
                continue;
            if (!runtime._world_map_data_context.GetSettlementAt(target).IsEmpty)
                continue;
            if (runtime._world_map_data_context.GetEncounterAnchorAt(target) != null)
                continue;
            return direction;
        }
        return Vector2I.Zero;
    }
}
