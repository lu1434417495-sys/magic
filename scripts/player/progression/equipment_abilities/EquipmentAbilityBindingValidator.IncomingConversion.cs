using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateIncomingDamageConversions(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (EquipmentIncomingDamageConversionImportModel value in binding.incoming_damage_conversions ?? Array.Empty<EquipmentIncomingDamageConversionImportModel>())
        {
            bool valid = value != null && !string.IsNullOrWhiteSpace(value.conversion_id)
                && ids.Add(value.conversion_id)
                && DamageTagContentRules.ToDamageTagKind(value.from_damage_tag) != DamageTagKind.Unknown
                && DamageTagContentRules.ToDamageTagKind(value.to_damage_tag) != DamageTagKind.Unknown
                && value.from_damage_tag != value.to_damage_tag
                && value.converted_percent_basis_points > 0 && value.converted_percent_basis_points < 10000
                && value.chance_basis_points > 0 && value.chance_basis_points <= 10000
                && EquipmentAbilityUsagePeriodKinds.TryParse(value.usage_period_kind, out EquipmentAbilityUsagePeriodKind period)
                && ((period == EquipmentAbilityUsagePeriodKind.None && value.max_uses_per_period == 0 && value.usage_key == "")
                    || (period != EquipmentAbilityUsagePeriodKind.None && value.max_uses_per_period > 0 && !string.IsNullOrWhiteSpace(value.usage_key)));
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_INCOMING_CONVERSION_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".incoming_damage_conversions",
                    "conversion requires distinct damage tags, bounded chance/fraction, unique id and consistent usage fields");
        }
    }
}
