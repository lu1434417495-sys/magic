using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateFatalRescueExtensions(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        foreach (var value in binding.fatal_intercepts ?? Array.Empty<EquipmentFatalInterceptImportModel>())
        {
            if (value == null) continue;
            string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".fatal_intercepts[" + value.intercept_id + "]";
            bool hasUpgrade = !string.IsNullOrWhiteSpace(value.upgrade_trait_id);
            if (value.recovery_minimum_hp < 0 || value.upgraded_recovery_minimum_hp < 0
                || value.upgraded_safe_teleport_radius < 0 || value.upgraded_safe_teleport_radius > 20
                || (!hasUpgrade && (value.upgraded_recovery_minimum_hp != 0 || value.upgraded_safe_teleport_radius != 0))
                || (hasUpgrade && !EquipmentAbilityContentRegistry.ContainsValue(context.KnownTraitIds, value.upgrade_trait_id))
                || ((value.recovery_minimum_hp > 0 || hasUpgrade) && value.recovery_kind != "max_hp_percent"))
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_FATAL_RESCUE_INVALID", path,
                    "fatal rescue extensions require max_hp_percent recovery, nonnegative minima and a known upgrade trait");
            if (string.IsNullOrWhiteSpace(value.origin_burst_skill_id)) continue;
            bool valid = context.KnownSkillDefinitions.TryGetValue(value.origin_burst_skill_id, out var skill)
                && skill?.CombatProfile != null && skill.CombatProfile.Windup == null
                && skill.CombatProfile.GetEffectiveCastingTimeTu(1) == 0
                && skill.CombatProfile.TargetModeKind == BattleTargetMode.Ground
                && skill.CombatProfile.EffectDefinitions.Count > 0;
            if (valid)
                foreach (var effect in skill.CombatProfile.EffectDefinitions)
                    if (effect?.EffectKind != BattleEffectKind.Damage) { valid = false; break; }
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_FATAL_BURST_INVALID", path,
                    "origin burst requires a known immediate ground skill containing only damage effects");
        }
    }

    private static void ValidateRescueRelocations(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in binding.rescue_relocations ?? Array.Empty<EquipmentRescueRelocationImportModel>())
        {
            bool valid = value != null && !string.IsNullOrWhiteSpace(value.relocation_id)
                && ids.Add(value.relocation_id) && value.radius > 0 && value.radius <= 20
                && (value.damage_tag == "" || DamageTagContentRules.ToDamageTagKind(value.damage_tag) != DamageTagKind.Unknown)
                && EquipmentAbilityUsagePeriodKinds.TryParse(value.usage_period_kind, out var period)
                && period != EquipmentAbilityUsagePeriodKind.None
                && value.max_uses_per_period > 0 && !string.IsNullOrWhiteSpace(value.usage_key);
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_RESCUE_RELOCATION_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".rescue_relocations",
                    "rescue relocation requires a unique id, a known damage tag, bounded radius and persistent usage contract");
        }
    }
}
