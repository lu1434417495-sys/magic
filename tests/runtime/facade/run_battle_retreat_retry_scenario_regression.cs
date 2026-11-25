using System;
using System.Linq;
using Godot;

public partial class run_battle_retreat_retry_scenario_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        var runner = new GameTextCommandRunner();
        try
        {
            runner.initialize();
            AssertRetreatCanRetryAfterSaveFailure(runner);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected battle retreat retry failure: {exception}");
        }
        finally
        {
            runner.Dispose(true);
            RequestTestExit(_test.Finish("Battle retreat retry scenario regression"));
        }
    }

    private void AssertRetreatCanRetryAfterSaveFailure(GameTextCommandRunner runner)
    {
        RunOk(runner, "game new test");
        HeadlessGameTestSession headless = runner.GetSession();
        GameRuntimeFacade runtime = headless.GetRuntimeFacadeTyped();
        GameSession session = headless.GetGameSessionTyped();
        _test.False(runtime.CommandBattleRetreatTyped().Ok, "The world should reject a retreat without an active battle.");
        RunOk(runner, "battle start settlement");
        RunOk(runner, "battle confirm");
        _test.True(runtime.IsBattleActive(), "A confirmed encounter should be active before attempting to retreat.");
        _test.True(session.IsBattleSaveLocked(), "A confirmed encounter should own the world save lock.");

        BattleState during = runtime.GetBattleState();
        var phase = during.PhaseKind;
        var modal = during.ModalStateKind;
        StringName activeUnitId = during.active_unit_id;
        bool frozen = during.timeline.frozen;
        StringName[] readyUnitIds = during.timeline.ready_unit_ids.ToArray();
        int goldBefore = runtime.GetPartyState().GetGold();

        session.fail_payload_write = true;
        try
        {
            RuntimeCommandResult failed = runtime.CommandBattleRetreatTyped();
            _test.False(failed.Ok, "A retreat whose write is rejected should remain retryable.");
            _test.True(runtime.IsBattleActive(), "Failed retreat persistence must keep the active encounter.");
            _test.True(session.IsBattleSaveLocked(), "Failed retreat persistence must preserve the save lock.");
            BattleState restored = runtime.GetBattleState();
            _test.Eq(restored.PhaseKind, phase, "Rollback must restore the previous battle phase.");
            _test.Eq(restored.ModalStateKind, modal, "Rollback must restore the previous battle modal state.");
            _test.Eq(restored.active_unit_id, activeUnitId, "Rollback must preserve the active-unit selection.");
            _test.Eq(restored.timeline.frozen, frozen, "Rollback must restore the timeline freeze state.");
            _test.True(restored.timeline.ready_unit_ids.SequenceEqual(readyUnitIds), "Rollback must restore the exact ready-unit order.");
            _test.True(restored.FinalDecision == null, "A failed retreat must not leave a terminal decision latched.");
            _test.Eq(runtime.GetPartyState().GetGold(), goldBefore, "A failed retreat must preserve party gold.");
        }
        finally
        {
            session.fail_payload_write = false;
        }

        RuntimeCommandResult accepted = runtime.CommandBattleRetreatTyped();
        _test.True(accepted.Ok, $"Retry after restoring persistence should succeed: {accepted.Message}");
        _test.False(runtime.IsBattleActive(), "A successfully persisted retreat must leave the battle.");
        _test.False(session.IsBattleSaveLocked(), "A successfully persisted retreat must release the save lock.");
        _test.False(runtime.GetPartyState().HasPendingBattleLoot, "A retreat without casualties should produce no claimable loot.");
        BattleReportSummary report = runtime.GetLastBattleReportSummary();
        _test.True(report.IsRetreat && !report.IsVictory, "A successful retreat should publish a retreat report.");
        _test.False(runtime.CommandBattleRetreatTyped().Ok, "Repeating retreat after settlement should be rejected.");
        _test.True(runtime.GetLastBattleReportSummary().IsRetreat, "The repeated request should keep the recorded retreat.");
        RunOk(runner, $"game load {session.GetActiveSaveId()}");
        _test.False(headless.GetRuntimeFacadeTyped().IsBattleActive(), "The reloaded save should remain at the world state after retreat.");
    }

    private void RunOk(GameTextCommandRunner runner, string command)
    {
        using GameTextCommandResult result = runner.ExecuteLine(command);
        _test.True(result.ok, $"{command}: {result.message}");
    }
}
