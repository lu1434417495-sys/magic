using System;
using System.Linq;
using Godot;

// Focused frozen-fact boundary checks. Formal command/renderer cases are exercised
// separately by the unit-spell native scene; no combat outcome is calculated here.
public partial class run_unit_spell_capture_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            CheckEligibility();
            CheckFrozenContactAndTerminal();
            CheckMissDoesNotBorrowExistingStatus();
            CheckBarrierContactHeight();
            CheckInterruptedCastHasNoContact();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Unit spell capture regression")); }
    }

    private void CheckEligibility()
    {
        foreach (string id in new[] { "mage_ashen_mark", "mage_black_flame", "mage_boulder_throw",
            "mage_cinder_bolt", "mage_conductive_mark", "mage_cryo_lock", "mage_earthen_grasp",
            "mage_ether_pull", "mage_fear_whisper", "mage_glacial_prison" })
        {
            SkillDefinition definition = TestSkillDefinitionProjection.LoadSkillDefinition(id);
            _test.True(BattleUnitSpellContentRules.Supports(definition), id + " uses one supported spell contact");
            _test.True(BattleUnitSpellContentRules.Enabled(definition), id + " opts in through its animation profile");
        }
        foreach (string id in new[] { "mage_arcane_missile", "mage_force_lance", "mage_confusion_wave",
            "mage_chain_lightning", "basic_attack" })
            _test.False(BattleUnitSpellContentRules.Supports(TestSkillDefinitionProjection.LoadSkillDefinition(id)),
                id + " remains in its own ordered/area/weapon contract");
        _test.False(BattleUnitSpellContentRules.Enabled(null), "Missing definitions never opt in");
        var bone = TestSkillDefinitionProjection.LoadSkillDefinition("mage_bone_chill");
        _test.True(BattleUnitSpellContentRules.Enabled(bone), "Bone chill now owns an independent animation");
        var unprofiled = TestSkillDefinitionProjection.BuildSkill("unit_spell_unprofiled", maxLevel: 7,
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("unit_spell_unprofiled",
                effects: bone.CombatProfile.EffectDefinitions, minTargetCount: 1, maxTargetCount: 1,
                projectileKind: "magical", attackDeliveryKind: BattleSpellAttackDeliveryKind.ProjectileSpell));
        _test.True(BattleUnitSpellContentRules.Supports(unprofiled), "Generic eligibility is independent of concrete skill ID");
        _test.False(BattleUnitSpellContentRules.Enabled(unprofiled), "Eligible unprofiled skills do not opt in");
    }

    private void CheckFrozenContactAndTerminal()
    {
        using var fixture = new Fixture();
        using var batch = new BattleEventBatch();
        var statusIds = new StringNameList { "burning" };
        var damageEvents = new[] { new DamageEventResult { DamageTag = "fire", HpDamage = 20, ShieldAbsorbed = 7 } };
        using (var capture = fixture.Capture(batch))
        {
            fixture.Source.SetFacing(BattleFacing.South);
            capture.BeforeContact();
            fixture.Target.SetCurrentHp(80);
            fixture.Target.SetStatusEffect(new BattleStatusEffectState { status_id = "burning", duration = 80, stacks = 1 });
            capture.Record(default, new AttackEffectResolutionResult {
                AttackResolution = AttackResolutionKind.CriticalHit, AttackSuccess = true, CriticalHit = true,
                HpDamage = 20, ShieldAbsorbed = 7, StatusEffectIds = statusIds, DamageEvents = damageEvents });
            // A synchronous reaction changes the contact target and another unit.
            fixture.Target.SetCurrentHp(95);
            fixture.Target.GetStatusEffect("burning").duration = 5;
            fixture.Source.SetCurrentHp(60);
            batch.AddChangedUnitId(fixture.Source.unit_id);
            statusIds.Clear();
            damageEvents[0] = new DamageEventResult { DamageTag = "freeze", HpDamage = 999 };
        }
        var fact = Fact(batch);
        _test.True(fact.Released && fact.Hit && fact.CriticalHit, "Only recorded contact reports released critical hit");
        _test.Eq(fact.TargetBefore.Hp, 100, "Start snapshot predates damage");
        _test.Eq(fact.TargetAtImpact.Hp, 80, "Contact preserves HP before later reaction");
        _test.Eq(fact.TargetAfter.Hp, 95, "Terminal keeps real post-reaction HP");
        _test.Eq(fact.SourceAfter.Hp, 60, "Terminal captures reaction damage on caster");
        _test.Eq(fact.ShieldAbsorbed, 7, "Actual shield component is retained");
        _test.Eq(fact.AppliedStatuses.Single().DurationTu, 80, "Status duration is frozen at contact");
        _test.Eq(fact.DamagePresentation.Components.Single().HpDamage, 20, "Damage arrays cannot mutate a recorded fact");
        _test.Eq(fact.Participants.At(BattlePresentationCheckpointKind.Contact)
            .Single(unit => unit.UnitId == fixture.Target.unit_id).Hp, 80, "Timeline contact shares committed contact state");
        _test.Eq(fact.Participants.At(BattlePresentationCheckpointKind.Terminal)
            .Single(unit => unit.UnitId == fixture.Target.unit_id).Hp, 95, "Timeline terminal preserves subsequent reactions");
        fixture.Target.SetAnchorCoord(new(6, 6));
        _test.Eq(fact.TargetAfter.Anchor, new Vector2I(4, 2), "Published positions do not borrow live units");
    }

    private void CheckMissDoesNotBorrowExistingStatus()
    {
        using var fixture = new Fixture();
        using var batch = new BattleEventBatch();
        fixture.Target.SetStatusEffect(new BattleStatusEffectState { status_id = "frozen", duration = 120, stacks = 1 });
        using (var capture = fixture.Capture(batch))
        {
            capture.BeforeContact();
            capture.Record(default, new AttackEffectResolutionResult { AttackResolution = AttackResolutionKind.Miss });
        }
        var fact = Fact(batch);
        _test.True(fact.Released && !fact.Hit, "A real miss has a released projectile");
        _test.Eq(fact.AppliedStatuses.Count, 0, "Existing frozen state is not a new successful application");
        _test.Eq(fact.TargetAtImpact.Hp, 100, "Miss does not invent damage");
    }

    private void CheckBarrierContactHeight()
    {
        using var fixture = new Fixture();
        using var batch = new BattleEventBatch();
        var visual = new BattleBarrierVisualSnapshot("barrier", fixture.Target.unit_id, "test",
            new(3, 2), 2, 100, new[] { new BattleBarrierVisualCell(new(3, 2), 2) },
            new[] { new BattleBarrierVisualLayer("layer", "test", 0, false) });
        var contact = new BattleBarrierPresentation(BattleBarrierPresentationKind.Blocked,
            visual, visual, "layer", new(2.5f, 2), 6);
        using (var capture = fixture.Capture(batch))
        {
            capture.BeforeContact();
            capture.Record(new(true, true, BlockedCoord: contact.ContactCoord, Contact: contact));
        }
        var fact = Fact(batch);
        _test.True(fact.Released && fact.Blocked && !fact.Hit, "Barrier ends an actual release before target hit");
        _test.Eq(fact.BlockedCoord.Value, new Vector2(2.5f, 2), "Fractional actual barrier boundary is preserved");
        _test.Eq(fact.BlockedHeight, 6, "Barrier contact height wins over rounded cell terrain");
        _test.Eq(fact.BarrierInteractions.Single().ContactHeight, 6, "Barrier interaction retains detached contact");
        _test.Eq(fact.TargetAtImpact.Hp, 100, "Blocked shot has no invented target damage");
    }

    private void CheckInterruptedCastHasNoContact()
    {
        using var fixture = new Fixture();
        using var batch = new BattleEventBatch();
        var capture = fixture.Capture(batch);
        fixture.Source.SetCurrentHp(0);
        batch.AddChangedUnitId(fixture.Source.unit_id);
        capture.Dispose();
        capture.Dispose();
        var fact = Fact(batch);
        _test.False(fact.Released, "Interruption cannot invent a release");
        _test.False(fact.SourceAfter.IsAlive, "Interrupted cast still projects committed caster death");
        _test.Eq(fact.Participants.At(BattlePresentationCheckpointKind.Contact).Count, 0,
            "Zero-contact action has no contact checkpoint");
        _test.True(fact.Participants.At(BattlePresentationCheckpointKind.Prelude).Count > 0,
            "Interruption retains prelude mutations");
        _test.Eq(fact.AppliedStatuses.Count, 0, "Interrupted action applies no status");
    }

    private static BattleUnitSpellPresentation Fact(BattleEventBatch batch) =>
        batch.ActionPresentations.OfType<BattleUnitSpellPresentation>().Single();

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleState State = BattleTestFixture.BuildFlatState("unit_spell_capture", new(8, 8));
        internal readonly BattleUnitState Source = BattleTestFixture.BuildUnit("caster", "player", new(2, 2), 3, 100);
        internal readonly BattleUnitState Target = BattleTestFixture.BuildUnit("target", "enemy", new(4, 2), 3, 100);
        internal Fixture() => BattleTestFixture.InstallUnits(State, new[] { Source }, new[] { Target });
        internal BattleUnitSpellPresentationCapture Capture(BattleEventBatch batch) =>
            new(State, Source, Target, batch, "cinder_bolt");
        public void Dispose() => BattleTestFixture.DisposeBattleState(State);
    }
}
