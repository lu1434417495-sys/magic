using System;

public partial class BattleAiScoreService
{
    // Consumes canonical command-scoped equipment harmful-status outcomes directly from preview.
    private void PopulateCommandEquipmentStatusMetrics(
        BattleAiScoreInput input,
        IBattleAiScoreContext context,
        BattleSkillExpectedOutcomePreview expectedOutcome,
        BattleUnitState source
    )
    {
        if (
            input == null
            || source == null
            || expectedOutcome?.CommandEquipmentStatusOutcomes == null
            || expectedOutcome.CommandEquipmentStatusOutcomes.Count == 0
        )
        {
            return;
        }
        SanitizedBattleView view = ContextView(context);
        if (!view.IsValid)
        {
            return;
        }
        foreach (
            BattleCommandEquipmentStatusExpectedOutcome row in
                expectedOutcome.CommandEquipmentStatusOutcomes
        )
        {
            int probability = row.HarmfulStatusProbabilityBasisPoints;
            if (probability <= 0)
            {
                continue;
            }
            BattleUnitState target = GetUnit(view, row.TargetUnitId);
            if (target == null || target.faction_id == source.faction_id)
            {
                continue;
            }
            input.estimated_control_probability_basis_points += probability;
            input.hit_payoff_score += (int)Math.Clamp(
                (long)probability * _scoreProfile.StatusWeight / 10000L,
                int.MinValue,
                int.MaxValue
            );
        }
    }
}
