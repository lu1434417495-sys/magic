using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Converts an already-scored spell decision into a conservative zero-cost
/// preparation step. The next AI pass evaluates the spell again against the
/// current state, so the preparation never bypasses canonical command preview.
/// </summary>
internal static class BattleAiPredeterminedRollPolicy
{
    internal static BattleAiDecision TryPrepareForResolvedSpell(
        BattleAiContext context,
        BattleAiDecision spellDecision
    )
    {
        BattleCommand plannedCommand = spellDecision?.command;
        BattleAiScoreInput scoreInput = spellDecision?.score_input
            ?? spellDecision?.skill_score_input;
        BattleUnitState actor = context?.unit_state;
        if (
            context == null
            || actor == null
            || plannedCommand?.CommandKind != BattleCommandKind.Skill
            || scoreInput == null
            || !context.TryGetSkillDefinitionTyped(
                plannedCommand.skill_id,
                out SkillDefinition skill
            )
            || !BattleSkillSpellClassificationRules.IsNormalSpell(skill)
            || scoreInput.effective_target_count <= 0
        )
        {
            return spellDecision;
        }

        IReadOnlyList<BattlePredeterminedRollOption> options =
            context.QueryPredeterminedRollOptions();
        if (options.Count == 0)
            return spellDecision;

        if (
            TryBuildSavingThrowPreparation(
                context,
                scoreInput,
                options,
                out BattleCommand preparation,
                out BattlePredeterminedRollOption option,
                out BattleUnitState target
            )
            || TryBuildAttackPreparation(
                context,
                scoreInput,
                options,
                out preparation,
                out option,
                out target
            )
        )
        {
            BattleAiDecision prepared = BuildPreparationDecision(
                spellDecision,
                preparation,
                skill,
                option,
                target
            );
            spellDecision.ClearOwnedRuntimeReferences();
            return prepared;
        }

        return spellDecision;
    }

    private static bool TryBuildSavingThrowPreparation(
        BattleAiContext context,
        BattleAiScoreInput scoreInput,
        IReadOnlyList<BattlePredeterminedRollOption> options,
        out BattleCommand command,
        out BattlePredeterminedRollOption selectedOption,
        out BattleUnitState selectedTarget
    )
    {
        command = null;
        selectedOption = null;
        selectedTarget = null;
        if (
            scoreInput.estimated_damage <= 0
            && scoreInput.estimated_control_count <= 0
            && scoreInput.estimated_lethal_target_count <= 0
        )
        {
            return false;
        }

        selectedOption = SelectLowestEnemySaveOption(options);
        if (selectedOption == null)
            return false;

        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        foreach (StringName targetId in EnumerateTargetIds(scoreInput))
        {
            BattleUnitState target = BattleAiSanitizedEvalBridge.GetUnit(view, targetId);
            if (
                target == null
                || !target.IsAlive()
                || target.faction_id == context.unit_state.faction_id
                || !HasUsefulSavingThrow(scoreInput, targetId)
            )
            {
                continue;
            }

            BattleCommand candidate = BuildCommand(
                context.unit_state.unit_id,
                target.unit_id,
                selectedOption.OptionId,
                PredeterminedCheckKind.SavingThrow
            );
            if (context.PreviewCommand(candidate)?.allowed == true)
            {
                command = candidate;
                selectedTarget = target;
                return true;
            }
        }

        selectedOption = null;
        return false;
    }

    private static bool TryBuildAttackPreparation(
        BattleAiContext context,
        BattleAiScoreInput scoreInput,
        IReadOnlyList<BattlePredeterminedRollOption> options,
        out BattleCommand command,
        out BattlePredeterminedRollOption selectedOption,
        out BattleUnitState selectedTarget
    )
    {
        command = null;
        selectedOption = null;
        selectedTarget = null;
        if (
            scoreInput.preview?.hit_preview == null
            || scoreInput.estimated_damage <= 0
            || scoreInput.estimated_hit_rate_percent >= 100
        )
        {
            return false;
        }

        selectedOption = SelectHighestAttackOption(options);
        if (selectedOption == null)
            return false;

        BattleCommand candidate = BuildCommand(
            context.unit_state.unit_id,
            context.unit_state.unit_id,
            selectedOption.OptionId,
            PredeterminedCheckKind.Attack
        );
        if (context.PreviewCommand(candidate)?.allowed != true)
        {
            selectedOption = null;
            return false;
        }

        command = candidate;
        selectedTarget = context.unit_state;
        return true;
    }

    private static BattlePredeterminedRollOption SelectLowestEnemySaveOption(
        IReadOnlyList<BattlePredeterminedRollOption> options
    )
    {
        BattlePredeterminedRollOption best = null;
        foreach (BattlePredeterminedRollOption option in options)
        {
            if (
                option == null
                || !option.IsAvailable
                || !option.AllowEnemySave
                || option.NaturalRoll != 1
            )
            {
                continue;
            }
            if (
                best == null
                || option.NaturalRoll < best.NaturalRoll
                || option.NaturalRoll == best.NaturalRoll
                    && string.CompareOrdinal(option.OptionId, best.OptionId) < 0
            )
            {
                best = option;
            }
        }
        return best;
    }

    private static BattlePredeterminedRollOption SelectHighestAttackOption(
        IReadOnlyList<BattlePredeterminedRollOption> options
    )
    {
        BattlePredeterminedRollOption best = null;
        foreach (BattlePredeterminedRollOption option in options)
        {
            if (option == null || !option.IsAvailable || option.NaturalRoll != 20)
                continue;
            if (
                best == null
                || option.NaturalRoll > best.NaturalRoll
                || option.NaturalRoll == best.NaturalRoll
                    && string.CompareOrdinal(option.OptionId, best.OptionId) < 0
            )
            {
                best = option;
            }
        }
        return best;
    }

    private static bool HasUsefulSavingThrow(
        BattleAiScoreInput scoreInput,
        StringName targetId
    )
    {
        if (
            !scoreInput.save_estimates_by_target_id.TryGetValue(
                targetId,
                out List<BattleAiScoreService.DamageSaveEstimate> estimates
            )
        )
        {
            return false;
        }
        foreach (BattleAiScoreService.DamageSaveEstimate estimate in estimates)
        {
            if (
                estimate?.HasSave == true
                && !estimate.Immune
                && estimate.SaveFailureProbabilityBasisPoints < 10000
            )
            {
                return true;
            }
        }
        return false;
    }

    private static IEnumerable<StringName> EnumerateTargetIds(
        BattleAiScoreInput scoreInput
    )
    {
        var seen = new HashSet<StringName>();
        StringName primary = scoreInput.command?.target_unit_id ?? "";
        if (primary != "" && seen.Add(primary))
            yield return primary;
        foreach (StringName targetId in scoreInput.target_unit_ids)
        {
            if (targetId != "" && seen.Add(targetId))
                yield return targetId;
        }
    }

    private static BattleCommand BuildCommand(
        StringName actorId,
        StringName targetId,
        string optionId,
        PredeterminedCheckKind checkKind
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.PrepareRoll,
            unit_id = actorId,
            target_unit_id = targetId,
        };
        command.SetPredeterminedRollSelection(
            new BattlePredeterminedRollSelection(optionId, checkKind)
        );
        return command;
    }

    private static BattleAiDecision BuildPreparationDecision(
        BattleAiDecision spellDecision,
        BattleCommand command,
        SkillDefinition plannedSkill,
        BattlePredeterminedRollOption option,
        BattleUnitState target
    )
    {
        string checkLabel = command.GetPredeterminedRollSelection().CheckKind
            == PredeterminedCheckKind.Attack
            ? "攻击"
            : "豁免";
        string targetName = string.IsNullOrWhiteSpace(target?.display_name)
            ? target?.unit_id.ToString() ?? "目标"
            : target.display_name;
        return new BattleAiDecision
        {
            command = command,
            brain_id = spellDecision.brain_id,
            state_id = spellDecision.state_id,
            action_id = new StringName($"{spellDecision.action_id}_prepare_roll"),
            action_trace_id = spellDecision.action_trace_id,
            score_bucket_id = spellDecision.score_bucket_id,
            Transition = spellDecision.Transition,
            reason_text =
                $"先为 {targetName} 准备自然骰 {option.NaturalRoll}（{checkLabel}），随后重新评估 {plannedSkill.DisplayName}。",
        };
    }
}
