using System;

public partial class BattleAiScoreService
{
    private void PopulateResourceSiphonMetrics(
        BattleAiScoreInput input,
        BattleSkillExpectedOutcomePreview expectedOutcome
    )
    {
        if (input == null || expectedOutcome == null)
        {
            return;
        }
        bool hasAnySiphon = false;
        foreach (BattleTargetExpectedOutcome outcome in expectedOutcome.TargetOutcomes)
        {
            if (outcome.EnemyMpDrained <= 0 && outcome.SelfMpRestored <= 0)
            {
                continue;
            }
            hasAnySiphon = true;
            input.estimated_enemy_mp_drained += outcome.EnemyMpDrained;
            input.estimated_self_mp_restored += outcome.SelfMpRestored;
            if (
                outcome.EnemyMpDrained > 0
                && input.CountedEffectiveTargetIdsTyped.Add(outcome.TargetUnitId)
            )
            {
                input.effective_target_count++;
            }
        }
        if (!hasAnySiphon)
        {
            return;
        }
        // Use the same resource value as MP expenditure; this is resource utility, never HP damage.
        input.hit_payoff_score +=
            (input.estimated_enemy_mp_drained + input.estimated_self_mp_restored)
            * Math.Max(0, _scoreProfile.MpCostWeight);
    }
}
