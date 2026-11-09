using Godot;

public partial class run_nonlethal_defeat_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestActualEligibleFearMarksDefeatAfterFatalResolution();
        TestUnrelatedFearCannotGrantEligibility();
        TestSuccessfulFatalRescueWinsBeforeNonlethalOutcome();
        RequestTestExit(_test.Finish("Nonlethal defeat regression"));
    }

    private void TestActualEligibleFearMarksDefeatAfterFatalResolution()
    {
        BattleUnitState target = NewUnit("eligible");
        target.SetStatusEffect(NewFear(eligible: true));
        target.MarkDead();

        _test.True(
            BattleNonlethalDefeatRules.TryMarkAfterFatalInterception(target),
            "复生/致死拦截后仍死亡且同源 fear 有效时应转为非致死 defeat。"
        );
        _test.True(
            BattleNonlethalDefeatRules.IsNonlethalDefeated(target),
            "非致死结果应写 battle-only typed marker。"
        );
        _test.Eq(
            target.GetStatusEffect(BattleNonlethalDefeatRules.NonlethalDefeatedStatusId)?.source_skill_id ?? "",
            new StringName("equipment_abyss_gaze"),
            "marker 应保留实际资格 fear 的 skill source。"
        );
    }

    private void TestUnrelatedFearCannotGrantEligibility()
    {
        BattleUnitState target = NewUnit("unrelated");
        target.SetStatusEffect(NewFear(eligible: false));
        target.MarkDead();

        _test.False(
            BattleNonlethalDefeatRules.TryMarkAfterFatalInterception(target),
            "普通其他来源 fear 不得代用项链同源非致死资格。"
        );
    }

    private void TestSuccessfulFatalRescueWinsBeforeNonlethalOutcome()
    {
        BattleUnitState target = NewUnit("rescued");
        target.SetStatusEffect(NewFear(eligible: true));

        _test.False(
            BattleNonlethalDefeatRules.TryMarkAfterFatalInterception(target),
            "复生/致死拦截已令单位存活时不得产生非致死 defeat。"
        );
        _test.False(
            BattleNonlethalDefeatRules.IsNonlethalDefeated(target),
            "成功 rescue 后不得残留非致死 marker。"
        );
    }

    private static BattleUnitState NewUnit(StringName id) => new BattleUnitState
    {
        unit_id = id,
        display_name = id.ToString(),
    }.WithCombatResourcesForTest(
        hp: 20,
        mp: 0,
        stamina: 0,
        ap: 1,
        movePoints: 1,
        isAlive: true
    );

    private static BattleStatusEffectState NewFear(bool eligible) => new()
    {
        status_id = "frightened",
        source_unit_id = "necklace_owner",
        source_skill_id = "equipment_abyss_gaze",
        power = 1,
        stacks = 1,
        duration = 120,
        grants_nonlethal_defeat_eligibility = eligible,
    };
}
