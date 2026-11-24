using System;
using System.Linq;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal static void CommitResourceTransition(BattleState state, BattleUnitState unit, BattleEquipmentResourceActionView view)
    {
        var pool = state.GetOrCreateEquipmentResource(view.Key);
        int now = state.timeline.current_tu;
        pool.Spend(view.EffectiveCost);
        pool.SetActionCooldown(view.Action.GrantedActionId, now, view.Action.CooldownTu);
        if (view.Action.Kind == EquipmentBattleResourceActionKind.Gain) pool.Gain(view.Action.GainAmount, view.Capacity);
        if (view.Action.Kind == EquipmentBattleResourceActionKind.Overdrive)
        {
            pool.TryStartForm(now, view.Profile.FormDurationTu);
            if (view.Profile.FormStatusImmunityId != "") unit.RemoveStatusEffect(view.Profile.FormStatusImmunityId);
        }
    }

    private bool ResolveGrantedBattleResource(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        if (context.BattleState == null || context.IsPreview && !context.IsDetachedPreview) return false;
        var binding = CollectActiveBindings(context.SourceUnit).FirstOrDefault(a => a.Binding.BindingId == context.BindingId).Binding;
        var view = BattleEquipmentResourceRules.ResolveAction(context.BattleState, context.SourceUnit, binding, context.GrantedActionId);
        if (view == null) return false;
        if (context.IsPreview)
        {
            if (!view.IsSelectable) return false;
            CommitResourceTransition(context.BattleState, context.SourceUnit, view);
        }
        int amount = view.Action.Kind == EquipmentBattleResourceActionKind.Overdrive ? view.Profile.FormTempHp
            : view.Action.Kind == EquipmentBattleResourceActionKind.TemporaryHitPoints ? view.GuardAmount : 0;
        if (amount <= 0)
        {
            context.PreviewActionSink?.Invoke(new BattleEquipmentAbilityActionPreviewResult
            {
                BindingId = context.BindingId, ActionId = context.GrantedActionId,
                ActionKind = view.Action.Kind == EquipmentBattleResourceActionKind.Gain ? "battle_resource_gain" : "battle_resource_action",
                Applied = true, Supported = true, Guaranteed = true, TriggerProbabilityBasisPoints = 10000,
            });
            return true;
        }
        var target = view.Action.Kind == EquipmentBattleResourceActionKind.Overdrive ? context.SourceUnit : context.TargetUnit ?? context.SourceUnit;
        int now = context.BattleState.timeline.current_tu;
        int duration = view.Action.Kind == EquipmentBattleResourceActionKind.Overdrive ? view.Profile.FormDurationTu : view.Action.DurationTu;
        int previous = BattleTemporaryHitPointService.Read(target, now).Remaining;
        bool changed = BattleTemporaryHitPointService.Grant(target, amount, checked(now + duration),
            BattleEquipmentResourceRules.TemporaryHpIdentity(context.SourceUnit, view.Profile, view.Action), now);
        context.Batch?.AddChangedUnitId(target.unit_id);
        if (changed) context.Batch?.AddLogLine($"{target.unit_id} 获得 {amount} 点临时生命（{duration} TU）。");
        context.PreviewActionSink?.Invoke(new BattleEquipmentAbilityActionPreviewResult
        {
            BindingId = context.BindingId, ActionId = context.GrantedActionId, ActionKind = "temporary_hit_points",
            Applied = changed, Supported = true, Guaranteed = true, TriggerProbabilityBasisPoints = 10000,
            TemporaryHitPointGrants = new[] { new BattleTemporaryHitPointGrantPreviewResult(target.unit_id, previous,
                amount, BattleTemporaryHitPointService.Read(target, now).Remaining, checked(now + duration)) },
        });
        return true;
    }

    internal bool ResolveResourceDamageTaken(BattleEquipmentAbilityDamageAppliedContext context)
    {
        // The finalized incoming callback presents the defender as SourceUnit.
        var holder = context?.SourceUnit;
        var attacker = context?.TargetUnit;
        var action = context?.AttackAction;
        if (holder?.IsAlive() != true || attacker == null || context.BattleState == null
            || context.IsPreview && !context.IsBranchLocalProjection
            || context.HpDamage + context.TemporaryHpAbsorbed <= 0
            || context.IsEquipmentGenerated || context.IsSelfDamage || context.IsTransferredDamage || context.IsSupplementalSegment
            || context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect
            || action?.Origin?.OriginKind != "player_command" || action.SegmentRole != BattleAttackSegmentRole.Primary
            || !BattleTargetTeamRules.IsUnitValidForFilter(attacker, holder, "enemy")) return false;
        bool changed = false;
        int now = context.BattleState.timeline.current_tu;
        foreach (var active in CollectActiveBindings(holder))
            foreach (var profile in active.Binding.GetProfiles<EquipmentBattleResourceProfileDefinition>())
            {
                var key = new BattleEquipmentResourceKey(holder.unit_id, profile.GearSetId, profile.PoolId);
                // Reserve before all capacity/timing gates. Later segments may not retry.
                if (!action.RootDamageState.TryReserveCommandReaction($"battle_resource:{holder.unit_id}:{profile.GearSetId}", profile.PoolId)
                    || !context.BattleState.TryGetEquipmentResource(key, out var pool)) continue;
                pool.Advance(now, true, holder.IsAlive(), holder.HasEffectiveTrait(profile.FormRequiredTraitId), profile);
                changed |= pool.TryGainFromDamage(now, profile.GainCooldownTu, profile.Capacity, profile.GainAmount);
            }
        if (changed) context.Batch?.AddChangedUnitId(holder.unit_id);
        return changed;
    }
}
