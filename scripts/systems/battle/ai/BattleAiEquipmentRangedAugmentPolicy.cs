using System;
using System.Collections.Generic;
using Godot;

internal sealed record BattleAiEquipmentRangedAugmentChoice(
    BattleCommand Command,
    BattlePreview Preview,
    BattleAiScoreInput ScoreInput,
    BattleEquipmentRangedAugmentOptionSnapshot Option,
    BattleEquipmentRangedAugmentMode Mode
);

internal static class BattleAiEquipmentRangedAugmentPolicy
{
    internal static BattleAiEquipmentRangedAugmentChoice SelectBest(
        BattleAiContext context,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattleCommand baselineCommand,
        BattlePreview baselinePreview,
        BattleAiScoreInput baselineScore,
        Func<BattleCommand, BattlePreview, BattleAiScoreInput> buildScore
    )
    {
        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        if (
            !view.IsValid
            || baselineCommand == null
            || baselinePreview?.allowed != true
            || baselineScore == null
            || buildScore == null
        )
        {
            return null;
        }

        BattleAiEquipmentRangedAugmentChoice best = null;
        foreach (StringName anchorId in baselinePreview.TargetUnitIdsTyped)
        {
            BattleUnitState anchor = BattleAiSanitizedEvalBridge.GetUnit(view, anchorId);
            if (anchor == null)
                continue;
            IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot> options =
                context.QueryEquipmentRangedAugmentOptions(skill, effects, anchor);
            foreach (BattleEquipmentRangedAugmentOptionSnapshot option in options)
            {
                if (option?.Available != true || option.ModifierId == "")
                    continue;
                Evaluate(
                    option.IsBurst ? BattleEquipmentRangedAugmentMode.Burst : BattleEquipmentRangedAugmentMode.Focus,
                    Array.Empty<StringName>()
                );
                if (!option.IsBurst)
                {
                    foreach (
                        IReadOnlyList<StringName> scatterTargets
                        in CollectScatterTargetSets(context, anchor, option, baselinePreview)
                    )
                    {
                        Evaluate(BattleEquipmentRangedAugmentMode.Scatter, scatterTargets);
                    }
                }

                void Evaluate(
                    BattleEquipmentRangedAugmentMode mode,
                    IReadOnlyList<StringName> additionalTargetIds
                )
                {
                    BattleCommand candidateCommand = baselineCommand.Clone();
                    candidateCommand.target_unit_id = anchor.unit_id;
                    candidateCommand.SetEquipmentRangedAugment(
                        option.ModifierId,
                        mode,
                        additionalTargetIds
                    );
                    BattlePreview candidatePreview = context.PreviewCommand(candidateCommand);
                    if (
                        candidatePreview?.allowed != true
                        || !candidatePreview.ContainsTargetUnitId(anchor.unit_id)
                    )
                    {
                        return;
                    }
                    BattleAiScoreInput candidateScore = buildScore(
                        candidateCommand,
                        candidatePreview
                    );
                    if (!ShouldSpendVolley(baselineScore, candidateScore))
                        return;
                    if (
                        best != null
                        && !BattleAiDecisionEngine.IsBetterScoreInputTyped(
                            candidateScore,
                            best.ScoreInput
                        )
                    )
                    {
                        return;
                    }
                    best = new BattleAiEquipmentRangedAugmentChoice(
                        candidateCommand,
                        candidatePreview,
                        candidateScore,
                        option,
                        mode
                    );
                }
            }
        }
        return best;
    }

    private static IReadOnlyList<IReadOnlyList<StringName>> CollectScatterTargetSets(
        BattleAiContext context,
        BattleUnitState anchor,
        BattleEquipmentRangedAugmentOptionSnapshot option,
        BattlePreview baselinePreview
    )
    {
        var result = new List<IReadOnlyList<StringName>>();
        int limit = Math.Min(Math.Max(option.AdditionalTargetLimit, 0), 2);
        if (limit <= 0)
            return result;

        var eligible = new List<BattleUnitState>();
        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        foreach (BattleUnitState candidate in BattleAiSanitizedEvalBridge.GetUnits(view))
        {
            if (
                candidate != null
                && baselinePreview?.ContainsTargetUnitId(candidate.unit_id) != true
                && context.CanSelectEquipmentRangedScatterAdditionalTarget(
                    anchor,
                    candidate,
                    Array.Empty<StringName>(),
                    option.ScatterRadius
                )
            )
            {
                eligible.Add(candidate);
            }
        }
        eligible.Sort(
            static (left, right) => string.CompareOrdinal(
                left.unit_id.ToString(),
                right.unit_id.ToString()
            )
        );
        for (int firstIndex = 0; firstIndex < eligible.Count; firstIndex++)
        {
            StringName firstId = eligible[firstIndex].unit_id;
            result.Add(new[] { firstId });
            if (limit < 2)
                continue;
            for (int secondIndex = firstIndex + 1; secondIndex < eligible.Count; secondIndex++)
            {
                StringName secondId = eligible[secondIndex].unit_id;
                if (
                    context.CanSelectEquipmentRangedScatterAdditionalTarget(
                        anchor,
                        eligible[secondIndex],
                        new[] { firstId },
                        option.ScatterRadius
                    )
                )
                {
                    result.Add(new[] { firstId, secondId });
                }
            }
        }
        return result;
    }

    private static bool ShouldSpendVolley(
        BattleAiScoreInput baseline,
        BattleAiScoreInput augmented
    ) => baseline != null
        && augmented != null
        && augmented.total_score > baseline.total_score
        && augmented.estimated_enemy_damage > baseline.estimated_enemy_damage
        && augmented.estimated_friendly_fire_damage <= baseline.estimated_friendly_fire_damage
        && augmented.estimated_friendly_lethal_target_count
            <= baseline.estimated_friendly_lethal_target_count;
}
