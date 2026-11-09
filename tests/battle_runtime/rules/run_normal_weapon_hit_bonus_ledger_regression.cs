using System;
using Godot;

public partial class run_normal_weapon_hit_bonus_ledger_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var state = new BattleState();
            var first = new BattleNormalWeaponHitBonusKey("wearer", "first");
            var second = new BattleNormalWeaponHitBonusKey("wearer", "second");
            var other = new BattleNormalWeaponHitBonusKey("other", "first");
            _test.True(!state.TryConsumeNormalWeaponHitBonus(first, 0), "no normal activation means no allowance");
            _test.True(state.TryConsumeNormalWeaponHitBonus(first, 1), "first profile can trigger");
            _test.True(!state.TryConsumeNormalWeaponHitBonus(first, 1), "same activation cannot trigger twice");
            _test.True(state.TryConsumeNormalWeaponHitBonus(second, 1), "separate profile has independent allowance");
            _test.True(state.TryConsumeNormalWeaponHitBonus(other, 1), "separate wearer has independent allowance");
            var detached = new BattleState();
            detached.RestoreNormalWeaponHitBonuses(state.CaptureNormalWeaponHitBonuses());
            _test.True(!detached.TryConsumeNormalWeaponHitBonus(first, 1), "detached state inherits consumed allowance");
            _test.True(detached.TryConsumeNormalWeaponHitBonus(first, 2), "next activation restores allowance");
            _test.True(!state.TryConsumeNormalWeaponHitBonus(first, 1), "detached mutation cannot alter real ledger");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Normal weapon hit bonus ledger regression"));
    }
}
