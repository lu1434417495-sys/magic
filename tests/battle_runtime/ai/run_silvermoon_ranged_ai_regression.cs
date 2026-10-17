using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_silvermoon_ranged_ai_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestCanonicalVolleyScoreAndPreviewPurity();
            TestRadiantImmunityRemovesFocusGain();
            TestPolicySelectsBestLegalVolley();
            TestPolicyPreservesVolleyWhenScoreDoesNotImprove();
            TestRealEvaluatorCarriesVolleyIntoExecution();
            TestRealEvaluatorPreservesVolleyForAlreadyLethalTarget();
            TestMultiUnitEvaluatorUsesPassiveDamageBeforeSpendingVolley();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        RequestTestExit(_test.Finish("Silvermoon ranged AI regression"));
    }

    private void TestCanonicalVolleyScoreAndPreviewPurity()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            "silvermoon_ai_anchor",
            coord: new Vector2I(4, 3)
        );
        BattleUnitState secondary = SilvermoonSetTestFixture.Enemy(
            "silvermoon_ai_secondary",
            coord: new Vector2I(4, 4)
        );
        fixture.Setup(false, anchor, secondary);

        // Establish a real source-owned moon mark, then prove preview and AI scoring
        // leave it, usage, HP and the battle RNG seed untouched.
        fixture.Runtime.IssueCommand(fixture.Command("basic_attack", anchor));
        // The mark lasts 60 TU and expires at the exact boundary. Keep the
        // scorer inside that window so the hover assertion observes the same
        // active mark whose preview purity is checked below.
        fixture.State.timeline.current_tu = 1;
        fixture.ResetActivation("basic_attack");

        SkillDefinition skill = fixture.Skills["basic_attack"];
        IReadOnlyList<CombatEffectDefinition> effects = skill.CombatProfile.EffectDefinitions;
        BattleEquipmentRangedAugmentOptionSnapshot option = fixture.Runtime
            .CollectEquipmentRangedAugmentOptions(fixture.Source, skill, effects, anchor)
            .Single();
        BattleAiContext mutationContext = BuildMutationContext(fixture);
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(mutationContext);
        int anchorHp = anchor.GetCurrentHp();
        int secondaryHp = secondary.GetCurrentHp();
        int remainingUses = option.RemainingUses;

        BattleCommand none = fixture.Command("basic_attack", anchor);
        BattleCommand focus = BuildAugmentedCommand(
            fixture,
            anchor,
            option.ModifierId,
            BattleEquipmentRangedAugmentMode.Focus
        );
        BattleCommand scatter = BuildAugmentedCommand(
            fixture,
            anchor,
            option.ModifierId,
            BattleEquipmentRangedAugmentMode.Scatter,
            secondary.unit_id
        );
        BattlePreview nonePreview = fixture.Runtime.PreviewCommand(none);
        BattlePreview focusPreview = fixture.Runtime.PreviewCommand(focus);
        BattlePreview scatterPreview = fixture.Runtime.PreviewCommand(scatter);
        _test.True(
            nonePreview.allowed && focusPreview.allowed && scatterPreview.allowed,
            "None/Focus/Scatter都应通过正式runtime preview。"
        );

        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(fixture.Runtime.GetDamageResolver());
        var scoreContext = new BattleAiScoreContextAdapter();
        scoreContext.Setup(
            scoreService,
            fixture.State,
            fixture.Source,
            fixture.Runtime.GetGridService(),
            skillDefinitions: fixture.Skills,
            equipmentAbilityBindings: fixture.Bindings,
            itemDefinitions: fixture.Items,
            basicAttackSkillId: "basic_attack"
        );
        BattleAiScoreInput noneScore = Score(
            scoreService,
            scoreContext,
            skill,
            none,
            nonePreview,
            effects
        );
        BattleAiScoreInput focusScore = Score(
            scoreService,
            scoreContext,
            skill,
            focus,
            focusPreview,
            effects
        );
        BattleAiScoreInput scatterScore = Score(
            scoreService,
            scoreContext,
            skill,
            scatter,
            scatterPreview,
            effects
        );

        _test.True(
            focusScore.total_score > noneScore.total_score
                && focusScore.estimated_enemy_damage > noneScore.estimated_enemy_damage,
            "Focus的canonical齐射净伤应提高AI伤害与总分。"
        );
        _test.True(
            scatterScore.total_score > noneScore.total_score
                && scatterScore.estimated_enemy_damage > noneScore.estimated_enemy_damage,
            "Scatter的canonical齐射净伤应提高AI伤害与总分。"
        );
        BattleEquipmentRangedTargetDamagePreview secondarySupplement = scatterPreview
            .EquipmentRangedDamagePreviewTyped
            ?.Targets
            ?.SingleOrDefault(target => target.TargetUnitId == secondary.unit_id);
        _test.True(secondarySupplement != null, "Scatter preview应包含显式次目标的typed净伤。 ");
        _test.Eq(
            SumTargetHpDamage(scatterScore, secondary.unit_id),
            secondarySupplement?.IncrementalExpectedHpDamage ?? 0,
            "散射次目标只应获得齐射增量，不得再次套用原技能伤害。"
        );
        _test.Eq(
            SumTargetHpDamage(focusScore, secondary.unit_id),
            0,
            "Focus不得把未选敌人计入原技能或齐射伤害。"
        );

        using (var hudAdapter = new BattleHudAdapter())
        {
            hudAdapter.SetupRuntimeContext(new MarkHudContext(fixture));
            BattleHoverSnapshot hover = hudAdapter.BuildHoverPreview(
                fixture.State,
                anchor.GetAnchorCoord(),
                "",
                "",
                Array.Empty<Vector2I>(),
                null
            );
            BattleHudStatusEffectSnapshot markStatus = hover.TargetUnit?.StatusEffects
                ?.SingleOrDefault(status =>
                    status.StatusId.StartsWith(
                        "equipment_ranged_mark::",
                        StringComparison.Ordinal
                    )
                );
            _test.True(markStatus != null, "目标hover应显示source-owned月标。 ");
            _test.True(
                markStatus?.RemainingTu > 0
                    && markStatus.TooltipText.Contains("命中时消费")
                    && markStatus.TooltipText.Contains("TU"),
                $"月标hover应显示消费条件、追加伤害与剩余TU，实际：{markStatus?.TooltipText}"
            );
        }

        IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot> afterOptions =
            fixture.Runtime.CollectEquipmentRangedAugmentOptions(
                fixture.Source,
                skill,
                effects,
                anchor
            );
        _test.Eq(anchor.GetCurrentHp(), anchorHp, "preview与AI评分不得修改锚点HP。 ");
        _test.Eq(secondary.GetCurrentHp(), secondaryHp, "preview与AI评分不得修改次目标HP。 ");
        _test.Eq(afterOptions.Single().RemainingUses, remainingUses, "preview与AI评分不得消耗齐射次数。 ");
        _test.True(
            before.MatchesCurrentState(mutationContext),
            $"preview与AI评分不得修改live HP/RNG/月标/次数状态：{string.Join(" | ", before.CompareCurrentState(mutationContext))}"
        );
        scoreContext.ClearRuntimeBindings();
    }

    private void TestRadiantImmunityRemovesFocusGain()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("silvermoon_ai_immune");
        target.SetDamageResistanceTyped("radiant", "immune");
        fixture.Setup(false, target);
        SkillDefinition skill = fixture.Skills["basic_attack"];
        IReadOnlyList<CombatEffectDefinition> effects = skill.CombatProfile.EffectDefinitions;
        BattleEquipmentRangedAugmentOptionSnapshot option = fixture.Runtime
            .CollectEquipmentRangedAugmentOptions(fixture.Source, skill, effects, target)
            .Single();
        BattleCommand none = fixture.Command("basic_attack", target);
        BattleCommand focus = BuildAugmentedCommand(
            fixture,
            target,
            option.ModifierId,
            BattleEquipmentRangedAugmentMode.Focus
        );
        BattlePreview nonePreview = fixture.Runtime.PreviewCommand(none);
        BattlePreview focusPreview = fixture.Runtime.PreviewCommand(focus);

        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(fixture.Runtime.GetDamageResolver());
        var scoreContext = new BattleAiScoreContextAdapter();
        scoreContext.Setup(
            scoreService,
            fixture.State,
            fixture.Source,
            fixture.Runtime.GetGridService(),
            skillDefinitions: fixture.Skills,
            equipmentAbilityBindings: fixture.Bindings,
            itemDefinitions: fixture.Items,
            basicAttackSkillId: "basic_attack"
        );
        BattleAiScoreInput noneScore = Score(
            scoreService,
            scoreContext,
            skill,
            none,
            nonePreview,
            effects
        );
        BattleAiScoreInput focusScore = Score(
            scoreService,
            scoreContext,
            skill,
            focus,
            focusPreview,
            effects
        );
        _test.Eq(
            focusPreview.EquipmentRangedDamagePreviewTyped?.IncrementalExpectedHpDamage ?? -1,
            nonePreview.EquipmentRangedDamagePreviewTyped?.IncrementalExpectedHpDamage ?? -2,
            "光耀免疫时Focus不得产生额外typed净HP伤害。"
        );
        _test.Eq(
            focusScore.estimated_enemy_damage,
            noneScore.estimated_enemy_damage,
            "光耀免疫时Focus不得虚增AI伤害。"
        );
        _test.Eq(focusScore.total_score, noneScore.total_score, "光耀免疫时Focus不得虚增AI总分。 ");
        scoreContext.ClearRuntimeBindings();
    }

    private void TestPolicySelectsBestLegalVolley()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            "silvermoon_policy_anchor",
            coord: new Vector2I(4, 3)
        );
        BattleUnitState secondaryA = SilvermoonSetTestFixture.Enemy(
            "silvermoon_policy_secondary_a",
            coord: new Vector2I(4, 4)
        );
        BattleUnitState secondaryB = SilvermoonSetTestFixture.Enemy(
            "silvermoon_policy_secondary_b",
            coord: new Vector2I(5, 3)
        );
        BattleUnitState distant = SilvermoonSetTestFixture.Enemy(
            "silvermoon_policy_distant",
            coord: new Vector2I(9, 8)
        );
        BattleUnitState ally = BattleTestFixture.BuildUnit(
            "silvermoon_policy_ally",
            "ally",
            new Vector2I(5, 4),
            currentHp: 100
        );
        fixture.Setup(false, anchor, secondaryA, secondaryB, distant);
        fixture.State.SetUnit(ally);

        SkillDefinition skill = fixture.Skills["basic_attack"];
        IReadOnlyList<CombatEffectDefinition> effects = skill.CombatProfile.EffectDefinitions;
        BattleCommand baselineCommand = fixture.Command("basic_attack", anchor);
        BattlePreview baselinePreview = fixture.Runtime.PreviewCommand(baselineCommand);
        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(fixture.Runtime.GetDamageResolver());
        var scoreContext = new BattleAiScoreContextAdapter();
        scoreContext.Setup(
            scoreService,
            fixture.State,
            fixture.Source,
            fixture.Runtime.GetGridService(),
            skillDefinitions: fixture.Skills,
            equipmentAbilityBindings: fixture.Bindings,
            itemDefinitions: fixture.Items,
            basicAttackSkillId: "basic_attack"
        );
        BattleAiScoreInput baselineScore = Score(
            scoreService,
            scoreContext,
            skill,
            baselineCommand,
            baselinePreview,
            effects
        );
        int remainingUsesBefore = fixture.Runtime
            .CollectEquipmentRangedAugmentOptions(
                fixture.Source,
                skill,
                effects,
                anchor
            )
            .Single()
            .RemainingUses;
        BattleAiContext policyContext = BuildPolicyContext(fixture);

        BattleAiEquipmentRangedAugmentChoice choice =
            BattleAiEquipmentRangedAugmentPolicy.SelectBest(
                policyContext,
                skill,
                effects,
                baselineCommand,
                baselinePreview,
                baselineScore,
                (candidateCommand, candidatePreview) =>
                    Score(
                        scoreService,
                        scoreContext,
                        skill,
                        candidateCommand,
                        candidatePreview,
                        effects
                    )
            );

        _test.True(choice != null, "真实齐射策略应选择一个有净收益的合法候选。 ");
        _test.Eq(
            choice?.Mode ?? BattleEquipmentRangedAugmentMode.None,
            BattleEquipmentRangedAugmentMode.Scatter,
            "两个合法次目标应使真实策略选择总净伤更高的散射。"
        );
        IReadOnlyList<StringName> selectedIds =
            choice?.Command?.EquipmentRangedAugmentTargetUnitIdsTyped
            ?? Array.Empty<StringName>();
        _test.Eq(selectedIds.Count, 2, "散射策略应填满正式的两个次目标上限。 ");
        _test.True(
            selectedIds.Contains(secondaryA.unit_id)
                && selectedIds.Contains(secondaryB.unit_id)
                && !selectedIds.Contains(distant.unit_id)
                && !selectedIds.Contains(ally.unit_id),
            "散射策略只应提交半径内的敌方次目标。"
        );
        _test.True(
            choice?.Preview?.allowed == true
                && choice.Command.target_unit_id == anchor.unit_id,
            "策略返回的最终命令应保留合法锚点并通过canonical preview。"
        );
        _test.Eq(
            fixture.Runtime
                .CollectEquipmentRangedAugmentOptions(
                    fixture.Source,
                    skill,
                    effects,
                    anchor
                )
                .Single()
                .RemainingUses,
            remainingUsesBefore,
            "策略枚举与选优不得在命令提交前消耗齐射次数。"
        );

        policyContext.ClearRuntimeBindings();
        scoreContext.ClearRuntimeBindings();
    }

    private void TestPolicyPreservesVolleyWhenScoreDoesNotImprove()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            "silvermoon_policy_no_gain_anchor",
            coord: new Vector2I(4, 3)
        );
        BattleUnitState secondary = SilvermoonSetTestFixture.Enemy(
            "silvermoon_policy_no_gain_secondary",
            coord: new Vector2I(4, 4)
        );
        fixture.Setup(false, anchor, secondary);
        SkillDefinition skill = fixture.Skills["basic_attack"];
        IReadOnlyList<CombatEffectDefinition> effects = skill.CombatProfile.EffectDefinitions;
        BattleCommand baselineCommand = fixture.Command("basic_attack", anchor);
        BattlePreview baselinePreview = fixture.Runtime.PreviewCommand(baselineCommand);
        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(fixture.Runtime.GetDamageResolver());
        var scoreContext = new BattleAiScoreContextAdapter();
        scoreContext.Setup(
            scoreService,
            fixture.State,
            fixture.Source,
            fixture.Runtime.GetGridService(),
            skillDefinitions: fixture.Skills,
            equipmentAbilityBindings: fixture.Bindings,
            itemDefinitions: fixture.Items,
            basicAttackSkillId: "basic_attack"
        );
        BattleAiScoreInput baselineScore = Score(
            scoreService,
            scoreContext,
            skill,
            baselineCommand,
            baselinePreview,
            effects
        );
        BattleAiContext policyContext = BuildPolicyContext(fixture);

        BattleAiEquipmentRangedAugmentChoice choice =
            BattleAiEquipmentRangedAugmentPolicy.SelectBest(
                policyContext,
                skill,
                effects,
                baselineCommand,
                baselinePreview,
                baselineScore,
                (_, _) => baselineScore
            );

        _test.True(
            choice == null,
            "候选评分未提高伤害与总分时，真实策略应保留齐射次数。"
        );
        policyContext.ClearRuntimeBindings();
        scoreContext.ClearRuntimeBindings();
    }

    private void TestRealEvaluatorCarriesVolleyIntoExecution()
    {
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            "silvermoon_evaluator_anchor",
            hp: 2000,
            coord: new Vector2I(4, 3)
        );
        BattleUnitState secondaryA = SilvermoonSetTestFixture.Enemy(
            "silvermoon_evaluator_secondary_a",
            hp: 2000,
            coord: new Vector2I(4, 4)
        );
        BattleUnitState secondaryB = SilvermoonSetTestFixture.Enemy(
            "silvermoon_evaluator_secondary_b",
            hp: 2000,
            coord: new Vector2I(5, 3)
        );
        using var fixture = new SilvermoonSetTestFixture();
        fixture.Setup(false, anchor, secondaryA, secondaryB);
        SkillDefinition skill = fixture.Skills["basic_attack"];
        IReadOnlyList<CombatEffectDefinition> effects = skill.CombatProfile.EffectDefinitions;
        int remainingBefore = fixture.Runtime
            .CollectEquipmentRangedAugmentOptions(
                fixture.Source,
                skill,
                effects,
                anchor
            )
            .Single()
            .RemainingUses;
        int anchorHpBefore = anchor.GetCurrentHp();
        int secondaryAHpBefore = secondaryA.GetCurrentHp();
        int secondaryBHpBefore = secondaryB.GetCurrentHp();
        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(
            fixture.Source
        );
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Source, context);
        BattleAiDecision decision = null;
        try
        {
            BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
            decision = BattleAiDecisionResult.Capture(
                context,
                EvaluateBasicAttack(context),
                captureTrace: false
            ).Decision;
            _test.True(
                decision?.command != null,
                "实际unit-skill evaluator应生成合法银月攻击命令。"
            );
            if (decision?.command == null)
                return;
            _test.True(
                decision.command.equipment_ranged_augment_modifier_id != ""
                    && decision.command.equipment_ranged_augment_mode
                        == BattleEquipmentRangedAugmentMode.Scatter
                    && decision.command.target_unit_id == anchor.unit_id
                    && decision.command.EquipmentRangedAugmentTargetUnitIdsTyped.Count == 2,
                "实际evaluator最终命令应选择最近锚点及两个合法散射次目标。"
            );
            _test.True(
                decision.command.EquipmentRangedAugmentTargetUnitIdsTyped.Contains(
                    secondaryA.unit_id
                )
                    && decision.command.EquipmentRangedAugmentTargetUnitIdsTyped.Contains(
                        secondaryB.unit_id
                    ),
                "实际evaluator最终命令应携带两名合法次目标。"
            );
            _test.True(
                before.MatchesCurrentState(context),
                $"实际evaluator不得在提交前改写live状态：{string.Join(" | ", before.CompareCurrentState(context))}"
            );
            _test.Eq(
                fixture.Runtime
                    .CollectEquipmentRangedAugmentOptions(
                        fixture.Source,
                        skill,
                        effects,
                        anchor
                    )
                    .Single()
                    .RemainingUses,
                remainingBefore,
                "实际evaluator不得在提交前消耗齐射次数。"
            );

            BattleAiDecisionCommitter.Commit(fixture.Source, decision);
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(decision.command);

            _test.Eq(
                fixture.Runtime
                    .CollectEquipmentRangedAugmentOptions(
                        fixture.Source,
                        skill,
                        effects,
                        anchor
                    )
                    .Single()
                    .RemainingUses,
                remainingBefore - 1,
                "实际evaluator命令执行后应只消耗一次共享齐射次数。"
            );
            _test.True(
                anchor.GetCurrentHp() < anchorHpBefore
                    && secondaryA.GetCurrentHp() < secondaryAHpBefore
                    && secondaryB.GetCurrentHp() < secondaryBHpBefore,
                "实际提交的散射命令应对锚点和两个次目标产生HP伤害。"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void TestRealEvaluatorPreservesVolleyForAlreadyLethalTarget()
    {
        BattleUnitState target = SilvermoonSetTestFixture.Enemy(
            "silvermoon_evaluator_lethal_without_volley",
            hp: 1,
            coord: new Vector2I(4, 3)
        );
        using var fixture = new SilvermoonSetTestFixture();
        fixture.Setup(false, target);
        SkillDefinition skill = fixture.Skills["basic_attack"];
        IReadOnlyList<CombatEffectDefinition> effects = skill.CombatProfile.EffectDefinitions;
        int remainingBefore = fixture.Runtime
            .CollectEquipmentRangedAugmentOptions(
                fixture.Source,
                skill,
                effects,
                target
            )
            .Single()
            .RemainingUses;
        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(
            fixture.Source
        );
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Source, context);
        BattleAiDecision decision = null;
        try
        {
            decision = BattleAiDecisionResult.Capture(
                context,
                EvaluateBasicAttack(context),
                captureTrace: false
            ).Decision;
            _test.True(
                decision?.command != null,
                "基础攻击已足以击倒目标时实际evaluator仍应生成攻击命令。"
            );
            if (decision?.command == null)
                return;
            _test.True(
                decision.command.equipment_ranged_augment_modifier_id == ""
                    && decision.command.equipment_ranged_augment_mode
                        == BattleEquipmentRangedAugmentMode.None,
                "基础攻击已确保击倒且无额外有效HP收益时，实际evaluator应保留齐射。"
            );

            BattleAiDecisionCommitter.Commit(fixture.Source, decision);
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(decision.command);

            _test.Eq(target.GetCurrentHp(), 0, "未发动齐射的实际AI命令仍应击倒1HP目标。 ");
            _test.Eq(
                fixture.Runtime
                    .CollectEquipmentRangedAugmentOptions(
                        fixture.Source,
                        skill,
                        effects,
                        target
                    )
                    .Single()
                    .RemainingUses,
                remainingBefore,
                "无有效HP收益的实际AI命令不得消耗齐射次数。"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void TestMultiUnitEvaluatorUsesPassiveDamageBeforeSpendingVolley()
    {
        // Native average bow damage alone is insufficient; the always-on silvermoon
        // first-hit damage kills both targets without spending the optional volley.
        BattleUnitState first = SilvermoonSetTestFixture.Enemy(
            "silvermoon_multi_first", hp: 10, coord: new Vector2I(4, 3));
        BattleUnitState second = SilvermoonSetTestFixture.Enemy(
            "silvermoon_multi_second", hp: 10, coord: new Vector2I(4, 4));
        using var fixture = new SilvermoonSetTestFixture();
        fixture.Setup(false, first, second);
        fixture.Learn("archer_multishot");
        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Source);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Source, context);
        BattleAiDecision decision = null;
        try
        {
            var before = BattleAiMutationSnapshot.Capture(context);
            decision = BattleAiDecisionResult.Capture(context,
                new BattleAiMultiUnitSkillEvaluator().Evaluate(
                    new UseMultiUnitSkillActionDefinition(
                        "silvermoon_multi_attack", "", BattleAiActionIntent.Positioning,
                        new StringName[] { "archer_multishot" }, "nearest_enemy",
                        0, 6, "target_unit", 4, 4), context), captureTrace: false).Decision;
            _test.True(decision?.command != null, "真实多目标evaluator应生成连珠箭命令。");
            if (decision?.command == null)
                return;
            _test.Eq(decision.command.TargetUnitIdsTyped.Count, 2,
                "连珠箭应选择两名被动伤害足以击倒的敌人。");
            _test.True(decision.command.equipment_ranged_augment_modifier_id == ""
                    && decision.command.equipment_ranged_augment_mode == BattleEquipmentRangedAugmentMode.None,
                "连珠箭基线必须先计银月被动，已有致死收益时保留齐射。");
            BattlePreview formalPreview = fixture.Runtime.PreviewCommand(decision.command);
            _test.True(formalPreview.EquipmentRangedDamagePreviewTyped?.IncrementalExpectedHpDamage > 0,
                "未选齐射的连珠箭正式预览仍应含银月被动净伤。");
            SkillDefinition skill = fixture.Skills["archer_multishot"];
            BattleAiScoreInput formalScore = context.BuildSkillScoreInputTyped(
                skill, decision.command, formalPreview,
                skill.CombatProfile.CastVariants.Single(variant =>
                    variant.VariantId == decision.command.skill_variant_id).EffectDefinitions);
            _test.Eq(decision.score_input?.estimated_enemy_damage ?? -1,
                formalScore?.estimated_enemy_damage ?? -2,
                "冻结后的多目标基线和正式预览评分必须使用同一银月增量口径。");
            _test.True(before.MatchesCurrentState(context),
                $"多目标候选与正式预览不得改写live状态：{string.Join(" | ", before.CompareCurrentState(context))}");
            BattleAiDecisionCommitter.Commit(fixture.Source, decision);
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(decision.command);
            _test.Eq(first.GetCurrentHp(), 0, "未强化连珠箭应击倒第一名敌人。");
            _test.Eq(second.GetCurrentHp(), 0, "未强化连珠箭应击倒第二名敌人。");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private static BattleAiDecision EvaluateBasicAttack(BattleAiContext context) =>
        new BattleAiUnitSkillCandidateEvaluator().Evaluate(
            new UseUnitSkillActionDefinition(
                "silvermoon_ranged_unit_attack",
                "",
                BattleAiActionIntent.Positioning,
                new StringName[] { "basic_attack" },
                "nearest_enemy",
                1,
                0,
                false,
                0,
                6,
                "target_unit"
            ),
            context
        );

    private static BattleCommand BuildAugmentedCommand(
        SilvermoonSetTestFixture fixture,
        BattleUnitState anchor,
        StringName modifierId,
        BattleEquipmentRangedAugmentMode mode,
        params StringName[] additionalTargetIds
    )
    {
        BattleCommand command = fixture.Command("basic_attack", anchor);
        command.equipment_ranged_augment_modifier_id = modifierId;
        command.equipment_ranged_augment_mode = mode;
        command.SetEquipmentRangedAugmentTargetUnitIds(additionalTargetIds);
        return command;
    }

    private static BattleAiScoreInput Score(
        BattleAiScoreService scoreService,
        BattleAiScoreContextAdapter context,
        SkillDefinition skill,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyList<CombatEffectDefinition> effects
    ) => scoreService.BuildSkillScoreInput(
        context,
        skill,
        command,
        preview,
        effects,
        new Dictionary<string, object>
        {
            ["action_kind"] = new StringName("skill"),
            ["action_label"] = "银月齐射AI回归",
            ["score_bucket_id"] = new StringName("attack"),
        }
    );

    private static int SumTargetHpDamage(BattleAiScoreInput score, StringName targetUnitId)
    {
        if (
            score?.damage_estimates_by_target_id == null
            || !score.damage_estimates_by_target_id.TryGetValue(
                targetUnitId,
                out List<BattleAiScoreService.DamageEstimateBreakdown> estimates
            )
            || estimates == null
        )
        {
            return 0;
        }
        return estimates.Sum(estimate => Math.Max(estimate?.HpDamage ?? 0, 0));
    }

    private static BattleAiContext BuildMutationContext(SilvermoonSetTestFixture fixture)
    {
        var context = new BattleAiContext
        {
            state = fixture.State,
            unit_state = fixture.Source,
            grid_service = fixture.Runtime.GetGridService(),
        };
        context.SetSkillDefinitions(fixture.Skills);
        return context;
    }

    private static BattleAiContext BuildPolicyContext(SilvermoonSetTestFixture fixture)
    {
        BattleAiContext context = BuildMutationContext(fixture);
        context.preview_command_callback = fixture.Runtime.PreviewCommand;
        context.equipment_ranged_augment_options_callback = (
            source,
            skill,
            effects,
            anchor
        ) => fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            source,
            skill,
            effects,
            anchor
        );
        context.equipment_ranged_scatter_target_allowed_callback = (
            source,
            anchor,
            candidate,
            selectedIds,
            radius
        ) => fixture.Runtime.CanSelectEquipmentRangedScatterAdditionalTarget(
            source,
            anchor,
            candidate,
            selectedIds,
            radius
        );
        return context;
    }

    private sealed class MarkHudContext : IBattleHudContext
    {
        private readonly SilvermoonSetTestFixture _fixture;

        internal MarkHudContext(SilvermoonSetTestFixture fixture)
        {
            _fixture = fixture;
        }

        public BattleState GetBattleState() => _fixture.State;

        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            GetEquipmentAbilityBindings() => _fixture.Bindings;

        public int GetBattleWorldStep() =>
            _fixture.State.GetEnvironmentSnapshot().WorldStep;

        public BattlePreview PreviewBattleCommand(BattleCommand command) =>
            _fixture.Runtime.PreviewCommand(command);

        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() =>
            _fixture.Items;

        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() =>
            _fixture.Skills;

        public ISkillCatalog GetSkillCatalog() => null;

        public PartyMemberState GetPartyMemberState(StringName memberId) => null;

        public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(
            StringName memberId,
            EquipmentState equipmentView
        ) => null;

        public string GetBattleSkillCastBlockMessage(
            BattleUnitState activeUnit,
            StringName skillId
        ) => "";

        public IReadOnlyList<BattleEquipmentRangedMarkView>
            CollectEquipmentRangedMarksForTarget(BattleUnitState target) =>
            _fixture.Runtime.CollectEquipmentRangedMarksForTarget(target);
    }
}
