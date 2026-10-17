using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentIncomingDamageConversionDefinition> ProjectIncomingDamageConversions(
        IReadOnlyList<EquipmentIncomingDamageConversionImportModel> values)
    {
        var result = new List<EquipmentIncomingDamageConversionDefinition>();
        foreach (EquipmentIncomingDamageConversionImportModel value in values ?? Array.Empty<EquipmentIncomingDamageConversionImportModel>())
        {
            EquipmentAbilityUsagePeriodKinds.TryParse(value.usage_period_kind, out EquipmentAbilityUsagePeriodKind period);
            result.Add(new EquipmentIncomingDamageConversionDefinition
            {
                ConversionId = value.conversion_id,
                FromDamageTag = value.from_damage_tag,
                ToDamageTag = value.to_damage_tag,
                ConvertedPercentBasisPoints = value.converted_percent_basis_points,
                Priority = value.priority,
                MainDirectOnly = value.main_direct_only,
                ChanceBasisPoints = value.chance_basis_points,
                UsagePeriodKind = period,
                MaxUsesPerPeriod = value.max_uses_per_period,
                UsageKey = value.usage_key,
            });
        }
        return result.AsReadOnly();
    }
}
