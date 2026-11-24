using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_spell_modifiers_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestMainDamageAndPerTargetLedger();
            TestDetachedPreviewAndResistance();
            TestCostsAndTransactionalReadiness();
            TestSaveAndFrozenSnapshot();
            TestLiveQuoteExpiryAndRefund();
            TestRefundNegativeGatesDoNotSpendBudget();
            TestOptionRemainingUsesShareWorldDayIndex();
        }
        catch (Exception e) { _test.Fail(e.ToString()); }
        RequestTestExit(_test.Finish("Equipment spell modifiers regression"));
    }

    private void TestMainDamageAndPerTargetLedger()
    {
        using var resolver = new FixedHitMaxDamageResolver();
        var source = Unit("mage", "ally");
        source.EquipmentSpellCast = Cast();
        var target = Unit("enemy", "enemy");
        var first = resolver.ResolveEffects(source, target, new[] { Effect() }, Context(critical: true));
        _test.Eq(first.Damage, 72, "20 base +6 flat +1D4 +2D6 +1D6 all multiply once by1.5; equipment dice do not crit");
        var second = resolver.ResolveEffects(source, target, new[] { Effect() }, Context());
        _test.Eq(second.Damage, 45, "same target later main segment gets only flat6 and1D4");
        var other = resolver.ResolveEffects(source, Unit("other", "enemy"), new[] { Effect() }, Context());
        _test.Eq(other.Damage, 72, "each distinct AOE target receives one followup and optional roll");
        _test.Eq(source.EquipmentSpellCast.DamagedEnemies.Count, 2, "actual main HP losses count distinct opposing units");
        var reaction = resolver.ResolveEffects(source, Unit("reaction", "enemy"), new[] { Effect() },
            Context().WithDamageOriginKind(BattleDamageOriginKind.EquipmentTriggeredSkill));
        _test.Eq(reaction.Damage, 20, "equipment-generated damage never recursively obtains spell bonuses");
    }

    private void TestDetachedPreviewAndResistance()
    {
        using var resolver = new FixedHitMaxDamageResolver();
        var source = Unit("mage", "ally"); source.EquipmentSpellCast = Cast();
        var target = Unit("target", "enemy"); target.SetDamageResistanceTyped("fire", "half");
        var working = BattleDamagePreviewWorkingSet.CreateDetached(source, target);
        var first = resolver.PreviewDamageScoreOnWorkingSetTyped(working, Effect(), Context());
        var second = resolver.PreviewDamageScoreOnWorkingSetTyped(working, Effect(), Context());
        _test.True(first.HpDamage > second.HpDamage, "detached multi-segment preview consumes only its own first-target bonus");
        _test.Eq(source.EquipmentSpellCast.BonusTargets.Count, 0, "preview leaves actual ledger untouched");
        _test.Eq(target.GetCurrentHp(), 500, "preview leaves actual target untouched");
        var actual = resolver.ResolveEffects(source, target, new[] { Effect() }, Context());
        _test.Eq(actual.Damage, 72, "full modifier bypasses half resistance");
        var immune = Unit("immune", "enemy"); immune.SetDamageResistanceTyped("fire", "immune");
        _test.Eq(resolver.ResolveEffects(source, immune, new[] { Effect() }, Context()).Damage, 0, "immune remains immune");
        _test.True(source.EquipmentSpellCast.BonusTargets.Contains(immune.unit_id), "immune legally resolved first segment still spends target entitlement");
    }

    private void TestCostsAndTransactionalReadiness()
    {
        var cast = Cast();
        _test.Eq(cast.MpCost(101), 81, "fire MP quote rounds upward");
        _test.Eq(cast.MpCost(1), 1, "positive MP retains minimum1");
        _test.Eq(cast.MpCost(0), 0, "free spells stay free");
        var unit = Unit("mage", "ally"); unit.EquipmentSpellCast = cast;
        cast.Committed = false;
        _test.True(!BattleEquipmentSpellRules.Commit(unit, 80, 20, 0), "optional requires a real persistent equipped instance");
        _test.True(!cast.Committed, "failed optional reservation never commits spell snapshot");
        cast.OptionalModifierId = "";
        var source = cast.Sources[0];
        unit.SetPerBattleChargeTyped(source.StateKey("followup"), 120);
        unit.SetPerBattleChargeTyped(source.StateKey("casting"), 120);
        unit.SetPerBattleChargeTyped(source.StateKey("refund_uses"), 2);
        cast.CastingReductionTu = 10;
        _test.True(BattleEquipmentSpellRules.Commit(unit, 80, 0, 0), "instant command can commit readiness");
        _test.Eq(unit.GetPerBattleChargeTyped(source.StateKey("casting")), 120, "instant cast does not consume positive-cast readiness");
        BattleEquipmentSpellRules.ClearReadiness(unit);
        _test.Eq(unit.GetPerBattleChargeTyped(source.StateKey("refund_uses")), 2, "cleanup preserves per-battle refund use budget");
    }

    private void TestSaveAndFrozenSnapshot()
    {
        var source = Unit("mage", "ally"); source.EquipmentSpellCast = Cast();
        source.attribute_snapshot.SetValue("intelligence_modifier", 3);
        source.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        var dynamicEffect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "fire", power: 1,
            saveAbility: "constitution", saveTag: "magic", saveDcMode: "caster_spell", saveDcSourceAbility: "intelligence");
        var fixedEffect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "fire", power: 1,
            saveAbility: "constitution", saveTag: "magic", saveDc: 12);
        var normalSaveContext = BattleSaveContext.ForSkill("test_spell").WithEquipmentSaveModifierPorts(
            null, null, null, false, BattleDamageOriginKind.MainDirectEffect);
        _test.Eq(BattleSaveResolver.ResolveSaveDc(source, dynamicEffect, normalSaveContext), 16, "dynamic fire DC gains3");
        var equipmentSaveContext = BattleSaveContext.ForSkill("test_spell").WithEquipmentSaveModifierPorts(
            null, null, null, false, BattleDamageOriginKind.EquipmentDirectReaction);
        _test.Eq(BattleSaveResolver.ResolveSaveDc(source, dynamicEffect, equipmentSaveContext), 13,
            "A nested equipment reaction with the same skill id cannot borrow normal-spell DC bonuses.");
        _test.Eq(BattleSaveResolver.ResolveSaveDc(source, fixedEffect, BattleSaveContext.ForSkill("test_spell")), 12, "fixed DC remains fixed");
        var damageOnly = new EquipmentSpellModifierDefinition { ModifierId="damage_only", DamageTag="fire", DynamicSaveDcBonus=1, DamageSaveOnly=true };
        var general = new EquipmentSpellModifierDefinition { ModifierId="general", DynamicSaveDcBonus=1 };
        var fire = new EquipmentSpellModifierDefinition { ModifierId="fire", DamageTag="fire", DynamicSaveDcBonus=1 };
        var saveProfile = new BattleEquipmentSpellCast { IsSpell=true, Sources=new[] {
            new BattleEquipmentSpellSource(damageOnly,"b","i","s"),
            new BattleEquipmentSpellSource(general,"b","i","s"),
            new BattleEquipmentSpellSource(fire,"b","i","s") } };
        _test.Eq(saveProfile.SaveBonus(dynamicEffect), 3, "fire damage gets general, fire, and damage-only DC");
        var fireControl = TestSkillDefinitionProjection.BuildEffect("status", damageTag:"fire");
        var coldControl = TestSkillDefinitionProjection.BuildEffect("status", damageTag:"cold");
        _test.Eq(saveProfile.SaveBonus(fireControl), 2, "fire control excludes damage-only DC");
        _test.Eq(saveProfile.SaveBonus(coldControl), 1, "unrelated control receives only general DC in mixed spell");
        var pending = new SkillCostTransaction { MpCost = 80, EquipmentSpellCast = source.EquipmentSpellCast };
        var clone = pending.Clone();
        source.EquipmentSpellCast.BonusTargets.Add("later");
        _test.True(!clone.EquipmentSpellCast.BonusTargets.Contains("later"), "pending snapshot owns target ledger independently");
        _test.Eq(clone.EquipmentSpellCast.DamageBonus("fire"), 50, "frozen full multiplier remains50 not25+50");
    }

    private void TestLiveQuoteExpiryAndRefund()
    {
        var unit = Unit("live_mage", "ally");
        unit.attribute_snapshot.SetValue("mp_max", 200);
        using var fixture = BattleTestFixture.CreateFlatBattle("spell_live", new Vector2I(4,4), new[] {unit}, Array.Empty<BattleUnitState>());
        var modifier = new EquipmentSpellModifierDefinition { ModifierId="live", DamageTag="fire",
            MpCostReductionPercent=20, FollowupDamageDiceCount=2, FollowupDamageDiceSides=6, FollowupDurationTu=120,
            NextCastReductionTu=10, NextCastDurationTu=120, RefundPaidMpPercent=25,
            RefundMinDamagedEnemies=2, RefundMaxMp=12, RefundCooldownTu=120, RefundMaxUsesPerBattle=3 };
        fixture.Runtime._equipmentAbilityBindingIndex["live_binding"] = new EquipmentAbilityBindingDefinition
        { BindingId="live_binding", Profiles = EquipmentAbilityBindingProfileSet.Of(new[] {modifier})};
        unit.ReplaceEquipmentAbilityProjectionTyped(new[] {new BattleEquipmentAbilitySourceState
        { EffectiveInstanceKey="live_source", SourceEquipmentInstanceId="live_instance", SourceKind=EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
            EquipmentDefId="test_item", AbilityIds=new() {"live_binding"} }}, null);
        var skill = TestSkillDefinitionProjection.LoadSkillDefinition("mage_fireball");
        var owner = fixture.Runtime._equipment_ability_runtime_service;
        var cast = BattleEquipmentSpellRules.Capture(owner,unit,skill);
        _test.Eq(fixture.Runtime._skill_turn_resolver.GetEffectiveSkillResourceCosts(unit,skill).MpCost, 80, "live availability quote applies discount before affordability gate");
        var source = cast.Sources[0];
        unit.SetPerBattleChargeTyped(source.StateKey("followup"), 120);
        fixture.State.timeline.current_tu=119;
        _test.Eq(BattleEquipmentSpellRules.Capture(owner,unit,skill).ReadySources.Count, 1, "readiness valid strictly before expiry");
        fixture.State.timeline.current_tu=120;
        _test.Eq(BattleEquipmentSpellRules.Capture(owner,unit,skill).ReadySources.Count, 0, "default capture uses actual TU and rejects exact expiry");
        for (int attempt=0; attempt<4; attempt++)
        {
            var refundCast=BattleEquipmentSpellRules.Capture(owner,unit,skill);
            refundCast.Committed=true; refundCast.ResolutionCompleted=true; refundCast.PaidMp=80;
            refundCast.DamagedEnemies.UnionWith(new StringName[] {"one","two"});
            unit.EquipmentSpellCast=refundCast;
            BattleEquipmentSpellRules.Complete(owner,unit,attempt*120);
        }
        _test.Eq(unit.GetCurrentMp(),36,"refund is capped12 per cast and3 times per battle");
        _test.Eq(unit.GetPerBattleChargeTyped(source.StateKey("refund_uses")),3,"fourth qualifying completion cannot refund");
        unit.ClearEquipmentAbilityProjectionTyped();
        BattleEquipmentSpellRules.PruneReadiness(owner,unit);
        _test.Eq(unit.GetPerBattleChargeTyped(source.StateKey("followup")),0,"unequip removes source-bound readiness");
        _test.Eq(unit.GetPerBattleChargeTyped(source.StateKey("refund_uses")),3,"unequip cannot reset refund cap");
    }

    private void TestOptionRemainingUsesShareWorldDayIndex()
    {
        var unit = Unit("option_mage", "ally");
        var equipment = new EquipmentState();
        equipment.SetEquippedEntry(
            "ring_2",
            "test_burning_ring",
            new[] { new StringName("ring_2") },
            EquipmentInstanceState.CreateInstance("test_burning_ring", "ring_instance")
        );
        unit.SetEquipmentView(equipment);
        using var fixture = BattleTestFixture.CreateFlatBattle(
            "spell_option_day_index",
            new Vector2I(4, 4),
            new[] { unit },
            Array.Empty<BattleUnitState>()
        );
        var modifier = new EquipmentSpellModifierDefinition
        {
            ModifierId = "burning_ring_optional",
            DamageTag = "fire",
            OptionalDamageDiceCount = 1,
            OptionalDamageDiceSides = 6,
            OptionalUsesPerDay = 3,
            OptionalUsageKey = "burning_ring_daily",
        };
        fixture.Runtime._equipmentAbilityBindingIndex["option_binding"] =
            new EquipmentAbilityBindingDefinition
            {
                BindingId = "option_binding",
                Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { modifier }),
            };
        unit.ReplaceEquipmentAbilityProjectionTyped(
            new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "ring_instance",
                    SourceEquipmentInstanceId = "ring_instance",
                    SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                    EquipmentDefId = "test_burning_ring",
                    AbilityIds = new() { "option_binding" },
                },
            },
            null
        );
        SkillDefinition fireball = TestSkillDefinitionProjection.LoadSkillDefinition(
            "mage_fireball"
        );
        var owner = fixture.Runtime._equipment_ability_runtime_service;

        _test.Eq(
            BattleEquipmentSpellOptionRules.Query(owner, unit, fireball, null, 2).RemainingUses,
            3,
            "fresh daily option should expose all uses"
        );
        _test.True(
            EquipmentAbilityUsageRuntime.TryCommitPeriodUse(
                unit,
                "ring_instance",
                "burning_ring_daily",
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                3,
                2
            ),
            "first optional use should commit"
        );
        _test.Eq(
            BattleEquipmentSpellOptionRules.Query(owner, unit, fireball, null, 12).RemainingUses,
            2,
            "different steps in the same world day must share remaining uses"
        );
        _test.Eq(
            BattleEquipmentSpellOptionRules.Query(owner, unit, fireball, null, 15).RemainingUses,
            3,
            "next world day should expose a fresh daily budget"
        );
    }

    private void TestRefundNegativeGatesDoNotSpendBudget()
    {
        var unit = Unit("refund_gate_mage", "ally");
        unit.attribute_snapshot.SetValue("mp_max", 100);
        unit.SetCombatResources(500, 50, 30, 0, 3, 4);
        unit.UnlockCombatResource("mp");
        using var fixture = BattleTestFixture.CreateFlatBattle(
            "spell_refund_negative_gates",
            new Vector2I(4, 4),
            new[] { unit },
            Array.Empty<BattleUnitState>()
        );
        var modifier = new EquipmentSpellModifierDefinition
        {
            ModifierId = "refund_gate",
            DamageTag = "fire",
            RefundPaidMpPercent = 25,
            RefundMinDamagedEnemies = 2,
            RefundMaxMp = 12,
            RefundCooldownTu = 120,
            RefundMaxUsesPerBattle = 3,
        };
        fixture.Runtime._equipmentAbilityBindingIndex["refund_gate_binding"] =
            new EquipmentAbilityBindingDefinition
            {
                BindingId = "refund_gate_binding",
                Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { modifier }),
            };
        unit.ReplaceEquipmentAbilityProjectionTyped(
            new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "refund_gate_source",
                    SourceEquipmentInstanceId = "refund_gate_instance",
                    SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
                    EquipmentDefId = "refund_gate_item",
                    AbilityIds = new() { "refund_gate_binding" },
                },
            },
            null
        );
        SkillDefinition fireball = TestSkillDefinitionProjection.LoadSkillDefinition(
            "mage_fireball"
        );
        BattleEquipmentAbilityRuntimeService owner =
            fixture.Runtime._equipment_ability_runtime_service;
        BattleEquipmentSpellSource refundSource = BattleEquipmentSpellRules
            .Capture(owner, unit, fireball)
            .Sources[0];

        CompleteRefundProbe(owner, unit, fireball, 80, 0, "one");
        AssertNoRefundState(unit, refundSource, 50,
            "one damaged enemy must not refund or spend budget");

        unit.SetCurrentMp(100);
        CompleteRefundProbe(owner, unit, fireball, 80, 0, "one", "two");
        AssertNoRefundState(unit, refundSource, 100,
            "full MP must not spend refund use or cooldown");

        unit.SetCurrentMp(50);
        CompleteRefundProbe(owner, unit, fireball, 3, 0, "one", "two");
        AssertNoRefundState(unit, refundSource, 50,
            "a zero rounded refund must not spend use or cooldown");

        using var resolver = new FixedHitMaxDamageResolver();
        BattleUnitState ledgerSource = Unit("refund_ledger_source", "ally");
        ledgerSource.EquipmentSpellCast = Cast();
        BattleUnitState shielded = Unit("refund_shielded_enemy", "enemy");
        shielded.ReplaceShieldStateTyped(
            100,
            100,
            100,
            "refund_test_shield",
            shielded.unit_id,
            "refund_test_shield"
        );
        resolver.ResolveEffects(ledgerSource, shielded, new[] { Effect() }, Context());
        BattleUnitState friendly = Unit("refund_friendly", "ally");
        resolver.ResolveEffects(ledgerSource, friendly, new[] { Effect() }, Context());
        _test.Eq(ledgerSource.EquipmentSpellCast.DamagedEnemies.Count, 0,
            "shield-only and friendly HP damage must not enter the enemy refund ledger");

        CompleteRefundProbe(owner, unit, fireball, 80, 0, "one", "two");
        _test.Eq(unit.GetCurrentMp(), 62,
            "the first qualifying cast after negative gates must still refund 12 MP");
        _test.Eq(unit.GetPerBattleChargeTyped(refundSource.StateKey("refund_uses")), 1,
            "negative gates must leave the first refund use available");
        _test.Eq(unit.GetPerBattleChargeTyped(refundSource.StateKey("refund_cooldown")), 120,
            "only the qualifying cast may start refund cooldown");
    }

    private static void CompleteRefundProbe(
        BattleEquipmentAbilityRuntimeService owner,
        BattleUnitState unit,
        SkillDefinition skill,
        int paidMp,
        int now,
        params StringName[] damagedEnemies
    )
    {
        BattleEquipmentSpellCast cast = BattleEquipmentSpellRules.Capture(owner, unit, skill);
        cast.Committed = true;
        cast.ResolutionCompleted = true;
        cast.PaidMp = paidMp;
        cast.DamagedEnemies.UnionWith(damagedEnemies);
        unit.EquipmentSpellCast = cast;
        BattleEquipmentSpellRules.Complete(owner, unit, now);
    }

    private void AssertNoRefundState(
        BattleUnitState unit,
        BattleEquipmentSpellSource source,
        int expectedMp,
        string message
    )
    {
        _test.Eq(unit.GetCurrentMp(), expectedMp, message);
        _test.Eq(unit.GetPerBattleChargeTyped(source.StateKey("refund_uses")), 0,
            $"{message}: use budget must remain untouched");
        _test.Eq(unit.GetPerBattleChargeTyped(source.StateKey("refund_cooldown")), 0,
            $"{message}: cooldown must remain untouched");
    }

    private static BattleUnitState Unit(string id, string faction) =>
        BattleTestFixture.BuildUnit(id, faction, new Vector2I(1,1), currentHp: 500);
    private static CombatEffectDefinition Effect() => TestSkillDefinitionProjection.BuildEffect("damage", damageTag:"fire", power:20);
    private static DamageResolutionContext Context(bool critical = false) =>
        DamageResolutionContext.Create(critical, true, false, skillId:"test_spell")
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
    private static BattleEquipmentSpellCast Cast()
    {
        var m = new EquipmentSpellModifierDefinition { ModifierId="test", DamageTag="fire", DamagePercentBonus=50,
            MainDamageFlatBonus=6, MainDamageDiceCount=1, MainDamageDiceSides=4,
            FollowupDamageDiceCount=2, FollowupDamageDiceSides=6, FollowupDurationTu=120,
            OptionalDamageDiceCount=1, OptionalDamageDiceSides=6, OptionalUsesPerDay=3, OptionalUsageKey="daily",
            MpCostReductionPercent=20, DynamicSaveDcBonus=3, IgnoreHalfResistance=true };
        var source = new BattleEquipmentSpellSource(m,"binding","instance","source");
        return new BattleEquipmentSpellCast { SkillId="test_spell", IsSpell=true, IsDirectSpell=true,
            Sources=new[] { source }, Tags=new() { "fire" }, DirectTags=new() { "fire" }, ReadySources=new() { source.StateKey("followup") },
            OptionalModifierId="test", Committed=true };
    }
}
