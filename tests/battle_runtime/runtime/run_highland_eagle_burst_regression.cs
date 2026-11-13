using System;
using System.Linq;
using Godot;

public partial class run_highland_eagle_burst_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            foreach (bool critical in new[] { false, true })
            {
                TestIndependentWeaponPools(critical, threeWeaponPools: false);
                TestIndependentWeaponPools(critical, threeWeaponPools: true);
            }
            TestTwoUsesAndPreviewIsolation();
            TestAllMissesReleaseReservation();
            TestImmunityConsumesCommittedHit();
            TestPendingInvalidation("height");
            TestPendingInvalidation("source");
            TestPendingInvalidation("weapon");
            TestOnlySelectedTargetAndFirstSegment();
            TestLethalPrimaryDoesNotRetargetSupplements();
            TestFixedArrowCannotSelectBurst();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Highland eagle burst production regression"));
    }

    private void TestIndependentWeaponPools(bool critical, bool threeWeaponPools)
    {
        using var baseline = new HighlandEagleBurstTestFixture(critical);
        using var boosted = new HighlandEagleBurstTestFixture(critical);
        var baseTarget = HighlandEagleBurstTestFixture.Enemy("baseline");
        var burstTarget = HighlandEagleBurstTestFixture.Enemy("burst");
        baseline.Setup(baseTarget); boosted.Setup(burstTarget);
        string skill = threeWeaponPools ? "archer_long_draw" : "archer_aimed_shot";
        baseline.Learn(skill, threeWeaponPools ? 3 : 1); boosted.Learn(skill, threeWeaponPools ? 3 : 1);
        var ordinary = baseline.Command(skill, baseTarget, burst: false, windupTier: threeWeaponPools ? 2 : 0);
        var burst = boosted.Command(skill, burstTarget, windupTier: threeWeaponPools ? 2 : 0);
        var option = boosted.Option(skill, burstTarget);
        _test.True(option.Available && option.IsBurst, "published ten-piece bow exposes an available Burst option");
        _test.Eq(option.BurstWeaponDiceCopies, 2, "published Burst authorizes two additional original weapon pools");
        _test.Eq(option.MinimumHeightAdvantage, 2, "published Burst requires two real height layers");
        _test.Eq(option.BurstBonusDice.Terms.Single().DiceCount, 4, "published fixed supplement contains four dice");
        _test.Eq(option.BurstBonusDice.Terms.Single().DiceSides, 8, "published fixed supplement uses d8");
        var preview = boosted.Runtime.PreviewCommand(burst);
        var ordinaryPreview = baseline.Runtime.PreviewCommand(ordinary);
        _test.True(ordinaryPreview.allowed, "The same production shot remains legal without Burst.");
        _test.True(preview.allowed, $"Burst production preview allows {skill}: {string.Join(" | ", preview.LogLinesTyped)}");
        _test.Eq(boosted.Used, 0, "preview cannot spend a Burst use");
        _test.Eq(boosted.Reservations, 0, "preview cannot reserve a live Burst use");
        int hp = burstTarget.GetCurrentHp();
        int ordinaryHp = baseTarget.GetCurrentHp();
        using (var ignored = baseline.Runtime.IssueCommand(ordinary)) { }
        using (var ignored = boosted.Runtime.IssueCommand(burst)) { }
        if (threeWeaponPools)
        {
            _test.True(baseline.Source.HasPendingCast() && boosted.Source.HasPendingCast(), "production three-W shot starts real windup");
            _test.Eq(boosted.Reservations, 1, "windup retains exactly one Burst reservation");
            _test.Eq(boosted.Used, 0, "starting windup does not consume the use");
            baseline.Advance(Math.Max(baseline.Source.pending_cast?.BaseCastingTimeTu ?? 5, 5));
            boosted.Advance(Math.Max(boosted.Source.pending_cast?.BaseCastingTimeTu ?? 5, 5));
            _test.False(boosted.Source.HasPendingCast(), "three-W pending command finishes normally");
        }
        var native = baseline.Main(baseTarget);
        var augmented = boosted.Main(burstTarget);
        int expectedNativeDice = threeWeaponPools ? 3 : 1; // Published Phoenix bow has one d8 per W.
        _test.Eq(native.WeaponDamageDice.Count, expectedNativeDice, "production skill determines original W before Burst");
        _test.Eq(augmented.WeaponDamageDice.Count, native.WeaponDamageDice.Count, "Burst cannot enlarge the original W pool");
        _test.Eq(augmented.WeaponBurstDamageDice.Count, native.WeaponDamageDice.Count * 2, "Burst rolls precisely two independent copies of original post-skill W");
        _test.Eq(augmented.WeaponBurstDamageDice.Sides, native.WeaponDamageDice.Sides, "Burst preserves weapon die sides");
        _test.Eq(augmented.WeaponBurstDamageDice.Bonus, 0, "Burst never copies the weapon flat bonus");
        _test.Eq(augmented.WeaponDamageDice.Bonus, native.WeaponDamageDice.Bonus, "native weapon flat bonus remains unchanged");
        _test.Eq(augmented.DamageDice.Count, native.DamageDice.Count, "native skill dice are not copied");
        _test.Eq(augmented.BonusDamageDice.Count, native.BonusDamageDice.Count, "other equipment and conditional dice are not copied");
        _test.Eq(augmented.CriticalExtraWeaponDamageDice.Count, native.CriticalExtraWeaponDamageDice.Count, "critical duplicates only the original W");
        _test.Eq(augmented.CriticalExtraWeaponDamageDice.Count, critical ? expectedNativeDice : 0, "critical W remains independent from two Burst W pools");
        _test.Eq(augmented.CriticalExtraDamageDice.Count, native.CriticalExtraDamageDice.Count, "Burst does not alter native critical skill dice");
        var fixedPackages = boosted.Resolver.Events.Where(e => e.Damage.DamageSourceGroup == "equipment_weapon_burst").ToArray();
        _test.Eq(fixedPackages.Length, 1, "one successful selected main segment submits one fixed supplement");
        if (fixedPackages.Length == 1)
        {
            var fixedPackage = fixedPackages[0].Damage;
            _test.Eq(fixedPackage.DamageTag, new StringName("physical_pierce"), "fixed supplement uses published piercing tag");
            _test.Eq(fixedPackage.BonusDamageDice.Count, 4, "fixed supplement remains four dice on normal and critical hits");
            _test.Eq(fixedPackage.BonusDamageDice.Sides, 8, "fixed supplement remains d8");
            _test.False(fixedPackage.CriticalHit, "fixed equipment supplement never inherits critical doubling");
            _test.Eq(fixedPackage.OffenseMultiplier, 1.0, "fixed supplement ignores attacker damage multipliers");
        }
        _test.Eq(boosted.Resolver.Events.Where(e => e.Damage.DamageTag == "fire").Sum(e => e.Damage.BonusDamageDice.Count),
            baseline.Resolver.Events.Where(e => e.Damage.DamageTag == "fire").Sum(e => e.Damage.BonusDamageDice.Count),
            "Phoenix bow fire-arrow dice are unchanged by Burst");
        _test.Eq(boosted.Used, 1, "weapon and fixed supplements share one committed use");
        _test.Eq(boosted.Reservations, 0, "completed Burst releases its reservation exactly once");
        if (!critical)
        {
            _test.Eq(preview.DamagePreviewTyped?.MaxDamage ?? -1, hp - burstTarget.GetCurrentHp(),
                $"{skill} tier={burst.windup_tier}: canonical maximum preview equals controlled maximum production execution");
            _test.Eq(ordinaryPreview.DamagePreviewTyped?.MaxDamage ?? -1, ordinaryHp - baseTarget.GetCurrentHp(),
                $"{skill} tier={ordinary.windup_tier}: ordinary maximum preview equals controlled maximum production execution without Burst");
        }
        int used = boosted.Used;
        boosted.Runtime._equipmentRangedRuntimeService.CompleteCommand(boosted.Source);
        boosted.Runtime._equipmentRangedRuntimeService.CompleteCommand(boosted.Source);
        _test.Eq(boosted.Used, used, "duplicate completion callbacks cannot charge another use");
        boosted.Advance(5);
        _test.Eq(boosted.Used, used, "later timeline completion cannot charge a completed Burst again");
        BattleRuntimeModule.DisposeBattlePreview(preview);
        BattleRuntimeModule.DisposeBattlePreview(ordinaryPreview);
    }

    private void TestTwoUsesAndPreviewIsolation()
    {
        using var fixture = new HighlandEagleBurstTestFixture();
        var target = HighlandEagleBurstTestFixture.Enemy(); fixture.Setup(target);
        var ai = fixture.Runtime._prepare_ai_context_for_decision(fixture.Source);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Source, ai);
        try
        {
            var before = BattleAiMutationSnapshot.Capture(ai);
            for (int i = 0; i < 3; i++)
            {
                var preview = fixture.Runtime.PreviewCommand(fixture.Command("basic_attack", target));
                _test.True(preview.allowed, "repeat preview remains legal before using Burst");
                BattleRuntimeModule.DisposeBattlePreview(preview);
            }
            _test.True(before.MatchesCurrentState(ai), $"repeat detached previews preserve exact live state: {string.Join(" | ", before.CompareCurrentState(ai))}");
        }
        finally { ai.ClearRuntimeBindings(); fixture.Runtime._runtime_services.ClearRuntimeBindings(); }
        for (int used = 1; used <= 2; used++)
        {
            if (used > 1) fixture.NextAction("basic_attack");
            using var batch = fixture.Runtime.IssueCommand(fixture.Command("basic_attack", target));
            _test.Eq(fixture.Used, used, "each successful Burst commits one wearer/set use");
            _test.Eq(fixture.Reservations, 0, "no reservation survives a completed command");
        }
        fixture.NextAction("basic_attack");
        var exhausted = fixture.Option("basic_attack", target);
        _test.Eq(exhausted.RemainingUses, 0, "third Burst is exhausted in the same battle");
        _test.False(exhausted.Available, "exhausted Burst is unavailable");
        fixture.Source.GetEquipmentView().SetEquippedEntry("head", "armor_highland_eagle_head", new StringName[] { "head" },
            EquipmentInstanceState.CreateInstance("armor_highland_eagle_head", "burst_rebound_head"));
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        _test.Eq(fixture.Option("basic_attack", target).RemainingUses, 0, "projection and anchor rebind cannot replenish wearer/set uses");
    }

    private void TestAllMissesReleaseReservation()
    {
        using var fixture = new HighlandEagleBurstTestFixture();
        var target = HighlandEagleBurstTestFixture.Enemy(); fixture.Setup(target); fixture.Learn("archer_double_nock");
        fixture.Runtime.ConfigureHitResolverForTests(new FixedMissResolver());
        int hp = target.GetCurrentHp();
        using var batch = fixture.Runtime.IssueCommand(fixture.Command("archer_double_nock", target));
        _test.Eq(target.GetCurrentHp(), hp, "all missed segments submit no main or Burst damage");
        _test.Eq(fixture.Used, 0, "all-miss command does not spend Burst use");
        _test.Eq(fixture.Reservations, 0, "all-miss root releases reservation");
        _test.Eq(fixture.Option("basic_attack", target).RemainingUses, 2, "both uses remain after all misses");
    }

    private void TestImmunityConsumesCommittedHit()
    {
        using var fixture = new HighlandEagleBurstTestFixture();
        var target = HighlandEagleBurstTestFixture.Enemy();
        target.SetDamageResistanceTyped("physical_pierce", "immune"); target.SetDamageResistanceTyped("fire", "immune");
        fixture.Setup(target);
        int hp = target.GetCurrentHp();
        using var batch = fixture.Runtime.IssueCommand(fixture.Command("basic_attack", target));
        _test.Eq(target.GetCurrentHp(), hp, "complete immunity absorbs native and Burst damage");
        _test.Eq(fixture.Used, 1, "a submitted immune hit still consumes one Burst use");
        _test.Eq(fixture.Reservations, 0, "immune committed hit leaves no reservation");
    }

    private void TestPendingInvalidation(string cause)
    {
        using var fixture = new HighlandEagleBurstTestFixture();
        var target = HighlandEagleBurstTestFixture.Enemy(); fixture.Setup(target); fixture.Learn("archer_long_draw", 3);
        using (var batch = fixture.Runtime.IssueCommand(fixture.Command("archer_long_draw", target, windupTier: 2))) { }
        _test.True(fixture.Source.HasPendingCast(), $"{cause}: Burst starts pending windup");
        _test.Eq(fixture.Reservations, 1, $"{cause}: pending command holds one reservation");
        int duration = Math.Max(fixture.Source.pending_cast?.BaseCastingTimeTu ?? 5, 5);
        if (cause == "height") fixture.SetHighGround(false);
        else
        {
            fixture.Source.GetEquipmentView().PopEquippedInstance(cause == "source" ? "badge" : "main_hand");
            fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        }
        fixture.Advance(duration);
        _test.Eq(fixture.Used, 0, $"{cause}: invalidated benefit does not spend a use");
        _test.Eq(fixture.Reservations, 0, $"{cause}: invalidation releases pending reservation");
        _test.False(fixture.Source.HasPendingCast(), $"{cause}: pending command reaches its terminal completion/interruption");
        _test.False(fixture.Resolver.Events.Any(e => e.Damage.WeaponBurstDamageDice.Count > 0
            || e.Damage.DamageSourceGroup == "equipment_weapon_burst"), $"{cause}: invalidated Burst emits no weapon or fixed supplement");
        if (cause == "height")
        {
            fixture.SetHighGround(true);
            _test.Eq(fixture.Option("basic_attack", target).RemainingUses, 2, "restoring height after released pending benefit retains both uses");
        }
    }

    private void TestLethalPrimaryDoesNotRetargetSupplements()
    {
        using var fixture = new HighlandEagleBurstTestFixture();
        var anchor = HighlandEagleBurstTestFixture.Enemy("lethal_anchor", new(4, 3));
        var other = HighlandEagleBurstTestFixture.Enemy("survivor", new(5, 3));
        anchor.SetCurrentHp(1);
        fixture.Setup(anchor, other); fixture.Learn("archer_multishot");
        var command = fixture.Command("archer_multishot", anchor, variant: "multishot_volley");
        command.SetTargetUnitIds(new[] { anchor.unit_id, other.unit_id });
        using var batch = fixture.Runtime.IssueCommand(command);
        _test.False(anchor.IsAlive(), "selected primary can kill its anchor before fixed supplement delivery");
        _test.Eq(fixture.Used, 1, "lethal primary with submitted Burst weapon pool consumes one use");
        _test.False(fixture.Resolver.Events.Any(e => e.Damage.DamageSourceGroup == "equipment_weapon_burst"),
            "lethal primary cannot send a fixed supplement to the corpse or another target");
        _test.False(fixture.Resolver.Events.Any(e => e.TargetId == other.unit_id && e.Damage.WeaponBurstDamageDice.Count > 0),
            "later surviving target cannot inherit the lethal anchor's Burst");
    }

    private void TestOnlySelectedTargetAndFirstSegment()
    {
        using (var fixture = new HighlandEagleBurstTestFixture())
        {
            var target = HighlandEagleBurstTestFixture.Enemy(); fixture.Setup(target); fixture.Learn("archer_double_nock");
            using var batch = fixture.Runtime.IssueCommand(fixture.Command("archer_double_nock", target));
            _test.Eq(fixture.Resolver.Events.Count(e => e.Damage.WeaponBurstDamageDice.Count > 0), 1,
                "multi-segment command enhances only its first qualifying main segment");
            _test.Eq(fixture.Used, 1, "multi-segment command spends only one Burst use");
        }
        using (var fixture = new HighlandEagleBurstTestFixture())
        {
            var anchor = HighlandEagleBurstTestFixture.Enemy("anchor", new(4, 3));
            var other = HighlandEagleBurstTestFixture.Enemy("other", new(5, 3));
            fixture.Setup(anchor, other); fixture.Learn("archer_multishot");
            var command = fixture.Command("archer_multishot", anchor, variant: "multishot_volley");
            command.SetTargetUnitIds(new[] { other.unit_id, anchor.unit_id });
            var preview = fixture.Runtime.PreviewCommand(command);
            _test.True(preview.allowed, $"ordered multi-target Burst preview is legal: {string.Join(" | ", preview.LogLinesTyped)}");
            using var batch = fixture.Runtime.IssueCommand(command);
            _test.True(fixture.Resolver.Events.Any(e => e.TargetId == anchor.unit_id && e.Damage.WeaponBurstDamageDice.Count > 0),
                "selected anchor receives the Burst even when another target resolves first");
            _test.False(fixture.Resolver.Events.Any(e => e.TargetId == other.unit_id && (e.Damage.WeaponBurstDamageDice.Count > 0
                || e.Damage.DamageSourceGroup == "equipment_weapon_burst")), "non-anchor target cannot steal either Burst supplement");
            _test.Eq(fixture.Used, 1, "multi-target root shares a single reservation");
            BattleRuntimeModule.DisposeBattlePreview(preview);
        }
    }

    private void TestFixedArrowCannotSelectBurst()
    {
        using var fixture = new HighlandEagleBurstTestFixture();
        var target = HighlandEagleBurstTestFixture.Enemy(); fixture.Setup(target); fixture.Learn("archer_far_horizon");
        _test.False(fixture.Option("archer_far_horizon", target).Available, "fixed arrow with no W cannot select Burst");
        var forged = fixture.Command("archer_far_horizon", target);
        var forgedPreview = fixture.Runtime.PreviewCommand(forged);
        _test.False(forgedPreview.allowed, "forged no-W Burst fails canonical preview");
        int hp = target.GetCurrentHp();
        using (var forgedBatch = fixture.Runtime.IssueCommand(forged)) { }
        _test.Eq(target.GetCurrentHp(), hp, "forged no-W Burst is rejected before original damage");
        _test.Eq(fixture.Used, 0, "rejected no-W selection spends no use");
        fixture.NextAction("archer_far_horizon");
        using var batch = fixture.Runtime.IssueCommand(fixture.Command("archer_far_horizon", target, burst: false));
        _test.True(fixture.Resolver.Events.Any(e => e.Damage.IsEquipmentFollowup && e.Damage.BonusDamageDice.Sides == 8
            && e.Damage.DamageSourceGroup != "equipment_weapon_burst"),
            "ordinary fixed arrow still receives its independent action opening package; "
                + $"logs={string.Join(" | ", batch.LogLinesTyped)}; "
                + $"events={string.Join(" | ", fixture.Resolver.Events.Select(e => $"{e.TargetId}:followup={e.Damage.IsEquipmentFollowup},dice={e.Damage.BonusDamageDice.Count}d{e.Damage.BonusDamageDice.Sides}"))}");
        _test.Eq(fixture.Used, 0, "ordinary fixed arrow cannot spend a Burst use");
        BattleRuntimeModule.DisposeBattlePreview(forgedPreview);
    }
}
