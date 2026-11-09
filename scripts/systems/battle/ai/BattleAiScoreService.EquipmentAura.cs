using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleAiScoreService
{
    private void PopulateEquipmentAuraActivationMetrics(BattleAiScoreInput input, IBattleAiScoreContext context)
    {
        var activation = input?.preview?.EquipmentAuraActivation;
        var state = ContextState(context);
        var actor = ContextUnitState(context);
        if (activation?.SourceAfter == null || state == null || actor == null || activation.DurationTu <= 0) return;
        int relief = 0, controlProbability = 0;
        var beneficiaries = activation.Benefits.Select(b => b.TargetUnitId).Distinct().ToArray();
        foreach (var targetId in beneficiaries)
        foreach (var threat in GetHostileThreatUnitsForActor(context))
        {
            if (threat?.IsAlive() != true) continue;
            int ready = ResolveThreatReadyInTu(state, threat);
            if (ready >= activation.DurationTu) continue;
            var projectedThreat = BuildThreatActivationProjection(threat, ready);
            var before = BattleDetachedPreviewState.Create(state, projectedThreat);
            var after = BattleDetachedPreviewState.Create(state, projectedThreat, activation.SourceAfter);
            before.State.timeline.current_tu += ready;
            after.State.timeline.current_tu += ready;
            var targetBefore = before.GetUnit(targetId);
            var targetAfter = after.GetUnit(targetId);
            if (targetBefore == null || targetAfter == null) continue;
            if (ready > 0)
            {
                BattleStatusDurationRules.AdvanceUnitProjection(targetBefore, ready);
                BattleStatusDurationRules.AdvanceUnitProjection(targetAfter, ready);
            }
            int bestDamageRelief = 0, bestControlRelief = 0;
            var candidates = new HashSet<StringName>();
            foreach (StringName knownSkill in threat.GetKnownActiveSkillsViewTyped()) candidates.Add(knownSkill);
            if (context.basic_attack_skill_id != "") candidates.Add(context.basic_attack_skill_id);
            foreach (var skillId in candidates)
            {
                var skill = GetSkillDefinition(ContextSkillDefinitions(context), skillId);
                if (skill?.CombatProfile == null || !CanThreatUseSkillAtActivation(context, threat, projectedThreat, skill, ready)) continue;
                int range = BattleRangeService.GetEffectiveSkillThreatRange(projectedThreat, skill, ContextSkillCatalog(context));
                int distance = DistanceBetweenUnits(context, threat, targetBefore);
                if (range <= 0 || distance < 0 || distance > range) continue;
                var effects = CollectRoleThreatEffectDefinitions(projectedThreat, skill, ContextSkillCatalog(context));
                if (IsDamageSkill(effects))
                {
                    int oldDamage = EstimateDamageForTargetResult(before.GetUnit(threat.unit_id), effects,
                        targetBefore, skillId, before.State)?.IncomingBudgetDamage ?? 0;
                    int newDamage = EstimateDamageForTargetResult(after.GetUnit(threat.unit_id), effects,
                        targetAfter, skillId, after.State)?.IncomingBudgetDamage ?? 0;
                    bestDamageRelief = Math.Max(bestDamageRelief, Math.Max(oldDamage - newDamage, 0));
                }
                foreach (var effect in effects)
                {
                    if (effect == null || !activation.Benefits.Any(b => b.TargetUnitId == targetId && b.SaveTag != "" && b.SaveTag == effect.SaveTag)) continue;
                    int oldSuccess = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(before.GetUnit(threat.unit_id),
                        targetBefore, effect, BuildAiSaveContext(before.State, skillId, before.GetUnit(threat.unit_id))).SuccessProbabilityBasisPoints;
                    int newSuccess = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(after.GetUnit(threat.unit_id),
                        targetAfter, effect, BuildAiSaveContext(after.State, skillId, after.GetUnit(threat.unit_id))).SuccessProbabilityBasisPoints;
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
