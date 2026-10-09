using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_ai_unit_attack_preview_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestEvaluatorPrefersHittableTargetWithoutRejectingLowHitPlayerCommand();
            TestFacingAndRollModesReachProductionScoring();
            TestNonAttackDamageRetainsItsResolutionMode();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Battle AI unit attack preview regression"));
    }

    private void TestEvaluatorPrefersHittableTargetWithoutRejectingLowHitPlayerCommand()
    {
        SkillDefinition skill = BuildDamageSkill("ai_hit_target_choice");
        BattleUnitState actor = BuildActor(skill);
        BattleUnitState armored = BuildTarget("a_armored", new(3, 1), 26);
        BattleUnitState exposed = BuildTarget("z_exposed", new(1, 3), 10);
        exposed.SetFacing(BattleFacing.North);
        using BattleTestFixture fixture = CreateFixture(skill, actor, armored, exposed);
        Dictionary<StringName, BattleAiScoreInput> inputs = new();
        BattleAiDecision decision = Evaluate(fixture, actor, skill, inputs);

        _test.True(decision != null, "Ordinary damage must produce an AI candidate.");
        _test.Eq(inputs.Count, 2, "Both legal targets must reach scoring despite their different AC.");
        if (!inputs.TryGetValue(armored.unit_id, out BattleAiScoreInput armorScore)
            || !inputs.TryGetValue(exposed.unit_id, out BattleAiScoreInput exposedScore))
            return;
        _test.True(
            exposedScore.estimated_hit_rate_percent > armorScore.estimated_hit_rate_percent,
            "AI scoring must distinguish target AC using canonical hit probabilities."
        );
        _test.True(
            exposedScore.hit_payoff_score > armorScore.hit_payoff_score,
            "Canonical hit probabilities must affect actual damage payoff scoring."
        );
        _test.Eq(decision?.command?.target_unit_id ?? "", exposed.unit_id,
            "The evaluator must prefer the hittable target over the earlier equal-distance target.");

        BattlePreview manualPreview = fixture.Runtime.PreviewCommand(armorScore.command);
        _test.True(manualPreview.allowed,
            "A low hit chance changes AI preference, never the player's legal target set.");
        _test.True(manualPreview.ContainsTargetUnitId(armored.unit_id),
            "The player must still be allowed to attack the armored target.");
        BattleTestFixture.DisposeBattlePreview(manualPreview);
        using BattleEventBatch committed = fixture.Runtime.IssueCommand(armorScore.command);
        _test.Eq(actor.GetCurrentAp(), 1,
            "The low-hit player command must execute and pay its ordinary AP cost.");
        _test.Eq(actor.GetCurrentStamina(), 18,
            "AI preference must not veto the player's paid attack against high AC.");
    }

    private void TestFacingAndRollModesReachProductionScoring()
    {
        SkillDefinition skill = BuildDamageSkill("ai_hit_facing_and_modes");
        BattleUnitState actor = BuildActor(skill);
        BattleUnitState target = BuildTarget("facing_target", new(3, 1), 16);
        using BattleTestFixture fixture = CreateFixture(skill, actor, target);

        BattleAiScoreInput front = EvaluateSingle(fixture, actor, target, skill);
        target.SetFacing(BattleFacing.North);
        BattleAiScoreInput side = EvaluateSingle(fixture, actor, target, skill);
        target.SetFacing(BattleFacing.East);
        BattleAiScoreInput rear = EvaluateSingle(fixture, actor, target, skill);
        _test.True(side.estimated_hit_rate_percent > front.estimated_hit_rate_percent,
            "Side AC adjustment must reach evaluator scoring.");
        _test.True(rear.estimated_hit_rate_percent > side.estimated_hit_rate_percent,
            "Rear AC adjustment must reach evaluator scoring.");

        target.SetFacing(BattleFacing.West);
        actor.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "ai_preview_advantage",
            source_unit_id = actor.unit_id,
            stacks = 1,
            duration = 40,
            attack_roll_advantage = true,
            consume_on_next_attack_check = true,
        });
        BattleAiScoreInput advantage = EvaluateSingle(fixture, actor, target, skill);
        _test.True(advantage.estimated_hit_rate_percent > front.estimated_hit_rate_percent,
            "Attack advantage must improve evaluator hit payoff probability.");
        _test.True(actor.HasStatusEffect("ai_preview_advantage"),
            "AI preview must not consume an advantage that expires on the next real attack.");
        actor.EraseStatusEffect("ai_preview_advantage");
        fixture.State.attack_disadvantage_tags.Add("ai_preview_disadvantage");
        BattleAiScoreInput disadvantage = EvaluateSingle(fixture, actor, target, skill);
        _test.True(disadvantage.estimated_hit_rate_percent < front.estimated_hit_rate_percent,
            "Attack disadvantage must reduce evaluator hit payoff probability.");
    }

    private void TestNonAttackDamageRetainsItsResolutionMode()
    {
        foreach (bool usesSave in new[] { false, true })
        {
            SkillDefinition skill = BuildDamageSkill(
                usesSave ? "ai_save_damage" : "ai_direct_damage",
                usesSave ? "auto" : "direct_effect",
                usesSave
            );
            BattleUnitState actor = BuildActor(skill);
            BattleUnitState target = BuildTarget("non_attack_target", new(3, 1), 40);
            using BattleTestFixture fixture = CreateFixture(skill, actor, target);
            BattleAiScoreInput score = EvaluateSingle(fixture, actor, target, skill, expectsAttack: false);
            _test.Eq(score.estimated_hit_rate_percent, 100,
                "Direct/save damage must not acquire an unrelated AC attack gate.");
            _test.True(score.estimated_enemy_damage > 0,
                "Direct/save damage must retain positive damage utility against high AC.");
        }
    }

    private BattleAiScoreInput EvaluateSingle(
        BattleTestFixture fixture,
        BattleUnitState actor,
        BattleUnitState target,
        SkillDefinition skill,
        bool expectsAttack = true
    )
    {
        Dictionary<StringName, BattleAiScoreInput> inputs = new();
        BattleAiDecision decision = Evaluate(fixture, actor, skill, inputs, expectsAttack);
        _test.True(decision != null, "Legal single-target skill must remain an evaluator candidate.");
        if (!inputs.TryGetValue(target.unit_id, out BattleAiScoreInput input))
            throw new InvalidOperationException("Expected target never reached production AI scoring.");
        return input;
    }

    private BattleAiDecision Evaluate(
        BattleTestFixture fixture,
        BattleUnitState actor,
        SkillDefinition skill,
        Dictionary<StringName, BattleAiScoreInput> inputs,
        bool expectsAttack = true
    )
    {
        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(fixture.Runtime.GetDamageResolver());
        BattleAiContext context = new()
        {
            state = fixture.State,
            unit_state = actor,
            grid_service = fixture.Runtime.GetGridService(),
            preview_command_callback = fixture.Runtime.PreviewCommand,
            skill_cast_block_reason_callback = (_, _) => BattleSkillCastBlockReasonKind.None,
            skill_score_input_callback = (scoreContext, definition, command, preview, effects, metadata, facts) =>
            {
                // Observe the preview delivered by the real evaluator, then pass it
                // unchanged to the production scorer.
                BattlePreview canonical = fixture.Runtime.PreviewCommand(command);
                _test.True(preview.allowed && canonical.allowed,
                    "Evaluator and canonical command preview must agree on legality.");
                if (expectsAttack)
                {
                    _test.True(preview.hit_preview?.IsEmpty == false,
                        "Ordinary unit attacks must supply hit preview data to production scoring.");
                    _test.Eq(preview.hit_preview?.SuccessRatePercent ?? -1,
                        canonical.hit_preview?.SuccessRatePercent ?? -2,
                        "Evaluator must carry canonical AC/facing/roll-mode hit probability.");
                }
                else
                {
                    _test.True(preview.hit_preview == null && canonical.hit_preview == null,
                        "Non-attack damage must preserve canonical no-attack semantics.");
                }
                BattleAiScoreInput input = scoreService.BuildSkillScoreInput(
                    scoreContext, definition, command, preview, effects, metadata, facts
                );
                inputs[command.target_unit_id] = input;
                _test.Eq(input.estimated_hit_rate_percent,
                    canonical.hit_preview?.SuccessRatePercent ?? 100,
                    "Production scorer must consume canonical hit probability without defaulting attacks to 100%.");
                BattleTestFixture.DisposeBattlePreview(canonical);
                return input;
            },
        };
        context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
        var guard = new BattleAiMutationGuard();
        _test.True(guard.Capture(context), "Capture full battle mutation evidence before evaluation.");
        int nonce = fixture.State.attack_roll_nonce;
        scoreService.BeginDecisionScope(fixture.State, actor);
        try
        {
            var action = new UseUnitSkillActionDefinition(
                "unit_attack_preview", "test", BattleAiActionIntent.Offense,
                new[] { skill.SkillId }, "nearest_enemy", 1, 0, false,
                0, 4, EnemyAiDistanceReferences.ToStringName(EnemyAiDistanceReference.TargetUnit)
            );
            BattleAiDecision decision = new BattleAiUnitSkillCandidateEvaluator().Evaluate(action, context);
            _test.Eq(fixture.State.attack_roll_nonce, nonce, "Evaluation must not consume attack RNG.");
            List<string> violations = guard.ValidateTyped(context);
            _test.Eq(violations.Count, 0,
                "Evaluation must not mutate resources, facing, status, cooldown or battle state: "
                    + string.Join(" | ", violations));
            return decision;
        }
        finally
        {
            scoreService.EndDecisionScope();
            context.ClearRuntimeBindings();
        }
    }

    private static BattleUnitState BuildActor(SkillDefinition skill)
    {
        BattleUnitState actor = BattleTestFixture.BuildUnit("preview_actor", "player", new(1, 1), 2, 100);
        actor.attribute_snapshot.SetValue("base_attack_bonus", 5);
        actor.attribute_snapshot.SetValue("armor_class", 16);
        actor.SetCurrentStamina(20);
        actor.AddKnownActiveSkill(skill.SkillId);
        actor.SetKnownSkillLevelTyped(skill.SkillId, 1);
        return actor;
    }

    private static BattleUnitState BuildTarget(StringName id, Vector2I coord, int armorClass)
    {
        BattleUnitState target = BattleTestFixture.BuildUnit(id, "enemy", coord, 2, 100);
        target.attribute_snapshot.SetValue("armor_class", armorClass);
        target.attribute_snapshot.SetValue("constitution", 10);
        target.SetFacing(BattleFacing.West);
        return target;
    }

    private static SkillDefinition BuildDamageSkill(
        StringName id,
        StringName mode = default,
        bool usesSave = false
    ) => TestSkillDefinitionProjection.BuildSkill(
        id,
        combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
            id,
            effects: new[]
            {
                TestSkillDefinitionProjection.BuildEffect(
                    "damage", power: 20, damageTag: "force",
                    saveAbility: usesSave ? "constitution" : "",
                    saveDc: usesSave ? 15 : 0,
                    savePartialOnSuccess: usesSave
                ),
            },
            rangeValue: 4,
            rangePattern: "diamond",
            apCost: 1,
            staminaCost: 2,
            attackResolutionMode: string.IsNullOrEmpty(mode?.ToString()) ? "auto" : mode
        )
    );

    private static BattleTestFixture CreateFixture(
        SkillDefinition skill,
        BattleUnitState actor,
        params BattleUnitState[] targets
    )
    {
        BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            skill.SkillId, new(6, 6), new[] { actor }, targets
        );
        fixture.Runtime.setup(skill_definitions:
            new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
        fixture.Runtime.SetupStateForTests(fixture.State);
        return fixture;
    }
}
