using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Conditional, read-only projection of simple source-status aura activations. Numeric
// damage probes and AI both use the canonical resolver, including existing protection.
internal static class BattleEquipmentAuraActivationPreviewRules
{
    internal static BattleEquipmentAuraActivationPreview Build(
        BattleState state,
        BattleDamageResolver resolver,
        BattleEquipmentAbilityRuntimeService service,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex,
        BattleUnitState source, BattleCommand command, BattleAvailableSkillEntry entry)
    {
        if (state == null || resolver == null || service == null || bindingIndex == null
            || source?.IsAlive() != true || entry?.EquipmentBindingId == ""
            || entry?.EntryRef.SourceKind != BattleSkillEntrySourceKind.EquipmentSkill) return null;
        var active = service.CollectActiveBindings(source).FirstOrDefault(value =>
            value.Binding.BindingId == entry.EquipmentBindingId
            && value.Source.SourceEquipmentInstanceId == entry.EntryRef.SourceEquipmentInstanceId);
        if (active.Binding == null) return null;
        var payloads = new List<ApplyStatusActionPayloadDefinition>();
        foreach (var reaction in active.Binding.Reactions)
        {
            if (reaction.Trigger != EquipmentAbilityTriggerKind.OnGrantedSkillUsed
                || reaction.ConditionGroup != null || reaction.RollGate != null || reaction.OutcomeTable != null) continue;
            foreach (var action in reaction.Actions)
                if (action.ConditionGroup == null && action.RollGate == null
                    && action.PayloadDefinition is ApplyStatusActionPayloadDefinition payload
                    && payload.TargetSelector == "source" && payload.DurationTu > 0
                    && payload.CountsAsDebuffOverride && !payload.CountsAsDebuff)
                    payloads.Add(payload);
        }
        if (payloads.Count == 0) return null;
        var statusIds = new HashSet<StringName>(payloads.Select(p => p.StatusId));
        var bindings = bindingIndex.Values.Where(binding =>
            binding.BindingId == active.Binding.BindingId || statusIds.Contains(binding.ActivationStatusId)).ToArray();
        if (!bindings.Any(binding => binding.GetProfiles<EquipmentCheckAuraDefinition>().Count > 0 || binding.GetProfiles<EquipmentMitigationAuraDefinition>().Count > 0)) return null;
        var detached = BattleDetachedPreviewState.Create(state, source);
        var after = detached.GetUnit(source.unit_id);
        int now = detached.State.timeline.current_tu;
        foreach (var payload in payloads)
        {
            after.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = payload.StatusId, stacks = Math.Max(payload.StackDelta, 1), duration = payload.DurationTu,
                source_provenance_unit_id = source.unit_id,
                source_provenance_binding_id = active.Binding.BindingId,
                source_provenance_effective_key = active.Source.EffectiveInstanceKey,
                source_provenance_source_kind = BattleEquipmentAbilitySourceState.ToStringName(active.Source.SourceKind),
            });
            after.EquipmentTemporalState.BoundStatuses["preview:" + payload.StatusId] = new(
                active.Binding.BindingId, payload.StatusId, "", active.Source.EffectiveInstanceKey.ToString(),
                active.Source.SourceKind, now + payload.DurationTu);
        }
        var tags = new HashSet<StringName> { "fire" };
        var saveTags = new HashSet<StringName>();
        foreach (var binding in bindings)
        {
            foreach (var aura in binding.GetProfiles<EquipmentCheckAuraDefinition>())
            {
                foreach (var tag in aura.DamageTags) tags.Add(tag);
                foreach (var tag in aura.SaveTags) saveTags.Add(tag);
            }
            foreach (var aura in binding.GetProfiles<EquipmentMitigationAuraDefinition>()) tags.Add(aura.DamageTag);
        }
        var benefits = new List<BattleEquipmentAuraBenefitPreview>();
        foreach (var target in state.GetUnitsTyped())
        {
            if (target?.IsAlive() != true || !BattleTargetTeamRules.IsUnitValidForFilter(source, target, "ally")) continue;
            var targetAfter = detached.GetUnit(target.unit_id);
            foreach (var tag in tags.OrderBy(t => t.ToString(), StringComparer.Ordinal))
            {
                int previousReduction = Reduction(service, state, source, target, tag);
                int activatedReduction = Reduction(service, detached.State, after, targetAfter, tag);
                int previousDamage = DamageProbe(resolver, state, source, target, tag, 100);
                int activatedDamage = DamageProbe(resolver, detached.State, after, targetAfter, tag, 100);
                if (activatedReduction > previousReduction || activatedDamage < previousDamage)
                    benefits.Add(new(target.unit_id, tag, previousReduction, activatedReduction,
                        previousDamage, activatedDamage, "", 0, 0));
            }
            foreach (var tag in saveTags.OrderBy(t => t.ToString(), StringComparer.Ordinal))
            {
                int previous = SaveBonus(service, state, source, target, tag);
                int activated = SaveBonus(service, detached.State, after, targetAfter, tag);
                if (activated > previous) benefits.Add(new(target.unit_id, "", 0, 0, 0, 0, tag, previous, activated));
            }
        }
        return new() { SourceAfter = after, DurationTu = payloads.Max(p => p.DurationTu), Benefits = benefits.AsReadOnly() };
    }

    private static int Reduction(BattleEquipmentAbilityRuntimeService service, BattleState state,
        BattleUnitState source, BattleUnitState target, StringName tag) =>
        service.DamageQuery.CollectDamageReductions(new() { BattleState = state, SourceUnit = source,
            TargetUnit = target, DamageTag = tag, IsPreview = true, DamageOriginKind = BattleDamageOriginKind.MainDirectEffect }).Sum(r => r.Amount);

    private static int SaveBonus(BattleEquipmentAbilityRuntimeService service, BattleState state,
        BattleUnitState source, BattleUnitState target, StringName tag) =>
        BattleEquipmentCheckAuraRules.CollectSaveBonus(new() { BattleState = state, SourceUnit = source,
            TargetUnit = target, SaveTag = tag }, service.SaveModifierQuery);

    internal static int DamageProbe(BattleDamageResolver resolver, BattleState state, BattleUnitState source,
        BattleUnitState target, StringName tag, int amount) => resolver.PreviewDamageEffectTyped(source, target,
            BattleRuntimeEffectDefinitions.Damage(tag, 0, 0, 0, power: amount),
            DamageResolutionContext.ForSkill("equipment_aura_projection").WithBattleState(state)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithDetachedPreviewMode()).IncomingBudgetDamage;
}
