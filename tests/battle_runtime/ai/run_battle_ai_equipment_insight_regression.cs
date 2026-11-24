using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_ai_equipment_insight_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            DefaultSelectionIsWrittenBeforeCanonicalPreview();
            FrozenSaveAndRefundUseTypedScoreFacts();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        RequestTestExit(_test.Finish("Battle AI equipment insight regression"));
    }

    private void DefaultSelectionIsWrittenBeforeCanonicalPreview()
    {
        BattleUnitState actor = Unit("selector", "enemy", new Vector2I(1, 1));
        int captureCount = 0;
        var context = new BattleAiContext { unit_state = actor };
        context.equipment_spell_cast_callback = (_, _) =>
        {
            captureCount += 1;
            return new BattleEquipmentSpellCast { InsightTargetId = "marked_target" };
        };
        context.preview_command_callback = command =>
        {
            _test.Eq(command.GetEquipmentInsightTargetId(), new StringName("marked_target"),
                "AI must write the shared default insight target before canonical preview.");
            return new BattlePreview { allowed = true };
        };
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = actor.unit_id,
            skill_id = "probe",
        };

        BattlePreview preview = context.PreviewCommand(command);

        _test.True(preview?.allowed == true, "Canonical preview should receive the frozen command.");
        _test.Eq(captureCount, 1, "One candidate command freezes insight exactly once before preview.");
        _test.Eq(command.GetEquipmentInsightTargetId(), new StringName("marked_target"),
            "The returned AI command must retain the target used by preview and execution.");
    }

    private void FrozenSaveAndRefundUseTypedScoreFacts()
    {
        BattleUnitState actor = Unit("caster", "enemy", new Vector2I(1, 1));
        BattleUnitState target = Unit("target", "player", new Vector2I(2, 1));
        actor.SetCurrentMp(100);
        actor.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), 100);
        actor.EquipmentInsightState.Marks[target.unit_id] = 120;
        target.attribute_snapshot.SetValue("willpower", 10);
        var state = new BattleState();
        state.SetUnit(actor);
        state.SetUnit(target);

        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "psychic",
            power: 20,
            saveFailureStatusId: "frightened",
            appliedStatusDurationTu: 60,
            saveDc: 15,
            saveAbility: "willpower",
            saveTag: "magic",
            savePartialOnSuccess: true,
            effectCategories: new StringName[] { "mental_attack" }
        );
        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill(
            "insight_spell",
            "Insight Spell",
            TestSkillDefinitionProjection.BuildCombatProfile(
                "insight_spell",
                effects: new[] { effect },
                mpCost: 100,
                deliveryCategories: new StringName[] { "spell" }
            ),
            tags: new StringName[] { "magic" }
        );
        EquipmentSpellModifierDefinition insight = new()
        {
            ModifierId = "insight",
            QualifiedEffectCategoriesAny = new StringName[] { "mental_attack" },
            InsightDurationTu = 120,
            InsightSavePenalty = 2,
        };
        EquipmentSpellModifierDefinition reduction = new()
        {
            ModifierId = "cost",
            MpCostReductionPercent = 25,
        };
        EquipmentSpellModifierDefinition refund = new()
        {
            ModifierId = "refund",
            RefundTrigger = EquipmentSpellRefundTrigger.InsightConsumed,
            RefundPaidMpPercent = 20,
            RefundCapKind = EquipmentSpellRefundCapKind.PaidCostPercentOnly,
            RefundCooldownTu = 60,
            RefundMaxUsesPerBattle = 3,
        };
        BattleEquipmentSpellCast FrozenCast() => new()
        {
            SkillId = skill.SkillId,
            IsSpell = true,
            HostilePrimaryEffects = new[] { effect },
            Sources = new[]
            {
                Source(insight, "insight"), Source(reduction, "cost"), Source(refund, "refund"),
            },
            InsightProfile = insight,
            InsightEffect = effect,
            InsightFrozen = true,
            InsightTargetId = target.unit_id,
        };

        var context = new BattleAiContext
        {
            state = state,
            unit_state = actor,
            equipment_spell_cast_callback = (_, _) => FrozenCast(),
        };
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = actor.unit_id,
            skill_id = skill.SkillId,
            target_unit_id = target.unit_id,
        };
        command.SetEquipmentInsightTargetId(target.unit_id);
        command.SetTargetUnitIds(new[] { target.unit_id });
        var preview = new BattlePreview { allowed = true };
        preview.AddTargetUnitId(target.unit_id);

        using var damageResolver = new BattleDamageResolver();
        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(damageResolver);
        context.skill_score_input_callback = (aiContext, definition, candidate, canonicalPreview,
            effects, metadata, facts) => scoreService.BuildSkillScoreInput(aiContext, definition,
                candidate, canonicalPreview, effects, metadata, facts);

        BattleAiScoreInput score = context.BuildSkillScoreInputTyped(
            skill,
            command,
            preview,
            new[] { effect },
            new Dictionary<string, object>(StringComparer.Ordinal)
        );

        _test.True(score.save_estimates_by_target_id.TryGetValue(target.unit_id, out var estimates)
            && estimates.Count > 0, "Insight scoring must retain the canonical Will save estimate.");
        if (score.save_estimates_by_target_id.TryGetValue(target.unit_id, out estimates)
            && estimates.Count > 0)
        {
            _test.Eq(estimates[0].Bonus, -2,
                "AI save valuation must use the same frozen -2 penalty as preview and execution.");
        }
        _test.Eq(score.mp_cost, 60,
            "AI resource scoring must use paid MP 75 then the typed 20% insight refund (15).");
        _test.True(actor.EquipmentInsightState.Marks.ContainsKey(target.unit_id),
            "AI scoring must not consume the live insight mark.");
        _test.Eq(actor.GetCurrentMp(), 100, "AI scoring must not mutate live MP.");
    }

    private static BattleEquipmentSpellSource Source(
        EquipmentSpellModifierDefinition modifier,
        string suffix
    ) => new(modifier, $"binding_{suffix}", $"instance_{suffix}", $"source_{suffix}");

    private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: 100);
        unit.attribute_snapshot.SetValue("willpower", 10);
        return unit;
    }
}
