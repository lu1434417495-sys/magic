using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleTemporarySkillRules
{
    internal static bool TryGetPreparation(EquipmentAbilityBindingDefinition binding, StringName grantedActionId,
        out EquipmentTemporarySkillProfileDefinition profile, out EquipmentTemporarySkillActionDefinition action)
    {
        foreach (var candidate in binding?.GetProfiles<EquipmentTemporarySkillProfileDefinition>() ?? Array.Empty<EquipmentTemporarySkillProfileDefinition>())
            foreach (var option in candidate.Actions)
                if (option.GrantedActionId == grantedActionId) { profile = candidate; action = option; return true; }
        profile = null; action = null; return false;
    }

    internal static bool CanPrepare(BattleUnitState unit, BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding, EquipmentGrantedActionDefinition grant, int now, out StringName reason,
        BattleState state = null, int worldStep = 0)
    {
        reason = "";
        if (!TryGetPreparation(binding, grant.GrantedActionId, out var profile, out var action)) return true;
        if (unit?.IsAlive() != true) { reason = "temporary_skill_source_dead"; return false; }
        if (source == null || !SourceIsPresent(unit, binding.BindingId, source.SourceEquipmentInstanceId, source.EffectiveInstanceKey))
        { reason = "temporary_skill_source_lost"; return false; }
        if (unit.TemporarySkills.Grants.Any(g => g.RemainingUses > 0 && g.ExpiresAtTu > now
            && SourceIsPresent(unit, g.SourceBindingId, g.SourceEquipmentInstanceId, g.SourceEffectiveInstanceKey)
            && (g.RequiredTraitId == "" || unit.HasEffectiveTrait(g.RequiredTraitId))))
        { reason = "temporary_skill_grant_already_active"; return false; }
        bool full = state?.GetTemporarySkillMode(unit, profile) == BattleTemporarySkillMode.FullSetBattle;
        if (full && !unit.HasEffectiveTrait(profile.ModeRequiredTraitId))
        { reason = "temporary_skill_source_lost"; return false; }
        if (action.Kind == EquipmentTemporarySkillActionKind.Review
            || action.Kind == EquipmentTemporarySkillActionKind.Study && !full)
        { reason = "temporary_skill_requires_full_set_mode"; return false; }
        if (!full && state?.IsTemporarySkillInstanceOccupied(source.SourceEquipmentInstanceId) == true)
        { reason = "temporary_skill_instance_occupied"; return false; }
        if (action.Kind == EquipmentTemporarySkillActionKind.Copy && unit.TemporarySkills.FindObservation(action.SkillId) == null)
        { reason = "temporary_skill_not_observed"; return false; }
        bool available = full
            ? state.GetEquipmentPeriodUses(BattleEquipmentUsageOwnerKey.GearSetBattle(unit.unit_id, profile.ModeGearSetId), profile.ModeUsageId) < profile.ModeMaxPages
            : EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(unit, source.SourceEquipmentInstanceId,
                EquipmentAbilityUsageRuntime.ResolveGrantedUsageAbilityId(grant), EquipmentAbilityUsagePeriodKind.PerWorldDay,
                grant.MaxUsesPerPeriod, worldStep);
        if (!available) { reason = "temporary_skill_allowance_exhausted"; return false; }
        return true;
    }

    internal static bool TryPrepare(BattleUnitState unit, BattleAvailableSkillEntry entry,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings, int now, out BattleTemporarySkillGrant grant,
        BattleState state = null, int worldStep = 0, bool commitAllowance = false)
    {
        grant = null;
        if (unit == null || entry == null || bindings == null || !bindings.TryGetValue(entry.EquipmentBindingId, out var binding)
            || !TryGetPreparation(binding, entry.EquipmentGrantedActionId, out var profile, out var action)) return false;
        var source = unit.GetEquipmentAbilitySourcesReadViewTyped().FirstOrDefault(s =>
            s.SourceEquipmentInstanceId == entry.EntryRef.SourceEquipmentInstanceId
            && s.EffectiveInstanceKey == entry.EntryRef.SourceEquipmentEffectiveInstanceKey && s.AbilityIds.Contains(binding.BindingId));
        var configuredGrant = binding.GrantedActions.FirstOrDefault(g => g.GrantedActionId == entry.EquipmentGrantedActionId);
        if (source == null || configuredGrant == null || !CanPrepare(unit, source, binding, configuredGrant, now, out _, state, worldStep)) return false;
        bool full = state?.GetTemporarySkillMode(unit, profile) == BattleTemporarySkillMode.FullSetBattle;
        int level = full && action.UpgradeRequiredTraitId != "" ? action.UpgradedLevel : action.Level;
        if (action.Kind == EquipmentTemporarySkillActionKind.Copy)
            level = Math.Min(level, unit.TemporarySkills.FindObservation(action.SkillId).Level);
        var candidate = new BattleTemporarySkillGrant
        {
            SkillId = action.SkillId, SkillLevel = level, Kind = action.Kind, RemainingUses = 1,
            ExpiresAtTu = checked(now + action.DurationTu),
            SourceBindingId = binding.BindingId, SourceEquipmentInstanceId = source.SourceEquipmentInstanceId,
            SourceEffectiveInstanceKey = source.EffectiveInstanceKey,
            RequiredTraitId = full ? profile.ModeRequiredTraitId : new StringName(""),
        };
        if (commitAllowance)
        {
            bool committed = full
                ? state.TryCommitEquipmentPeriodUse(BattleEquipmentUsageOwnerKey.GearSetBattle(unit.unit_id, profile.ModeGearSetId),
                    profile.ModeUsageId, profile.ModeMaxPages, now, 0)
                : EquipmentAbilityUsageRuntime.TryCommitPeriodUse(unit, source.SourceEquipmentInstanceId,
                    EquipmentAbilityUsageRuntime.ResolveGrantedUsageAbilityId(configuredGrant), EquipmentAbilityUsagePeriodKind.PerWorldDay,
                    configuredGrant.MaxUsesPerPeriod, worldStep);
            if (!committed) return false;
        }
        grant = unit.TemporarySkills.Add(candidate);
        return true;
    }

    internal static bool CanUseGrant(BattleUnitState unit, BattleTemporarySkillGrant grant,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings, int now, out StringName reason)
    {
        reason = "";
        if (unit?.IsAlive() != true || grant == null) reason = "temporary_skill_source_dead";
        else if (grant.RemainingUses != 1) reason = "temporary_skill_exhausted";
        else if (now >= grant.ExpiresAtTu) reason = "temporary_skill_expired";
        else if (!SourceIsPresent(unit, grant.SourceBindingId, grant.SourceEquipmentInstanceId, grant.SourceEffectiveInstanceKey)
            || grant.RequiredTraitId != "" && !unit.HasEffectiveTrait(grant.RequiredTraitId)) reason = "temporary_skill_source_lost";
        else if (bindings == null || !bindings.TryGetValue(grant.SourceBindingId, out var binding)
            || !binding.GetProfiles<EquipmentTemporarySkillProfileDefinition>().Any(p => p.AllowedSkillIds.Contains(grant.SkillId)
                && p.Actions.Any(a => MatchesGrantContract(p, a, grant, now)))) reason = "temporary_skill_catalog_invalid";
        return reason == "";
    }

    private static bool MatchesGrantContract(EquipmentTemporarySkillProfileDefinition profile,
        EquipmentTemporarySkillActionDefinition action, BattleTemporarySkillGrant grant, int now)
    {
        if (action.Kind != grant.Kind || action.SkillId != grant.SkillId || action.Kind == EquipmentTemporarySkillActionKind.Review) return false;
        bool full = grant.RequiredTraitId != "";
        if (full && grant.RequiredTraitId != profile.ModeRequiredTraitId) return false;
        if (!full && action.Kind == EquipmentTemporarySkillActionKind.Study) return false;
        int level = full && action.UpgradeRequiredTraitId != "" ? action.UpgradedLevel : action.Level;
        return grant.SkillLevel >= 0 && (action.Kind == EquipmentTemporarySkillActionKind.Copy ? grant.SkillLevel <= level : grant.SkillLevel == level)
            && grant.RemainingUses == 1 && (long)grant.ExpiresAtTu - now <= action.DurationTu;
    }

    internal static bool SourceIsPresent(BattleUnitState unit, StringName bindingId, StringName instanceId, StringName effectiveKey)
    {
        foreach (var source in unit.GetEquipmentAbilitySourcesReadViewTyped())
            if (source.SourceEquipmentInstanceId == instanceId && source.EffectiveInstanceKey == effectiveKey && source.AbilityIds.Contains(bindingId)) return true;
        return false;
    }

    internal static IEnumerable<EquipmentTemporarySkillProfileDefinition> GetProfiles(BattleUnitState unit,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        if (unit == null || bindings == null) yield break;
        foreach (var source in unit.GetEquipmentAbilitySourcesReadViewTyped())
            foreach (var id in source.AbilityIds)
                if (bindings.TryGetValue(id, out var binding)
                    && binding.RequiredEffectiveTraitIds.All(unit.HasEffectiveTrait)
                    && !binding.ExcludedEffectiveTraitIds.Any(unit.HasEffectiveTrait))
                    foreach (var profile in binding.GetProfiles<EquipmentTemporarySkillProfileDefinition>()) yield return profile;
    }

    internal static void Reconcile(BattleUnitState unit, IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings, int now)
    {
        if (unit == null) return;
        if (!unit.IsAlive()) { unit.TemporarySkills.Clear(); return; }
        int capacity = GetProfiles(unit, bindings).Select(p => p.ObservationCapacity).DefaultIfEmpty(0).Max();
        unit.TemporarySkills.TrimObservations(capacity);
        unit.TemporarySkills.RemoveInvalid(g => CanUseGrant(unit, g, bindings, now, out _));
    }
}
