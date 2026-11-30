using System;
using Godot;

/// Conservative, read-only recovery facts for cross-action ordering.
internal static class BattleAiCombatRecovery
{
    private static readonly StringName RetreatAction = "retreat";

    internal static bool HasRecoveryBenefit(
        BattleAiContext context,
        BattleAiScoreInput score
    )
    {
        if (context?.unit_state == null || score == null)
            return false;

        if (score.estimated_ally_healing > 0)
            return true;

        // Active rest reaches the stamina threshold for another attack.
        BattleAiScoreRuntimeMetadata metadata = score.runtime_action_metadata;
        if (score.action_kind == "wait"
            && metadata != null
            && metadata.HasActiveRest
            && metadata.active_rest)
        {
            return true;
        }

        return HasScheduledPeriodicRecoveryAfterRetreat(context, score);
    }

    private static bool HasScheduledPeriodicRecoveryAfterRetreat(
        BattleAiContext context,
        BattleAiScoreInput score
    )
    {
        if (
            !IsRetreatCandidate(score)
            || !score.has_post_action_threat_projection
            || !score.pre_action_is_lethal_survival_risk
            || score.post_action_is_lethal_survival_risk
            || score.post_action_survival_margin <= 0
        )
        {
            return false;
        }

        BattleUnitState actor = context.unit_state;
        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        if (!view.IsValid || actor == null || actor.IsAlive() != true)
            return false;

        int nowTu = view.CurrentTu;
        int activationDeltaTu = TimeUntilNextActivation(view, actor);
        if (activationDeltaTu == int.MaxValue)
            return false;
        int nextActivationTu = nowTu + activationDeltaTu;
        int hpMax = actor.attribute_snapshot?.GetValue("hp_max") ?? 0;
        int missingHp = Math.Max(hpMax - actor.GetCurrentHp(), 0);
        if (missingHp <= 0)
            return false;

        foreach (BattleStatusEffectState status in actor.GetStatusEffectsTyped())
        {
            if (
                status?.PeriodicHealing is not BattlePeriodicHealingState healing
                || status.tick_interval_tu <= 0
                || status.next_tick_at_tu <= nowTu
                || status.next_tick_at_tu > nextActivationTu
                || (healing.ExpiresAtTu >= 0 && status.next_tick_at_tu > healing.ExpiresAtTu)
            )
            {
                continue;
            }

            int effective = BattleStatusModifierRules.ApplyHealMultiplier(
                actor,
                healing.Amount,
                healing.OriginKind,
                status.next_tick_at_tu
            );
            effective = Math.Min(effective, missingHp);
            if (effective > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static int TimeUntilNextActivation(
        SanitizedBattleView view,
        BattleUnitState actor
    )
    {
        if (!BattleAiSanitizedScoreBridge.IsReadyUnit(view, actor.unit_id))
            return BattleAiSanitizedNavBridge.ResolveThreatReadyInTu(view, actor);
        int ratePercent = BattleTemporalStatusService.GetActionProgressRatePercent(actor);
        if (ratePercent <= 0)
            return int.MaxValue;
        int threshold = actor.GetActionThresholdTyped();
        if (threshold <= 0)
            threshold = BattleUnitState.DefaultActionThreshold;
        return (threshold * 100 + ratePercent - 1) / ratePercent;
    }

    private static bool IsRetreatCandidate(BattleAiScoreInput score)
    {
        if (
            score == null
            || score.move_cost <= 0
            || score.estimated_damage > 0
            || score.position_objective_kind != BattleTypedNames.PositionDistanceFloorProgress
            || score.position_safe_distance <= 0
            || score.distance_to_primary_coord < score.position_safe_distance
        )
            return false;
        return score.action_kind == RetreatAction;
    }
}
