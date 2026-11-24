using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal void CompleteAmbushHitEffects(BattleRootDamageCommandState root, BattleState state,
        BattleEventBatch batch)
    {
        if (root == null || state == null) return;
        foreach (var entry in root.EnumerateAmbushPlans())
        {
            var actor = state.GetUnit(entry.ActorId);
            var completions = entry.Plan.TakeHitCompletions();
            if (actor?.IsAlive() != true) continue;
            foreach (var hit in completions)
            {
                var candidate = hit.Candidate;
                if (!IsCurrentAmbushCandidate(state, actor, candidate)) continue;
                var target = state.GetUnit(hit.TargetUnitId);
                if (hit.QualifiedHpDamage && target?.IsAlive() == true
                    && !string.IsNullOrEmpty(candidate.Ambush.CompletionStatusId))
                {
                    var effect = BattleAmbushCompletionRules.BuildEffect(candidate);
                    var result = _damageResolver.ResolveEffects(actor, target, new[] { effect },
                        DamageResolutionContext.Empty().WithBattleState(state)
                            .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction)
                            .WithDamageApplicationHookContext(batch, BattleEffectOrigin.EquipmentDirectReaction()));
                    _runtime?.MarkAppliedStatusesForTurnTiming(target, result.StatusEffectIds);
                    batch?.AddChangedUnitId(target.unit_id);
                    _runtime?.AppendDamageResultLogLines(batch, "装备伏击", target.display_name, result);
                }
                ConsumeAmbushStatus(actor, candidate, batch);
            }
        }
    }

    private bool IsCurrentAmbushCandidate(BattleState state, BattleUnitState actor, BattleAmbushCandidate candidate)
    {
        foreach (var current in CaptureAmbushPlan(state, actor, new Dictionary<StringName, bool>(), true).Candidates)
            if (current.SourceKey == candidate.SourceKey && current.BindingId == candidate.BindingId
                && current.ReactionId == candidate.ReactionId && current.ActionId == candidate.ActionId)
                return true;
        return false;
    }

    private static void ConsumeAmbushStatus(BattleUnitState actor, BattleAmbushCandidate candidate,
        BattleEventBatch batch)
    {
        string statusId = candidate.Ambush.ConsumeSourceStatusId;
        if (string.IsNullOrEmpty(statusId)) return;
        var status = actor.GetStatusEffect(statusId);
        if (status == null || status.source_provenance_binding_id != candidate.BindingId) return;
        if (status.stacks > 1) status.stacks--;
        else actor.EraseStatusEffect(statusId);
        batch?.AddChangedUnitId(actor.unit_id);
    }
}
