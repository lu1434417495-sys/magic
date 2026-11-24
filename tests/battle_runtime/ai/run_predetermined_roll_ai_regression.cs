using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_predetermined_roll_ai_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            ProductionMageSpellPreparesLowEnemySaveThroughCanonicalPreview();
            PreviewRejectionPreservesTheOrdinarySpellDecision();
            PreparesHighAttackRollForAnUncertainSpellAttack();
            NonSpellSkillsAreNeverConverted();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Predetermined roll AI regression"));
    }

    private void ProductionMageSpellPreparesLowEnemySaveThroughCanonicalPreview()
    {
        SkillDefinition productionSpell = TestSkillDefinitionProjection.LoadSkillDefinition(
            "mage_absolute_zero",
            "predetermined_roll_ai_production_spell"
        );
        _test.True(
            !productionSpell.Tags.Contains(new StringName("spell"))
                && BattleSkillSpellClassificationRules.IsNormalSpell(productionSpell),
            "the production mage spell should enter through typed spell classification without a synthetic spell tag"
        );
        var fixture = BuildFixture(productionSpell);
        int previewCalls = 0;
        fixture.Context.predetermined_roll_options_callback = () =>
            new[]
            {
                Option("high", 20, allowEnemySave: true),
                Option("low", 1, allowEnemySave: true),
            };
        fixture.Context.preview_command_callback = command =>
        {
            previewCalls++;
            return Preview(command.CommandKind == BattleCommandKind.PrepareRoll);
        };
        BattleAiDecision planned = SaveSpellDecision(fixture);

        BattleAiDecision actual = BattleAiPredeterminedRollPolicy.TryPrepareForResolvedSpell(
            fixture.Context,
            planned
        );

        _test.Eq(previewCalls, 1, "AI should send the candidate through canonical preview once.");
        _test.Eq(
            actual.command.CommandKind,
            BattleCommandKind.PrepareRoll,
            "a useful low enemy save should become the zero-cost preparation step"
        );
        _test.Eq(
            actual.command.target_unit_id,
            fixture.Enemy.unit_id,
            "save preparation should preserve the evaluated spell target"
        );
        _test.Eq(actual.command.GetPredeterminedRollSelection().OptionId, "low", "lowest useful slot should be selected");
        _test.Eq(
            actual.command.GetPredeterminedRollSelection().CheckKind,
            PredeterminedCheckKind.SavingThrow,
            "enemy preparation must use the saving-throw category"
        );
        _test.True(
            actual.reason_text.Contains("随后重新评估") && !actual.reason_text.Contains("控制成功"),
            "trace text should explain the two-step choice without claiming immediate control"
        );
    }

    private void PreviewRejectionPreservesTheOrdinarySpellDecision()
    {
        var fixture = BuildFixture(
            TestSkillDefinitionProjection.LoadSkillDefinition(
                "mage_absolute_zero",
                "predetermined_roll_ai_preview_rejection"
            )
        );
        fixture.Context.predetermined_roll_options_callback = () =>
            new[] { Option("low", 1, allowEnemySave: true) };
        fixture.Context.preview_command_callback = _ => Preview(false);
        BattleAiDecision planned = SaveSpellDecision(fixture);

        BattleAiDecision actual = BattleAiPredeterminedRollPolicy.TryPrepareForResolvedSpell(
            fixture.Context,
            planned
        );

        _test.True(
            ReferenceEquals(actual, planned),
            "a canonical preview rejection should keep the already-legal ordinary spell"
        );
        _test.Eq(
            actual.command.CommandKind,
            BattleCommandKind.Skill,
            "preview rejection must not create an unvalidated preparation command"
        );
    }

    private void PreparesHighAttackRollForAnUncertainSpellAttack()
    {
        var fixture = BuildFixture(
            TestSkillDefinitionProjection.LoadSkillDefinition(
                "mage_absolute_zero",
                "predetermined_roll_ai_attack"
            )
        );
        fixture.Context.predetermined_roll_options_callback = () =>
            new[]
            {
                Option("fifteen", 15, allowEnemySave: false),
                Option("twenty", 20, allowEnemySave: false),
            };
        fixture.Context.preview_command_callback = _ => Preview(true);
        var score = new BattleAiScoreInput
        {
            command = SkillCommand(fixture),
            effective_target_count = 1,
            estimated_damage = 12,
            estimated_hit_rate_percent = 65,
            preview = new BattlePreview { allowed = true, hit_preview = new AttackPreviewData() },
        };
        var planned = new BattleAiDecision
        {
            command = score.command,
            score_input = score,
            skill_score_input = score,
            action_id = "spell_attack",
        };

        BattleAiDecision actual = BattleAiPredeterminedRollPolicy.TryPrepareForResolvedSpell(
            fixture.Context,
            planned
        );

        _test.Eq(actual.command.GetPredeterminedRollSelection().OptionId, "twenty", "attack policy should prefer the strongest legal high slot");
        _test.Eq(
            actual.command.target_unit_id,
            fixture.Actor.unit_id,
            "an attack roll preparation should be assigned to the acting caster"
        );
        _test.Eq(
            actual.command.GetPredeterminedRollSelection().CheckKind,
            PredeterminedCheckKind.Attack,
            "spell attack preparation should use the attack category"
        );
    }

    private void NonSpellSkillsAreNeverConverted()
    {
        var fixture = BuildFixture(
            TestSkillDefinitionProjection.BuildSkill(
                "predetermined_ai_non_spell",
                "预兆测试非施法技能"
            )
        );
        fixture.Context.predetermined_roll_options_callback = () =>
            new[] { Option("low", 1, allowEnemySave: true) };
        fixture.Context.preview_command_callback = _ => Preview(true);
        BattleAiDecision planned = SaveSpellDecision(fixture);

        BattleAiDecision actual = BattleAiPredeterminedRollPolicy.TryPrepareForResolvedSpell(
            fixture.Context,
            planned
        );

        _test.True(
            ReferenceEquals(actual, planned),
            "generic AI policy should require the established typed spell classification"
        );
    }

    private static BattleAiDecision SaveSpellDecision(Fixture fixture)
    {
        BattleCommand command = SkillCommand(fixture);
        var score = new BattleAiScoreInput
        {
            command = command,
            effective_target_count = 1,
            estimated_damage = 12,
            estimated_hit_rate_percent = 100,
            target_unit_ids = new List<StringName> { fixture.Enemy.unit_id },
        };
        score.save_estimates_by_target_id[fixture.Enemy.unit_id] = new List<
            BattleAiScoreService.DamageSaveEstimate
        >
        {
            new()
            {
                HasSave = true,
                Immune = false,
                SaveFailureProbabilityBasisPoints = 5500,
            },
        };
        return new BattleAiDecision
        {
            command = command,
            score_input = score,
            skill_score_input = score,
            action_id = "save_spell",
            reason_text = "ordinary spell",
        };
    }

    private static BattleCommand SkillCommand(Fixture fixture) =>
        new()
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = fixture.Actor.unit_id,
            target_unit_id = fixture.Enemy.unit_id,
            skill_id = fixture.Skill.SkillId,
        };

    private static BattlePreview Preview(bool allowed) => new() { allowed = allowed };

    private static BattlePredeterminedRollOption Option(
        string id,
        int naturalRoll,
        bool allowEnemySave
    ) =>
        new(id, "测试预兆", naturalRoll, true, "", allowEnemySave)
        {
            Range = 8,
            DurationTu = 360,
            RemainingUses = 1,
        };

    private static Fixture BuildFixture(SkillDefinition skill)
    {
        BattleUnitState actor = BattleTestFixture.BuildUnit(
            "predetermined_ai_actor",
            "enemy",
            new Vector2I(2, 2)
        );
        BattleUnitState enemy = BattleTestFixture.BuildUnit(
            "predetermined_ai_target",
            "player",
            new Vector2I(4, 2)
        );
        var state = new BattleState();
        state.SetUnit(actor);
        state.SetUnit(enemy);
        var context = new BattleAiContext { state = state, unit_state = actor };
        context.SetSkillDefinitions(
            new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill }
        );
        return new Fixture(context, actor, enemy, skill);
    }

    private sealed record Fixture(
        BattleAiContext Context,
        BattleUnitState Actor,
        BattleUnitState Enemy,
        SkillDefinition Skill
    );
}
