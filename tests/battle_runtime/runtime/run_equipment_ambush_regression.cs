using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_ambush_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            var body = Binding("body", 100, false, false, 0, 1);
            var six = Binding("six", 200, true, true, 1, 2);
            var ten = Binding("ten", 300, true, true, 2, 3, 60);
            runtime = new BattleRuntimeModule();
            runtime.setup(equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
                { ["body"] = body, ["six"] = six, ["ten"] = ten });
            var actor = Unit("actor", "allies", new(1, 1));
            var target = Unit("target", "enemies", new(2, 1));
            var other = Unit("other", "enemies", new(2, 2));
            state = BattleTestFixture.BuildFlatState("ambush", new(5, 5));
            BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { target, other });
            runtime.SetupStateForTests(state);
            var service = runtime.GetEquipmentAbilityRuntimeService();
            using var resolver = new FixedRollDamageResolver();
            resolver.SetEquipmentAbilityPorts(service.DamageQuery, reactionSink: null);
            using var effectResource = new CombatEffectDef { effect_type = "damage", damage_tag = "physical_slash", power = 10 };
            var effect = CombatEffectDefinition.FromDiagnosticFixture(effectResource, "test://ambush");
            Attach(actor, "body", "six", "ten");
            actor.CharacterLevel = 17;
            actor.attribute_snapshot.SetValue("agility_modifier", 4);
            BattleAttackActionContext Action(long id, bool unseen = true, BattleAttackDeliveryKind delivery = BattleAttackDeliveryKind.MeleeWeapon,
                BattleEffectOrigin origin = null) => new(new(id), id, origin ?? BattleEffectOrigin.PlayerCommand(), delivery,
                    new BattleRootDamageCommandState(ambushActorId: actor.unit_id, ambushPlan: service.CaptureAmbushPlan(state, actor,
                        new Dictionary<StringName, bool> { [target.unit_id] = unseen, [other.unit_id] = unseen }, true)));
            DamageResolutionContext Context(BattleAttackActionContext action, bool hit = true) => DamageResolutionContext.Create(false, hit, false,
                    skillId: "test_ambush").WithBattleState(state).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                    .WithAttackCheck().WithAttackAction(action);
            int Resolve(BattleAttackActionContext action, BattleUnitState victim, bool hit = true, int repeats = 1)
            {
                var effects = new CombatEffectDefinition[repeats];
                Array.Fill(effects, effect);
                return resolver.ResolveAttackEffects(actor, victim, effects,
                    new AttackCheckInput(requiredRoll: 21, naturalTwentyAutoHit: false, critLocked: true,
                        forceHitNoCrit: hit, skillId: "test_ambush"),
                    new AttackContext { BattleState = state, Action = action, SkillId = "test_ambush",
                        DamageOriginKind = BattleDamageOriginKind.MainDirectEffect }).Damage;
            }

            var first = Action(1);
            var winner = first.RootDamageState.GetAmbushPlan(actor.unit_id).Candidates[0];
            _test.Eq(winner.BindingId, new StringName("ten"), "highest complete replacement package wins");
            _test.Eq(winner.DiceCount, 6, "level 17 ten-piece captures six dice");
            _test.Eq(winner.FlatBonus, 8, "ten-piece captures twice nonnegative agility");
            actor.CharacterLevel = 1;
            actor.attribute_snapshot.SetValue("agility_modifier", -3);
            _test.Eq(Resolve(first, target, false), 0, "miss does not deal ambush damage");
            _test.False(actor.AmbushUsage.IsConsumed("ambush_group"), "miss does not consume allowance");
            int damage = Resolve(first, target, repeats: 2);
            _test.True(damage > 28 && damage <= 64, "canonical two-effect damage uses one frozen six-die plus eight package");
            _test.True(actor.AmbushUsage.IsConsumed("ambush_group"), "first hit consumes action group");
            _test.Eq(Resolve(first, other), 10, "same-command second target cannot receive another package");
            _test.Eq(first.RootDamageState.GetAmbushPlan(actor.unit_id).CompletionRequests().Count, 1, "actual HP damage queues one root completion");
            _test.Eq(Resolve(Action(2), other), 10, "second command in same accepted action cannot retrigger");
            Attach(actor, "body");
            _test.Eq(Resolve(Action(3), other), 10, "removing higher source cannot fall back to body after consumption");

            actor.AmbushUsage.BeginAcceptedAction();
            Attach(actor, "six");
            foreach (var pair in new[] { (1, 2), (4, 2), (5, 3), (10, 3), (11, 4), (16, 4), (17, 5), (20, 5) })
            {
                actor.CharacterLevel = pair.Item1;
                var candidate = Action(10 + pair.Item1).RootDamageState.GetAmbushPlan(actor.unit_id).Candidates[0];
                _test.Eq(candidate.DiceCount, pair.Item2, $"level {pair.Item1} uses the authored growth tier");
                _test.Eq(candidate.FlatBonus, 0, "negative agility never subtracts from ambush");
            }
            var pure = Action(40);
            var query = new BattleEquipmentAbilityDirectDamageContext { SourceUnit = actor, TargetUnit = other,
                BattleState = state, DamageOriginKind = BattleDamageOriginKind.MainDirectEffect, IsMainDirectEffect = true,
                HasAttackCheck = true, AttackSucceeded = true, AttackAction = pure, DeliveryKind = BattleAttackDeliveryKind.MeleeWeapon };
            _test.Eq(service.DamageQuery.CollectBonusDamageDiceForEffect(query).Count, 1, "pure query returns winning package");
            _test.Eq(service.DamageQuery.CollectBonusDamageDiceForEffect(query).Count, 1, "repeated pure query is stable");
            _test.False(actor.AmbushUsage.IsConsumed("ambush_group"), "query does not consume real allowance");

            var detached = BattleDetachedPreviewState.Create(state, actor);
            var previewActor = detached.GetUnit(actor.unit_id);
            var previewTarget = detached.GetUnit(other.unit_id);
            var previewAction = pure.CloneForDetachedPreview();
            resolver.ResolveEffects(previewActor, previewTarget, new[] { effect }, Context(previewAction).WithBattleState(detached.State).WithDetachedPreviewMode());
            _test.False(actor.AmbushUsage.IsConsumed("ambush_group"), "detached canonical execution preserves real usage");
            _test.False(pure.RootDamageState.GetAmbushPlan(actor.unit_id).IsReserved("ambush_group"), "detached execution preserves live command plan");
            _test.True(previewActor.AmbushUsage.IsConsumed("ambush_group"), "detached branch consumes its own allowance");
            _test.Eq(Resolve(Action(50, delivery: BattleAttackDeliveryKind.ProjectileSpell), other), 10, "spell delivery cannot ambush");
            _test.Eq(Resolve(Action(51, origin: BattleEffectOrigin.EquipmentAbility()), other), 10, "equipment tool origin cannot ambush");

            var specific = new BattleAmbushCommandPlan(new Dictionary<StringName, bool> { [target.unit_id] = true }, true, new[] { winner });
            actor.AmbushUsage.BeginAcceptedAction();
            specific.TryReserve(actor, target.unit_id, 77, 0, winner);
            specific.ObserveHpDamage(target.unit_id, 77, 1, 10);
            _test.Eq(specific.CompletionRequests().Count, 0, "later direct segment HP cannot rescue shielded ambush segment");
            specific.ObserveHpDamage(target.unit_id, 77, 0, 0);
            _test.Eq(specific.CompletionRequests().Count, 0, "shield-only or immune ambush cannot rehide");
            specific.ObserveHpDamage(target.unit_id, 77, 0, 1);
            _test.Eq(specific.CompletionRequests().Count, 1, "matching segment actual HP enables completion");
            TestExpectedDamage(runtime, state, actor, target, other, effect, resolver);
            TestCommitConditionValidation();
            TestPendingPlanOwnership(state, actor, winner);
            TestCanonicalPendingCast();
            TestStealthPreviewAndAi();
            TestAmbushSpatialPreview();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
        RequestTestExit(_test.Finish("Equipment ambush regression"));
    }

    private void TestCanonicalPendingCast()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            var effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 10, damageTag: "physical_slash", addWeaponDice: true);
            var skill = TestSkillDefinitionProjection.BuildSkill("test_pending_ambush", combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile("test_pending_ambush", new[] { effect },
                    targetTeamFilter: "enemy", castingTimeTu: 10, attackResolutionMode: "force_hit_no_crit",
                    attackDeliveryKind: BattleSpellAttackDeliveryKind.MeleeWeapon));
            runtime = new BattleRuntimeModule();
            runtime.setup(skill_definitions: new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill },
                equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
                    { ["ten"] = Binding("ten", 300, true, true, 2, 3, 60) });
            state = BattleTestFixture.BuildFlatState("pending_ambush", new(4, 4));
            var actor = Unit("pending_actor", "allies", new(1, 1));
            var target = Unit("pending_target", "enemies", new(2, 1));
            BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { target });
            runtime.SetupStateForTests(state);
            runtime.ConfigureDamageResolverForTests(new FixedRollDamageResolver());
            state.active_unit_id = actor.unit_id;
            state.PhaseKind = BattlePhaseKind.UnitActing;
            actor.SetKnownSkillLevelTyped(skill.SkillId, 1);
            actor.AddKnownActiveSkill(skill.SkillId);
            actor.CharacterLevel = 17;
            actor.attribute_snapshot.SetValue("agility_modifier", 4);
            actor.ConcealmentState.Invisible = new BattleConcealmentSource { SourceKey = "start", ExpiresAtTu = 600 };
            Attach(actor, "ten");
            using var batch = new BattleEventBatch();
            var command = BuildAvailablePreviewCommand(state, actor, target, skill);
            var completionPreview = runtime.PreviewCommand(command);
            _test.True(completionPreview.allowed && completionPreview.AmbushCompletionBenefit.ProbabilityBasisPoints > 0,
                "canonical command preview exposes HP-conditioned rehide benefit");
            using (var previewLease = BattlePreviewProjection.BuildLease(completionPreview))
                _test.Eq((int)previewLease.Value["ambush_completion_invisibility_probability_basis_points"],
                    completionPreview.AmbushCompletionBenefit.ProbabilityBasisPoints,
                    "proxy keeps canonical completion probability");
            BattleReactionRootTestHelper.ExecuteInReactionRoot(runtime, batch, () =>
                runtime._casting_time_service.TryHandleCastingSkillStart(actor, command, skill, null, null, true, batch));
            _test.True(actor.pending_cast?.CostTransaction?.AmbushPlan != null, "canonical casting start stores committed ambush plan");
            if (actor.pending_cast?.CostTransaction?.AmbushPlan == null) return;
            _test.False(BattleConcealmentRules.CaptureQualification(actor, target.faction_id).HasUnseenQualification,
                "casting commitment reveals actor after freezing qualification");
            actor.CharacterLevel = 1;
            actor.attribute_snapshot.SetValue("agility_modifier", 0);
            var pending = actor.ClearPendingCast();
            pending.RemainingCastProgress = 0;
            int before = target.GetCurrentHp();
            BattleReactionRootTestHelper.ExecuteInReactionRoot(runtime, batch,
                BattleEffectOrigin.Timeline("ready_unit_activation"), () =>
                runtime._skill_orchestrator.ResolvePendingCast(actor, pending, batch));
            _test.True(before - target.GetCurrentHp() > 30, "canonical completion uses original level/agility/unseen package");
            _test.True(actor.ConcealmentState.Invisible != null, "pending ambush completion rehides only after its reaction root finishes");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private void TestCommitConditionValidation()
    {
        var errors = new List<string>();
        var action = new EquipmentAbilityActionImportModel { payload = new AddDamageDiceActionPayloadImportModel
            { ambush = new EquipmentAbilityAmbushImportModel() }, condition_group = new EquipmentAbilityConditionGroupImportModel
            { conditions = new[] { new EquipmentAbilityConditionImportModel { kind = "has_status",
                payload = new HasStatusConditionPayloadImportModel { subject = "target", status_id = "test" } } } } };
        EquipmentAbilityAmbushValidator.ValidateReaction(new EquipmentAbilityReactionImportModel
            { trigger = "on_damage_roll", timing = "before_damage" }, action, "test", errors);
        _test.True(errors.Exists(e => e.Contains("EQA_AMBUSH_CONDITION_INVALID")), "target conditions fail strict commit-plan validation");
    }

    private void TestPendingPlanOwnership(BattleState state, BattleUnitState actor, BattleAmbushCandidate candidate)
    {
        actor.AmbushUsage.BeginAcceptedAction();
        var plan = new BattleAmbushCommandPlan(new Dictionary<StringName, bool> { ["enemy"] = true }, true,
            new[] { candidate }, actor.AmbushUsage.AcceptedActionSerial, actor.AmbushUsage.CaptureConsumedGroups());
        var pending = new BattlePendingCastState { SourceUnitId = actor.unit_id,
            CostTransaction = new SkillCostTransaction { AmbushPlan = plan } };
        actor.SetPendingCast(pending);
        actor.AmbushUsage.BeginAcceptedAction();
        var detached = actor.pending_cast.Clone();
        var frozen = detached.CostTransaction.AmbushPlan;
        _test.True(frozen.WasUnseenBy("enemy"), "pending clone retains actual-target unseen-at-commit qualification");
        _test.True(frozen.TryReserve(actor, "enemy", 99, 0, candidate), "completion retains its originally available action allowance");
        _test.False(actor.AmbushUsage.IsConsumed(candidate.GroupId), "old pending completion cannot spend newly accepted action allowance");
        _test.False(actor.pending_cast.CostTransaction.AmbushPlan.IsReserved(candidate.GroupId), "pending preview clone owns independent reservations");
        var root = new BattleRootDamageCommandState(state);
        root.RegisterAmbushPlan(actor.unit_id, frozen);
        root.RegisterAmbushPlan("other_actor", plan.Clone());
        _test.True(root.GetAmbushPlan(actor.unit_id).IsReserved(candidate.GroupId), "root restores the frozen pending plan");
        _test.False(root.GetAmbushPlan("other_actor").IsReserved(candidate.GroupId), "same tick second actor has independent plan");
        actor.ClearPendingCast();
    }

    private void TestExpectedDamage(BattleRuntimeModule runtime, BattleState state, BattleUnitState actor,
        BattleUnitState first, BattleUnitState second, CombatEffectDefinition effect, BattleDamageResolver resolver)
    {
        actor.AmbushUsage.BeginAcceptedAction();
        Attach(actor, "six");
        actor.CharacterLevel = 1;
        actor.attribute_snapshot.SetValue("agility_modifier", 0);
        actor.ConcealmentState.Invisible = new BattleConcealmentSource { SourceKey = "test", ExpiresAtTu = 600 };
        state.active_unit_id = actor.unit_id;
        var skill = TestSkillDefinitionProjection.BuildSkill("ambush_preview", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("ambush_preview", effects: new[] { effect },
                targetSelectionMode: "multi_unit", maxTargetCount: 2, attackDeliveryKind: BattleSpellAttackDeliveryKind.MeleeWeapon));
        var hit = new AttackPreviewData { HitRatePercent = 50, SuccessRatePercent = 50 };
        var plan = resolver.CaptureAmbushPreviewPlan(state, actor, skill, true);
        var ids = new StringName[] { first.unit_id, second.unit_id };
        var withAmbush = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(state, actor, skill,
            new[] { effect }, ids, resolver, runtime.GetGridService(), 1, true, ambushPlan: plan, hitProbabilities: hit);
        var withoutAmbush = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(state, actor, skill,
            new[] { effect }, ids, resolver, runtime.GetGridService(), 1, true, hitProbabilities: hit);
        int firstExtra = withAmbush.Units[first.unit_id].DirectHpDamage - withoutAmbush.Units[first.unit_id].DirectHpDamage;
        int secondExtra = withAmbush.Units[second.unit_id].DirectHpDamage - withoutAmbush.Units[second.unit_id].DirectHpDamage;
        _test.True(firstExtra > secondExtra && secondExtra > 0, "first hit receives package; second receives it only after first miss");
        _test.False(actor.AmbushUsage.IsConsumed("ambush_group"), "probability forks never consume real action usage");
        _test.False(plan.IsReserved("ambush_group"), "probability forks never reserve caller plan");
        using var scorer = new BattleAiScoreService();
        scorer.Setup(resolver);
        var context = new BattleAiContext { state = state, unit_state = actor, grid_service = runtime.GetGridService() };
        var preview = new BattlePreview { allowed = true, hit_preview = hit };
        preview.AddTargetUnitId(first.unit_id);
        preview.AddTargetUnitId(second.unit_id);
        var scored = scorer.BuildSkillScoreInput(context, skill, null, preview, new[] { effect });
        Attach(actor);
        var baseline = scorer.BuildSkillScoreInput(context, skill, null, preview, new[] { effect });
        _test.Eq(scored.estimated_damage - baseline.estimated_damage, firstExtra + secondExtra,
            "actual AI scorer adds shared-command expected marginal damage");
        _test.Eq(scored.hit_payoff_score - baseline.hit_payoff_score,
            (firstExtra + secondExtra) * scorer.GetProfile().DamageWeight,
            "AI does not multiply the already probability-weighted package a second time");
        var randomSkill = TestSkillDefinitionProjection.BuildSkill("ambush_random", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("ambush_random", new[] { effect }, targetSelectionMode: "random_chain",
                maxHitsPerTarget: 1, attackResolutionMode: "force_hit_no_crit", attackDeliveryKind: BattleSpellAttackDeliveryKind.MeleeWeapon));
        var randomPreview = new BattlePreview { allowed = true };
        randomPreview.AddRandomChainCandidateUnitId(first.unit_id);
        randomPreview.AddRandomChainCandidateUnitId(second.unit_id);
        var randomBaseline = scorer.BuildSkillScoreInput(context, randomSkill, null, randomPreview, new[] { effect });
        Attach(actor, "six");
        var randomScore = scorer.BuildSkillScoreInput(context, randomSkill, null, randomPreview, new[] { effect });
        int randomDelta = randomScore.estimated_damage - randomBaseline.estimated_damage;
        _test.True(randomDelta > 0 && randomDelta <= 12,
            "random living-target pool receives at most one two-die package across the command");
        _test.False(actor.AmbushUsage.IsConsumed("ambush_group"), "random-chain scoring preserves actual usage");
        Attach(actor, "ten");
        var completionPlan = resolver.CaptureAmbushPreviewPlan(state, actor, skill, true);
        var completion = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(state, actor, skill,
            new[] { effect }, ids, resolver, runtime.GetGridService(), 1, true, ambushPlan: completionPlan, hitProbabilities: hit);
        _test.Eq(completion.CompletionInvisibilityProbabilityBasisPoints, 7500,
            "two 50-percent hits share one completion opportunity: at least one hit is 75 percent");
        var completionScore = scorer.BuildSkillScoreInput(context, skill, null, preview, new[] { effect });
        Attach(actor);
        var noCompletionScore = scorer.BuildSkillScoreInput(context, skill, null, preview, new[] { effect });
        _test.Eq(completionScore.hit_payoff_score - noCompletionScore.hit_payoff_score,
            (completionScore.estimated_damage - noCompletionScore.estimated_damage) * scorer.GetProfile().DamageWeight
                + 7500 * scorer.GetProfile().StatusWeight / 10000,
            "actual scorer adds probability-weighted completion buff once beyond marginal damage");
        Attach(actor, "ten");
        foreach (var unit in new[] { first, second }) unit.ReplaceShieldStateTyped(10000, 10000, 600, "test", unit.unit_id, "shield");
        var shielded = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(state, actor, skill,
            new[] { effect }, ids, resolver, runtime.GetGridService(), 1, true, ambushPlan: completionPlan, hitProbabilities: hit);
        _test.Eq(shielded.CompletionInvisibilityProbabilityBasisPoints, 0, "fully shielded canonical branches give no rehide benefit");
        foreach (var unit in new[] { first, second })
        {
            unit.SetCurrentShieldHpAndNormalizeTyped(0);
            unit.SetDamageResistanceTyped("physical_slash", "immune");
            unit.SetDamageResistanceTyped("negative_energy", "immune");
        }
        var immune = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(state, actor, skill,
            new[] { effect }, ids, resolver, runtime.GetGridService(), 1, true, ambushPlan: completionPlan, hitProbabilities: hit);
        _test.Eq(immune.CompletionInvisibilityProbabilityBasisPoints, 0, "immune canonical branches give no rehide benefit");
        var laterDamage = TestSkillDefinitionProjection.BuildEffect("damage", power: 100, damageTag: "fire");
        var laterHp = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(state, actor, skill,
            new[] { effect, laterDamage }, new StringName[] { first.unit_id }, resolver, runtime.GetGridService(), 1, true,
            ambushPlan: completionPlan, hitProbabilities: hit);
        _test.True(laterHp.TotalHpDamage > 0, "later direct segment still reaches HP after immune ambush package");
        _test.Eq(laterHp.CompletionInvisibilityProbabilityBasisPoints, 0,
            "later direct segment HP must not rescue an immune first ambush package in expected preview");
        _test.False(actor.AmbushUsage.IsConsumed("ambush_group"), "completion preview preserves actual usage");
    }

    private static BattleUnitState Unit(string id, string faction, Vector2I coord)
    {
        var unit = new BattleUnitState { unit_id = id, faction_id = faction, display_name = id };
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetCombatResources(1000, 0, 0, 0, 10, 10);
        unit.SetAnchorCoord(coord);
        unit.SetUnarmedWeaponProjectionTyped();
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    private static void Attach(BattleUnitState actor, params StringName[] bindings) => actor.ReplaceEquipmentAbilityProjectionTyped(
        new[] { new BattleEquipmentAbilitySourceState { EffectiveInstanceKey = "test:ambush", SourceEquipmentInstanceId = "test:ambush",
            EquipmentDefId = "test_ambush", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment, AbilityIds = new(bindings) } }, null);

    private static EquipmentAbilityBindingDefinition Binding(string id, int priority, bool rear, bool once, int agility, int baseCount, int completion = 0) => new()
    {
        BindingId = id,
        Reactions = new[] { new EquipmentAbilityReactionDefinition { ReactionId = $"reaction.{id}",
            Trigger = EquipmentAbilityTriggerKind.OnDamageRoll, Timing = EquipmentAbilityTimingKind.BeforeDamage,
            Actions = new[] { new EquipmentAbilityActionDefinition { ActionId = $"action.{id}", Kind = EquipmentAbilityActionKind.AddDamageDice,
                PayloadDefinition = new AddDamageDiceActionPayloadDefinition { TargetSelector = "holder", RequireWeaponDamage = false,
                    MeleeOnly = true, DamageTypeMode = "explicit", DamageType = "negative_energy", DamageTags = new Godot.StringName[] { "negative_energy" }, ReplacementGroupId = "ambush_group", ReplacementPriority = priority,
                    Dice = new DiceExpressionDefinition { Terms = new[] { new DiceExpressionTermDefinition { DiceCount = baseCount, DiceSides = 6 } } },
                    Ambush = new EquipmentAbilityAmbushDefinition { AllowRear = rear, OncePerAcceptedAction = once,
                        AgilityModifierMultiplier = agility, CompletionInvisibilityDurationTu = completion,
                        CompletionEffectGroupId = completion > 0 ? "veil" : "",
                        LevelDiceSteps = once ? new[] { new EquipmentAbilityAmbushLevelStep(1, baseCount), new(5, baseCount + 1), new(11, baseCount + 2), new(17, baseCount + 3) }
                            : Array.Empty<EquipmentAbilityAmbushLevelStep>() } } } } } },
    };
}
