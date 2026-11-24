using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_scorpion_ambush_completion_regression : LifecycleTestSceneTree
{
    private const string Three = "scorpion_set3_ambush", Six = "scorpion_set6_ambush";
    private const string Prepared = "scorpion_prepare_ambush", Coating = "scorpion_coating_ambush";
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProductionGrowthAndReplacement();
            TestQualificationAndEntryClassification();
            TestPoisonHpQualificationAndPreparedConsumption();
            TestCompletionSaveAndFrozenDc();
            TestCoatingWinnerConsumptionAndActionBudget();
            TestPreviewPreservesLiveState();
            TestCompletionImmediatelyEndsHardControlMaintainedStatus();
            TestPreparationHasReachableMarginalValue();
            TestActionBudgetOptInIsIndependentOfUnseenQualification();
        }
        catch (Exception exception) { _test.Fail($"Scorpion ambush completion crashed: {exception}"); }
        RequestTestExit(_test.Finish("Scorpion ambush completion regression"));
    }

    private void TestProductionGrowthAndReplacement()
    {
        using var fixture = new Fixture(Three);
        var three = fixture.Plan().Candidates.Single();
        _test.Eq(three.DiceCount, 2, "Production three-piece package contains two poison dice.");
        _test.Eq(three.FlatBonus, 0, "Three-piece package has no agility bonus.");
        fixture.Attach(Three, Six);
        foreach (var pair in new[] { (12, 4), (16, 4), (17, 5), (20, 5) })
        {
            fixture.Actor.CharacterLevel = pair.Item1;
            var six = fixture.Plan().Candidates.First();
            _test.Eq(six.BindingId, (StringName)Six, "Six-piece whole bundle precedes the lower tier.");
            _test.Eq(six.DiceCount, pair.Item2, $"Production six-piece growth at level {pair.Item1}.");
            _test.Eq(six.FlatBonus, 4, "Six-piece adds one nonnegative agility modifier.");
        }
        fixture.Attach(Three, Six, Prepared);
        fixture.Status("scorpion_prepared", Prepared, 1);
        var enhanced = fixture.Plan().Candidates.First();
        _test.Eq(enhanced.BindingId, (StringName)Prepared, "Prepared enhanced bundle has highest priority.");
        _test.Eq(enhanced.DiceCount, 8, "Enhanced bundle replaces the normal dice with eight dice.");
        _test.Eq(enhanced.FlatBonus, 4, "Enhanced bundle adds agility exactly once.");
        var actual = fixture.Hit();
        var poisonPackets = actual.DamageEvents.Where(e => e.DamageTag == "poison").ToArray();
        _test.Eq(poisonPackets.Length, 1,
            "Canonical resolver submits one winning poison bundle, not stacked threshold bundles.");
        if (poisonPackets.Length == 1)
        {
            _test.Eq(poisonPackets[0].BonusDamageDice.Count, 8, "The actual poison packet rolls the enhanced eight-die bundle.");
            _test.Eq(poisonPackets[0].BonusDamageDice.Sides, 6, "The actual poison packet uses d6 dice.");
            _test.True(poisonPackets[0].HpDamage > 0, "The winning poison packet actually injures HP.");
        }
        _test.Eq(fixture.LastPlan.HitCompletions().Count, 1, "One winning package queues one completion.");
    }

    private void TestActionBudgetOptInIsIndependentOfUnseenQualification()
    {
        using var fixture = new Fixture(Six);
        fixture.Hit();
        var template = fixture.LastPlan.Candidates.Single();
        var visibleCandidate = template with
        {
            Ambush = new EquipmentAbilityAmbushDefinition { RequireUnseen = false, OncePerAcceptedAction = false },
        };
        BattleAmbushCommandPlan Plan(BattleAmbushCandidate candidate) => new(
            new Dictionary<StringName, bool> { [fixture.Target.unit_id] = false }, true, new[] { candidate },
            fixture.Actor.AmbushUsage.AcceptedActionSerial, fixture.Actor.AmbushUsage.CaptureConsumedGroups());
        _test.False(Plan(visibleCandidate).TryReserve(fixture.Actor, fixture.Target.unit_id, 101, 0, visibleCandidate),
            "Removing unseen qualification does not implicitly bypass a consumed action group.");
        var independent = visibleCandidate with
        {
            Ambush = new EquipmentAbilityAmbushDefinition
            {
                RequireUnseen = false, OncePerAcceptedAction = false, IgnoreAcceptedActionGroupConsumption = true,
            },
        };
        _test.True(Plan(independent).TryReserve(fixture.Actor, fixture.Target.unit_id, 102, 0, independent),
            "An explicit independent-command opt-in can use a consumed action group.");
        fixture.Attach(Coating);
        fixture.Status("scorpion_coating", Coating, 3);
        _test.True(fixture.Plan(unseen: false).Candidates.Single().Ambush.IgnoreAcceptedActionGroupConsumption,
            "Production coating preserves the explicit opt-in through strict import and immutable projection.");
        var errors = new List<string>();
        AddDamageDiceActionPayloadImportModel Payload(bool once) => new()
        {
            replacement_group_id = "test_group", melee_only = true, damage_type = "poison",
            dice = new DiceExpressionImportModel { terms = new[] { new DiceExpressionTermImportModel { dice_count = 1, dice_sides = 6 } } },
            ambush = new EquipmentAbilityAmbushImportModel
            {
                RequireUnseen = false, OncePerAcceptedAction = once, IgnoreAcceptedActionGroupConsumption = true,
            },
        };
        EquipmentAbilityAmbushValidator.Validate(Payload(false), "test", errors);
        _test.Eq(errors.Count, 0, "Independent command opportunity accepts its non-action frequency.");
        EquipmentAbilityAmbushValidator.Validate(Payload(true), "test", errors);
        _test.True(errors.Any(error => error.Contains("EQA_AMBUSH_INVALID")),
            "Validation rejects ignoring action consumption while also claiming a once-per-action budget.");
    }

    private void TestQualificationAndEntryClassification()
    {
        using (var observed = new Fixture(Six))
        {
            observed.Hit(unseen: false);
            _test.Eq(observed.LastPlan.HitCompletions().Count, 0, "Already observed actor cannot claim unseen-only ambush.");
        }
        using (var equipment = new Fixture(Six))
        {
            equipment.Hit(ordinary: false);
            _test.Eq(equipment.LastPlan.HitCompletions().Count, 0,
                "An equipment-entry command remains ineligible despite native melee delivery.");
        }
        using (var ordinary = new Fixture(Six))
        {
            ordinary.Hit(ordinary: true);
            _test.Eq(ordinary.LastPlan.HitCompletions().Count, 1,
                "An ordinary learned-melee command may claim the frozen unseen package.");
        }
    }

    private void TestPoisonHpQualificationAndPreparedConsumption()
    {
        using var fixture = new Fixture(Six, Prepared);
        fixture.Status("scorpion_prepared", Prepared, 1);
        fixture.Target.SetDamageResistanceTyped("poison", "immune");
        int before = fixture.Target.GetCurrentHp();
        fixture.Hit();
        _test.True(fixture.Target.GetCurrentHp() < before, "The primary physical packet still reaches HP.");
        _test.False(fixture.LastPlan.HitCompletions().Single().QualifiedHpDamage,
            "Primary physical HP cannot qualify the poison-specific completion.");
        _test.False(fixture.Target.HasStatusEffect("poisoned"), "Poison-immune bonus does not apply poisoned.");
        _test.False(fixture.Target.HasStatusEffect("paralyzed"), "Poison-immune bonus does not apply paralysis.");
        _test.False(fixture.Actor.HasStatusEffect("scorpion_prepared"),
            "A qualified hit consumes preparation even when poison immunity prevents completion.");
        using var miss = new Fixture(Prepared);
        miss.Status("scorpion_prepared", Prepared, 1);
        miss.Hit(hit: false);
        _test.True(miss.Actor.HasStatusEffect("scorpion_prepared"), "A missed attack does not consume preparation.");
    }

    private void TestCompletionSaveAndFrozenDc()
    {
        using var fixture = new Fixture(Prepared);
        fixture.Status("scorpion_prepared", Prepared, 1);
        var candidate = fixture.Plan().Candidates.Single();
        int frozenDc = candidate.CompletionSaveDc;
        fixture.Actor.attribute_snapshot.SetValue("agility_modifier", -10);
        var effect = BattleAmbushCompletionRules.BuildEffect(candidate);
        _test.Eq(effect.SaveDc, frozenDc, "Completion effect retains the DC captured at command commit.");
        var result = fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Actor, fixture.Target, new[] { effect },
            DamageResolutionContext.Empty().WithBattleState(fixture.State)
                .WithSaveRollOverrides(new[] { 1 })
                .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction));
        _test.Eq(result.SaveResults.Length, 1, "Enhanced poison and paralysis share exactly one canonical save.");
        _test.True(fixture.Target.HasStatusEffect("poisoned"), "A failed shared save applies poison.");
        _test.True(fixture.Target.HasStatusEffect("paralyzed"), "The same failed save applies paralysis.");
        _test.Eq(fixture.Target.GetStatusEffect("poisoned")?.duration ?? 0, 120, "Enhanced poison lasts 120 TU.");
        _test.Eq(fixture.Target.GetStatusEffect("paralyzed")?.duration ?? 0, 30, "Enhanced paralysis lasts 30 TU.");
        fixture.Target.EraseStatusEffect("poisoned");
        fixture.Target.EraseStatusEffect("paralyzed");
        var saved = fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Actor, fixture.Target, new[] { effect },
            DamageResolutionContext.Empty().WithBattleState(fixture.State).WithSaveRollOverrides(new[] { 20 }));
        _test.Eq(saved.SaveResults.Length, 1, "Successful branch still uses one save.");
        _test.False(fixture.Target.HasStatusEffect("poisoned"), "Successful shared save blocks poison.");
        _test.False(fixture.Target.HasStatusEffect("paralyzed"), "Successful shared save blocks paralysis.");
    }

    private void TestCoatingWinnerConsumptionAndActionBudget()
    {
        using var fixture = new Fixture(Coating);
        fixture.Status("scorpion_coating", Coating, 3);
        fixture.Hit(unseen: false, hit: false);
        _test.Eq(fixture.Actor.GetStatusEffect("scorpion_coating")?.stacks ?? 0, 3, "Miss does not consume coating.");
        fixture.Hit(unseen: false);
        _test.Eq(fixture.Actor.GetStatusEffect("scorpion_coating")?.stacks ?? 0, 2,
            "A visible-target native melee hit consumes one coating opportunity.");
        fixture.Attach(Coating, Six);
        fixture.Hit();
        _test.Eq(fixture.Actor.GetStatusEffect("scorpion_coating")?.stacks ?? 0, 2,
            "Coating does not consume when the higher ambush bundle wins.");
        fixture.Attach(Three);
        fixture.Hit();
        _test.Eq(fixture.LastPlan.HitCompletions().Count, 0,
            "Removing the higher source cannot reclaim an already consumed normal-action ambush budget.");
        fixture.Attach(Coating);
        fixture.State.active_unit_id = fixture.Actor.unit_id;
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        var skill = TestSkillDefinitionProjection.BuildSkill("coating_after_ambush", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("coating_after_ambush", new[] { fixture.Effect },
                targetTeamFilter: "enemy", attackDeliveryKind: BattleSpellAttackDeliveryKind.MeleeWeapon));
        var preview = new BattlePreview { allowed = true,
            hit_preview = new AttackPreviewData { HitRatePercent = 100, SuccessRatePercent = 100 } };
        preview.AddTargetUnitId(fixture.Target.unit_id);
        var expected = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(fixture.State, fixture.Actor, skill,
            new[] { fixture.Effect }, new[] { fixture.Target.unit_id }, fixture.Runtime.GetDamageResolver(),
            fixture.Runtime.GetGridService(), 1, true, ambushPlan: fixture.Plan(unseen: false), hitProbabilities: preview.hit_preview);
        var uncoated = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(fixture.State, fixture.Actor, skill,
            new[] { fixture.Effect }, new[] { fixture.Target.unit_id }, fixture.Runtime.GetDamageResolver(),
            fixture.Runtime.GetGridService(), 1, true, hitProbabilities: preview.hit_preview);
        _test.True(expected.TotalHpDamage > uncoated.TotalHpDamage,
            "Independent coating remains available after this action's shared ambush allowance was consumed.");
        using var scorer = new BattleAiScoreService();
        scorer.Setup(fixture.Runtime.GetDamageResolver());
        var context = new BattleAiContext { state = fixture.State, unit_state = fixture.Actor,
            grid_service = fixture.Runtime.GetGridService() };
        var coatedScore = scorer.BuildSkillScoreInput(context, skill, null, preview, new[] { fixture.Effect });
        fixture.Attach();
        var uncoatedScore = scorer.BuildSkillScoreInput(context, skill, null, preview, new[] { fixture.Effect });
        _test.Eq(coatedScore.estimated_damage - uncoatedScore.estimated_damage,
            expected.TotalHpDamage - uncoated.TotalHpDamage,
            "AI retains the canonical coating marginal damage despite the consumed shared-action group.");
        _test.Eq(fixture.Actor.GetStatusEffect("scorpion_coating")?.stacks ?? 0, 2,
            "Expected and AI queries do not consume live coating opportunities.");
    }

    private void TestPreviewPreservesLiveState()
    {
        using var fixture = new Fixture(Six, Prepared);
        fixture.Status("scorpion_prepared", Prepared, 1);
        fixture.Target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "test_maintained", duration = 120, stacks = 1, break_on_hard_control = true,
        });
        fixture.Actor.ConcealmentState.Invisible = new BattleConcealmentSource { SourceKey = "preview", ExpiresAtTu = 600 };
        fixture.State.active_unit_id = fixture.Actor.unit_id;
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        var skill = TestSkillDefinitionProjection.BuildSkill("scorpion_preview_melee", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("scorpion_preview_melee", new[] { fixture.Effect },
                targetTeamFilter: "enemy", attackDeliveryKind: BattleSpellAttackDeliveryKind.MeleeWeapon));
        var plan = fixture.Plan();
        var nonce = fixture.State.attack_roll_nonce;
        int hp = fixture.Target.GetCurrentHp();
        var preview = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(fixture.State, fixture.Actor, skill,
            new[] { fixture.Effect }, new StringName[] { fixture.Target.unit_id }, fixture.Runtime.GetDamageResolver(),
            fixture.Runtime.GetGridService(), 1, true, ambushPlan: plan,
            hitProbabilities: new AttackPreviewData { HitRatePercent = 100, SuccessRatePercent = 100 });
        _test.True(preview.TotalHpDamage > 0, "Canonical expected preview includes the winning damage package.");
        _test.Eq(fixture.State.attack_roll_nonce, nonce, "Preview does not advance live attack RNG nonce.");
        _test.Eq(fixture.Target.GetCurrentHp(), hp, "Preview does not mutate target HP.");
        _test.True(fixture.Actor.HasStatusEffect("scorpion_prepared"), "Preview does not consume live preparation.");
        _test.False(fixture.Actor.AmbushUsage.IsConsumed("scorpion_sting"), "Preview does not consume live action budget.");
        _test.False(plan.IsReserved("scorpion_sting"), "Preview does not reserve its caller's plan.");
        _test.False(fixture.Target.HasStatusEffect("poisoned"), "Preview does not apply live completion statuses.");
        _test.True(fixture.Target.HasStatusEffect("test_maintained"),
            "Preview must not terminate the live maintained status.");
        var status = preview.AmbushStatusPreviews.Single();
        _test.Eq(status.QualifiedHpProbabilityBasisPoints, 10000,
            "Guaranteed hit with positive poison HP reaches the completion save on every branch.");
        _test.True(status.ApplicationProbabilityBasisPoints > 0 && status.ApplicationProbabilityBasisPoints < 10000,
            "Canonical save preserves both successful and failed save outcomes.");
        _test.Eq(status.AdditionalApplicationProbabilityBasisPoints, status.ApplicationProbabilityBasisPoints,
            "Poison and paralysis probabilities share one failed save when neither is immune.");
        _test.Eq(status.SaveDc, plan.Candidates.First().CompletionSaveDc, "Typed preview exposes the frozen command DC.");
        var typed = new BattlePreview { allowed = true, hit_preview = new AttackPreviewData { HitRatePercent = 100,
            SuccessRatePercent = 100 }, AmbushStatusPreviews = preview.AmbushStatusPreviews };
        typed.AddTargetUnitId(fixture.Target.unit_id);
        using (var projection = BattlePreviewProjection.BuildLease(typed))
            _test.Eq(projection.Value["ambush_status_previews"].AsGodotArray().Count, 1,
                "Typed completion probabilities reach the official boundary projection.");
        using var hud = new BattleHudAdapter();
        var snapshot = hud.BuildSnapshot(fixture.State, fixture.Actor.GetAnchorCoord(), skill.SkillId, "test", "",
            Array.Empty<Vector2I>(), 0, new[] { fixture.Target.unit_id }, "", "", typed);
        _test.Eq(snapshot.AmbushStatusPreviews.Count, 1, "HUD snapshot consumes typed completion probabilities.");
        _test.True(snapshot.SelectedSkillPreviewTooltipText.Contains("同一次")
            && snapshot.SelectedSkillPreviewTooltipText.Contains("DC"), "HUD explains the shared save and frozen DC.");
        using var scorer = new BattleAiScoreService();
        scorer.Setup(fixture.Runtime.GetDamageResolver());
        var context = new BattleAiContext { state = fixture.State, unit_state = fixture.Actor,
            grid_service = fixture.Runtime.GetGridService() };
        var scored = scorer.BuildSkillScoreInput(context, skill, null, typed, new[] { fixture.Effect });
        _test.True(scored.estimated_status_count > 0, "AI consumes canonical completion status probability.");
        fixture.Target.SetDamageResistanceTyped("poison", "immune");
        var immune = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(fixture.State, fixture.Actor, skill,
            new[] { fixture.Effect }, new StringName[] { fixture.Target.unit_id }, fixture.Runtime.GetDamageResolver(),
            fixture.Runtime.GetGridService(), 1, true, ambushPlan: plan,
            hitProbabilities: new AttackPreviewData { HitRatePercent = 100, SuccessRatePercent = 100 });
        _test.Eq(immune.AmbushStatusPreviews.Count, 0, "Poison immunity prevents physical HP from leaking into status preview.");
    }

    private void TestCompletionImmediatelyEndsHardControlMaintainedStatus()
    {
        using var fixture = new Fixture(Prepared);
        fixture.Status("scorpion_prepared", Prepared, 1);
        fixture.Target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "test_maintained", duration = 120, stacks = 1, break_on_hard_control = true,
        });
        long activation = fixture.State.PredeterminedRolls.BeginNormalActivation(fixture.Actor.unit_id);
        var option = new BattlePredeterminedRollOption("test:save-low", "Test", 1, true, "", true)
        {
            Range = 8, DurationTu = 360, RemainingUses = 1,
        };
        _test.True(BattlePredeterminedRollRules.TryAssign(fixture.State, fixture.Actor, fixture.Target,
            new BattlePredeterminedRollSelection(option.OptionId, PredeterminedCheckKind.SavingThrow),
            activation, option, "", "", "", 0, null, out _),
            "The fixture must deterministically assign a failed completion save.");
        fixture.Hit();
        _test.True(fixture.Target.HasStatusEffect("paralyzed"),
            "The production prepared ambush applies paralysis on the failed save.");
        _test.False(fixture.Target.HasStatusEffect("test_maintained"),
            "Completion hard control immediately terminates the maintained status.");
    }

    private void TestPreparationHasReachableMarginalValue()
    {
        using var fixture = new Fixture(Six, Prepared);
        fixture.Actor.SetKnownSkillLevelTyped("basic_attack", 1);
        fixture.Actor.AddKnownActiveSkill("basic_attack");
        fixture.Actor.SetCombatResources(1000, 100, 100, 100, 10, 10);
        fixture.Actor.ConcealmentState.Invisible = new BattleConcealmentSource { SourceKey = "prepare", ExpiresAtTu = 600 };
        fixture.State.active_unit_id = fixture.Actor.unit_id;
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        var skill = fixture.Runtime.GetSkillDefinitionTyped("equipment_scorpion_prepare");
        BattleAmbushPreparationPreview BuildPreparation() => BattleAmbushPreparationPreviewRules.Build(
            fixture.State, fixture.Runtime.GetGridService(), fixture.Runtime.GetDamageResolver(),
            fixture.Runtime.GetEquipmentAbilityRuntimeService(), fixture.Runtime.GetSkillDefinitionTyped,
            fixture.Actor, skill);
        var value = BuildPreparation();
        _test.True(value.IsUseful, "Preparation has value when an affordable ordinary melee can reach a known unseen enemy.");
        _test.False(fixture.Actor.HasStatusEffect("scorpion_prepared"), "Preparation estimate never grants the live status.");
        _test.False(fixture.Actor.AmbushUsage.IsConsumed("scorpion_sting"), "Preparation estimate never consumes live ambush budget.");
        fixture.Actor.ConcealmentState.Invisible = null;
        var observed = BuildPreparation();
        _test.False(observed.IsUseful, "Observed actor has no invented unseen benefit for opening preparation.");
        fixture.Actor.ConcealmentState.Invisible = new BattleConcealmentSource { SourceKey = "prepare", ExpiresAtTu = 600 };
        fixture.Target.SetAnchorCoord(new(5, 4));
        _test.False(BuildPreparation().IsUseful,
            "A distant enemy cannot justify an immediate melee preparation payoff.");
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor, Target;
        internal readonly CombatEffectDefinition Effect;
        internal BattleAmbushCommandPlan LastPlan;

        internal Fixture(params StringName[] bindings)
        {
            var content = GameSessionTestFactory.GetProcessSnapshot();
            Runtime.setup(equipment_ability_bindings: content.EquipmentAbilityBindings,
                skill_definitions: content.Skills, trait_defs: content.Traits);
            Actor = Unit("actor", "ally", new(1, 1));
            Target = Unit("target", "enemy", new(2, 1));
            Actor.CharacterLevel = 17;
            Actor.attribute_snapshot.SetValue("agility_modifier", 4);
            State = BattleTestFixture.BuildFlatState("scorpion_completion", new(6, 5));
            BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Target });
            Runtime.SetupStateForTests(State);
            Runtime.ConfigureDamageResolverForTests(new FixedRollDamageResolver());
            Attach(bindings);
            Effect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_slash", power: 10, addWeaponDice: true);
        }

        internal void Attach(params StringName[] bindings) => Actor.ReplaceEquipmentAbilityProjectionTyped(new[]
        {
            new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "test:scorpion", SourceEquipmentInstanceId = "test:scorpion",
                EquipmentDefId = "test:scorpion", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new List<StringName>(bindings),
            },
        }, null);

        internal void Status(string id, string binding, int stacks) => Actor.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = id, stacks = stacks, duration = 120,
            source_provenance_unit_id = Actor.unit_id, source_provenance_effective_key = "test:scorpion",
            source_provenance_source_kind = BattleEquipmentAbilitySourceState.ToStringName(EquipmentAbilitySourceKind.PlayerPersistentEquipment),
            source_provenance_binding_id = binding,
        });

        internal BattleAmbushCommandPlan Plan(bool unseen = true, bool ordinary = true)
            => Runtime.GetEquipmentAbilityRuntimeService().CaptureAmbushPlan(State, Actor,
                new Dictionary<StringName, bool> { [Target.unit_id] = unseen }, true, ordinary);

        internal AttackEffectResolutionResult Hit(bool unseen = true, bool ordinary = true, bool hit = true)
        {
            LastPlan = Plan(unseen, ordinary);
            using var batch = new BattleEventBatch();
            return BattleReactionRootTestHelper.ExecuteLogicalAttack(Runtime, batch, Actor, new[] { Effect }, action =>
            {
                action.RootDamageState.RegisterAmbushPlan(Actor.unit_id, LastPlan);
                return Runtime.GetDamageResolver().ResolveAttackEffects(Actor, Target, new[] { Effect },
                    new AttackCheckInput(requiredRoll: 21, naturalTwentyAutoHit: false, critLocked: true,
                        forceHitNoCrit: hit, skillId: "ordinary_learned_melee"),
                    new AttackContext { Action = action, EventBatch = batch, BattleState = State,
                        SkillId = "ordinary_learned_melee", DamageOriginKind = BattleDamageOriginKind.MainDirectEffect });
            });
        }

        private static BattleUnitState Unit(string id, string faction, Vector2I coord)
        {
            var unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: 1000);
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
            unit.attribute_snapshot.SetValue("armor_class", 10);
            unit.SetUnarmedWeaponProjectionTyped("physical_slash", new WeaponDice { dice_count = 1, dice_sides = 4 }, attackRange: 1);
            unit.SetEquipmentView(new EquipmentState());
            return unit;
        }

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
