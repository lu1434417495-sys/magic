using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_desert_scorpion_actions_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { Hide(); Claw(); Fang(); Recovery(); Coating(); Preparation(); AttackBonuses(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Desert Scorpion production equipment actions regression"));
    }
    private BattleCommand Command(BonusStepRuntimeFixture f, StringName skill, BattleUnitState target) =>
        WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, target, f.Entry(f.Actor, skill), skill);
    private void Issue(BonusStepRuntimeFixture f, StringName id, BattleUnitState target)
    {
        BattleCommand command = Command(f, id, target);
        try
        {
            BattlePreview preview = f.Runtime.PreviewCommand(command);
            _test.True(preview?.allowed == true, $"{id} 应可提交：{string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}; entry={f.Entry(f.Actor, id).DisabledReason}");
            using var batch = f.Runtime.IssueCommand(command);
            _test.True(batch != null, $"{id} 应产生正式动作结果。");
        }
        finally { BattleTestFixture.DisposeBattleCommand(command); }
    }
    private void Hide()
    {
        using var f = new BonusStepRuntimeFixture();
        f.Begin(1);
        Issue(f, "equipment_scorpion_sand_hide", f.Actor);
        _test.Eq(f.Actor.GetCurrentAp(), 0, "扬沙与尝试隐匿共消耗1 AP。");
        var hide = Command(f, "equipment_scorpion_hide", f.Actor);
        try { _test.False(f.Runtime.PreviewCommand(hide)?.allowed == true, "同次正常行动不能再次藏刺。"); }
        finally { BattleTestFixture.DisposeBattleCommand(hide); }
        f.Actor.ConcealmentState.Hidden = null;
        f.Begin(0);
        var exhausted = Command(f, "equipment_scorpion_hide", f.Actor);
        try { _test.False(f.Runtime.PreviewCommand(exhausted)?.allowed == true, "AP耗尽后不能开始藏刺。"); }
        finally { BattleTestFixture.DisposeBattleCommand(exhausted); }
        f.Actor.SetCurrentAp(1);
        Issue(f, "equipment_scorpion_hide", f.Actor);
        _test.Eq(f.Actor.GetCurrentAp(), 1, "满套藏刺不消耗AP。");
        var next = Command(f, "equipment_scorpion_coating", f.Actor);
        try { _test.True(f.Runtime.PreviewCommand(next)?.allowed == true, "零AP藏刺不新增行动锁，后续主动仍可提交。"); }
        finally { BattleTestFixture.DisposeBattleCommand(next); }
        f.Actor.ConcealmentState.Hidden = null;
        f.Begin(1);
        Issue(f, "equipment_scorpion_sand_hide", f.Actor);
        f.Begin(1);
        _test.False(f.Entry(f.Actor, "equipment_scorpion_sand_hide").IsSelectable, "扬沙每战最多两次。");
        foreach (string id in new[] { "equipment_scorpion_sand_hide", "equipment_scorpion_hide", "equipment_scorpion_claw", "equipment_scorpion_fang", "equipment_scorpion_antidote", "equipment_scorpion_heat_recovery", "equipment_scorpion_coating", "equipment_scorpion_prepare" })
        {
            _test.False(f.Actor.HasKnownSkillLevelTyped(id), $"装备技能 {id} 不进入永久已学。");
            _test.Eq(f.Entry(f.Actor, id).SkillLevel, 1, $"装备技能 {id} 固定1级。");
        }
    }
    private void Claw()
    {
        using var f = new BonusStepRuntimeFixture();
        f.Enemy.ReplaceDamageResistancesTyped(new Dictionary<StringName, StringName>());
        f.Begin(2); int before = f.Enemy.GetCurrentHp();
        Issue(f, "equipment_scorpion_claw", f.Enemy);
        _test.Eq(before - f.Enemy.GetCurrentHp(), 18, "爪刺最大骰应造成1D6穿刺与2D6毒伤。");
        var item = f.Snapshot.Items["weapon_unique_longsword_courage"];
        f.Actor.GetEquipmentView().SetEquippedEntry("main_hand", item.ItemId, new[] { new StringName("main_hand") }, EquipmentInstanceState.CreateInstance(item.ItemId, "scorpion-test-weapon"));
        _test.False(f.Entry(f.Actor, "equipment_scorpion_claw").IsSelectable, "主手持武器时不能爪刺。");
    }
    private void Fang()
    {
        using var f = new BonusStepRuntimeFixture();
        f.Begin(2); int before = f.Enemy.GetCurrentHp();
        Issue(f, "equipment_scorpion_fang", f.Enemy);
        _test.Eq(f.Enemy.GetCurrentHp(), before, "毒免阻止毒牙生命损失。");
        _test.False(f.Enemy.HasStatusEffect("poisoned"), "毒伤未入血不施加中毒。");
        using var unresisted = new BonusStepRuntimeFixture();
        unresisted.Enemy.ReplaceDamageResistancesTyped(new Dictionary<StringName, StringName>());
        unresisted.Begin(2); int unresistedBefore = unresisted.Enemy.GetCurrentHp();
        Issue(unresisted, "equipment_scorpion_fang", unresisted.Enemy);
        _test.Eq(unresistedBefore - unresisted.Enemy.GetCurrentHp(), 12, "毒牙应仅造成2D6毒伤，不产生穿刺伤害。");
    }
    private void Recovery()
    {
        using var f = new BonusStepRuntimeFixture();
        f.Begin(2); f.Actor.SetCurrentHp(151);
        _test.False(f.Entry(f.Actor, "equipment_scorpion_heat_recovery").IsSelectable, "生命高于一半时不可热息回生。");
        f.Actor.SetCurrentHp(150); Issue(f, "equipment_scorpion_heat_recovery", f.Actor);
        _test.True(f.Actor.GetCurrentHp() > 150, "生命不高于一半时正式恢复生命。");
        _test.False(f.Entry(f.Actor, "equipment_scorpion_heat_recovery").IsSelectable, "热息回生每战一次。");
    }
    private void Coating()
    {
        using var f = new BonusStepRuntimeFixture();
        f.Begin(2); Issue(f, "equipment_scorpion_coating", f.Actor);
        _test.Eq(f.Actor.GetStatusEffect("scorpion_coating")?.stacks ?? 0, 3, "淬刃创建3个命中机会。");
        _test.False(f.Entry(f.Actor, "equipment_scorpion_coating").IsSelectable, "淬刃有效时不能重施补满。");
    }
    private void AttackBonuses()
    {
        using var f = new BonusStepRuntimeFixture();
        f.Begin(2);
        BattleCommand command = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Actor, f.Enemy);
        try
        {
            var normal = f.Runtime.PreviewCommand(command);
            var specs = normal?.hit_preview?.AttackRollModifierBreakdownTyped;
            _test.Eq(specs?.Where(x => x.label == "毒牙戒指" || x.label == "蝎尾贯甲").Sum(x => x.modifier_delta) ?? 0, 2, "普通命中预览应累计戒指和六件+2。");
            f.Enemy.SetStatusEffect(new BattleStatusEffectState { status_id = "poisoned", stacks = 1, power = 1, duration = 120 });
            var poisoned = f.Runtime.PreviewCommand(command);
            var poisonedSpecs = poisoned?.hit_preview?.AttackRollModifierBreakdownTyped;
            _test.Eq(poisonedSpecs?.Where(x => x.label == "毒牙戒指" || x.label == "蝎尾贯甲" || x.label == "刺后退沙").Sum(x => x.modifier_delta) ?? 0, 3, "对起手中毒目标的近战预览应合计+3。");
        }
        finally { BattleTestFixture.DisposeBattleCommand(command); }
    }
    private void Preparation()
    {
        using var f = new BonusStepRuntimeFixture();
        f.Begin(1); Issue(f, "equipment_scorpion_prepare", f.Actor);
        _test.Eq(f.Actor.GetCurrentAp(), 1, "蓄刺不消耗AP。");
        _test.True(f.Actor.HasStatusEffect("scorpion_prepared"), "蓄刺创建准备状态。");
        _test.False(f.Entry(f.Actor, "equipment_scorpion_prepare").IsSelectable, "准备有效时不能重施。");
    }
}
