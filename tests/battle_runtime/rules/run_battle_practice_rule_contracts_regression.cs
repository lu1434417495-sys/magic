using System;
using Godot;

// Keeps the practice-only battle helpers deterministic at their public rule boundary.
public partial class run_battle_practice_rule_contracts_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestAuraCostsAndCooldownBoundaries();
            TestWaterlineAndToggleBoundaries();
            TestStaggerOnlyInterceptsLargeDirectDamage();
            TestRealDamageLedgerFailsClosed();
            TestOriginClassificationIsExplicit();
            TestDyingSparkOnlyTriggersOnAQualifiedCrisis();
            TestManaDiscountAndTempoRespectTheCurrentCast();
            TestMartialDiscountCapsEachResource();
        }
        catch (Exception exception) { _test.Fail($"Unexpected practice rule contract failure: {exception}"); }
        finally { RequestTestExit(_test.Finish("Battle practice rule contracts regression")); }
    }

    private void TestAuraCostsAndCooldownBoundaries()
    {
        BattleUnitState plain = BuildUnit("plain", 0);
        plain.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AuraMax), 99);
        CombatSkillResourceCosts normal = BattlePracticeAffixRules.ResolveAuraActivationCosts(plain);
        _test.Eq(normal.ApCost, 1, "ordinary opening consumes an action point.");
        _test.Eq(normal.AuraCost, 8, "8% aura cost rounds and floors at eight.");

        BattleUnitState swift = BuildUnit("swift", Bit(PracticeAffixKind.SwiftOpen));
        swift.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AuraMax), 200);
        CombatSkillResourceCosts first = BattlePracticeAffixRules.ResolveAuraActivationCosts(swift);
        _test.Eq(first.ApCost, 0, "SwiftOpen waives exactly the first opening AP.");
        _test.Eq(first.AuraCost, 16, "opening retains aura proportional cost.");
        swift.PracticeState.Values.AuraOpenedOnce = true;
        _test.Eq(BattlePracticeAffixRules.ResolveAuraActivationCosts(swift).ApCost, 1, "later openings restore AP cost.");
        swift.PracticeState.Values.AuraActive = true;
        CombatSkillResourceCosts close = BattlePracticeAffixRules.ResolveAuraActivationCosts(swift);
        _test.True(close == new CombatSkillResourceCosts(0, 0, 0, 0, 100), "closing has no resources and fixed cooldown.");
        swift.PracticeState.Values.AuraCooldownUntilTu = 20;
        _test.Eq(BattlePracticeAffixRules.GetAuraActivationCooldown(swift, -2), 20, "negative clock is clamped for cooldown preview.");
        _test.Eq(BattlePracticeAffixRules.GetAuraActivationCooldown(swift, 25), 0, "expired cooldown does not go negative.");
    }

    private void TestWaterlineAndToggleBoundaries()
    {
        BattleUnitState unit = BuildUnit("water", Bit(PracticeAffixKind.SwiftOpen));
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), 100);
        unit.SetCurrentMp(50);
        BattlePracticeAffixRules.RefreshManaWaterline(unit);
        _test.True(unit.PracticeState.Values.ManaAboveWaterline, "50% is included in high-water boundary.");
        unit.SetCurrentMp(25);
        BattlePracticeAffixRules.RefreshManaWaterline(unit);
        _test.True(unit.PracticeState.Values.ManaLowDesperation, "25% is included in low-water boundary.");
        unit.SetCurrentMp(26);
        BattlePracticeAffixRules.RefreshManaWaterline(unit);
        _test.False(unit.PracticeState.Values.ManaLowDesperation, "26% leaves low-water state.");
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), 0);
        BattlePracticeAffixRules.RefreshManaWaterline(unit);
        _test.False(unit.PracticeState.Values.ManaAboveWaterline || unit.PracticeState.Values.ManaLowDesperation, "zero maximum fails closed.");

        unit.SetActionProgressTyped(10);
        BattlePracticeAffixRules.ToggleAura(unit, 30);
        _test.True(unit.PracticeState.Values.AuraActive && unit.PracticeState.Values.AuraOpenedOnce, "opening records active and first-open state.");
        _test.Eq(unit.PracticeState.Values.NextAuraUpkeepAtTu, 130, "opening arms upkeep at a fixed interval.");
        _test.Eq(unit.GetActionProgressTyped(), 30, "SwiftOpen advances action recovery by twenty TU.");
        BattlePracticeAffixRules.ToggleAura(unit, 30);
        _test.False(unit.PracticeState.Values.AuraActive, "second toggle closes aura.");
        _test.Eq(unit.PracticeState.Values.AuraCooldownUntilTu, 130, "manual close starts fixed cooldown.");
    }

    private void TestStaggerOnlyInterceptsLargeDirectDamage()
    {
        BattleUnitState defender = BuildUnit("tank", Bit(PracticeAffixKind.StaggerPool));
        defender.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), 100);
        foreach ((BattleDamageOriginKind origin, bool direct) in new[]
        {
            (BattleDamageOriginKind.MainDirectEffect, true), (BattleDamageOriginKind.EquipmentBonus, true),
            (BattleDamageOriginKind.EquipmentDirectReaction, true), (BattleDamageOriginKind.EquipmentTriggeredSkill, true),
            (BattleDamageOriginKind.Terrain, false), (BattleDamageOriginKind.TimelineUpkeep, false), (BattleDamageOriginKind.Reflection, false),
        })
        {
            BattlePracticeStaggerResult result = BattlePracticeDamageRules.InterceptIncomingSpikeDamage(defender, 20, 10, origin);
            _test.Eq(result.DeferredDamage > 0, direct, $"{origin} has explicit direct-damage eligibility.");
        }
        defender.PracticeState.Values.StaggeredDamagePool = 0;
        BattlePracticeStaggerResult threshold = BattlePracticeDamageRules.InterceptIncomingSpikeDamage(defender, 15, 10, BattleDamageOriginKind.MainDirectEffect);
        _test.True(threshold == new BattlePracticeStaggerResult(15, 0), "15% exact threshold is not staggered.");
        BattlePracticeStaggerResult spike = BattlePracticeDamageRules.InterceptIncomingSpikeDamage(defender, 16, 10, BattleDamageOriginKind.MainDirectEffect);
        _test.True(spike == new BattlePracticeStaggerResult(11, 5), "16 direct damage defers 35% by integer rule.");
        _test.Eq(defender.PracticeState.Values.NextStaggerTickAtTu, 60, "first stagger arms a tick fifty TU later.");
        BattlePracticeDamageRules.InterceptIncomingSpikeDamage(defender, -4, 10, BattleDamageOriginKind.MainDirectEffect);
        _test.Eq(defender.PracticeState.Values.StaggeredDamagePool, 5, "negative incoming damage cannot mutate stagger state.");
    }

    private void TestRealDamageLedgerFailsClosed()
    {
        BattleUnitState initialized = BuildUnit("ledger", 0);
        BattlePracticeDamageRules.RecordRealHpDamageTaken(initialized, 7);
        BattlePracticeDamageRules.RecordRealHpDamageTaken(initialized, 0);
        BattlePracticeDamageRules.RecordRealHpDamageTaken(initialized, -3);
        _test.Eq(initialized.PracticeState.Values.RealHpDamageTaken, 7, "only positive finalized HP loss is recorded.");
        var raw = new BattleUnitState();
        BattlePracticeDamageRules.RecordRealHpDamageTaken(raw, 7);
        _test.Eq(raw.PracticeState.Values.RealHpDamageTaken, 0, "uninitialized practice state does not gain ledger facts.");
    }

    private void TestOriginClassificationIsExplicit()
    {
        _test.True(BattlePracticeDamageRules.IsDirectDamageOrigin(BattleDamageOriginKind.MainDirectEffect), "main effect is direct.");
        _test.False(BattlePracticeDamageRules.IsDirectDamageOrigin(BattleDamageOriginKind.SelfDamage), "self damage is never treated as direct practice input.");
    }

    private void TestDyingSparkOnlyTriggersOnAQualifiedCrisis()
    {
        BattleUnitState defender = BuildUnit("defender", Bit(PracticeAffixKind.DyingSpark));
        BattleUnitState ally = BuildUnit("ally", 0);
        BattleUnitState enemy = BattleTestFixture.BuildUnit("enemy", "hostile", Vector2I.One, currentHp: 100);
        defender.SetCurrentHp(60);
        defender.SetCurrentMp(40);
        defender.SetCurrentAura(90);
        BattleDamageOriginKind direct = BattleDamageOriginKind.MainDirectEffect;

        _test.False(BattlePracticeDamageRules.ResolveFinalizedIncomingDamage(defender, 4, false, enemy, direct, null),
            "Damage above the low-HP threshold does not trigger Dying Spark by itself.");
        _test.False(BattlePracticeDamageRules.ResolveFinalizedIncomingDamage(defender, 0, true, null, direct, null),
            "Shield break without a source cannot count as hostile direct damage.");
        _test.False(BattlePracticeDamageRules.ResolveFinalizedIncomingDamage(defender, 0, true, ally, direct, null),
            "An ally breaking the shield does not trigger Dying Spark.");
        _test.False(BattlePracticeDamageRules.ResolveFinalizedIncomingDamage(defender, 0, true, enemy, BattleDamageOriginKind.Terrain, null),
            "Indirect shield damage does not qualify even when the source is hostile.");
        _test.True(BattlePracticeDamageRules.ResolveFinalizedIncomingDamage(defender, 0, true, enemy, direct, null),
            "Hostile direct shield break triggers Dying Spark above the low-HP threshold.");
        _test.Eq(defender.GetCurrentMp(), 70, "The response restores 30% of effective maximum MP.");
        _test.Eq(defender.GetCurrentAura(), 100, "Aura recovery is capped at the maximum.");
        _test.False(BattlePracticeDamageRules.ResolveFinalizedIncomingDamage(defender, 2, true, enemy, direct, null),
            "A second qualifying crisis in the same battle cannot restore resources again.");
        _test.Eq(defender.PracticeState.Values.RealHpDamageTaken, 6, "Finalized damage is still recorded on non-triggering events.");

        BattleUnitState voidCaster = BuildUnit("void_caster", Bit(PracticeAffixKind.DyingSpark) | Bit(PracticeAffixKind.VoidCataclysm));
        voidCaster.SetCurrentHp(25);
        voidCaster.SetCurrentMp(10);
        voidCaster.SetCurrentAura(0);
        _test.True(BattlePracticeDamageRules.ResolveFinalizedIncomingDamage(voidCaster, 1, false, null, BattleDamageOriginKind.Terrain, null),
            "Reaching the low-HP threshold qualifies without a shield or source.");
        _test.Eq(voidCaster.GetCurrentMp(), 10, "Void Cataclysm suppresses the MP recovery.");
        _test.Eq(voidCaster.GetCurrentAura(), 30, "Void Cataclysm leaves Aura recovery available.");
    }

    private static BattleUnitState BuildUnit(string id, ulong mask)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, "player", Vector2I.Zero, currentHp: 100);
        foreach (AttributeIdKind attribute in new[] { AttributeIdKind.HpMax, AttributeIdKind.MpMax, AttributeIdKind.AuraMax, AttributeIdKind.StaminaMax })
            unit.attribute_snapshot.SetValue(AttributeService.ToStringName(attribute), 100);
        unit.SetCombatResources(100, 100, 100, 100, 2, 4);
        unit.PracticeState.InitializeFrozen(
            new BattlePracticeFrozenHeader("", "", false, false, mask, 0, PrimalAspectKind.None),
            startAuraActive: false
        );
        return unit;
    }

    private void TestManaDiscountAndTempoRespectTheCurrentCast()
    {
        var spell = TestSkillDefinitionProjection.BuildSkill(
            "ordinary_spell",
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("ordinary_spell", mpCost: 20)
        );
        var ultimate = TestSkillDefinitionProjection.BuildSkill(
            "ultimate_spell",
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("ultimate_spell", mpCost: 20),
            practiceTier: "ultimate"
        );
        ulong affixes = Bit(PracticeAffixKind.VoidDesperation)
            | Bit(PracticeAffixKind.SilentChant)
            | Bit(PracticeAffixKind.SpellbladeWeave);
        BattleUnitState unit = BuildUnit("spellcaster", affixes);
        unit.SetCurrentMp(25);
        BattlePracticeAffixRules.RefreshManaWaterline(unit);
        var fullCost = new CombatSkillResourceCosts(1, 20, 0, 0, 25);
        _test.Eq(BattlePracticeAffixRules.ApplyPracticeCostModifiers(unit, spell, fullCost).MpCost,
            12, "Low waterline discounts an ordinary spell.");
        _test.Eq(BattlePracticeAffixRules.ApplyPracticeCostModifiers(unit, ultimate, fullCost), fullCost,
            "The same discount is unavailable on an ultimate.");

        unit.SetCurrentMp(26);
        BattlePracticeAffixRules.RefreshManaWaterline(unit);
        _test.Eq(BattlePracticeAffixRules.ApplyPracticeCostModifiers(unit, spell, fullCost), fullCost,
            "Crossing above the low waterline restores the ordinary spell cost.");

        unit.PracticeState.Values.LastCommittedTrack = CombatResourceKind.Aura;
        _test.Eq(BattlePracticeAffixRules.ApplyTimelineTempoModifiers(unit, spell, 100, 100), (48, 63),
            "Stationary casting and an alternating track each compress the corresponding timeline.");
        unit.PracticeState.Values.MovedThisTurn = true;
        _test.Eq(BattlePracticeAffixRules.ApplyTimelineTempoModifiers(unit, spell, 100, 100), (75, 75),
            "Moving only suppresses the stationary-casting reduction.");
        unit.PracticeState.Values.LastCommittedTrack = CombatResourceKind.Mp;
        _test.Eq(BattlePracticeAffixRules.ApplyTimelineTempoModifiers(unit, spell, 100, 100), (100, 100),
            "Repeating the same track no longer qualifies for alternation.");
    }

    private void TestMartialDiscountCapsEachResource()
    {
        var martial = TestSkillDefinitionProjection.BuildSkill(
            "martial",
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("martial", staminaCost: 100, auraCost: 100)
        );
        BattleUnitState unit = BuildUnit("martial_user", Bit(PracticeAffixKind.StaminaSustain));
        unit.PracticeState.Values.DualFountainNextMartialDiscount = true;
        unit.PracticeState.Values.HarmonySpellEdgeReady = true;
        var baseCosts = new CombatSkillResourceCosts(2, 0, 100, 100, 25);

        CombatSkillResourceCosts adjusted = BattlePracticeAffixRules.ApplyPracticeCostModifiers(unit, martial, baseCosts);
        _test.Eq(adjusted, baseCosts with { StaminaCost = 60, AuraCost = 85 },
            "Sustain, the capped dual-resource reduction and the martial edge compose without changing AP or cooldown.");
        _test.Eq(BattlePracticeAffixRules.ApplyPracticeCostModifiers(unit, martial, CombatSkillResourceCosts.Zero),
            CombatSkillResourceCosts.Zero, "Discounts cannot make zero-cost resources negative.");
    }

    private static ulong Bit(PracticeAffixKind value) => 1UL << (int)value;
}
