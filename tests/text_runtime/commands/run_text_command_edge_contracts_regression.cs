using System;
using System.Collections.Generic;

public partial class run_text_command_edge_contracts_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        var runner = new GameTextCommandRunner();
        try
        {
            runner.initialize();
            using (GameTextCommandResult nullLine = runner.ExecuteLine(null))
            {
                _test.True(nullLine.skipped, "A null protocol line is a no-op.");
                _test.Eq(nullLine.code, RuntimeCommandCode.None, "A no-op has no command code.");
            }
            using GameTextCommandResult start = runner.ExecuteLine("game new test");
            _test.True(start.ok, $"The test world must load: {start.message}");
            if (!start.ok) return;

            IReadOnlyDictionary<string, object> before = runner.GetSession().BuildSnapshotPlain();
            using (GameTextCommandResult rejected = runner.ExecuteLine("party leader missing-member"))
            {
                _test.False(rejected.ok, "A rejected runtime command cannot report success.");
                _test.True(rejected.SnapshotTyped.Count > 0,
                    "A rejected runtime command still publishes its current snapshot.");
            }
            IReadOnlyDictionary<string, object> after = runner.GetSession().BuildSnapshotPlain();
            _test.Eq(WorldStep(after), WorldStep(before), "Rejected commands cannot advance world time.");

            using GameTextCommandResult expectation = runner.ExecuteLine("expect field world.world_step == true");
            _test.False(expectation.ok, "A mismatched expectation fails.");
            _test.Eq(expectation.code, RuntimeCommandCode.Failed, "A failed expectation has a stable code.");
            _test.Eq(expectation.AssertionFactsTyped.Count, 1,
                "A failed expectation publishes exactly one structured fact.");
        }
        catch (Exception exception) { _test.Fail($"Unexpected text command edge-contract failure: {exception}"); }
        finally { runner.Dispose(true); RequestTestExit(_test.Finish("Text command edge contracts regression")); }
    }

    private static int WorldStep(IReadOnlyDictionary<string, object> snapshot) =>
        Convert.ToInt32(((IReadOnlyDictionary<string, object>)snapshot["world"])["world_step"]);
}
