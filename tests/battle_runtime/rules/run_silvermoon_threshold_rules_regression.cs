using System;
using Godot;

public partial class run_silvermoon_threshold_rules_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            using var baseline = new SilvermoonSetTestFixture(pieces: 0);
            var baselineTarget = SilvermoonSetTestFixture.Enemy();
            baseline.Setup(false, baselineTarget);
            AttackCheckInput plain = Check(baseline, baselineTarget);
            _test.False(plain.Invalid, "无套装基线攻击检定应有效。");
            _test.Eq(baseline.Source.GetWeaponProjectionReadViewTyped().Values.AttackRange, 4,
                "正式长弓基线射程为4。");

            foreach (int pieces in new[] { 2, 3, 6, 10 })
            {
                using var fixture = new SilvermoonSetTestFixture(pieces);
                var target = SilvermoonSetTestFixture.Enemy();
                fixture.Setup(false, target);
                AttackCheckInput check = Check(fixture, target);
                _test.False(check.Invalid, $"{pieces}件攻击检定应有效。");
                _test.Eq(check.SituationalAttackBonus - plain.SituationalAttackBonus,
                    pieces >= 6 ? 2 : 1, $"{pieces}件的远程专属命中采用最高档。");
                _test.Eq(check.CritThreshold, plain.CritThreshold - (pieces >= 6 ? 1 : 0),
                    $"{pieces}件只在六件门槛降低自然d20暴击阈值。");
                _test.Eq(fixture.Source.GetWeaponProjectionReadViewTyped().Values.AttackRange,
                    pieces >= 3 ? 7 : 4, $"{pieces}件武器射程只增加一次3格。");
                _test.False(BattleFateAttackRules.IsHighThreatCritRoll(20, true, 20, check.CritThreshold),
                    "暴击锁继续禁止自然高点暴击。");
                _test.False(BattleFateAttackRules.IsHighThreatCritRoll(20, false, 30, check.CritThreshold),
                    "大于d20的命运门骰不会使用降低后的自然d20阈值。");
            }

            using var melee = new SilvermoonSetTestFixture(10, "iron_sword");
            var meleeTarget = SilvermoonSetTestFixture.Enemy(coord: new Vector2I(2, 3));
            melee.Setup(false, meleeTarget);
            AttackCheckInput meleeCheck = Check(melee, meleeTarget);
            _test.Eq(meleeCheck.SituationalAttackBonus - plain.SituationalAttackBonus, 0,
                "手持近战武器不取得远程专属命中。");
            _test.Eq(meleeCheck.CritThreshold, plain.CritThreshold,
                "手持近战武器不取得远程暴击阈值修正。");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Silvermoon threshold rules regression"));
    }

    private static AttackCheckInput Check(SilvermoonSetTestFixture fixture,
        BattleUnitState target, bool noCrit = false)
    {
        var policy = fixture.Runtime.GetAttackCheckPolicyService();
        var context = policy.BuildSkillDefinitionAttackContext(fixture.State, fixture.Source,
            target, fixture.Skills["basic_attack"], "skill_attack_preview", "silvermoon_threshold", noCrit);
        return policy.BuildAttackCheck(context, 0, 0);
    }
}
