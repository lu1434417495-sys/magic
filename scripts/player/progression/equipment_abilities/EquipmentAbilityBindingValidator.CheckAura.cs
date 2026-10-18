using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateCheckAuras(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var aura in binding.check_auras ?? Array.Empty<EquipmentCheckAuraImportModel>())
        {
            string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".check_auras";
            if (aura == null || string.IsNullOrWhiteSpace(aura.aura_id)
                || !ids.Add(aura.aura_id) || string.IsNullOrWhiteSpace(aura.replacement_group_id)
                || aura.radius < 0 || aura.radius > 100
                || aura.attack_bonus < 0 || aura.attack_bonus > 100
                || aura.save_bonus < 0 || aura.save_bonus > 100
                || aura.attack_bonus + aura.save_bonus == 0
                || (aura.self_only && aura.radius != 0)
                || HasInvalidTags(aura.attack_target_creature_tags)
                || HasInvalidTags(aura.save_tags)
                || (aura.attack_bonus == 0 && aura.attack_target_creature_tags.Count != 0)
                || (aura.save_bonus == 0 && aura.save_tags.Count != 0))
            {
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_CHECK_AURA_INVALID", path,
                    "check aura requires a unique id, replacement group, bounded radius and bonuses, and nonempty distinct condition tags");
                continue;
            }
            if (aura.required_status_id != "")
                ValidateStatusReference(aura.required_status_id, context, path + ".required_status_id", errors);
        }
    }

    private static bool HasInvalidTags(IReadOnlyList<string> values)
    {
        if (values == null) return true;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string value in values)
            if (string.IsNullOrWhiteSpace(value) || !seen.Add(value)) return true;
        return false;
    }
}
