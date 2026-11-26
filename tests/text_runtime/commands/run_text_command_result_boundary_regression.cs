using System;
using System.Collections.Generic;

// Guards the automation result boundary: rejected party commands must remain
// side-effect free and callers must receive isolated structured facts/snapshots.
public partial class run_text_command_result_boundary_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        var runner = new GameTextCommandRunner();
        try
        {
            runner.initialize();
            using GameTextCommandResult start = runner.ExecuteLine("game new test");
            _test.True(start.ok, $"test world must load: {start.message}");
            if (!start.ok)
                return;

            TestPartyNamedArgumentRejectionDoesNotChangeSnapshot(runner);
            TestExpectationFactsAndSnapshotsAreDefensiveCopies(runner);
            TestSkippedLinesRemainProtocolNoOps(runner);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected text command result-boundary failure: {exception}");
        }
        finally
        {
            runner.Dispose(true);
            RequestTestExit(_test.Finish("Text command result boundary regression"));
        }
    }

    private void TestPartyNamedArgumentRejectionDoesNotChangeSnapshot(GameTextCommandRunner runner)
    {
        using GameTextCommandResult snapshotResult = runner.ExecuteLine("snapshot");
        string memberId = FirstActiveMember(snapshotResult.SnapshotTyped);
        IReadOnlyDictionary<string, object> before = runner.GetSession().BuildSnapshotPlain();
        foreach (string command in new[]
        {
            $"party equip {memberId} fixture_item instance_id=first instance_id=second",
            $"party equip {memberId} fixture_item malformed",
            $"party equip {memberId} fixture_item instance_id=",
            $"party contingency status",
            $"party contingency unknown {memberId}",
        })
        {
            using GameTextCommandResult result = runner.ExecuteLine(command);
            _test.False(result.ok, $"invalid party command should fail: {command}");
            _test.True(!result.skipped, $"invalid party command must be executed rather than skipped: {command}");
            _test.True(result.SnapshotTyped.Count > 0, $"failed command still publishes the current typed snapshot: {command}");
        }
        IReadOnlyDictionary<string, object> after = runner.GetSession().BuildSnapshotPlain();
        _test.Eq(WorldStep(after), WorldStep(before), "argument rejection cannot advance world time");
        _test.Eq(FirstActiveMember(after), FirstActiveMember(before), "argument rejection cannot replace the active party leader/member ordering");
    }

    private void TestExpectationFactsAndSnapshotsAreDefensiveCopies(GameTextCommandRunner runner)
    {
        int step = WorldStep(runner.GetSession().BuildSnapshotPlain());
        using GameTextCommandResult result = runner.ExecuteLine($"expect field world.world_step == {step + 1}");
        _test.False(result.ok, "deliberately wrong expectation fails");
        _test.Eq(result.code, RuntimeCommandCode.Failed, "failed expectation has stable failure code");
        IReadOnlyList<IReadOnlyDictionary<string, object>> facts = result.AssertionFactsTyped;
        _test.Eq(facts.Count, 1, "failed expectation produces exactly one structured fact");
        _test.Eq(facts[0]["actual"].ToString(), step.ToString(), "fact retains observed scalar value");
        _test.Eq(facts[0]["expected"].ToString(), (step + 1).ToString(), "fact retains expected scalar value");

        var mutableFacts = facts[0] as Dictionary<string, object>;
        if (mutableFacts != null)
            mutableFacts["actual"] = "mutated";
        _test.Eq(result.AssertionFactsTyped[0]["actual"].ToString(), step.ToString(), "returned assertion facts cannot mutate stored automation evidence");

        IReadOnlyDictionary<string, object> snapshot = result.SnapshotTyped;
        var mutableRoot = snapshot as Dictionary<string, object>;
        mutableRoot?.Clear();
        _test.True(result.SnapshotTyped.ContainsKey("world"), "returned snapshot cannot clear stored command snapshot");
    }

    private void TestSkippedLinesRemainProtocolNoOps(GameTextCommandRunner runner)
    {
        foreach (string line in new[] { "", "   ", "# comment", "  # comment" })
        {
            using GameTextCommandResult result = runner.ExecuteLine(line);
            _test.True(result.skipped, $"blank/comment protocol line is skipped: '{line}'");
            _test.Eq(result.code, RuntimeCommandCode.None, "skipped protocol line has no command result code");
            _test.Eq(result.SnapshotTyped.Count, 0, "skipped protocol line does not manufacture a snapshot");
        }
    }

    private static int WorldStep(IReadOnlyDictionary<string, object> snapshot) =>
        Convert.ToInt32(((IReadOnlyDictionary<string, object>)snapshot["world"])["world_step"]);

    private static string FirstActiveMember(IReadOnlyDictionary<string, object> snapshot) =>
        ((IReadOnlyList<object>)((IReadOnlyDictionary<string, object>)snapshot["party"])["active_member_ids"])[0].ToString();
}
