using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateImmunityRecoveries(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var profile in binding.immunity_recoveries ?? Array.Empty<EquipmentImmunityRecoveryImportModel>())
        {
            string path = $"{EquipmentAbilityContentRegistry.BindingPath(binding)}.immunity_recoveries";
            if (profile == null || profile.recovery_id == "" || !seen.Add(profile.recovery_id))
            {
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_IMMUNITY_RECOVERY_ID_INVALID", path, "unique recovery_id required");
                continue;
            }
            if (DamageTagContentRules.ToDamageTagKind(profile.damage_tag) == DamageTagKind.Unknown
                || profile.multiplier_percent <= 0 || profile.multiplier_percent > 100
                || profile.immunity_binding_ids == null || profile.immunity_binding_ids.Count == 0
                || !EquipmentHealingCapContentRules.TryParse(profile.cap_kind, out var kind)
                || profile.max_amount < 0 || profile.minimum_cap < 0
                || (kind == EquipmentHealingCapKind.MaximumHpPercent
                    ? profile.max_hp_percent_basis_points <= 0 || profile.max_hp_percent_basis_points > 10000 || profile.max_amount != 0
                    : profile.max_hp_percent_basis_points != 0 || profile.minimum_cap != 0))
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_IMMUNITY_RECOVERY_INVALID", path, "invalid damage type, recovery factor or healing cap");
            if (profile.required_status_id != "")
                ValidateStatusReference(profile.required_status_id, context, path + ".required_status_id", errors);
            // The immunity group is declared on this binding; an unrelated source may
            // never be stripped by this recovery profile.
            foreach (var id in profile.immunity_binding_ids ?? Array.Empty<string>())
                if (id != binding.binding_id)
                    EquipmentAbilityContentRegistry.AddError(errors, "EQA_IMMUNITY_RECOVERY_SOURCE_INVALID", path,
                        "immunity recovery can only remove its own binding's immunity contribution");
        }
    }
}
