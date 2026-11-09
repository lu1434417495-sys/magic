using System;

public partial class BattleAiScoreService
{
    private void PopulateEquipmentPreparedMovementMetrics(BattleAiScoreInput scoreInput)
    {
        if (scoreInput?.preview == null) return;
        foreach (BattleEquipmentAbilityActionPreviewResult action in
            scoreInput.preview.EquipmentAbilityPreviewTyped.Actions
                ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>())
        {
            if (action?.Supported != true || !action.Applied) continue;
            foreach (BattlePreparedMovementPreview preparation in action.PreparedMovements
                ?? Array.Empty<BattlePreparedMovementPreview>())
            {
                if (preparation == null || preparation.TargetUnitId == "") continue;
                if (scoreInput.CountedEffectiveTargetIdsTyped.Add(preparation.TargetUnitId))
                    scoreInput.effective_target_count += 1;
                if (scoreInput.CountedAllyTargetIdsTyped.Add(preparation.TargetUnitId))
                    scoreInput.ally_target_count += 1;
                // A granted movement opportunity is a preparation benefit; it promises no later attack.
                scoreInput.estimated_status_count += 1;
                scoreInput.hit_payoff_score += Math.Max(_scoreProfile?.StatusWeight ?? 0, 0);
            }
        }
    }
}
