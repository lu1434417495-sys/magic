using System;
using System.Collections.Generic;
using Godot;

internal static partial class EquipmentAbilityUsageRuntime
{
    // Cost APIs do not carry the selected entry. Only quote a discount when the
    // skill has exactly one possible entry, so another instance cannot lend it.
    internal static int FirstUseApCost(BattleState state, BattleUnitState unit, SkillDefinition skill, int ordinaryCost,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, ItemDefinition> items, int worldStep)
    {
        if (bindings == null || state == null || unit == null || skill == null || ordinaryCost <= 0)
            return ordinaryCost;
        bool hasDiscount = false;
        foreach (var source in unit.GetEquipmentAbilitySourcesReadViewTyped())
        {
            if (source?.AbilityIds == null) continue;
            foreach (var bindingId in source.AbilityIds)
                if (bindings.TryGetValue(bindingId, out var candidateBinding))
                    foreach (var candidate in candidateBinding.GrantedActions)
                        if (candidate.SkillId == skill.SkillId && candidate.FirstUseApDiscount > 0)
                            hasDiscount = true;
        }
        if (!hasDiscount) return ordinaryCost;
        var service = new BattleSkillAvailabilityService(skills, bindings, items);
        var view = service.BuildView(new BattleSkillAvailabilityQuery
        {
            User = unit, Consumer = BattleSkillAvailabilityConsumer.PreviewExecution,
            IncludeKnownSkills = true, IncludeEquipmentSkills = true, IncludeTemporarySkills = true,
            BattleState = state, WorldStep = worldStep,
        });
        BattleAvailableSkillEntry selected = null;
        foreach (var entry in view.SkillEntries)
        {
            if (entry == null || entry.EntryRef.SkillId != skill.SkillId) continue;
            if (selected != null) return ordinaryCost;
            selected = entry;
        }
        if (selected == null || selected.EntryRef.SourceKind != BattleSkillEntrySourceKind.EquipmentSkill
            || selected.EquipmentUsagePeriodKind != EquipmentAbilityUsagePeriodKind.PerBattle
            || !bindings.TryGetValue(selected.EquipmentBindingId, out var binding)) return ordinaryCost;
        EquipmentGrantedActionDefinition grant = null;
        foreach (var candidate in binding.GrantedActions)
            if (candidate.GrantedActionId == selected.EquipmentGrantedActionId && candidate.SkillId == skill.SkillId)
            { grant = candidate; break; }
        if (grant == null || grant.FirstUseApDiscount <= 0) return ordinaryCost;
        var owner = ResolveOwner(unit, selected);
        var usageId = ResolveGrantedUsageAbilityId(selected);
        return owner.IsValid && usageId != "" && state.GetEquipmentPeriodUses(owner, usageId) == 0
            ? Math.Max(ordinaryCost - grant.FirstUseApDiscount, 0) : ordinaryCost;
    }
}
