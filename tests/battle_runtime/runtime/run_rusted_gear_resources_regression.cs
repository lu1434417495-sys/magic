using System;
using System.Linq;
using Godot;

public partial class run_rusted_gear_resources_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { Commands(); DamageSupply(); Lifecycle(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Rusted gear resources regression"));
    }
    private static BattleEquipmentResourceState Pool(RustedGearRuntimeFixture f) => f.State.GetOrCreateEquipmentResource(f.Entry("prime").BattleResourceAction.Key);
    private void Commands()
    {
        using (var f = new RustedGearRuntimeFixture(3))
        {
            _test.Eq(Pool(f).Amount, 2, "Qualified battle entry initializes two pressure.");
            int ap = f.Source.GetCurrentAp();
            var invalid = f.Command("pressure_guard", f.Ally);
            _test.False(f.Runtime.PreviewCommand(invalid).allowed, "Three pieces cannot shield an ally.");
            using (f.Runtime.IssueCommand(invalid)) { }
            _test.Eq(f.Source.GetCurrentAp(), ap, "Rejected target spends no AP.");
            _test.Eq(Pool(f).Amount, 2, "Rejected target spends no pressure.");
            f.Execute("pressure_guard");
            _test.Eq(Pool(f).Amount, 0, "Base guard pays two pressure.");
            _test.Eq(BattleTemporaryHitPointService.Read(f.Source, 0).Remaining, 16, "Three-piece guard grants sixteen temporary HP.");
            _test.Eq(f.Source.GetCurrentAp(), ap - 1, "Guard costs exactly one AP.");
        }
        using (var protectedUnit = new RustedGearRuntimeFixture())
        {
            BattleTemporaryHitPointService.Grant(protectedUnit.Source, 80, 300,
                new(protectedUnit.Source.unit_id, "", "larger_existing_guard"), 0);
            protectedUnit.Execute("prime");
            int ap = protectedUnit.Source.GetCurrentAp();
            protectedUnit.Execute("overdrive");
            _test.Eq(Pool(protectedUnit).Amount, 0, "Overdrive pays its full pressure cost even when its shield cannot improve the existing pool.");
            _test.Eq(protectedUnit.Source.GetCurrentAp(), ap - 1, "Overdrive pays AP when the existing shield is stronger.");
            _test.Eq(Pool(protectedUnit).FormEndsAtTu, 180, "Independent overdrive benefits remain available under a stronger shield.");
            _test.Eq(BattleTemporaryHitPointService.Read(protectedUnit.Source, 0).Remaining, 80, "Overdrive does not replace a stronger existing shield.");
        }
        using var full = new RustedGearRuntimeFixture();
        var before = SnapshotState.Capture(new BattleAiContext { state = full.State });
        var guard = full.Command("pressure_guard", full.Ally);
        for (int i = 0; i < 3; i++) _test.True(full.Runtime.PreviewCommand(guard).allowed, "Repeat detached preview is legal.");
        _test.Eq(Pool(full).Amount, 2, "Preview does not pay pressure.");
        _test.Eq(BattleTemporaryHitPointService.Read(full.Ally, 0).Remaining, 0, "Preview does not grant real temporary HP.");
        full.Execute("prime"); full.Execute("overdrive");
        _test.Eq(Pool(full).Amount, 0, "Prime then overdrive spends two plus four without refill.");
        _test.Eq(BattleTemporaryHitPointService.Read(full.Source, 0).Remaining, 40, "Overdrive grants forty temporary HP.");
        _test.Eq(Pool(full).FormEndsAtTu, 180, "Overdrive uses an absolute 180 TU deadline.");
        _test.Eq(full.Entry("pressure_guard").BattleResourceAction.EffectiveCost, 1, "Overdrive discounts guard to one.");
        _test.Eq(full.Entry("pressure_vent").BattleResourceAction.EffectiveCost, 2, "Overdrive discounts vent to two, not AP.");
        _test.Eq(full.Entry("steam_boost").BattleResourceAction.EffectiveCost, 1, "Discount has a floor of one.");
        full.Advance(60); full.Execute("prime");
        var stale = full.Command("pressure_guard", full.Ally);
        _test.True(full.Runtime.PreviewCommand(stale).allowed, "Discounted guard has a frozen preview.");
        int oldAp = full.Source.GetCurrentAp();
        full.Advance(180);
        _test.False(full.Runtime.PreviewCommand(stale).allowed, "Expired discount invalidates the old command.");
        int currentAp = full.Source.GetCurrentAp();
        using (full.Runtime.IssueCommand(stale)) { }
        _test.Eq(full.Source.GetCurrentAp(), currentAp, "Stale command cannot partially pay AP.");
        _test.Eq(Pool(full).Amount, 2, "Stale command cannot partially pay pressure.");
        _test.Eq(Pool(full).CoolingEndsAtTu, 240, "Natural expiry starts sixty TU cooling.");
        full.Execute("pressure_guard", full.Ally);
        _test.Eq(BattleTemporaryHitPointService.Read(full.Ally, 180).Remaining, 24, "Cooling permits the upgraded allied guard.");
        _test.False(full.Entry("overdrive").IsSelectable, "Overdrive remains once per wearer/set/battle.");
    }
    private void DamageSupply()
    {
        using var f = new RustedGearRuntimeFixture();
        var hit = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_slash", power: 4);
        BattleTemporaryHitPointService.Grant(f.Source, 20, 120, new(f.Source.unit_id, "", "test_shield"), 0);
        var context = Context(f, 1);
        int hp = f.Source.GetCurrentHp();
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Source, new[] { hit, hit }, context);
        _test.Eq(f.Source.GetCurrentHp(), hp, "Temporary HP absorbs the native damage before HP.");
        _test.Eq(Pool(f).Amount, 3, "Two native packets in one enemy root yield only one pressure.");
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Source, new[] { hit }, Context(f, 2));
        _test.Eq(Pool(f).Amount, 3, "Different roots respect the global thirty TU interval.");
        f.Advance(30);
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Source, new[] { hit }, Context(f, 3));
        _test.Eq(Pool(f).Amount, 4, "The exact interval boundary permits the next gain.");
        f.Advance(60);
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Source, new[] { hit }, Context(f, 4).WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus));
        _test.Eq(Pool(f).Amount, 4, "Equipment supplemental packets never generate pressure.");
        f.Runtime.GetDamageResolver().ResolveEffects(f.Ally, f.Source, new[] { hit }, Context(f, 5));
        _test.Eq(Pool(f).Amount, 4, "Friendly damage never generates pressure.");
        f.Execute("overdrive"); f.Advance(240);
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Source, new[] { hit }, Context(f, 6));
        _test.Eq(Pool(f).Amount, 0, "Cooling disables only incoming-hit supply.");
        f.Execute("prime");
        _test.Eq(Pool(f).Amount, 2, "Cooling still permits manual loading.");
        f.Advance(300);
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Source, new[] { hit }, Context(f, 7));
        _test.Eq(Pool(f).Amount, 3, "Cooling's exact end restores incoming supply.");
    }
    private void Lifecycle()
    {
        using var f = new RustedGearRuntimeFixture();
        f.Execute("prime"); f.Execute("overdrive");
        var key = f.Entry("prime").BattleResourceAction.Key;
        var state = Pool(f); f.Advance(40);
        f.Source.SetCurrentHp(0); f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(state.Amount, 0, "Death clears pressure.");
        _test.Eq(state.CoolingEndsAtTu, 100, "Early form end starts cooling at actual end time.");
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(state.CoolingEndsAtTu, 100, "Repeated cleanup does not extend cooling.");
        f.Source.SetCurrentHp(100); f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(state.Amount, 0, "Revival cannot reseed initial pressure.");
        var detached = BattleDetachedPreviewState.Create(f.State);
        detached.State.TryGetEquipmentResource(key, out var copy); copy.Amount = 6;
        _test.Eq(state.Amount, 0, "Detached resource pools are independently owned.");
        BattleTestFixture.DisposeBattleFixture(null, detached.State);
    }
    private static DamageResolutionContext Context(RustedGearRuntimeFixture f, long id) =>
        DamageResolutionContext.Create(false, true, true, damageRollMode: "maximum").WithBattleState(f.State)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithDamageApplicationHookContext(null, BattleEffectOrigin.PlayerCommand())
            .WithAttackAction(new BattleAttackActionContext(new(id), id, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon));
}
