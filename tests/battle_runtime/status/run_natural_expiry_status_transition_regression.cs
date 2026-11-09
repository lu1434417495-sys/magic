using Godot;

public partial class run_natural_expiry_status_transition_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestNaturalExpiryAppliesTimedSuccessor();
        TestEarlyEraseDoesNotApplyNaturalOnlySuccessor();
        TestOrdinaryOnRemovedTransitionKeepsExistingSemantics();
        RequestTestExit(_test.Finish("Natural expiry status transition regression"));
    }

    private void TestNaturalExpiryAppliesTimedSuccessor()
    {
        BattleUnitState unit = NewUnit("natural_expiry");
        unit.SetStatusEffect(NewMirrorStun());

        bool changed = BattleStatusDurationRules.AdvanceUnitProjection(unit, 60);

        _test.True(changed, "stun 自然到期应报告状态变化。");
        _test.False(unit.HasStatusEffect("stunned"), "自然到期后原 stun 应移除。");
        BattleStatusEffectState fear = unit.GetStatusEffect("frightened");
        _test.True(fear != null, "自然到期应施加 successor fear。");
        _test.Eq(fear?.duration ?? 0, 120, "successor fear 应使用 author 的 120 TU。");
        _test.Eq(fear?.source_unit_id ?? "", new StringName("mirror_owner"), "successor 应保留来源单位。");
        _test.Eq(fear?.source_skill_id ?? "", new StringName("mirror_skill"), "successor 应保留来源技能。");
    }

    private void TestEarlyEraseDoesNotApplyNaturalOnlySuccessor()
    {
        BattleUnitState unit = NewUnit("early_erase");
        unit.SetStatusEffect(NewMirrorStun());

        unit.EraseStatusEffect("stunned");

        _test.False(unit.HasStatusEffect("stunned"), "提前清除应移除 stun。");
        _test.False(unit.HasStatusEffect("frightened"), "净化/提前清除不得触发 natural-only fear。");
    }

    private void TestOrdinaryOnRemovedTransitionKeepsExistingSemantics()
    {
        BattleUnitState unit = NewUnit("ordinary_removal");
        BattleStatusEffectState status = NewMirrorStun();
        status.on_removed_status_natural_expire_only = false;
        status.on_removed_status_duration_tu = 30;
        unit.SetStatusEffect(status);

        unit.EraseStatusEffect("stunned");

        _test.Eq(
            unit.GetStatusEffect("frightened")?.duration ?? 0,
            30,
            "未声明 natural-only 的既有 on-removed 状态应继续在普通移除时触发。"
        );
    }

    private static BattleUnitState NewUnit(StringName id) => new BattleUnitState
    {
        unit_id = id,
        display_name = id.ToString(),
    }.WithCombatResourcesForTest(hp: 10, isAlive: true);

    private static BattleStatusEffectState NewMirrorStun() => new()
    {
        status_id = "stunned",
        source_unit_id = "mirror_owner",
        source_skill_id = "mirror_skill",
        power = 1,
        stacks = 1,
        duration = 60,
        on_removed_status_id = "frightened",
        on_removed_status_duration_tu = 120,
        on_removed_status_natural_expire_only = true,
    };
}
