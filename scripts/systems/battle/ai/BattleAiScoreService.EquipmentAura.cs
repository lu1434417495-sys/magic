using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleAiScoreService
{
    private void PopulateEquipmentAuraActivationMetrics(BattleAiScoreInput input, IBattleAiScoreContext context)
    {
        var activation = input?.preview?.EquipmentAuraActivation;
        SanitizedBattleView view = ContextView(context);
        var actor = ContextUnitState(context);
        if (activation?.SourceAfter == null || !view.IsValid || actor == null || activation.DurationTu <= 0) return;
        int relief = 0, controlProbability = 0;
        var beneficiaries = activation.Benefits.Select(b => b.TargetUnitId).Distinct().ToArray();
        foreach (var targetId in beneficiaries)
        foreach (var threat in GetHostileThreatUnitsForActor(context))
        {
            if (threat?.IsAlive() != true) continue;
            int ready = ResolveThreatReadyInTu(view, threat);
            if (ready >= activation.DurationTu) continue;
            var projectedThreat = BuildThreatActivationProjection(threat, ready);
            var branches = BattleAiSanitizedScoreBridge.CreateEquipmentAuraComparisonBranches(
                view,
                projectedThreat,
                activation.SourceAfter,
                threat.unit_id,
                targetId,
                ready
            );
            if (!branches.IsValid) continue;
            int bestDamageRelief = 0, bestControlRelief = 0;
            var candidates = new HashSet<StringName>();
            foreach (StringName knownSkill in threat.GetKnownActiveSkillsViewTyped()) candidates.Add(knownSkill);
            if (context.basic_attack_skill_id != "") candidates.Add(context.basic_attack_skill_id);
            foreach (var skillId in candidates)
            {
                var skill = GetSkillDefinition(ContextSkillDefinitions(context), skillId);
                if (skill?.CombatProfile == null || !CanThreatUseSkillAtActivation(context, threat, projectedThreat, skill, ready)) continue;
                int range = BattleRangeService.GetEffectiveSkillThreatRange(projectedThreat, skill, ContextSkillCatalog(context));
                int distance = DistanceBetweenUnits(context, threat, branches.TargetBefore);
                if (range <= 0 || distance < 0 || distance > range) continue;
                var effects = CollectRoleThreatEffectDefinitions(projectedThreat, skill, ContextSkillCatalog(context));
                if (IsDamageSkill(effects))
                {
                    int oldDamage = EstimateDamageForTargetResult(branches.ThreatBefore, effects,
                        branches.TargetBefore, skillId, branches.BeforeView)?.IncomingBudgetDamage ?? 0;
                    int newDamage = EstimateDamageForTargetResult(branches.ThreatAfter, effects,
                        branches.TargetAfter, skillId, branches.AfterView)?.IncomingBudgetDamage ?? 0;
                    bestDamageRelief = Math.Max(bestDamageRelief, Math.Max(oldDamage - newDamage, 0));
                }
                foreach (var effect in effects)
                {
                    if (effect == null || !activation.Benefits.Any(b => b.TargetUnitId == targetId && b.SaveTag != "" && b.SaveTag == effect.SaveTag)) continue;
                    int oldSuccess = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(branches.ThreatBefore,
                        branches.TargetBefore, effect, BuildAiSaveContext(branches.BeforeView, skillId, branches.ThreatBefore)).SuccessProbabilityBasisPoints;
                    int newSuccess = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(branches.ThreatAfter,
                        branches.TargetAfter, effect, BuildAiSaveContext(branches.AfterView, skillId, branches.ThreatAfter)).SuccessProbabilityBasisPoints;
                    bestControlRelief = Math.Max(bestControlRelief, Math.Max(newSuccess - oldSuccess, 0));
                }
            }
            // One next activation per observed threat; never assume 300 TU of repeated hits.
            relief += bestDamageRelief;
            controlProbability += bestControlRelief;
        }
        input.estimated_incoming_attack_damage_relief += relief;
        input.hit_payoff_score += relief * Math.Max(_scoreProfile.DamageWeight, 0)
            + controlProbability * Math.Max(_scoreProfile.StatusWeight, 0) / 10000;
        if (relief > 0 || controlProbability > 0)
        {
            input.ally_target_count = Math.Max(input.ally_target_count, beneficiaries.Length);
            input.effective_target_count = Math.Max(input.effective_target_count, beneficiaries.Length);
        }
    }
}
