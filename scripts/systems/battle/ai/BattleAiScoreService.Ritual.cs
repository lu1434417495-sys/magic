using System;

public partial class BattleAiScoreService
{
    private void PopulateRitualAttackMetrics(BattleAiScoreInput input, IBattleAiScoreContext context)
    {
        var preview = input?.preview?.RitualAttackPreview;
        SanitizedBattleView view = ContextView(context);
        var actor = ContextUnitState(context);
        if (preview == null || !view.IsValid || actor == null) return;
        int hitProbability = ResolveHitPayoffProbabilityBasisPoints(input.preview.hit_preview, input.estimated_hit_rate_percent);
        foreach (var row in preview.Targets)
        {
            var target = GetUnit(view, row.TargetUnitId);
            if (target == null) continue;
            int damage = Math.Max(row.PreparationExpectedHpDamage, 0);
            int control = row.StatusId != "" && !target.HasStatusEffect(row.StatusId)
                ? Math.Clamp(row.OnHitStatusProbabilityBasisPoints, 0, 10000) : 0;
            int existingDamage = SumExpectedHpDamage(input.damage_estimates_by_target_id, target.unit_id);
            AppendDamageEstimatesForTarget(input, target, new[] { new DamageEstimateBreakdown
            {
                HpDamage = damage, Damage = damage, PostSaveDamage = damage, IncomingBudgetDamage = damage,
                StableLethal = existingDamage + row.PreparationMinimumHpDamage >= Math.Max(target.GetCurrentHp(), 1),
            } });
            input.estimated_damage += damage;
            input.estimated_post_save_damage += damage;
            input.estimated_control_probability_basis_points += control;
            int payoffBefore = input.hit_payoff_score;
            int effectiveBefore = input.effective_target_count;
            bool countedBefore = input.CountedEffectiveTargetIdsTyped.Contains(target.unit_id);
            int lethal = !ContainsUnitId(input.estimated_lethal_target_ids, target.unit_id)
                && existingDamage + damage >= Math.Max(target.GetCurrentHp(), 1) ? 10000 : 0;
            if (target.faction_id == actor.faction_id)
            {
                input.estimated_ally_damage += damage;
                PopulateAllyTargetPayoff(input, target, damage, 0, 0, 0, control, 0, lethal);
            }
            else
            {
                input.estimated_enemy_damage += damage;
                PopulateEnemyTargetPayoff(input, context, target, damage, 0, 0, control, 0, 0, 0, 0, 0, 0, lethal);
            }
            // The ordinary attack already registered this target; supplements add payoff once.
            input.effective_target_count = effectiveBefore;
            if (!countedBefore) input.CountedEffectiveTargetIdsTyped.Remove(target.unit_id);
            input.hit_payoff_score = payoffBefore + RoundToInt((input.hit_payoff_score - payoffBefore) * hitProbability / 10000.0);
        }
    }
}
