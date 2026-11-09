using System;
using System.Collections.Generic;
using System.Linq;

public partial class BattleAiScoreService
{
    private void PopulateResourceSiphonMetrics(BattleAiScoreInput input, IBattleAiScoreContext context,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, BattleUnitState source)
    {
        if (source == null || skill == null || !effects.Any(e => e.ResourceSiphon != null)) return;
        var detached = BattleDetachedPreviewState.Create(ContextState(context), source);
        var actor = detached.GetUnit(source.unit_id);
        foreach (var id in input.target_unit_ids)
        {
            var target = detached.GetUnit(id);
            if (target?.IsAlive() != true || target.faction_id == actor.faction_id) continue;
            var working = BattleDamagePreviewWorkingSet.FromDetachedState(actor, target, detached.State);
            var damageContext = DamageResolutionContext.ForSkill(skill.SkillId)
                .WithBattleState(detached.State).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithDetachedPreviewMode();
            foreach (var effect in effects.Where(e => e.ResourceSiphon != null))
            {
                var estimate = _damageResolver.PreviewDamageScoreOnWorkingSetTyped(working, effect,
                    damageContext, BattleDamagePreviewRollMode.Average, BattleDamagePreviewSaveMode.Expected);
                if (estimate.ResourceTransferKind != "mp") continue;
                input.estimated_enemy_mp_drained += Math.Max(0, estimate.ResourceDrained);
                input.estimated_self_mp_restored += Math.Max(0, estimate.ResourceRestored);
                if (estimate.ResourceDrained > 0 && input.CountedEffectiveTargetIdsTyped.Add(id))
                    input.effective_target_count++;
            }
        }
        // Use the same resource value as MP expenditure; this is resource utility, never HP damage.
        input.hit_payoff_score += (input.estimated_enemy_mp_drained + input.estimated_self_mp_restored)
            * Math.Max(0, _scoreProfile.MpCostWeight);
    }
}
