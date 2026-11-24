using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    private bool DeferGrantedSkillSettlement(ActiveEquipmentAbilityBinding activeBinding,
        BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        bool hasDeferredReaction = false;
        foreach (var reaction in activeBinding.Binding.Reactions)
        {
            if (reaction.Trigger != EquipmentAbilityTriggerKind.OnGrantedSkillUsed
                || reaction.Timing != EquipmentAbilityTimingKind.AfterRootSettled) continue;
            hasDeferredReaction = true;
            if (!context.IsPreview) continue;
            foreach (var action in reaction.Actions)
                context.PreviewActionSink?.Invoke(new BattleEquipmentAbilityActionPreviewResult
                {
                    BindingId = activeBinding.Binding.BindingId, ActionId = action.ActionId,
                    ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                    TriggerSkillId = context.SkillId, Conditional = true, Supported = false,
                    UnsupportedReason = "granted_skill_root_settled_survival_not_simulated",
                });
        }
        if (!hasDeferredReaction) return false;
        if (context.IsPreview) return true;
        var root = _runtime?.GetAttackActionCoordinator().CurrentRootDamageState;
        if (root == null) return false;
        var outcome = context.SkillOutcome ?? BattleEquipmentSkillUseOutcome.Empty;
        root.RegisterGrantedSkillSettlement(new BattleGrantedSkillSettlementSnapshot
        {
            OwnerId = context.SourceUnit.unit_id, TargetId = context.TargetUnit?.unit_id ?? new StringName(""),
            TargetCoord = context.TargetCoord, BindingId = activeBinding.Binding.BindingId,
            SourceInstanceId = activeBinding.Source.SourceEquipmentInstanceId,
            EffectiveSourceKey = activeBinding.Source.EffectiveInstanceKey,
            GrantedActionId = context.GrantedActionId, SkillId = context.SkillId, SkillEntryId = context.SkillEntryId,
            TargetUnitIds = new List<StringName>(outcome.TargetUnitIds ?? Array.Empty<StringName>()).AsReadOnly(),
            DamagedTargetCount = outcome.DamagedTargetCount, KilledTargetCount = outcome.KilledTargetCount,
            HpDamageDealt = outcome.HpDamageDealt, MovedTargetCount = outcome.MovedTargetCount,
            UnmovedTargetCount = outcome.UnmovedTargetCount,
        });
        return true;
    }

    internal void SettleGrantedSkillReactions(BattleRootDamageCommandState root, BattleState state,
        BattleEventBatch batch)
    {
        // Drain before dispatch: repeated settlement, cancellation and battle end cannot replay a grant.
        var pending = root?.TakeGrantedSkillSettlements() ?? Array.Empty<BattleGrantedSkillSettlementSnapshot>();
        if (state == null || state.phase == "battle_ended" || batch?.battle_ended == true) return;
        foreach (var frozen in pending)
        {
            var owner = state.GetUnit(frozen.OwnerId);
            if (owner == null || !owner.IsAlive()) continue;
            foreach (var active in CollectActiveBindings(owner))
            {
                if (active.Binding.BindingId != frozen.BindingId
                    || active.Source.SourceEquipmentInstanceId != frozen.SourceInstanceId
                    || active.Source.EffectiveInstanceKey != frozen.EffectiveSourceKey
                    || !BindingHasGrantedAction(active.Binding, frozen.GrantedActionId, frozen.SkillId)) continue;
                var context = new BattleEquipmentAbilityGrantedSkillUsedContext
                {
                    SourceUnit = owner, TargetUnit = state.GetUnit(frozen.TargetId), TargetCoord = frozen.TargetCoord,
                    BattleState = state, Batch = batch, BindingId = frozen.BindingId,
                    GrantedActionId = frozen.GrantedActionId, SkillId = frozen.SkillId, SkillEntryId = frozen.SkillEntryId,
                    SkillOutcome = new BattleEquipmentSkillUseOutcome
                    {
                        TargetUnitIds = frozen.TargetUnitIds, DamagedTargetCount = frozen.DamagedTargetCount,
                        KilledTargetCount = frozen.KilledTargetCount, HpDamageDealt = frozen.HpDamageDealt,
                        MovedTargetCount = frozen.MovedTargetCount, UnmovedTargetCount = frozen.UnmovedTargetCount,
                    },
                };
                var facts = EquipmentAbilityFactContext.FromGrantedSkillUsed(context);
                var phase = new GrantedSkillPhase(this, context, facts);
                RunBindingReactions(active, new EquipmentReactionEvent
                {
                    Trigger = EquipmentAbilityTriggerKind.OnGrantedSkillUsed,
                    Timing = EquipmentAbilityTimingKind.AfterRootSettled,
                    GatePolicy = EquipmentReactionGatePolicy.GrantedSkill,
                    Owner = owner, EventTarget = context.TargetUnit, Facts = facts,
                }, ref phase);
            }
        }
    }
}
