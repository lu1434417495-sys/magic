using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleAiScoreService
{
    // Existing per-target estimates are conditional on hitting. Ambush instead owns
    // one command-wide opportunity: a miss leaves it available for the next hit.
    // Add its canonical marginal expectation after the ordinary hit payoff weighting.
    private void PopulateAmbushDamageMetrics(BattleAiScoreInput input, IBattleAiScoreContext context,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, BattleUnitState actor)
    {
        var state = ContextState(context);
        var grid = ContextGridService(context);
        var hitPreview = input?.preview?.hit_preview;
        bool randomChain = skill?.CombatProfile?.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain;
        IReadOnlyList<StringName> targets = randomChain ? input?.random_chain_candidate_unit_ids : input?.target_unit_ids;
        if (_damageResolver == null || state == null || grid == null || actor == null || skill == null
            || (!randomChain && hitPreview == null) || targets == null || targets.Count == 0) return;
        bool ordinary = input.command == null
            || input.command.skill_entry_id == BattleSkillEntryIds.KnownSkill(skill.SkillId)
            || input.command.skill_entry_id == "" && actor.GetKnownActiveSkillIdsTyped().Contains(skill.SkillId);
        var plan = _damageResolver.CaptureAmbushPreviewPlan(state, actor, skill, state.active_unit_id == actor.unit_id, ordinary);
        if (plan == null || plan.Candidates.Count == 0
            || plan.Candidates.All(candidate => candidate.Ambush.ChecksAcceptedActionBudget
                && plan.IsConsumed(actor, candidate.GroupId))) return;
        if ((skill.CombatProfile?.RearAttack != null || skill.CombatProfile?.ApproachAttack != null)
            && input.preview.resolved_anchor_coord != new Vector2I(-1, -1))
            actor = BattleRearAttackRules.ProjectSource(actor, input.preview.resolved_anchor_coord);
        int stages = Math.Max(hitPreview?.StageCount ?? 1, 1);
        var withAmbush = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(state, actor, skill, effects,
            targets, _damageResolver, grid, stages, true, ambushPlan: plan, hitProbabilities: hitPreview,
            resolveRandomChain: randomChain, randomChainAttempts: input.random_chain_max_attempt_count);
        var withoutAmbush = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(state, actor, skill, effects,
            targets, _damageResolver, grid, stages, true, hitProbabilities: hitPreview,
            resolveRandomChain: randomChain, randomChainAttempts: input.random_chain_max_attempt_count);
        AddStealthBenefit(input, withAmbush.CompletionInvisibilityProbabilityBasisPoints);
        foreach (var status in withAmbush.AmbushStatusPreviews)
        {
            var target = state.GetUnit(status.TargetUnitId);
            if (target == null || target.faction_id == actor.faction_id) continue;
            int statuses = (target.HasStatusEffect(status.StatusId) ? 0 : status.ApplicationProbabilityBasisPoints)
                + (status.AdditionalStatusId == "" || target.HasStatusEffect(status.AdditionalStatusId)
                    ? 0 : status.AdditionalApplicationProbabilityBasisPoints);
            if (statuses <= 0) continue;
            input.estimated_status_count += 1;
            input.hit_payoff_score += (int)((long)statuses * Math.Max(_scoreProfile.StatusWeight, 0) / 10000);
        }
        foreach (var pair in withAmbush.Units)
        {
            var target = state.GetUnit(pair.Key);
            if (target == null || !withoutAmbush.Units.TryGetValue(pair.Key, out var baseline)) continue;
            int delta = pair.Value.DirectHpDamage + pair.Value.RedirectedHpDamage
                - baseline.DirectHpDamage - baseline.RedirectedHpDamage;
            if (delta == 0) continue;
            bool enemy = target.faction_id != actor.faction_id;
            input.estimated_damage += delta;
            if (enemy)
            {
                input.estimated_enemy_damage += delta;
                input.hit_payoff_score += delta * Math.Max(_scoreProfile.DamageWeight, 0);
            }
            else input.hit_payoff_score -= delta * Math.Max(_scoreProfile.FriendlyFireDamageWeight, 0);
            AppendDamageEstimatesForTarget(input, target, new[] { new DamageEstimateBreakdown {
                HpDamage = delta, Damage = delta, PostSaveDamage = delta, IncomingBudgetDamage = delta,
                Diagnostics = new List<object> { "ambush_shared_command_expected_hp_delta" } } });
        }
    }

    private void PopulateStealthBenefitMetrics(BattleAiScoreInput input, IBattleAiScoreContext context,
        SkillDefinition skill, BattleUnitState actor)
    {
        if (input?.preview?.allowed != true || skill == null) return;
        var benefit = BattleStealthBenefitPreviewRules.ForSkill(ContextState(context), ContextGridService(context), actor, skill.SkillId);
        AddStealthBenefit(input, benefit.ProbabilityBasisPoints);
        var preparation = input.preview.AmbushPreparationBenefit;
        if (preparation.IsUseful)
        {
            input.effective_target_count = Math.Max(input.effective_target_count, 1);
            input.ally_target_count = Math.Max(input.ally_target_count, 1);
            input.estimated_status_count += 1;
            input.hit_payoff_score += preparation.ExpectedAdditionalDamage * Math.Max(_scoreProfile.DamageWeight, 0);
        }
    }

    private void AddStealthBenefit(BattleAiScoreInput input, int probability)
    {
        if (probability <= 0) return;
        input.effective_target_count = Math.Max(input.effective_target_count, 1);
        input.ally_target_count = Math.Max(input.ally_target_count, 1);
        input.estimated_status_count += 1;
        input.hit_payoff_score += (int)((long)probability * Math.Max(_scoreProfile.StatusWeight, 0) / 10000);
    }
}
