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
                || aura.armor_class_bonus < 0 || aura.armor_class_bonus > 100
                || aura.damage_reduction < 0 || aura.damage_reduction > 10000
                || aura.hostile_armor_class_penalty < 0 || aura.hostile_armor_class_penalty > 100
                || aura.hostile_attack_penalty < 0 || aura.hostile_attack_penalty > 100
                || aura.attack_bonus + aura.save_bonus + aura.hostile_armor_class_penalty
                    + aura.hostile_attack_penalty + aura.armor_class_bonus + aura.damage_reduction == 0
                || (aura.self_only && (aura.radius != 0 || aura.exclude_source_unit))
                || (aura.self_only
                    && (aura.hostile_armor_class_penalty != 0 || aura.hostile_attack_penalty != 0))
                || (aura.attack_target_lower_cr && aura.attack_bonus == 0)
                || (aura.hostile_target_lower_cr && aura.hostile_armor_class_penalty == 0)
                || HasInvalidTags(aura.attack_target_creature_tags)
                || HasInvalidTags(aura.hostile_creature_tags)
                || HasInvalidAuraDamageTags(aura.damage_tags)
                || HasInvalidTags(aura.save_tags)
                || (aura.attack_bonus == 0 && aura.attack_target_creature_tags.Count != 0)
                || (aura.damage_reduction == 0 && aura.damage_tags.Count != 0)
                || (aura.hostile_armor_class_penalty == 0 && aura.hostile_attack_penalty == 0
                    && aura.hostile_creature_tags.Count != 0)
                || (aura.save_bonus == 0 && aura.save_tags.Count != 0))
            {
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_CHECK_AURA_INVALID", path,
                    "check aura requires a unique id, replacement group, bounded radius/bonuses/hostile penalties, coherent CR gates, and nonempty distinct condition tags");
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

    private static bool HasInvalidAuraDamageTags(IReadOnlyList<string> values)
    {
        if (HasInvalidTags(values)) return true;
        foreach (string value in values)
            if (DamageTagContentRules.ToDamageTagKind(value) == DamageTagKind.Unknown) return true;
        return false;
    }
}
