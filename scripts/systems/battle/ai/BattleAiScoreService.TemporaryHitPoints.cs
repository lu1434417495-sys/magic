using System;

public partial class BattleAiScoreService
{
    internal void PopulateEquipmentTemporaryHitPointMetrics(BattleAiScoreInput scoreInput, IBattleAiScoreContext context = null)
    {
        if (scoreInput?.preview == null)
            return;
        int improvement = 0;
        BattleEquipmentResourceActionView resource = ResolveBattleResourceAction(scoreInput, context);
        foreach (
            BattleEquipmentAbilityActionPreviewResult action
            in scoreInput.preview.EquipmentAbilityPreviewTyped.Actions
                ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>()
        )
        {
            if (action?.Supported != true)
                continue;
            foreach (
                BattleTemporaryHitPointGrantPreviewResult grant
                in action?.TemporaryHitPointGrants
                    ?? Array.Empty<BattleTemporaryHitPointGrantPreviewResult>()
            )
            {
                if (grant == null)
                    continue;
                int targetImprovement = Math.Max(
                    grant.ResultingAmount - grant.PreviousAmount,
                    0
                );
                if (resource != null)
                    targetImprovement = Math.Min(targetImprovement,
                        EstimateBattleResourceProtectionBudget(context, grant.TargetUnitId,
                            Math.Max(grant.ExpiresTu - (context?.state?.timeline?.current_tu ?? 0), 0)));
                improvement += targetImprovement;
                if (targetImprovement <= 0 || grant.TargetUnitId == "")
                    continue;
                if (scoreInput.CountedEffectiveTargetIdsTyped.Add(grant.TargetUnitId))
                    scoreInput.effective_target_count += 1;
                if (scoreInput.CountedAllyTargetIdsTyped.Add(grant.TargetUnitId))
                    scoreInput.ally_target_count += 1;
            }
        }
        scoreInput.estimated_temporary_hp_granted += improvement;
        scoreInput.hit_payoff_score +=
            improvement * Math.Max(_scoreProfile?.ShieldAbsorbedWeight ?? 0, 0);
    }
}
