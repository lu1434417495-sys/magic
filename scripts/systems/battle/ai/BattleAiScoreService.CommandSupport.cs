using System;

public partial class BattleAiScoreService
{
    private void PopulateEquipmentCommandSupportMetrics(BattleAiScoreInput scoreInput)
    {
        if (scoreInput?.preview == null)
            return;
        foreach (
            BattleEquipmentAbilityActionPreviewResult action
            in scoreInput.preview.EquipmentAbilityPreviewTyped.Actions
                ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>()
        )
        {
            if (action?.Supported != true || !action.Applied)
                continue;
            foreach (
                BattleEquipmentCommandSupportPreview preparation
                in action.CommandSupportPreparations
                    ?? Array.Empty<BattleEquipmentCommandSupportPreview>()
            )
            {
                if (
                    preparation == null
                    || preparation.TargetUnitId == ""
                    || preparation.ExpiresAtTu <= preparation.PreviousExpiresAtTu
                )
                    continue;
                if (scoreInput.CountedEffectiveTargetIdsTyped.Add(preparation.TargetUnitId))
                    scoreInput.effective_target_count += 1;
                if (scoreInput.CountedAllyTargetIdsTyped.Add(preparation.TargetUnitId))
                    scoreInput.ally_target_count += 1;
                // The preparation is beneficial now; later mitigation or attacks
                // remain conditional and are not guaranteed damage/healing here.
                scoreInput.estimated_status_count += 1;
                scoreInput.hit_payoff_score += Math.Max(_scoreProfile?.StatusWeight ?? 0, 0);
            }
        }
    }
}
