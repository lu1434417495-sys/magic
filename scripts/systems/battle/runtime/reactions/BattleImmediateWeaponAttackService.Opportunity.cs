using System;
using Godot;

internal sealed partial class BattleImmediateWeaponAttackService
{
    internal bool ExecuteOpportunityAttack(BattleState state, BattleUnitState source, BattleUnitState target, BattleEventBatch batch)
    {
        var runtime = _runtime;
        var skill = runtime?.GetSkillDefinitionTyped(runtime.GetBasicAttackSkillId());
        if (skill == null || source?.IsAlive() != true || target?.IsAlive() != true) return false;
        var effective = SkillEffectiveCombatDefinition.BuildUncached(skill, Math.Max(source.GetKnownSkillLevelTyped(skill.SkillId), 1));
        var effects = effective.CombatProfile?.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>();
        if (BattleAttackDeliveryRules.Resolve(skill, effects, source) != BattleAttackDeliveryKind.MeleeWeapon) return false;
        if (runtime.GetLayeredBarrierService().PreviewSkillBarrierInteractionResult(source, target, skill, effects).Blocked) return false;
        if (source.GetCurrentStamina() < effective.ResourceCosts.StaminaCost || !source.EquipmentStealthState.TryConsumeOpportunity()) return false;
        if (!source.TryCommitCounterattackAttemptCostTyped(effective.ResourceCosts.StaminaCost, batch)) return false;
        using var origin = runtime.GetEffectExecutionContext().Push(BattleEffectOrigin.OpportunityAttack());
        using var boundary = runtime.BeginReactionBoundary(batch);
        try
        {
            using var attack = runtime.BeginLogicalAttack(BattleAttackDeliveryKind.MeleeWeapon);
            int beforeHp = target.GetCurrentHp();
            var policy = runtime.GetAttackCheckPolicyService();
            var policyContext = policy.BuildSkillDefinitionAttackContext(state, source, target, skill,
                "skill_attack_check", "opportunity_attack", force_hit_no_crit: false, effective_effect_definitions: effects);
            var check = policy.BuildAttackCheck(policyContext, 0, 0);
            using var presentation = BattleMeleeStrikePresentationCapture.TryCreate(state, source, target, batch, effects);
            var resolution = runtime.GetDamageResolver().ResolveAttackEffects(source, target, effects, check,
                new AttackContext { BattleState = state, SkillId = skill.SkillId, EventBatch = batch,
                    Action = attack.Context, DamageOriginKind = BattleDamageOriginKind.MainDirectEffect });
            presentation?.CaptureAttack(resolution);
            const BattleWeaponAttackOutcomeKind kind = BattleWeaponAttackOutcomeKind.OpportunityAttack;
            _weaponAttackOutcomeCommitter.CommitResolverSurface(new(kind, source, target, resolution, batch));
            _weaponAttackOutcomeCommitter.CommitPostProducerHooks(new(kind, source, target, resolution, batch, beforeHp,
                resolution.StatusEffectIds, runtime.AllocateContingencySourceEventId("opportunity_attack")));
            if (resolution.Applied)
                _weaponAttackOutcomeCommitter.CommitAppliedResultSurface(new(kind, source, target, resolution, batch,
                    $"{source.display_name} 借机攻击", target.display_name));
            else _weaponAttackOutcomeCommitter.CommitUnappliedResultSurface(new(kind, source, target, resolution, batch));
            _weaponAttackOutcomeCommitter.CommitTerminalOutcome(new(kind, source, target, resolution, batch, skill.SkillId,
                BattleKillProvenance.FromWeaponAttackResult(source, resolution, kind, skill.SkillId)));
            attack.Complete();
            attack.Dispose();
            boundary.Complete();
            return true;
        }
        catch { runtime.AbortActiveReactionBoundary(); throw; }
    }
}
