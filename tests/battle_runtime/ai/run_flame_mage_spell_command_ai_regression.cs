using System;
using Godot;

public partial class run_flame_mage_spell_command_ai_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            foreach (string route in new[] { FlameMageSpellCommandFixture.GroundId, FlameMageSpellCommandFixture.UnitId, FlameMageSpellCommandFixture.MultiId })
            {
                TestRealEvaluatorCarriesOptionIntoExecution(route, lethalGain: true);
                TestRealEvaluatorCarriesOptionIntoExecution(route, lethalGain: false);
            }
            TestExhaustedOptionIsNotSelected();
            TestRealScoringCacheSeparatesBothCommandOrders();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Flame Mage spell command AI regression"));
    }

    private void TestRealEvaluatorCarriesOptionIntoExecution(string route, bool lethalGain)
    {
        using var fixture = new FlameMageSpellCommandFixture(lethalGain ? 15 : 100);
        EvaluateAndExecute(fixture, route, expectedSelected: lethalGain);
    }

    private void EvaluateAndExecute(FlameMageSpellCommandFixture fixture, string route, bool expectedSelected)
    {
        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Actor);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Actor, context);
        BattleAiDecision decision = null;
        try
        {
            var before = BattleAiMutationSnapshot.Capture(context);
            int remaining = fixture.Option(route).RemainingUses;
            decision = BattleAiDecisionResult.Capture(context, Evaluate(route, context), captureTrace: false).Decision;
            _test.True(decision?.command != null, $"{route}: real evaluator should produce a legal command.");
            if (decision?.command == null) return;
            _test.Eq(decision.command.GetEquipmentSpellModifierId(),
                expectedSelected ? fixture.Option(route).ModifierId : new StringName(""),
                $"{route}: spend only when the real boosted score gains a lethal target.");
            _test.True(before.MatchesCurrentState(context),
                $"{route}: candidate generation must preserve live state: {string.Join(" | ", before.CompareCurrentState(context))}");
            _test.Eq(fixture.Option(route).RemainingUses, remaining, "AI evaluation must not consume daily usage.");
            int hp = fixture.Target.GetCurrentHp();
            int mp = fixture.Actor.GetCurrentMp();
            BattleAiDecisionCommitter.Commit(fixture.Actor, decision);
            fixture.Runtime.IssueCommand(decision.command);
            _test.Eq(fixture.Option(route).RemainingUses, remaining - (expectedSelected ? 1 : 0),
                "Executing the selected command consumes exactly its one optional use.");
            _test.Eq(mp - fixture.Actor.GetCurrentMp(), 5, "The option does not add MP cost.");
            _test.Eq(hp - fixture.Target.GetCurrentHp(), expectedSelected ? Math.Min(hp, 19) : 13,
                "Real command execution applies the production ring's flat 3 and optional 1D6.");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void TestExhaustedOptionIsNotSelected()
    {
        using var fixture = new FlameMageSpellCommandFixture(1000);
        for (int i = 0; i < 3; i++)
        {
            fixture.ResetActivation();
            fixture.Runtime.IssueCommand(fixture.Command(FlameMageSpellCommandFixture.GroundId, boosted: true));
        }
        _test.Eq(fixture.Option(FlameMageSpellCommandFixture.GroundId).RemainingUses, 0, "Three real casts exhaust the daily ring.");
        fixture.ResetActivation();
        fixture.Target.SetCurrentHp(15);
        EvaluateAndExecute(fixture, FlameMageSpellCommandFixture.GroundId, expectedSelected: false);
    }

    private void TestRealScoringCacheSeparatesBothCommandOrders()
    {
        foreach (bool boostedFirst in new[] { false, true })
        {
            using var fixture = new FlameMageSpellCommandFixture();
            BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Actor);
            fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Actor, context);
            var scoreService = fixture.Runtime._ai_service.GetScoreService();
            scoreService.BeginDecisionScope(fixture.State, fixture.Actor);
            try
            {
                var before = BattleAiMutationSnapshot.Capture(context);
                var skill = fixture.Skills[FlameMageSpellCommandFixture.GroundId];
                BattleAiScoreInput baseline = null, boosted = null;
                foreach (bool selected in new[] { boostedFirst, !boostedFirst, boostedFirst })
                {
                    BattleCommand command = fixture.Command(skill.SkillId, selected);
                    BattlePreview preview = fixture.Runtime.PreviewCommand(command);
                    try
                    {
                        var score = context.BuildSkillScoreInputTyped(skill, command, preview, skill.CombatProfile.EffectDefinitions);
                        if (selected) boosted = score; else baseline = score;
                    }
                    finally { BattleTestFixture.DisposeBattlePreview(preview); }
                }
                _test.True(boosted.estimated_damage > baseline.estimated_damage, "Scoring cache distinguishes selected modifier in either query order.");
                _test.Eq(baseline.estimated_lethal_target_count, 0, "Unboosted real source cannot kill the controlled target.");
                _test.Eq(boosted.estimated_lethal_target_count, 1, "Boosted real source crosses the lethal boundary.");
                _test.True(before.MatchesCurrentState(context), "Repeated real scoring must not consume resources or mutate canonical state.");
            }
            finally
            {
                scoreService.EndDecisionScope();
                context.ClearRuntimeBindings();
                fixture.Runtime._runtime_services.ClearRuntimeBindings();
            }
        }
    }

    private static BattleAiDecision Evaluate(string route, BattleAiContext context)
    {
        StringName[] skills = { route };
        if (route == FlameMageSpellCommandFixture.GroundId)
            return new BattleAiGroundSkillActionEvaluator().Evaluate(
                new UseGroundSkillActionDefinition("flame_ground", "", BattleAiActionIntent.Positioning,
                    skills, 1, false, false, 0, 0, 0, false, 0, 0, 0, 6, "target_coord"), context);
        if (route == FlameMageSpellCommandFixture.MultiId)
            return new BattleAiMultiUnitSkillEvaluator().Evaluate(
                new UseMultiUnitSkillActionDefinition("flame_multi", "", BattleAiActionIntent.Positioning,
                    skills, "nearest_enemy", 0, 6, "target_unit", 4, 4), context);
        return new BattleAiUnitSkillCandidateEvaluator().Evaluate(
            new UseUnitSkillActionDefinition("flame_unit", "", BattleAiActionIntent.Positioning,
                skills, "nearest_enemy", 1, 0, false, 0, 6, "target_unit"), context);
    }
}
