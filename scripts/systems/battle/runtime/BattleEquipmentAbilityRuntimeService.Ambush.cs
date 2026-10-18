using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal bool ResolveDetachedPreviewBarrier(BattleState state, BattleUnitState actor, BattleUnitState target,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects) =>
        _runtime?._layered_barrier_service?.ResolveDetachedPreviewBarrier(state, actor, target, skill, effects) == true;
    internal BattleAmbushCommandPlan CaptureAmbushPlan(BattleState state, BattleUnitState actor, IReadOnlyDictionary<Godot.StringName, bool> unseenByFaction, bool ownNormalAction)
    {
        var winners = new Dictionary<Godot.StringName, BattleAmbushCandidate>();
        if (actor == null || !ownNormalAction) return new(unseenByFaction, false, Array.Empty<BattleAmbushCandidate>());
        var facts = EquipmentAbilityFactContext.FromBattleState(state);
        foreach (var active in CollectActiveBindings(actor))
        foreach (var reaction in active.Binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
        {
            if (reaction.Trigger != EquipmentAbilityTriggerKind.OnDamageRoll || reaction.Timing != EquipmentAbilityTimingKind.BeforeDamage
                || !_conditionEvaluator.ConditionGroupPasses(reaction.ConditionGroup, actor, actor, facts, active)) continue;
            foreach (var action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
            {
                if (action.PayloadDefinition is not AddDamageDiceActionPayloadDefinition payload || payload.Ambush == null
                    || !_conditionEvaluator.ConditionGroupPasses(action.ConditionGroup, actor, actor, facts, active)) continue;
                var term = payload.Dice?.Terms.FirstOrDefault();
                if (term == null) continue;
                var candidate = new BattleAmbushCandidate(ChargeSourceKey(active), active.Binding.BindingId, reaction.ReactionId, action.ActionId,
                    payload.ReplacementGroupId, payload.ReplacementPriority,
                    payload.Ambush.ResolveDiceCount(actor.CharacterLevel, term.DiceCount), term.DiceSides,
                    Math.Max(payload.Dice.FlatBonus, 0) + Math.Max(new BattleUnitReadView(actor).GetAttributeValue("agility_modifier", 0), 0) * payload.Ambush.AgilityModifierMultiplier,
                    payload.DamageType, payload.DamageTags, payload.MitigationBypassDamageTags, payload.MitigationBypassTiers, payload.Ambush);
                if (!winners.TryGetValue(candidate.GroupId, out var old) || candidate.Priority > old.Priority
                    || (candidate.Priority == old.Priority && string.CompareOrdinal(candidate.BindingId.ToString() + candidate.ActionId, old.BindingId.ToString() + old.ActionId) < 0))
                    winners[candidate.GroupId] = candidate;
            }
        }
        return new(unseenByFaction, ownNormalAction, winners.Values.ToArray(), actor.AmbushUsage.AcceptedActionSerial,
            actor.AmbushUsage.CaptureConsumedGroups());
    }

    internal bool IsAmbushSourceActive(BattleState state, BattleUnitState actor, BattleAmbushCompletionRequest request)
    {
        if (actor?.IsAlive() != true || request == null) return false;
        var facts = EquipmentAbilityFactContext.FromBattleState(state);
        foreach (var active in CollectActiveBindings(actor))
        {
            if (ChargeSourceKey(active) != request.SourceKey || active.Binding.BindingId != request.BindingId) continue;
            foreach (var reaction in active.Binding.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
            {
                if (reaction.ReactionId != request.ReactionId
                    || !_conditionEvaluator.ConditionGroupPasses(reaction.ConditionGroup, actor, actor, facts, active)) continue;
                foreach (var action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
                    if (action.ActionId == request.ActionId && action.PayloadDefinition is AddDamageDiceActionPayloadDefinition payload
                        && payload.Ambush?.CompletionEffectGroupId == request.EffectGroupId
                        && payload.Ambush.CompletionInvisibilityDurationTu == request.DurationTu
                        && _conditionEvaluator.ConditionGroupPasses(action.ConditionGroup, actor, actor, facts, active)) return true;
            }
        }
        return false;
    }
}
