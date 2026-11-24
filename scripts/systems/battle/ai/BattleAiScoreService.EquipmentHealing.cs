using System;

public sealed partial class BattleAiScoreService
{
    // Discount a single potential tick: it is delayed, depends on future positions,
    // and is not included in the immediate healing estimate.
    internal void PopulateEquipmentHealingAreaMetrics(BattleAiScoreInput input)
    {
        if (input?.preview?.allowed != true) return;
        foreach (var action in input.preview.EquipmentAbilityPreviewTyped.Actions)
        {
            if (action?.Supported != true || !action.Applied) continue;
            if (action.ActionKind == "summon_units")
            {
                input.effective_target_count = Math.Max(input.effective_target_count, 1);
                input.ally_target_count = Math.Max(input.ally_target_count, 1);
                input.hit_payoff_score += Math.Max(_scoreProfile?.StatusWeight ?? 0, 0);
            }
            if (action.HealingArea == null) continue;
            int potential = 0;
            foreach (var grant in action.HealingArea.FirstTickPotential)
            {
                if (grant.ExpectedAmount <= 0) continue;
                potential += grant.ExpectedAmount;
                if (input.CountedEffectiveTargetIdsTyped.Add(grant.TargetUnitId)) input.effective_target_count++;
                if (input.CountedAllyTargetIdsTyped.Add(grant.TargetUnitId)) input.ally_target_count++;
            }
            input.hit_payoff_score += potential * Math.Max(_scoreProfile?.HealWeight ?? 0, 0) / 2;
        }
    }
}
