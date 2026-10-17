using System.Collections.Generic;
using Godot;

public partial class run_text_command_parse_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        var runner = new GameTextCommandRunner();
        runner.initialize();

        RunCommand(runner, "game new test");
        AssertInvalidScalarInputsFailWithoutStateDrift(runner);

        runner.Dispose(true);
        RequestTestExit(_test.Finish("Text command parse regression"));
    }

    private void AssertInvalidScalarInputsFailWithoutStateDrift(GameTextCommandRunner runner)
    {
        IReadOnlyDictionary<string, object> beforeSnapshot =
            runner.GetSession().BuildSnapshotPlain();
        IReadOnlyDictionary<string, object> beforeCoord = PlainDict(
            PlainDict(beforeSnapshot, "world"),
            "player_coord"
        );

        GameTextCommandResult badMove = RunCommandExpectFail(runner, "world move right nope");
        _test.True(badMove.message.Contains("移动次数"), "非法 world move count 应返回明确整数校验错误。");
        // GDictionary 是引用相等，坐标必须逐分量按值比较。
        IReadOnlyDictionary<string, object> afterCoord = PlainDict(
            PlainDict(badMove.SnapshotTyped, "world"),
            "player_coord"
        );
        _test.Eq(
            PlainInt(afterCoord, "x"),
            PlainInt(beforeCoord, "x"),
            "非法 world move count 不应漂移玩家坐标 X。"
        );
        _test.Eq(
            PlainInt(afterCoord, "y"),
            PlainInt(beforeCoord, "y"),
            "非法 world move count 不应漂移玩家坐标 Y。"
        );

        GameTextCommandResult badSelect = RunCommandExpectFail(runner, "world select left 3");
        _test.True(badSelect.message.Contains("世界坐标 X"), "非法 world 坐标应返回明确坐标校验错误。");

        GameTextCommandResult badTick = RunCommandExpectFail(runner, "battle tick nope");
        _test.True(badTick.message.Contains("战斗推进 tick"), "非法 battle tick 秒数应返回明确数值校验错误。");

        foreach (string command in new[]
        {
            "battle option", "battle option garbage", "battle option prevv",
            "battle option next extra", "battle option prev extra",
        })
        {
            using GameTextCommandResult invalidOption = RunCommandExpectFail(runner, command);
            _test.Eq(invalidOption.code, RuntimeCommandCode.InvalidArgument,
                "非法变体参数必须在调用战斗命令前被拒绝：" + command);
        }
        foreach (string direction in new[] { "next", "prev" })
        {
            using GameTextCommandResult validOption = runner.ExecuteLine("battle option " + direction);
            _test.True(validOption.code != RuntimeCommandCode.InvalidArgument,
                "有效变体参数应进入正式战斗状态校验：" + direction);
        }
        foreach (string command in new[]
        {
            "battle spell-option",
            "battle spell-option yes",
            "battle spell-option on extra",
        })
        {
            using GameTextCommandResult invalidSpellOption = RunCommandExpectFail(
                runner,
                command
            );
            _test.Eq(
                invalidSpellOption.code,
                RuntimeCommandCode.InvalidArgument,
                "非法装备法术选项参数必须在调用 facade 前被拒绝：" + command
            );
        }
        foreach (string value in new[] { "on", "off" })
        {
            using GameTextCommandResult spellOption = runner.ExecuteLine(
                "battle spell-option " + value
            );
            _test.True(
                spellOption.code != RuntimeCommandCode.InvalidArgument,
                "合法装备法术选项应进入正式 facade 战斗状态校验：" + value
            );
        }

        GameTextCommandResult badCapacity = RunCommandExpectFail(runner, "warehouse capacity nope");
        _test.True(badCapacity.message.Contains("仓库容量"), "非法 warehouse capacity 应返回明确整数校验错误。");
    }

    private void RunCommand(GameTextCommandRunner runner, string commandText)
    {
        GameTextCommandResult result = runner.ExecuteLine(commandText);
        ConsoleProcessOutput.WriteStandard(result.Render());
        _test.True(!result.skipped && result.ok, $"命令未实际执行或失败：{commandText} | {result.message}");
    }

    private GameTextCommandResult RunCommandExpectFail(GameTextCommandRunner runner, string commandText)
    {
        GameTextCommandResult result = runner.ExecuteLine(commandText);
        ConsoleProcessOutput.WriteStandard(result.Render());
        _test.True(!result.skipped, $"命令被跳过，无法验证失败：{commandText}");
        _test.False(result.ok, $"命令本应失败：{commandText}");
        return result;
    }

    private static IReadOnlyDictionary<string, object> PlainDict(
        IReadOnlyDictionary<string, object> dictionary,
        string key
    ) =>
        dictionary != null
        && dictionary.TryGetValue(key, out object value)
        && value is IReadOnlyDictionary<string, object> nested
            ? nested
            : new Dictionary<string, object>();

    private static int PlainInt(
        IReadOnlyDictionary<string, object> dictionary,
        string key,
        int fallback = int.MinValue
    ) =>
        dictionary != null && dictionary.TryGetValue(key, out object value)
            ? value switch
            {
                int intValue => intValue,
                long longValue => (int)longValue,
                _ => fallback,
            }
            : fallback;
}
