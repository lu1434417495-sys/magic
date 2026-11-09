using System;

public sealed partial class BattleAiScoreService
{
    private void PopulateGrantedResourceRecoveryMetrics(BattleAiScoreInput input, IBattleAiScoreContext context)
    {
        if (input?.preview?.allowed != true || input.command == null || context?.unit_state == null)
            return;
        foreach (BattleEquipmentAbilityActionPreviewResult action in input.preview.EquipmentAbilityPreviewTyped.Actions)
        {
            if (action?.Supported != true || !action.Applied || action.ActionKind != "recover_resource")
                continue;
            int healing = 0;
            foreach (var grant in action.HealingGrants)
                if (grant.TargetUnitId == context.unit_state.unit_id)
                    healing += grant.ExpectedAmount;
            if (action.MpRecovery <= 0 && healing <= 0) continue;
            input.effective_target_count = Math.Max(input.effective_target_count, 1);
            input.ally_target_count = Math.Max(input.ally_target_count, 1);
            input.hit_payoff_score += action.MpRecovery * Math.Max(_scoreProfile.MpCostWeight, 0);
            input.estimated_ally_healing += healing;
            input.hit_payoff_score += healing * Math.Max(_scoreProfile.HealWeight, 0);
        }
    }
}
