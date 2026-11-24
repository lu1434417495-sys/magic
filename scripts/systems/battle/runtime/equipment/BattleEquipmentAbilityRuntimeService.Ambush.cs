using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal bool ResolveDetachedPreviewBarrier(BattleState state, BattleUnitState actor, BattleUnitState target,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects) =>
        _runtime?.GetLayeredBarrierService()?.ResolveDetachedPreviewBarrier(state, actor, target, skill, effects) == true;
    internal BattleAmbushCommandPlan CaptureAmbushPlan(BattleState state, BattleUnitState actor,
        IReadOnlyDictionary<Godot.StringName, bool> unseenByFaction, bool ownNormalAction,
        bool? ordinaryMeleeCommand = null)
    {
        var candidates = new List<BattleAmbushCandidate>();
        if (actor == null || !ownNormalAction) return new(unseenByFaction, false, Array.Empty<BattleAmbushCandidate>());
        var facts = EquipmentAbilityFactContext.FromBattleState(state);
        BattleState fallbackState = state ?? _runtime?.GetState();
        foreach (var active in CollectActiveBindings(actor))
        foreach (var reaction in active.Binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
        {
            if (reaction.Trigger != EquipmentAbilityTriggerKind.OnDamageRoll || reaction.Timing != EquipmentAbilityTimingKind.BeforeDamage
                || !_conditionEvaluator.ConditionGroupPasses(reaction.ConditionGroup, actor, actor, facts, active, fallbackBattleState: fallbackState)) continue;
            foreach (var action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
            {
                if (action.PayloadDefinition is not AddDamageDiceActionPayloadDefinition payload || payload.Ambush == null
                    || !_conditionEvaluator.ConditionGroupPasses(action.ConditionGroup, actor, actor, facts, active, fallbackBattleState: fallbackState)) continue;
                var term = payload.Dice?.Terms.FirstOrDefault();
                if (term == null) continue;
                bool bypass = string.IsNullOrEmpty(payload.Ambush.MitigationBypassRequiredTraitId)
                    || actor.HasEffectiveTrait(payload.Ambush.MitigationBypassRequiredTraitId);
                int completionDc = string.IsNullOrEmpty(payload.Ambush.CompletionStatusId) ? 0
                    : BattleSaveResolver.ResolveSaveDc(actor, BattleRuntimeEffectDefinitions.ScalingSave(0,
                        "caster_spell", payload.Ambush.CompletionSaveDcSourceAbility, payload.Ambush.CompletionSaveDcBonus,
                        payload.Ambush.CompletionSaveAbility, payload.Ambush.CompletionSaveTag));
                var candidate = new BattleAmbushCandidate(ChargeSourceKey(active), active.Binding.BindingId, reaction.ReactionId, action.ActionId,
                    payload.ReplacementGroupId, payload.ReplacementPriority,
                    payload.Ambush.ResolveDiceCount(actor.CharacterLevel, term.DiceCount), term.DiceSides,
                    Math.Max(payload.Dice.FlatBonus, 0) + Math.Max(new BattleUnitReadView(actor).GetAttributeValue("agility_modifier", 0), 0) * payload.Ambush.AgilityModifierMultiplier,
                    payload.DamageType, payload.DamageTags,
                    bypass ? payload.MitigationBypassDamageTags : Array.Empty<Godot.StringName>(),
                    bypass ? payload.MitigationBypassTiers : Array.Empty<Godot.StringName>(), payload.Ambush, completionDc);
                candidates.Add(candidate);
            }
        }
        // Qualification and action budgets belong to each candidate. A lower, unconditional
        // coating remains eligible when an unseen-only higher tier cannot qualify.
        bool isDetachedState = state != null && !ReferenceEquals(state, _runtime?.GetState());
        return new(unseenByFaction, ownNormalAction, candidates.OrderByDescending(c => c.Priority)
            .ThenBy(c => c.BindingId.ToString(), StringComparer.Ordinal)
            .ThenBy(c => c.ActionId.ToString(), StringComparer.Ordinal).ToArray(), actor.AmbushUsage.AcceptedActionSerial,
            actor.AmbushUsage.CaptureConsumedGroups(), ordinaryMeleeCommand
                ?? (isDetachedState
                    ? true
                    : _runtime?.GetAttackActionCoordinator()?.CurrentRootDamageState?.OrdinaryMeleeCommand ?? true));
    }

    internal bool IsAmbushSourceActive(BattleState state, BattleUnitState actor, BattleAmbushCompletionRequest request)
    {
        if (actor?.IsAlive() != true || request == null) return false;
        var facts = EquipmentAbilityFactContext.FromBattleState(state);
        BattleState fallbackState = state ?? _runtime?.GetState();
        foreach (var active in CollectActiveBindings(actor))
        {
            if (ChargeSourceKey(active) != request.SourceKey || active.Binding.BindingId != request.BindingId) continue;
            foreach (var reaction in active.Binding.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
            {
                if (reaction.ReactionId != request.ReactionId
                    || !_conditionEvaluator.ConditionGroupPasses(reaction.ConditionGroup, actor, actor, facts, active, fallbackBattleState: fallbackState)) continue;
                foreach (var action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
                    if (action.ActionId == request.ActionId && action.PayloadDefinition is AddDamageDiceActionPayloadDefinition payload
                        && payload.Ambush?.CompletionEffectGroupId == request.EffectGroupId
                        && payload.Ambush.CompletionInvisibilityDurationTu == request.DurationTu
                        && _conditionEvaluator.ConditionGroupPasses(action.ConditionGroup, actor, actor, facts, active, fallbackBattleState: fallbackState)) return true;
            }
        }
        return false;
    }
}
