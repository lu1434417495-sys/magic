using System;
using System.Collections.Generic;
using Godot;

internal static class BattleEquipmentChargeRangeRules
{
    internal static int ResolveBonus(
        BattleUnitState unit,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    )
    {
        if (unit == null || bindings == null || bindings.Count == 0)
            return 0;
        int bonus = 0;
        BattleEquipmentAbilitySourceListReadView sources =
            unit.GetEquipmentAbilitySourcesReadViewTyped();
        if (sources.IsPresent)
        {
            foreach (BattleEquipmentAbilitySourceReadView source in sources)
            {
                if (source?.AbilityIds == null)
                    continue;
                foreach (StringName abilityId in source.AbilityIds)
                {
                    if (bindings.TryGetValue(abilityId, out EquipmentAbilityBindingDefinition binding)
                        && binding?.ActivationStatusId == "")
                        bonus = Math.Max(bonus, Math.Max(binding.ChargeRangeBonus, 0));
                }
            }
        }
        foreach (EquipmentAbilityBindingDefinition binding in bindings.Values)
        {
            if (binding?.ActivationStatusId != ""
                && unit.HasStatusEffect(binding.ActivationStatusId))
                bonus = Math.Max(bonus, Math.Max(binding.ChargeRangeBonus, 0));
        }
        return bonus;
    }
}
