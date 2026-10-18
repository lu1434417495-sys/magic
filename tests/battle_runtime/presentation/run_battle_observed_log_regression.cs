using System;
using Godot;

public partial class run_battle_observed_log_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        RuntimeLogDock dock = null;
        BattleState state = null;
        try
        {
            state = BattleTestFixture.BuildFlatState("observed_log", new(8, 5));
            var player = Unit("player", "player", "友方", new(1, 1));
            var enemy = Unit("concealed_enemy", "enemy", "未知影客", new(6, 1));
            BattleTestFixture.InstallUnits(state, new[] { player }, new[] { enemy });
            using var grid = new BattleGridService();
            var concealment = new BattleConcealmentService(state, grid, () => 20);
            concealment.GrantInvisibility(enemy, "veil", 60);
            enemy.ReplaceShieldStateTyped(20, 20, 60, "test_shield", enemy.unit_id, "");
            using var resolver = new BattleDamageResolver();
            var effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 10, damageTag: "physical_slash");
            resolver.ResolveEffects(player, enemy, new[] { effect },
                DamageResolutionContext.Create(false, true, false).WithBattleState(state));
            _test.Eq(enemy.GetCurrentHp(), 100, "范围主伤害被护盾完全吸收。");
            _test.Eq(enemy.GetShieldStateTyped().CurrentHp, 10, "正式伤害解析消费护盾。");
            _test.True(BattleConcealmentRules.IsInvisible(enemy), "全盾吸收不会揭示隐形目标。");
            state.AppendLogEntry("未知影客的护盾吸收10点伤害。");
            state.AppendLogEntry("友方施放范围技能。");
            state.AppendLogEntry("concealed_enemy 通过状态豁免。");

            dock = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/runtime_log_dock.tscn")
                .Instantiate<RuntimeLogDock>();
            Root.AddChild(dock);
            dock.ShowBattleLogs(state);
            var recent = BattleHudAdapter.BuildRecentBattleLogLines(state);
            _test.Eq(recent.Count, 1, "战斗面板不投影未知目标的姓名、ID或伤害行。");
            _test.False(dock.log_output.GetParsedText().Contains("未知影客") || dock.log_output.GetParsedText().Contains("concealed_enemy"),
                "正式日志面板也不泄漏未知目标身份。");
            _test.True(dock.meta_label.Text.Contains("1 条"), "日志计数只包含可见记录。");
            _test.Eq(state.log_entries.Count, 3, "观察投影保留完整诊断原始记录。");

            _test.True(concealment.Search(player).Executed, "正式搜索可定位五格内隐形目标。");
            _test.True(BattleObservationRules.IsKnownToPlayer(state, enemy), "搜索成功后目标可知。");
            dock.ShowBattleLogs(state);
            _test.Eq(BattleHudAdapter.BuildRecentBattleLogLines(state).Count, 3, "已定位目标的日志可读。");
            _test.Eq(dock.log_output.GetParsedText(), string.Join("\n", state.log_entries),
                "观察变化在已显示记录之前插入历史行，正式日志仍完整有序且不重复。");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            if (dock != null && GodotObject.IsInstanceValid(dock)) { Root.RemoveChild(dock); dock.Free(); }
            BattleTestFixture.DisposeBattleFixture(null, state);
        }
        RequestTestExit(_test.Finish("Battle observed log regression"));
    }

    private static BattleUnitState Unit(string id, string faction, string name, Vector2I coord)
    {
        var unit = new BattleUnitState { unit_id = id, faction_id = faction, display_name = name,
            attribute_snapshot = new AttributeSnapshot() }.WithCombatResourcesForTest(hp: 100, ap: 3, isAlive: true);
        unit.attribute_snapshot.SetValue("hp_max", 100);
        unit.SetAnchorCoord(coord);
        return unit;
    }
}
