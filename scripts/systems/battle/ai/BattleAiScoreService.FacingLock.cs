using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleAiScoreService
{
    // Static-position opportunity after the target's next activation. Compare its
    // canonical defensive choice against the retained facing, at most one attack
    // per other ally, before the target can act again. This is not action denial.
    private void PopulateFacingLockMetrics(BattleAiScoreInput input,
        IBattleAiScoreContext context, SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects)
    {
        SanitizedBattleView view = ContextView(context);
        BattleUnitState actor = ContextUnitState(context);
        if (input?.preview?.allowed != true || !view.IsValid || actor == null)
            return;
        CombatEffectDefinition[] locks = effects.Where(e => e.LockFacing
            && e.EffectKind is BattleEffectKind.Status or BattleEffectKind.ApplyStatus).ToArray();
        if (locks.Length == 0)
            return;
        using var hit = new BattleHitResolver();
        using var resolution = new BattleSkillResolutionRules();
        long opportunity = 0;
        foreach (StringName targetId in input.target_unit_ids)
        {
            BattleUnitState target = GetUnit(view, targetId);
            if (target?.IsAlive() != true || target.faction_id == actor.faction_id
                || BattleFacingRules.IsFacingLocked(target))
                continue;
            int duration = locks.Where(e => BattleStatusApplicationRules.CanApply(target, e)
                    && BattleDamageResolver.TargetStatusRequirementPasses(actor, target, e)
                    && IsUnitValidForEffect(actor, target, ResolveEffectTargetFilter(skill, e), e))
                .Select(e => e.DurationTu).DefaultIfEmpty(0).Max();
            int targetReady = ResolveThreatReadyInTu(view, target);
            if (duration <= 0 || targetReady >= duration)
                continue;
            BattleUnitState projectedTarget = BuildThreatActivationProjection(target, targetReady);
            if (BattleFacingRules.IsFacingSelectionBlocked(projectedTarget))
                continue;
            int spentHp = input.damage_estimates_by_target_id.TryGetValue(targetId, out var estimates)
                ? estimates.Sum(e => Math.Max(e.HpDamage, 0)) : 0;
            if (spentHp >= target.GetCurrentHp())
                continue;
            BattleFacing freeFacing = BattleAiSanitizedScoreBridge.ChooseDefensiveFacing(view, target, ContextGridService(context));
            if (freeFacing == target.Facing)
                continue;
            int rate = BattleTemporalStatusService.GetActionProgressRatePercent(target);
            int cycle = rate > 0 ? (int)Math.Min(int.MaxValue,
                ((long)Math.Max(target.GetActionThresholdTyped(), 1) * 100 + rate - 1) / rate) : int.MaxValue;
            long lastOpportunity = Math.Min((long)duration, (long)targetReady + cycle);
            foreach (BattleUnitState ally in BattleAiSanitizedScoreBridge.GetUnits(view))
            {
                if (!ally.IsAlive() || ally.faction_id != actor.faction_id || ally.unit_id == actor.unit_id)
                    continue;
                int ready = ResolveThreatReadyInTu(view, ally);
                if (ready <= targetReady || ready >= lastOpportunity)
                    continue;
                BattleUnitState projectedAlly = BuildThreatActivationProjection(ally, ready);
                BattleUnitState retained = target.DuplicateForPreview();
                retained.SetCurrentHp(target.GetCurrentHp() - spentHp);
                BattleStatusDurationRules.AdvanceUnitProjection(retained, ready);
                BattleUnitState turned = retained.DuplicateForPreview();
                turned.SetFacing(freeFacing);
                long best = 0;
                var candidates = new HashSet<StringName>();
                foreach (StringName knownSkillId in ally.GetKnownActiveSkillsViewTyped())
                    candidates.Add(knownSkillId);
                if (context.basic_attack_skill_id != new StringName(""))
                    candidates.Add(context.basic_attack_skill_id);
                foreach (StringName nextId in candidates)
                {
                    SkillDefinition next = GetSkillDefinition(ContextSkillDefinitions(context), nextId);
                    if (next?.CombatProfile?.TargetModeKind != BattleTargetMode.Unit
                        || next.CombatProfile.SpecialResolutionProfileId != new StringName("")
                        || !CanThreatUseSkillAtActivation(context, ally, projectedAlly, next, ready)
                        || !BattleSkillCreatureTypeTargetRules.Allows(next.CombatProfile, target)
                        || resolution.IsForceHitNoCritSkill(next, projectedAlly))
                        continue;
                    if (context.projected_skill_target_allowed_callback?.Invoke(projectedAlly, retained, next) != true)
                        continue;
                    int distance = DistanceBetweenUnits(context, ally, target);
                    int range = BattleRangeService.GetEffectiveSkillThreatRange(projectedAlly, next, ContextSkillCatalog(context));
                    if (distance < 0 || distance > range)
                        continue;
                    CombatEffectDefinition[] nextEffects = CollectRoleThreatEffectDefinitions(projectedAlly, next, ContextSkillCatalog(context))
                        .Where(e => e.EffectKind == BattleEffectKind.Damage
                            && IsUnitValidForEffect(projectedAlly, target, ResolveEffectTargetFilter(next, e), e)
                            && BattleDamageResolver.TargetStatusRequirementPasses(projectedAlly, target, e)).ToArray();
                    if (nextEffects.Length == 0
                        || !resolution.ShouldResolveUnitSkillAsFateAttack(projectedAlly, retained, next, nextEffects))
                        continue;
                    AttackCheckInput fixedCheck = BattleAiSanitizedScoreBridge.BuildFateAwareAttackCheckPreview(hit, view, projectedAlly, retained,
                        hit.BuildSkillAttackCheck(projectedAlly, retained, next));
                    AttackCheckInput freeCheck = BattleAiSanitizedScoreBridge.BuildFateAwareAttackCheckPreview(hit, view, projectedAlly, turned,
                        hit.BuildSkillAttackCheck(projectedAlly, turned, next));
                    if (fixedCheck.Invalid || freeCheck.Invalid)
                        continue;
                    int fixedDamage = EstimateDamageForTargetResult(projectedAlly, nextEffects, retained, nextId, view).IncomingBudgetDamage;
                    int freeDamage = EstimateDamageForTargetResult(projectedAlly, nextEffects, turned, nextId, view).IncomingBudgetDamage;
                    long delta = (long)Math.Max(fixedDamage, 0) * fixedCheck.SuccessRatePercent
                        - (long)Math.Max(freeDamage, 0) * freeCheck.SuccessRatePercent;
                    best = Math.Max(best, delta);
                }
                opportunity += best * Math.Clamp(input.estimated_hit_rate_percent, 0, 100);
            }
        }
        input.estimated_facing_lock_follow_up_damage_basis_points = (int)Math.Clamp(opportunity, 0L, int.MaxValue);
        input.hit_payoff_score += RoundToInt(input.estimated_facing_lock_follow_up_damage_basis_points
            * (double)Math.Max(_scoreProfile.DamageWeight, 0) / 10000.0);
    }
}
