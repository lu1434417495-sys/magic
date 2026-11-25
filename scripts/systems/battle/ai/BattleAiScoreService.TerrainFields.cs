using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleAiScoreService
{
    private static bool IsMarginalTerrainField(CombatEffectDefinition effect) =>
        effect?.EffectKind == BattleEffectKind.TerrainEffect
        && effect.DurationTu > 0
        && (
            (effect.MoveCostDelta > 0 && effect.TerrainRequiresGroundContact)
            || effect.AccuracyModifierSpec?.AppliesToKind
                == BattleAttackRollModifierApplyTarget.AttackDisadvantage
        );

    internal int EstimateMarginalTerrainFieldScore(
        IBattleAiScoreContext context,
        BattleAiScoreInput input,
        IEnumerable<CombatEffectDefinition> definitions
    )
    {
        SanitizedBattleView view = BattleAiSanitizedNavBridge.GetSanitizedView(context);
        if (
            input == null
            || !input.has_ground_terrain_effect_coords
            || !view.IsValid
            || context?.unit_state == null
            || context.grid_service == null
        )
        {
            return 0;
        }

        CombatEffectDefinition[] effects = (definitions ?? Array.Empty<CombatEffectDefinition>())
            .Where(IsMarginalTerrainField)
            .ToArray();
        if (effects.Length == 0)
            return 0;

        int duration = 0;
        for (int i = 0; i < effects.Length; i++)
            duration = Math.Max(duration, effects[i].DurationTu);
        if (duration <= 0)
            return 0;

        int terrainWeight = Math.Max(_scoreProfile?.TerrainWeight ?? 0, 0);
        int score = 0;

        CombatEffectDefinition[] moveCostEffects = effects
            .Where(e => e.MoveCostDelta > 0)
            .ToArray();
        if (moveCostEffects.Length > 0)
        {
            score +=
                BattleAiSanitizedNavBridge.EstimateTerrainApproachCostDelta(
                    context,
                    input,
                    moveCostEffects,
                    duration
                ) * terrainWeight;
        }

        if (
            effects.Any(e =>
                e.AccuracyModifierSpec?.AppliesToKind
                == BattleAttackRollModifierApplyTarget.AttackDisadvantage
            )
        )
        {
            score += BattleAiSanitizedNavBridge.EstimateTerrainRayDisadvantageDelta(
                context,
                input,
                effects,
                duration,
                GetContextSkillLevel(context, input.skill_id),
                terrainWeight,
                BuildThreatActivationProjection,
                CanThreatUseSkillAtActivation,
                CollectRoleThreatEffectDefinitions
            );
        }

        return score;
    }
}
