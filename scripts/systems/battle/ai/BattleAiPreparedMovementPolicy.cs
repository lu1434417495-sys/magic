using System;
using System.Collections.Generic;
using Godot;

internal static class BattleAiPreparedMovementPolicy
{
    internal static BattleAiDecision Evaluate(BattleAiContext context)
    {
        BattleUnitState actor = context?.unit_state;
        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        if (actor == null || !view.IsValid || context.grid_service == null
            || !BattleAiSanitizedEvalBridge.TryGetPreparedMovement(view, actor, out var preparation))
            return null;
        BattleUnitState target = BattleAiSanitizedEvalBridge.GetUnit(view, preparation.TargetUnitId);
        if (target == null || !BattleAiSanitizedEvalBridge.ResolveObservationForFaction(
                view, context.grid_service, actor.faction_id, target).IsVisible)
            return null;
        SkillDefinition attack = context.GetSkillDefinitionTyped(context.basic_attack_skill_id);
        int preferredRange = attack == null ? 1 : Math.Max(1,
            BattleRangeService.GetEffectiveSkillThreatRange(actor, attack, context.skill_catalog));
        int currentDistance = BattleAiActionEvaluatorUtilities.DistanceFromAnchorToUnit(
            context, actor, actor.GetAnchorCoord(), target);
        BattleAiDecision best = null;
        foreach (BattleCommand command in BattleAiSanitizedEvalBridge.GetPreparedMovementCandidates(view, actor))
        {
            BattlePreview preview = context.PreviewCommand(command);
            if (preview?.allowed != true) continue;
            if ((preview.BonusStepPath?.ExpectedContactDamage ?? 0) >= actor.GetCurrentHp()) continue;
            Vector2I destination = preview.resolved_anchor_coord;
            int distance = BattleAiActionEvaluatorUtilities.DistanceFromAnchorToUnit(
                context, actor, destination, target);
            // The optional move is useful only if it improves the actor's existing attack band.
            // Legality and the observed endpoint remain exclusively canonical-preview decisions.
            if (Math.Max(distance - preferredRange, 0) >= Math.Max(currentDistance - preferredRange, 0))
                continue;
            BattleAiScoreInput ScoreEndpoint(Vector2I endpoint)
            {
                BattleAiScoreInput endpointScore = context.BuildActionScoreInputTyped("move", "预备移动", "move",
                    command, preview, new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["position_target_unit_id"] = target.unit_id,
                    ["position_anchor_coord"] = endpoint,
                    ["desired_min_distance"] = 1,
                    ["desired_max_distance"] = preferredRange,
                    ["position_current_distance"] = currentDistance,
                    ["position_objective_kind"] = "distance_band_progress",
                    ["move_cost"] = 0,
                });
                if (endpointScore?.has_post_action_threat_projection == true)
                {
                    endpointScore.post_action_survival_margin -= preview.BonusStepPath?.ExpectedContactDamage ?? 0;
                    endpointScore.post_action_is_lethal_survival_risk |= endpointScore.post_action_survival_margin <= 0;
                }
                return endpointScore;
            }
            BattleAiScoreInput score = ScoreEndpoint(destination);
            if (score != null && preview.BonusStepPath?.Endpoints?.Count > 0)
            {
                long weightedScore = 0;
                bool safe = true;
                foreach (var endpoint in preview.BonusStepPath.Endpoints)
                {
                    BattleAiScoreInput endpointScore = ScoreEndpoint(endpoint.Coord);
                    if (!BattleAiSafetyGate.IsEligible(endpointScore)) { safe = false; break; }
                    weightedScore += (long)endpointScore.total_score * endpoint.ProbabilityBasisPoints;
                }
                if (!safe) continue;
                score.total_score = (int)(weightedScore / 10000) - preview.BonusStepPath.ExpectedContactDamage
                    * Math.Max(context.active_score_profile?.DamageWeight ?? BattleAiScoreProfileDefinition.Default.DamageWeight, 0);
            }
            if (!BattleAiSafetyGate.IsEligible(score)
                || !BattleAiDecisionEngine.IsBetterScoreInputTyped(score, best?.score_input))
                continue;
            best?.ClearOwnedRuntimeReferences();
            best = new BattleAiDecision { command = command, action_id = "prepared_move",
                score_bucket_id = score.score_bucket_id, score_input = score,
                reason_text = $"{actor.display_name} 使用预备移动接近 {target.display_name}。" };
        }
        return best;
    }
}
