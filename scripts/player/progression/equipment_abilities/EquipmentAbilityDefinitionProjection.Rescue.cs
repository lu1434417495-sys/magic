using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentRescueRelocationDefinition> ProjectRescueRelocations(
        IReadOnlyList<EquipmentRescueRelocationImportModel> values)
    {
        var result = new List<EquipmentRescueRelocationDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentRescueRelocationImportModel>())
        {
            EquipmentAbilityUsagePeriodKinds.TryParse(value.usage_period_kind, out var period);
            result.Add(new EquipmentRescueRelocationDefinition
            {
                RelocationId = value.relocation_id, DamageTag = value.damage_tag, Radius = value.radius,
                UsagePeriodKind = period, MaxUsesPerPeriod = value.max_uses_per_period, UsageKey = value.usage_key,
            });
        }
        return result.AsReadOnly();
    }
}
