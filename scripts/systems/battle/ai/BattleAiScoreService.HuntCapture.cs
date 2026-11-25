using System;

public sealed partial class BattleAiScoreService
{
    private void PopulateHuntCaptureDamageMetrics(BattleAiScoreInput input, IBattleAiScoreContext context)
    {
        BattleHuntCaptureQuote quote = input?.command.GetHuntCaptureQuote();
        SanitizedBattleView view = ContextView(context);
        if (quote == null || input.preview?.allowed != true
            || !view.IsValid || context.unit_state == null)
            return;
        BattleUnitState target = GetUnit(view, quote.TargetUnitId);
        if (target?.IsAlive() != true || target.faction_id == context.unit_state.faction_id)
            return;
        // Native scoring already uses the capture's +3 first-stage hit preview.
        // Complete its expected damage to the canonical command total instead of
        // adding a delta against a different, ordinary-accuracy baseline twice.
        int nativeExpected = RoundToInt(SumExpectedHpDamage(input.damage_estimates_by_target_id, target.unit_id)
            * (double)ResolveHitPayoffProbabilityBasisPoints(input.preview.hit_preview, input.estimated_hit_rate_percent)
            / 10000.0);
        int incremental = Math.Max(input.preview.HuntCaptureExpectedTotalDamage - nativeExpected, 0);
        if (incremental <= 0) return;
        AppendDamageEstimatesForTarget(input, target, new[]
        {
            new DamageEstimateBreakdown
            {
                HpDamage = incremental, Damage = incremental,
                PostSaveDamage = incremental, IncomingBudgetDamage = incremental,
            },
        });
        input.estimated_damage += incremental;
        input.estimated_post_save_damage += incremental;
        input.estimated_enemy_damage += incremental;
        // This increment is already probability weighted; native target/control
        // counts and role/kill rewards were accounted for by normal scoring.
        input.hit_payoff_score += incremental * Math.Max(_scoreProfile?.DamageWeight ?? 0, 0);
    }

    private void PopulateHuntCaptureCostMetrics(BattleAiScoreInput input, IBattleAiScoreContext context)
    {
        BattleHuntCaptureQuote quote = input?.command.GetHuntCaptureQuote();
        SanitizedBattleView view = ContextView(context);
        if (quote == null || input.preview?.allowed != true
            || input.command.GetHuntCaptureMode() == EquipmentHuntCaptureMode.None
            || !view.IsValid || context.unit_state == null)
            return;

        BattleHuntProgressView progress = BattleAiSanitizedScoreBridge.GetHuntProgress(
            view, context.unit_state, quote.GroupId);
        int unitValue = Math.Max((_scoreProfile?.ApCostWeight ?? 0) / 2, 1);
        int cost = Math.Max(quote.PointCost, 0) * unitValue;
        // Spending the pressure also gives up its current defensive readiness.
        // Do not credit hypothetical later control/hit income to pay this cost.
        if (quote.PointsBefore >= 2 && quote.PointsBefore - quote.PointCost < 2)
            cost += unitValue;
        if (progress != null && progress.CaptureLimit - progress.CapturesUsed <= 1)
            cost += unitValue;
        input.resource_cost_score += cost;
    }
}
