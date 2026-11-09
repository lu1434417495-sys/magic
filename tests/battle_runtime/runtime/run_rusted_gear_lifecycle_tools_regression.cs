using System;
using System.Linq;
using Godot;

public partial class run_rusted_gear_lifecycle_tools_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { Thresholds(); FormAndBoost(); Tools(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Rusted gear lifecycle and tools regression"));
    }
    private static void Refresh(RustedGearRuntimeFixture f)
    { f.Runtime._unit_factory.RefreshEquipmentProjection(f.Source); f.Runtime.ReconcileEquipmentTemporalState(); f.Prime(); }
    private void Thresholds()
    {
        using var f = new RustedGearRuntimeFixture(5);
        var key = f.Entry("prime").BattleResourceAction.Key;
        var guard = f.Command("pressure_guard", f.Ally);
        _test.True(f.Runtime.PreviewCommand(guard).allowed, "Five pieces allow the allied guard.");
        var cloak = f.Source.GetEquipmentView().PopEquippedInstance("cloak"); Refresh(f);
        _test.False(f.Runtime.PreviewCommand(guard).allowed, "Dropping below five invalidates a queued allied guard.");
        _test.Eq(f.Entry("pressure_guard").BattleResourceAction.GuardAmount, 16, "The single guard entry downgrades to sixteen.");
        _test.Eq(f.State.GetOrCreateEquipmentResource(key).Amount, 2, "Keeping three pieces retains pressure.");
        f.Execute("pressure_guard");
        var item = f.Snapshot.Items[cloak.item_id];
        f.Source.GetEquipmentView().SetEquippedEntry("cloak", cloak.item_id, item.GetEquipmentSlotIdsTyped(), cloak); Refresh(f);
        _test.Eq(f.Entry("pressure_guard").BattleResourceAction.CooldownRemainingTu, 60, "Upgrading preserves the same guard cooldown.");
        f.Source.GetEquipmentView().PopEquippedInstance("head");
        f.Source.GetEquipmentView().PopEquippedInstance("hands");
        f.Source.GetEquipmentView().PopEquippedInstance("feet"); Refresh(f);
        _test.Eq(f.State.GetOrCreateEquipmentResource(key).Amount, 0, "Losing three pieces clears the pool.");
        f.Source.GetEquipmentView().SetEquippedEntry("head", "armor_rusted_gear_head", new StringName[] { "head" },
            EquipmentInstanceState.CreateInstance("armor_rusted_gear_head", "replacement_head")); Refresh(f);
        _test.Eq(f.Entry("prime").BattleResourceAction.Amount, 0, "Reacquiring the third piece does not seed initial pressure.");
        _test.Eq(f.Entry("pressure_guard").BattleResourceAction.CooldownRemainingTu, 60, "Loss and reacquisition cannot clear the guard clock.");
    }
    private void FormAndBoost()
    {
        using var f = new RustedGearRuntimeFixture();
        f.State.GetOrCreateEquipmentResource(f.Entry("prime").BattleResourceAction.Key).Amount = 6;
        int capacity = f.Source.GetMovePointCapacity();
        f.Execute("steam_boost");
        _test.True(f.Source.EquipmentTemporalState.HasMovePreparation("equipment_rusted_gear_steam_boost"), "Paid boost installs a pending move preparation.");
        _test.Eq(f.Source.GetMovePointCapacity(), capacity, "Preparation does not change current movement capacity.");
        f.Execute("overdrive");
        _test.Eq(f.Entry("prime").BattleResourceAction.Amount, 1, "Boost and overdrive can coexist and preserve the remaining pressure.");
        _test.True(f.Source.HasStatusEffect("rusted_gear_overdrive"), "Overdrive has its formal status projection.");
        _test.Eq(BattleEquipmentResourceRules.ArmorClassBonus(f.State, f.Source), 2, "Active form provides exact AC bonus.");
        _test.Eq(BattleEquipmentResourceRules.AttackBonus(f.State, f.Source), 2, "Active form provides exact attack bonus.");
        var poison = TestSkillDefinitionProjection.BuildEffect("status", statusId: "poisoned", durationTu: 120);
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Source, new[] { poison }, DamageResolutionContext.Empty().WithBattleState(f.State));
        _test.False(f.Source.HasStatusEffect("poisoned"), "The form rejects poisoned even without a saving throw.");
        f.Runtime.OnEquipmentActivationEnded(f.Source); f.Begin();
        _test.Eq(f.Source.GetMovePointCapacity(), capacity + 3, "Boost is consumed by the next normal activation.");
        _test.False(f.Entry("steam_boost").IsSelectable, "An active boost cannot be prepared again.");
        f.Advance(30);
        var badge = f.Source.GetEquipmentView().PopEquippedInstance("badge"); Refresh(f);
        _test.False(f.Source.HasStatusEffect("rusted_gear_overdrive"), "Losing ten removes the form projection immediately.");
        _test.Eq(f.Entry("prime").BattleResourceAction.CoolingRemainingTu, 60, "Losing ten starts sixty TU cooling.");
        _test.Eq(BattleTemporaryHitPointService.Read(f.Source, 30).Remaining, 40, "Early form loss leaves already-granted temporary HP.");
        _test.Eq(BattleEquipmentResourceRules.ArmorClassBonus(f.State, f.Source), 0, "Early form loss removes continuing AC.");
        var item = f.Snapshot.Items[badge.item_id];
        f.Source.GetEquipmentView().SetEquippedEntry("badge", badge.item_id, item.GetEquipmentSlotIdsTyped(), badge); Refresh(f);
        _test.False(f.Entry("overdrive").IsSelectable, "Re-equipping cannot restore the once-per-battle form use.");
        _test.Eq(f.Entry("prime").BattleResourceAction.CoolingRemainingTu, 60, "Re-equipping does not shorten cooling.");
    }
    private void Tools()
    {
        using var f = new RustedGearRuntimeFixture();
        f.Source.SetCurrentHp(100); f.Execute("life_support");
        _test.Eq(f.Source.GetCurrentHp(), 132, "Life support resolves its native four d8 healing dice.");
        var raven = f.Snapshot.Skills["equipment_rusted_gear_raven_strike"].CombatProfile.EffectDefinitions;
        var failed = DamageResolutionContext.Create(false, true, true, damageRollMode: "maximum").WithBattleState(f.State)
            .WithSaveRollOverrides(new[] { 1 });
        var result = f.Runtime.GetDamageResolver().ResolveEffects(f.Source, f.Enemy, raven, failed);
        _test.True(f.Enemy.HasStatusEffect("armor_weakened"), "Raven's same failed save applies the fixed armor debuff.");
        _test.Eq(result.Damage, 18, "Raven's failed save deals three d6 piercing.");
        f.Enemy.RemoveStatusEffect("armor_weakened"); f.Enemy.attribute_snapshot.SetValue("agility", 100);
        var success = f.Runtime.GetDamageResolver().ResolveEffects(f.Source, f.Enemy, raven, failed.WithSaveRollOverrides(new[] { 20 }));
        _test.False(f.Enemy.HasStatusEffect("armor_weakened"), "Raven's same successful save rejects the debuff.");
        _test.Eq(success.Damage, 9, "Raven's successful save halves damage.");
        f.State.GetOrCreateEquipmentResource(f.Entry("prime").BattleResourceAction.Key).Amount = 3;
        int allyHp = f.Ally.GetCurrentHp(); int ap = f.Source.GetCurrentAp();
        var vent = f.Command("pressure_vent", new Vector2I(6, 3));
        _test.True(f.Runtime.PreviewCommand(vent).allowed, "The formal cone command is available.");
        using (f.Runtime.IssueCommand(vent)) { }
        _test.Eq(f.Entry("prime").BattleResourceAction.Amount, 0, "Vent pays three pressure.");
        _test.Eq(f.Source.GetCurrentAp(), ap - 2, "Vent pays two AP.");
        _test.Eq(f.Ally.GetCurrentHp(), allyHp, "The vent never damages allies in the cone.");
    }
}
