using System;
using System.Collections.Generic;
using System.Linq;

public partial class BattleAiScoreService
{
    // This opportunity belongs to a whole command. Its canonical hit/miss forks
    // already include the probability that an earlier target leaves it available.
    private void PopulateCommandEquipmentStatusMetrics(BattleAiScoreInput input, IBattleAiScoreContext context,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, BattleUnitState source)
    {
        if (_damageResolver?.RequiresCommandScopedPreview(source) != true || input == null) return;
        var state = ContextState(context);
        if (state == null) return;
        var targets = input.target_unit_ids.Select(state.GetUnit).Where(unit => unit != null).ToArray();
        var projection = BuildEquipmentDefenseCommandProjection(input, context, skill, effects, targets, source,
            Math.Max(input.preview?.hit_preview?.StageCount ?? 1, 1), resolveHitProbabilities: true);
        if (projection == null) return;
        foreach (var row in projection.Units.Values)
        {
            int probability = row.EquipmentHarmfulStatusProbabilityBasisPoints;
            if (probability <= 0) continue;
            var target = state.GetUnit(row.UnitId);
            if (target == null || target.faction_id == source.faction_id) continue;
            input.estimated_control_probability_basis_points += probability;
            input.hit_payoff_score += (int)Math.Clamp((long)probability * _scoreProfile.StatusWeight / 10000L,
                int.MinValue, int.MaxValue);
        }
    }
}
