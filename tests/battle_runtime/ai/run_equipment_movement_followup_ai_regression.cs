using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_movement_followup_ai_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestSideStepUsesCanonicalPreviewAndPreservesState();
            TestNoImprovementAndHazardsAreDeclined();
            TestFollowupRemainsAnOrdinaryEquipmentCandidate();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Equipment movement-followup AI regression"));
    }

    private void TestSideStepUsesCanonicalPreviewAndPreservesState()
    {
        using var f = new Fixture();
        var context = f.Context();
        BattleAiDecision decision = null;
        try
        {
            int calls = 0;
            context.preview_command_callback = command => { calls++; return f.Runtime.PreviewCommand(command); };
            var sideEntry = new BattleAiTypedActionHelper().ResolveAvailableSkillEntries(context, new[] { Fixture.SideSkill }).Single();
            _test.Ne(sideEntry.EquipmentBindingId, f.Actor.EquipmentTemporalState.MovementFollowups.Values.Single().SideStep.BindingId,
                "the fixture separates the granted six-piece entry from its winning form profile source");
            var before = BattleAiMutationSnapshot.Capture(context);
            decision = BattleAiMovementFollowupPolicy.Evaluate(context);
            _test.True(calls > 0, "side step candidates consult canonical preview");
            _test.True(decision?.command?.skill_id == Fixture.SideSkill, "a legal side step can improve the current unsafe distance band");
            if (decision?.command != null)
            {
                _test.True(f.Runtime.PreviewCommand(decision.command).allowed, "the selected equipment entry and landing remain canonical-legal");
                _test.True(decision.command.skill_entry_id.ToString().Contains("movement_followup:", StringComparison.Ordinal),
                    "the chosen command retains the current opportunity nonce");
                _test.True(Math.Abs(decision.command.target_coord.X - f.Actor.GetAnchorCoord().X)
                    + Math.Abs(decision.command.target_coord.Y - f.Actor.GetAnchorCoord().Y) <= 2,
                    "the policy proposes only the configured two-cell reward range");
            }
            _test.True(before.MatchesCurrentState(context), "evaluation preserves AP, quota, target memory and RNG");
            decision?.ClearOwnedRuntimeReferences(); decision = null;
            context.preview_command_callback = _ => new BattlePreview { allowed = false };
            _test.True(BattleAiMovementFollowupPolicy.Evaluate(context) == null, "preview rejection cannot be overridden by the policy");
        }
        finally { decision?.ClearOwnedRuntimeReferences(); f.ClearContext(context); }
    }

    private void TestNoImprovementAndHazardsAreDeclined()
    {
        using (var f = new Fixture())
        {
            f.Runtime.GetGridService().MoveUnitForce(f.State, f.Trigger, new(6, 2));
            f.Runtime.GetGridService().MoveUnitForce(f.State, f.Other, new(6, 4));
            var context = f.Context();
            try
            {
                var decision = BattleAiMovementFollowupPolicy.Evaluate(context);
                _test.True(decision == null, "an already safe actor need not spend an optional side step");
                decision?.ClearOwnedRuntimeReferences();
            }
            finally { f.ClearContext(context); }
        }
        using (var f = new Fixture())
        {
            foreach (var entry in f.State.GetCellEntriesTyped())
            {
                if (entry.Coord == f.Actor.GetAnchorCoord()) continue;
                entry.Cell.timed_terrain_effects.Add(new BattleTerrainEffectState
                {
                    field_instance_id = $"hazard:{entry.Coord.X}:{entry.Coord.Y}", effect_id = "fixture_hazard",
                    effect_type = "terrain_effect", source_unit_id = f.Trigger.unit_id, target_team_filter = "enemy",
                    remaining_tu = 120, contact_damage_dice_count = 100, contact_damage_dice_sides = 6,
                    contact_damage_tag = "fire",
                });
            }
            var context = f.Context();
            try
            {
                var decision = BattleAiMovementFollowupPolicy.Evaluate(context);
                _test.True(decision == null, "canonical lethal terrain contact makes the AI decline reward movement");
                decision?.ClearOwnedRuntimeReferences();
                var entry = new BattleAiTypedActionHelper().ResolveAvailableSkillEntries(context, new[] { Fixture.SideSkill }).Single();
                var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = f.Actor.unit_id,
                    skill_id = Fixture.SideSkill, skill_entry_id = entry.EntryRef.SkillEntryId, target_coord = new(1, 2) };
                _test.True(f.Runtime.PreviewCommand(command).allowed, "AI hazard ranking leaves the player's legal side step available");
            }
            finally { f.ClearContext(context); }
        }
    }

    private void TestFollowupRemainsAnOrdinaryEquipmentCandidate()
    {
        using var f = new Fixture();
        using var plan = new BattleAiActionAssembler().BuildUnitActionPlan(f.Actor, f.Brain, f.Skills,
            null, f.Bindings, f.Snapshot.Items, f.State, 0);
        var generated = plan.GetActionEntries("engage").FirstOrDefault(e => e.Metadata.generated
            && e.Metadata.skill_id == Fixture.FollowSkill && e.Action is UseUnitSkillActionDefinition);
        _test.True(generated != null, "the normal action assembler generates the equipment followup as a damage action");
        if (generated?.Action is UseUnitSkillActionDefinition generatedAction)
        {
            _test.Eq(generatedAction.DesiredMinDistance, 0, "the generated fixture action retains a valid minimum distance");
            _test.Eq(generatedAction.DesiredMaxDistance, 3, "the generated fixture action retains its declared selection distance");
            _test.Eq(generatedAction.DistanceReferenceKind, EnemyAiDistanceReference.TargetUnit,
                "the generated fixture action has the unit-target distance contract required before evaluation");
        }
        var context = f.Context();
        BattleAiDecision decision = null;
        try
        {
            var followEntry = new BattleAiTypedActionHelper()
                .ResolveAvailableSkillEntries(context, new[] { Fixture.FollowSkill }).Single();
            context.RestrictedSkillEntryId = followEntry.EntryRef.SkillEntryId;
            context.trace_enabled = true;
            int targetDistance = f.Runtime.GetGridService().GetDistanceBetweenUnits(f.Actor, f.Other);
            _test.True(targetDistance > BattleRangeService.GetWeaponAttackRange(f.Actor),
                "the followup fixture requires reward movement before its weapon attack");
            _test.True(BattleRangeService.GetEffectiveSkillRange(f.Actor, followEntry.SkillDefinition) >= targetDistance,
                "the production selection-range contract must cover the new target before the AI fast gate");
            var probe = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Other, followEntry, Fixture.FollowSkill);
            var probePreview = f.Runtime.PreviewCommand(probe);
            _test.True(probePreview.allowed, "the new target has a canonical legal followup: " + string.Join(" | ", probePreview.LogLinesTyped));
            probePreview.ReleaseHitPreview();
            _test.True(BattleAiMovementFollowupPolicy.Evaluate(context) == null, "the side step policy does not hijack a restricted followup attack");
            var before = BattleAiMutationSnapshot.Capture(context);
            if (generated != null) decision = new BattleAiDecisionEngine().EvaluateEntry(context, generated);
            _test.True(decision?.command?.skill_id == Fixture.FollowSkill,
                "the existing unit-skill evaluator can propose a canonical followup attack against another enemy; "
                + string.Join(" | ", context.GetActionTracesTyped().Select(t =>
                    $"{t.ActionId}: evaluations={t.EvaluationCount}, previewRejects={t.PreviewRejectCount}, candidates={t.CandidateCount}, blocks={string.Join(",", t.BlockReasons.Select(p => p.Key + "=" + p.Value))}")));
            _test.True(before.MatchesCurrentState(context), "ordinary followup evaluation also preserves the live opportunity");
        }
        finally { decision?.ClearOwnedRuntimeReferences(); f.ClearContext(context); }
    }

    private sealed class Fixture : IDisposable
    {
        internal static readonly StringName SideSkill = "fixture_reward_step";
        internal static readonly StringName FollowSkill = "equipment_panther_followup";
        internal readonly ContentSnapshot Snapshot = GameSessionTestFactory.GetProcessSnapshot();
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor, Trigger, Other;
        internal readonly Dictionary<StringName, SkillDefinition> Skills;
        internal readonly Dictionary<StringName, EquipmentAbilityBindingDefinition> Bindings;
        internal readonly EnemyAiBrainDefinition Brain;
        internal Fixture()
        {
            var side = TestSkillDefinitionProjection.BuildSkill(SideSkill, combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile(SideSkill, targetMode: "ground", rangeValue: 2));
            // Exercise the published weapon-plus-movement selection range. A synthetic
            // melee profile's default current-weapon policy would cap the fast AI gate at one cell.
            var follow = Snapshot.Skills[FollowSkill];
            Skills = new() { ["basic_attack"] = Snapshot.Skills["basic_attack"], [SideSkill] = side, [FollowSkill] = follow };
            var profile = new EquipmentMovementAttackProfileDefinition { ProfileId = "fixture_followup", GroupId = "fixture_group",
                DiceSides = 0, SideStepSkillId = SideSkill, FollowupSkillId = FollowSkill, MaxBonusMoveDistance = 2, MaxFollowups = 2 };
            Bindings = new()
            {
                ["fixture_binding_six"] = new() { BindingId = "fixture_binding_six", TraitId = "fixture_trait", GrantedActions = new[]
                { new EquipmentGrantedActionDefinition { GrantedActionId = "side", GrantedKind = EquipmentGrantedActionKind.Skill, SkillId = SideSkill, SkillLevel = 1 } } },
                ["fixture_binding_ten"] = new() { BindingId = "fixture_binding_ten", TraitId = "fixture_trait",
                    Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { profile }), GrantedActions = new[]
                    { new EquipmentGrantedActionDefinition { GrantedActionId = "follow", GrantedKind = EquipmentGrantedActionKind.Skill, SkillId = FollowSkill, SkillLevel = 1 } } },
            };
            var template = TestEnemyDefinitionFactory.UseUnitSkill("fixture_attack_template", scoreBucketId: "offense",
                targetSelector: "nearest_enemy", desiredMinDistance: 0, desiredMaxDistance: 3, distanceReference: "target_unit");
            Brain = TestEnemyDefinitionFactory.Brain("fixture_followup_brain", "engage", new[]
            {
                TestEnemyDefinitionFactory.State("engage", new EnemyAiActionDefinition[] { template }, new[]
                {
                    TestEnemyDefinitionFactory.GenerationSlot("fixture_attack", order: 10,
                        allowedAffordances: new StringName[] { "unit_hostile.damage" }, actionFamilies: new StringName[] { "use_unit_skill" },
                        styleTemplateActionId: template.ActionId, scoreBucketId: "offense", targetSelector: "nearest_enemy",
                        desiredMinDistance: 0, desiredMaxDistance: 3, distanceReference: "target_unit"),
                }),
            });
            Actor = Unit("fixture_actor", "enemy", new(2, 2));
            Trigger = Unit("fixture_trigger", "player", new(3, 2));
            Other = Unit("fixture_other", "player", new(3, 3));
            Actor.ai_brain_id = Brain.BrainId; Actor.control_mode = "ai";
            Actor.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
            { EffectiveInstanceKey = "fixture_source", SourceEquipmentInstanceId = "fixture_source", EquipmentDefId = "fixture_item",
                SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment, AbilityIds = new StringNameList(new StringName[] { "fixture_binding_six", "fixture_binding_ten" }) } }, null);
            State = BattleTestFixture.BuildFlatState("movement_followup_ai", new(8, 7));
            BattleTestFixture.InstallUnits(State, new[] { Trigger, Other }, new[] { Actor });
            Runtime.setup(skill_definitions: Skills, item_defs: Snapshot.Items, equipment_ability_bindings: Bindings,
                enemy_ai_brains: new Dictionary<StringName, EnemyAiBrainDefinition> { [Brain.BrainId] = Brain }, basic_attack_skill_id: "basic_attack");
            Runtime.SetupStateForTests(State);
            State.active_unit_id = Actor.unit_id; State.PhaseKind = BattlePhaseKind.UnitActing;
            Runtime.OnEquipmentActivationStarted(Actor);
            var source = Actor.MovementAttackState.Sources.Single();
            long serial = Actor.EquipmentTemporalState.NormalActionSerial;
            Actor.EquipmentTemporalState.MovementFollowups[profile.GroupId.ToString()] = new BattleMovementFollowupLedger
            {
                FormStarted = true, FirstFollowupReady = true, RemainingFollowups = 2, NextVersion = 2,
                SideStep = new(source.SourceKey, source.BindingId, profile, Trigger.unit_id, serial, 1),
                Followup = new(source.SourceKey, source.BindingId, profile, Trigger.unit_id, serial, 2),
            };
        }
        private static BattleUnitState Unit(string id, string faction, Vector2I cell)
        {
            var unit = BattleTestFixture.BuildUnit(id, faction, cell, currentHp: 100);
            BonusStepRuntimeFixture.EnsureCombatAttributes(unit);
            unit.SetCombatResources(100, 50, 100, 0, 6, 4);
            unit.SetUnarmedWeaponProjectionTyped();
            unit.SetKnownSkillLevelTyped("basic_attack", 1); unit.AddKnownActiveSkill("basic_attack");
            return unit;
        }
        internal BattleAiContext Context()
        {
            var context = Runtime._prepare_ai_context_for_decision(Actor);
            Runtime._bind_ai_helper_services_for_decision(Actor, context);
            return context;
        }
        internal void ClearContext(BattleAiContext context)
        { context.ClearRuntimeBindings(); Runtime._runtime_services.ClearRuntimeBindings(); }
        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
