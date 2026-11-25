using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Optional movement competes with normal actions using the existing movement score.
// Followup attacks keep their ordinary equipment-skill candidate and damage score.
internal static class BattleAiMovementFollowupPolicy
{
    internal static BattleAiDecision Evaluate(BattleAiContext context)
    {
        var actor = context?.unit_state;
        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        if (actor == null || !view.IsValid || context.grid_service == null) return null;
        var skills = actor.MovementAttackState.Sources.Select(s => s.Profile.SideStepSkillId)
            .Where(id => id != "").Distinct().OrderBy(id => id.ToString(), StringComparer.Ordinal).ToArray();
        if (skills.Length == 0) return null;
        var helper = new BattleAiTypedActionHelper();
        BattleAiDecision best = null;
        foreach (var entry in helper.ResolveAvailableSkillEntries(context, skills))
        {
            if (entry.EntryRef.SourceKind != BattleSkillEntrySourceKind.EquipmentSkill) continue;
            if (!BattleAiSanitizedEvalBridge.TryGetSideStepOpportunity(view, actor,
                entry.EntryRef.SkillId, out var token)) continue;
            var target = BattleAiSanitizedEvalBridge.GetUnit(view, token.TriggerTargetId);
            // A defeated or unobserved trigger supplies no current tactical retreat claim.
            if (target?.IsAlive() != true || !BattleAiSanitizedEvalBridge.CanTarget(
                view, context.grid_service, actor, target)) continue;
            int safeDistance = BattleAiActionEvaluatorUtilities.ResolveTargetSafeDistance(context, target, 1, 1, helper);
            int currentDistance = BattleAiActionEvaluatorUtilities.DistanceFromAnchorToUnit(
                context, actor, actor.GetAnchorCoord(), target);
            int currentGap = Math.Max(safeDistance - currentDistance, 0);
            int maxDistance = token.Profile.MaxBonusMoveDistance;
            for (int y = -maxDistance; y <= maxDistance; y++)
            for (int x = -maxDistance; x <= maxDistance; x++)
            {
                int distance = Math.Abs(x) + Math.Abs(y);
                if (distance == 0 || distance > maxDistance) continue;
                var command = new BattleCommand { CommandKind = BattleCommandKind.Skill,
                    unit_id = actor.unit_id, skill_id = entry.EntryRef.SkillId,
                    skill_entry_id = entry.EntryRef.SkillEntryId,
                    target_coord = actor.GetAnchorCoord() + new Vector2I(x, y) };
                var preview = context.PreviewCommand(command);
                if (preview?.allowed != true) { preview?.ReleaseHitPreview(); continue; }
                int contactDamage = preview.BonusStepPath?.ExpectedContactDamage ?? 0;
                if (contactDamage >= actor.GetCurrentHp()) { preview.ReleaseHitPreview(); continue; }
                BattleAiScoreInput ScoreEndpoint(Vector2I endpoint)
                {
                    var score = context.BuildActionScoreInputTyped("move", "命中后侧步", "move", command, preview,
                        new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            ["position_target_unit_id"] = target.unit_id, ["position_anchor_coord"] = endpoint,
                            ["desired_min_distance"] = safeDistance, ["desired_max_distance"] = safeDistance,
                            ["position_current_distance"] = currentDistance,
                            ["position_objective_kind"] = "distance_band_progress", ["move_cost"] = 0,
                        });
                    if (score?.has_post_action_threat_projection == true)
                    {
                        score.post_action_survival_margin -= contactDamage;
                        score.post_action_is_lethal_survival_risk |= score.post_action_survival_margin <= 0;
                    }
                    return score;
                }
                var score = ScoreEndpoint(preview.resolved_anchor_coord);
                int finalDistance = BattleAiActionEvaluatorUtilities.DistanceFromAnchorToUnit(
                    context, actor, preview.resolved_anchor_coord, target);
                if (score == null) { preview.ReleaseHitPreview(); continue; }
                long expectedUnsafeGap = (long)Math.Max(safeDistance - finalDistance, 0) * 10000;
                long expectedSurvivalMargin = (long)score.post_action_survival_margin * 10000;
                int contactDamagePenalty = contactDamage
                    * Math.Max(context.active_score_profile?.DamageWeight ?? BattleAiScoreProfileDefinition.Default.DamageWeight, 0);
                if (preview.BonusStepPath?.Endpoints?.Count > 0)
                {
                    long weighted = 0;
                    expectedUnsafeGap = 0;
                    expectedSurvivalMargin = 0;
                    bool safe = true;
                    foreach (var endpoint in preview.BonusStepPath.Endpoints)
                    {
                        var endpointScore = ScoreEndpoint(endpoint.Coord);
                        if (!BattleAiSafetyGate.IsEligible(endpointScore)) { safe = false; break; }
                        weighted += (long)endpointScore.total_score * endpoint.ProbabilityBasisPoints;
                        expectedSurvivalMargin += (long)endpointScore.post_action_survival_margin * endpoint.ProbabilityBasisPoints;
                        int endpointDistance = BattleAiActionEvaluatorUtilities.DistanceFromAnchorToUnit(context, actor, endpoint.Coord, target);
                        expectedUnsafeGap += (long)Math.Max(safeDistance - endpointDistance, 0) * endpoint.ProbabilityBasisPoints;
                    }
                    if (!safe) { preview.ReleaseHitPreview(); continue; }
                    score.total_score = (int)(weighted / 10000) - contactDamagePenalty;
                }
                else if (contactDamagePenalty > 0)
                {
                    score.total_score -= contactDamagePenalty;
                }
                bool threatImproved = score.has_post_action_threat_projection
                    && expectedSurvivalMargin > (long)score.pre_action_survival_margin * 10000;
                if ((!threatImproved && expectedUnsafeGap >= (long)currentGap * 10000)
                    || !BattleAiSafetyGate.IsEligible(score)
                    || !BattleAiDecisionEngine.IsBetterScoreInputTyped(score, best?.score_input))
                { preview.ReleaseHitPreview(); continue; }
                best?.ClearOwnedRuntimeReferences();
                best = new BattleAiDecision { command = command, action_id = "movement_followup",
                    score_bucket_id = score.score_bucket_id, score_input = score,
                    reason_text = $"{actor.display_name} 使用命中后的侧步改善站位。" };
            }
        }
        return best;
    }
}
