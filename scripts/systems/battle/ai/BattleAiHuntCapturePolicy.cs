using System;
using Godot;

internal sealed record BattleAiHuntCaptureChoice(
    BattleCommand Command,
    BattlePreview Preview,
    BattleAiScoreInput ScoreInput,
    BattleHuntCaptureQuote Quote
);

/// <summary>Ranks finite capture choices through the same command preview as player attacks.</summary>
internal static class BattleAiHuntCapturePolicy
{
    internal static BattleAiHuntCaptureChoice SelectBest(
        BattleAiContext context,
        BattleCommand baselineCommand,
        BattlePreview baselinePreview,
        BattleAiScoreInput baselineScore,
        Func<BattleCommand, BattlePreview, BattleAiScoreInput> buildScore
    )
    {
        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        if (!view.IsValid || context.grid_service == null
            || context.unit_state == null || baselineCommand == null
            || baselinePreview?.allowed != true || baselineScore == null || buildScore == null
            || baselineCommand.GetHuntCaptureMode() != EquipmentHuntCaptureMode.None)
            return null;

        BattleAiHuntCaptureChoice best = null;
        foreach (StringName targetId in baselinePreview.TargetUnitIdsTyped)
        {
            BattleUnitState target = BattleAiSanitizedEvalBridge.GetUnit(view, targetId);
            if (target?.IsAlive() != true
                || baselineScore.estimated_lethal_target_ids.Contains(targetId))
                continue;

            foreach (BattleHuntCaptureQuote quote in BattleAiSanitizedEvalBridge.GetHuntCaptureOptions(
                view, context.grid_service, context.unit_state, target))
            {
                BattleCommand candidate = baselineCommand.Clone();
                candidate.SetHuntCaptureAugment(quote.Mode, quote);
                BattlePreview preview = context.PreviewCommand(candidate);
                if (preview?.allowed != true || !preview.ContainsTargetUnitId(targetId))
                    continue;
                BattleAiScoreInput score = buildScore(candidate, preview);
                if (!ImprovesAttack(baselineScore, score))
                    continue;
                if (best != null && !BattleAiDecisionEngine.IsBetterScoreInputTyped(score, best.ScoreInput))
                    continue;
                best = new(candidate, preview, score, quote);
            }
        }
        return best;
    }

    private static bool ImprovesAttack(BattleAiScoreInput baseline, BattleAiScoreInput candidate) =>
        candidate != null
        && candidate.total_score > baseline.total_score
        && candidate.estimated_enemy_damage > baseline.estimated_enemy_damage
        && candidate.estimated_friendly_fire_damage <= baseline.estimated_friendly_fire_damage
        && candidate.estimated_friendly_lethal_target_count <= baseline.estimated_friendly_lethal_target_count;
}
