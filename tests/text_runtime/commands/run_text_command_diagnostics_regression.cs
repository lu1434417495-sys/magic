using System;
using System.Collections.Generic;

public partial class run_text_command_diagnostics_regression : LifecycleTestSceneTree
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
            _test.True(start.ok, $"The test world must load: {start.message}");
            if (!start.ok)
                return;

            TestMalformedBattleCommands(runner);
            TestSnapshotAssertions(runner, start.SnapshotTyped);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected text command failure: {exception}");
        }
        finally
        {
            runner.Dispose(true);
            RequestTestExit(_test.Finish("Text command diagnostics regression"));
        }
    }

    private void TestMalformedBattleCommands(GameTextCommandRunner runner)
    {
        GameRuntimeFacade runtime = runner.GetSession().GetRuntimeFacadeTyped();
        int startingStep = runtime.GetWorldStep();
        var cases = new (string Command, RuntimeCommandCode Code, string Diagnostic)[]
        {
            ("battle start", RuntimeCommandCode.Failed, "battle start"),
            ("battle tick", RuntimeCommandCode.Failed, "battle tick"),
            ("battle skill", RuntimeCommandCode.Failed, "battle skill"),
            ("battle skill true", RuntimeCommandCode.Failed, "技能栏位"),
            ("battle insight", RuntimeCommandCode.InvalidArgument, "battle insight"),
            ("battle prepared-spell-option", RuntimeCommandCode.InvalidArgument, "prepared-spell-option"),
            ("battle prepared-spell-option yes", RuntimeCommandCode.InvalidArgument, "prepared-spell-option"),
            ("battle prepared-spell-option off extra", RuntimeCommandCode.InvalidArgument, "prepared-spell-option"),
            ("battle prepared-move 3", RuntimeCommandCode.InvalidArgument, "battle prepared-move"),
            ("battle prepared-move 3 north", RuntimeCommandCode.InvalidArgument, "登船落点 Y"),
            ("battle move", RuntimeCommandCode.Failed, "battle move"),
            ("battle move 2 3.5", RuntimeCommandCode.Failed, "战斗坐标 Y"),
            ("battle equip main_hand", RuntimeCommandCode.Failed, "battle equip"),
            ("battle unequip", RuntimeCommandCode.Failed, "battle unequip"),
            ("battle inspect 1", RuntimeCommandCode.Failed, "battle inspect"),
            ("battle inspect west 1", RuntimeCommandCode.Failed, "战斗坐标 X"),
            ("battle finish", RuntimeCommandCode.Failed, "battle finish"),
            ("battle unknown_command", RuntimeCommandCode.Failed, "unknown_command"),
        };
        foreach (var (command, code, diagnostic) in cases)
        {
            using GameTextCommandResult result = runner.ExecuteLine(command);
            _test.False(result.ok, $"Malformed command '{command}' should fail.");
            _test.Eq(result.code, code, $"Malformed command '{command}' should report its parse failure.");
            _test.True(
                result.message.Contains(diagnostic, StringComparison.Ordinal),
                $"'{command}' should identify the invalid argument: {result.message}"
            );
        }
        _test.Eq(runtime.GetWorldStep(), startingStep, "Parse failures leave the world clock unchanged.");
        _test.False(runtime.IsBattleActive(), "Parse failures cannot start a battle.");
    }

    private void TestSnapshotAssertions(
        GameTextCommandRunner runner,
        IReadOnlyDictionary<string, object> snapshot
    )
    {
        var world = (IReadOnlyDictionary<string, object>)snapshot["world"];
        int worldStep = Convert.ToInt32(world["world_step"]);
        var party = (IReadOnlyDictionary<string, object>)snapshot["party"];
        var members = (IReadOnlyList<object>)party["active_member_ids"];
        _test.True(members.Count > 0, "The test party must have an active member.");
        if (members.Count == 0)
            return;
        string member = members[0].ToString();

        AssertExpectation(runner, $"expect field world.world_step == {worldStep}", true, $"{worldStep}", $"{worldStep}");
        AssertExpectation(runner, $"expect field world.world_step == {worldStep + 1}", false,
            $"{worldStep}", $"{worldStep + 1}");
        AssertExpectation(runner, $"expect field party.active_member_ids.0 == {member}", true, member, member);
        AssertExpectation(runner, $"expect list party.active_member_ids contains {member}", true, expected: member);
        AssertExpectation(runner, "expect list party.active_member_ids contains \"not an active member\"", false,
            expected: "not an active member");
        AssertExpectation(runner, "expect field world.missing == 0", false, summaryFragment: "missing at missing");
        AssertExpectation(runner, "expect field world.world_step.child == 0", false, summaryFragment: "cannot descend into child");
        AssertExpectation(runner, "expect field party.active_member_ids.zero == 0", false, summaryFragment: "expected numeric index");
        AssertExpectation(runner, "expect field party.active_member_ids.-1 == 0", false, summaryFragment: "index out of range");
        AssertExpectation(runner, $"expect field party.active_member_ids.{members.Count} == 0", false,
            summaryFragment: "index out of range");
        AssertExpectation(runner, "expect list world.world_step contains 0", false, summaryFragment: "is not a list");
    }

    private void AssertExpectation(
        GameTextCommandRunner runner,
        string command,
        bool passed,
        string actual = null,
        string expected = null,
        string summaryFragment = null
    )
    {
        using GameTextCommandResult result = runner.ExecuteLine(command);
        _test.Eq(result.ok, passed, $"'{command}' should report the assertion outcome.");
        _test.Eq(result.code, passed ? RuntimeCommandCode.Ok : RuntimeCommandCode.Failed,
            $"'{command}' should report a stable outcome code.");
        var facts = result.AssertionFactsTyped;
        _test.Eq(facts.Count, 1, $"'{command}' should emit a single assertion fact.");
        if (facts.Count != 1)
            return;
        if (actual != null)
            _test.Eq(facts[0]["actual"], actual, $"'{command}' should report the observed value.");
        if (expected != null)
            _test.Eq(facts[0]["expected"], expected, $"'{command}' should report the expected value.");
        if (summaryFragment != null)
        {
            string summary = facts[0]["summary"].ToString();
            _test.True(summary.Contains(summaryFragment, StringComparison.Ordinal),
                $"'{command}' should identify the invalid path: {summary}");
        }
    }
}
