using System;
using Godot;

public partial class run_equipment_battle_resource_ai_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            using var fixture = new RustedGearRuntimeFixture();
            var classifier = new BattleAiSkillAffordanceClassifier();
            foreach (string suffix in new[] { "prime", "pressure_guard", "steam_boost", "overdrive" })
            {
                var entry = fixture.Entry(suffix);
                var role = classifier.ClassifySkill(entry.SkillDefinition, 1, null, fixture.Source, fixture.Bindings);
                _test.True(role.is_generatable && role.HasActionFamily("use_unit_skill"), $"{suffix} is assembled through generic resource affordance.");
            }
            CheckReadOnlyCandidate(fixture);
            BattleAiScoreInput ordinary = Score(fixture, "pressure_guard", fixture.Ally);
            _test.True(ordinary.resource_cost_score > 0, "Pressure consumption participates in the ordinary resource opportunity cost.");
            _test.True(ordinary.estimated_temporary_hp_granted <= 24, "Guard protection is bounded by its actual grant and one visible activation per enemy.");
            fixture.Execute("prime"); fixture.Advance(60); fixture.Execute("prime"); fixture.Prime();
            _test.False(fixture.Runtime.PreviewCommand(fixture.Command("prime")).allowed, "Canonical preview rejects loading a full pool.");
            fixture.Execute("overdrive"); fixture.Prime();
            BattleAiScoreInput discounted = Score(fixture, "pressure_guard", fixture.Ally);
            _test.True(discounted.resource_cost_score < ordinary.resource_cost_score, "The actual form discount reduces resource cost while retaining AP and cooldown costs.");
            var self = Score(fixture, "pressure_guard", fixture.Source, requireAllowed: false);
            _test.False(self.preview.allowed, "An existing forty-point form pool cannot be stacked with a smaller self guard.");
            BattleTemporaryHitPointService.Grant(fixture.Ally, 40, 300, BattleTemporaryHitPointSourceIdentity.None, 60);
            _test.False(fixture.Runtime.PreviewCommand(fixture.Command("pressure_guard", fixture.Ally)).allowed,
                "Another forty-point pool also prevents the smaller ally guard from being scored as additive healing.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Equipment battle-resource AI regression")); }
    }

    private void CheckReadOnlyCandidate(RustedGearRuntimeFixture fixture)
    {
        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Source);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Source, context);
        BattleAiDecision decision = null;
        try
        {
            var before = BattleAiMutationSnapshot.Capture(context);
            int calls = 0; var canonical = context.preview_command_callback;
            context.preview_command_callback = command => { calls++; return canonical(command); };
            StringName skillId = fixture.Entry("prime").EntryRef.SkillId;
            decision = new BattleAiUnitSkillCandidateEvaluator().Evaluate(new UseUnitSkillActionDefinition(
                "resource_load", "", BattleAiActionIntent.Survival, new[] { skillId }, "self", 1, 0, false, 0, 0, "target_unit"), context);
            _test.True(calls > 0, "Resource candidates consult canonical command preview.");
            _test.True(decision?.command != null && decision.command.skill_id == skillId,
                "A useful affordable resource load survives canonical target and value gates.");
            _test.True(before.MatchesCurrentState(context), "AI evaluation preserves pool amount, timestamps, AP, RNG and usage.");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences(); context.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }
    private BattleAiScoreInput Score(RustedGearRuntimeFixture fixture, string suffix, BattleUnitState target, bool requireAllowed = true)
    {
        BattleCommand command = fixture.Command(suffix, target);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        if (requireAllowed) _test.True(preview.allowed, $"{suffix} uses a legal canonical preview.");
        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Source);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Source, context);
        try
        {
            var before = BattleAiMutationSnapshot.Capture(context);
            var skill = fixture.Snapshot.Skills[command.skill_id];
            var input = context.BuildSkillScoreInputTyped(skill, command, preview, skill.CombatProfile.EffectDefinitions);
            _test.True(before.MatchesCurrentState(context), "Resource scoring preserves canonical battle state.");
            return input;
        }
        finally { context.ClearRuntimeBindings(); fixture.Runtime._runtime_services.ClearRuntimeBindings(); }
    }
}
