using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_ambush_regression
{
    private static BattleCommand BuildAvailablePreviewCommand(BattleState state, BattleUnitState actor,
        BattleUnitState target, SkillDefinition skill)
    {
        var availability = new BattleSkillAvailabilityService(
            new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
        var entry = availability.BuildView(new BattleSkillAvailabilityQuery { User = actor, BattleState = state,
            IncludeKnownSkills = true, Consumer = BattleSkillAvailabilityConsumer.PreviewExecution })
            .SkillEntries.Single(value => value.EntryRef.SkillId == skill.SkillId && value.IsSelectable);
        return WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(actor, target, entry, skill.SkillId);
    }

    private void TestAmbushSpatialPreview()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            var rear = TestSkillDefinitionProjection.LoadSkillDefinition("warrior_shadow_strike");
            var effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 10, damageTag: "physical_slash", addWeaponDice: true);
            var chain = TestSkillDefinitionProjection.BuildSkill("ambush_barrier_chain", combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile("ambush_barrier_chain", new[] { effect }, rangeValue: 6,
                    targetSelectionMode: "random_chain", maxHitsPerTarget: 1, maxTargetCount: 2,
                    attackResolutionMode: "force_hit_no_crit", attackDeliveryKind: BattleSpellAttackDeliveryKind.MeleeWeapon));
            runtime = new BattleRuntimeModule();
            runtime.setup(skill_definitions: new Dictionary<StringName, SkillDefinition> { [rear.SkillId] = rear, [chain.SkillId] = chain },
                equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition> { ["ten"] = Binding("ten", 300, true, true, 2, 3, 60) });
            state = BattleTestFixture.BuildFlatState("ambush_spatial", new(8, 4));
            var actor = Unit("spatial_actor", "allies", new(1, 1));
            var target = Unit("open_target", "enemies", new(2, 1));
            var blocked = Unit("blocked_target", "enemies", new(5, 1));
            target.SetFacing(BattleFacing.West);
            actor.SetCombatResources(1000, 0, 100, 100, 10, 10);
            actor.attribute_snapshot.SetValue("stamina_max", 100);
            actor.attribute_snapshot.SetValue("attack_bonus", 20);
            actor.ApplyWeaponProjectionTyped(new WeaponProjection { weapon_profile_kind = "equipped", weapon_item_id = "test_weapon",
                weapon_profile_type_id = "dagger", weapon_range_type = "melee", weapon_family = "sword", weapon_current_grip = "one_handed",
                weapon_attack_range = 1, weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = new WeaponDice(), weapon_physical_damage_tag = "physical_slash" });
            foreach (var skill in new[] { rear, chain }) { actor.AddKnownActiveSkill(skill.SkillId); actor.SetKnownSkillLevelTyped(skill.SkillId, 1); }
            BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { target, blocked });
            runtime.SetupStateForTests(state);
            state.active_unit_id = actor.unit_id;
            state.PhaseKind = BattlePhaseKind.UnitActing;
            Attach(actor, "ten");
            var command = BuildAvailablePreviewCommand(state, actor, target, rear);
            var rearPreview = runtime.PreviewCommand(command);
            _test.True(rearPreview.allowed && rearPreview.resolved_anchor_coord != actor.GetAnchorCoord(), "rear skill canonical preview moves to a new attack position");
            _test.True(rearPreview.AmbushCompletionBenefit.ProbabilityBasisPoints > 0, "rear completion uses post-landing facing even when actor was visible at commit");
            _test.Eq(actor.GetAnchorCoord(), new Vector2I(1, 1), "rear completion projection never moves actual actor");

            var layer = new BattleBarrierLayerState { LayerId = "block", DisplayName = "block", Order = 1 };
            layer.SetBreakerSkillIds(new[] { chain.SkillId });
            var barrier = new BattleBarrierInstanceState { BarrierInstanceId = "chain_barrier", ProfileId = "test",
                AnchorCoord = blocked.GetAnchorCoord(), RadiusCells = 0, RemainingTu = 600, CatchAllProjectedEffects = true };
            barrier.SetLayers(new[] { layer });
            state.LayeredBarrierStore.Put(barrier);
            actor.ConcealmentState.Invisible = new() { SourceKey = "qualification", ExpiresAtTu = 600 };
            command = BuildAvailablePreviewCommand(state, actor, target, chain);
            var preview = runtime.PreviewCommand(command);
            _test.True(preview.allowed && preview.RandomChainCandidateUnitIdsTyped.Count == 2,
                "random chain retains the blocked unit in the original sampling pool");
            _test.Eq(preview.AmbushCompletionBenefit.ProbabilityBasisPoints, 5000,
                "blocked first draw ends chain; only the open-first half can rehide");
            _test.True(state.LayeredBarrierStore.TryGet("chain_barrier", out var unchanged) && !unchanged.Layers[0].Broken,
                "canonical barrier breaker preview only changes its detached random branch");
            _test.False(actor.AmbushUsage.IsConsumed("ambush_group"), "spatial completion preview preserves actual allowance");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private void TestStealthPreviewAndAi()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            var hide = TestSkillDefinitionProjection.LoadSkillDefinition("equipment_shadow_hide");
            var veil = TestSkillDefinitionProjection.LoadSkillDefinition("gear_set_shadow_veil");
            var skills = new Dictionary<StringName, SkillDefinition> { [hide.SkillId] = hide, [veil.SkillId] = veil };
            runtime = new BattleRuntimeModule();
            runtime.setup(skill_definitions: skills);
            state = BattleTestFixture.BuildFlatState("stealth_ai", new(8, 4));
            var actor = Unit("stealth_actor", "allies", new(1, 1));
            var observer = Unit("stealth_observer", "enemies", new(5, 1));
            BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { observer });
            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" }));
            state.active_unit_id = actor.unit_id;
            state.PhaseKind = BattlePhaseKind.UnitActing;
            runtime.SetupStateForTests(state);
            var profiles = new[] {
                new BattleEquipmentStealthSource("hide", "test", "test", new() { ProfileId = "hide", SkillId = hide.SkillId,
                    Operation = EquipmentStealthOperationKind.Hide, DurationTu = 120, PreserveConcealment = true }),
                new BattleEquipmentStealthSource("veil", "test", "test", new() { ProfileId = "veil", SkillId = veil.SkillId,
                    Operation = EquipmentStealthOperationKind.Invisibility, DurationTu = 60, PreserveConcealment = true }) };
            actor.EquipmentStealthState.Sources = profiles;
            foreach (var skill in new[] { hide, veil })
            {
                actor.AddKnownActiveSkill(skill.SkillId);
                actor.SetKnownSkillLevelTyped(skill.SkillId, 1);
            }
            using var scorer = new BattleAiScoreService();
            scorer.Setup(runtime.GetDamageResolver());
            var context = new BattleAiContext { state = state, unit_state = actor, grid_service = runtime.GetGridService(),
                skill_cast_block_reason_callback = (_, _) => BattleSkillCastBlockReasonKind.None,
                preview_command_callback = command => runtime.PreviewCommand(command) };
            context.SetSkillDefinitions(skills);
            context.skill_score_input_callback = (ctx, skill, command, preview, effects, metadata, facts) =>
                scorer.BuildSkillScoreInput(ctx, skill, command, preview, effects, metadata, facts);
            foreach (var skill in new[] { hide, veil })
            {
                actor.SetKnownSkillLevelTyped(skill.SkillId, 1);
                var classified = new BattleAiSkillAffordanceClassifier().ClassifySkill(skill, unitState: actor);
                _test.True(classified.is_generatable && classified.affordances.Contains("self_or_ally_buff"),
                    "typed stealth operation generates a buff action despite empty combat effects");
                var command = BuildAvailablePreviewCommand(state, actor, actor, skill);
                var preview = runtime.PreviewCommand(command);
                _test.True(preview.allowed, $"{skill.SkillId}: production stealth skill has a canonical legal self command: {string.Join(" / ", preview.LogLinesTyped)}");
                var score = scorer.BuildSkillScoreInput(context, skill, command, preview, Array.Empty<CombatEffectDefinition>());
                _test.True(score.hit_payoff_score > 0 && score.effective_target_count == 1,
                    "actual scorer values typed stealth without effect_defs");
                var action = new UseUnitSkillActionDefinition("stealth_test", "test", BattleAiActionIntent.Positioning,
                    new[] { skill.SkillId }, "self", 1, 0, false, 0, 0,
                    EnemyAiDistanceReferences.ToStringName(EnemyAiDistanceReference.TargetUnit));
                _test.True(new BattleAiUnitSkillCandidateEvaluator().Evaluate(action, context)?.command != null,
                    "actual unit evaluator retains a beneficial legal stealth candidate");
                using var lease = BattlePreviewProjection.BuildLease(preview);
                _test.Eq((int)lease.Value["stealth_probability_basis_points"], preview.StealthBenefit.ProbabilityBasisPoints,
                    "proxy projection preserves typed stealth probability");
                _test.True(preview.StealthBenefit.ProbabilityBasisPoints > 0 && preview.LogLinesTyped.Count > 0,
                    "canonical preview exposes typed stealth benefit and player text");
            }
            var hideBenefit = BattleStealthBenefitPreviewRules.ForSkill(state, runtime.GetGridService(), actor, hide.SkillId);
            _test.Eq(hideBenefit.ProbabilityBasisPoints, 5000, "hide uses strict greater than passive perception across d20 faces");
            observer.ConcealmentState.Invisible = new() { SourceKey = "unknown", ExpiresAtTu = 600 };
            observer.attribute_snapshot.SetValue("perception_modifier", 100);
            _test.Eq(BattleStealthBenefitPreviewRules.ForSkill(state, runtime.GetGridService(), actor, hide.SkillId).ProbabilityBasisPoints,
                10000, "unknown observer perception cannot leak into hide score");
            actor.ConcealmentState.Invisible = new() { SourceKey = "existing", ExpiresAtTu = 600 };
            _test.Eq(BattleStealthBenefitPreviewRules.ForSkill(state, runtime.GetGridService(), actor, veil.SkillId).ProbabilityBasisPoints,
                0, "existing invisibility has zero duplicate benefit");
            actor.ConcealmentState.Invisible = null;
            actor.ConcealmentState.Hidden = new() { SourceKey = "existing", ExpiresAtTu = 600 };
            _test.Eq(BattleStealthBenefitPreviewRules.ForSkill(state, runtime.GetGridService(), actor, hide.SkillId).ProbabilityBasisPoints,
                0, "existing hidden state has zero duplicate benefit");
            _test.Eq(actor.ConcealmentState.HideAttemptActionSerial, -1, "all preview and AI calls leave hide attempts untouched");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }
}
