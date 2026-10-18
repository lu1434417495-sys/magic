using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateStealthProfiles(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in binding.stealth_profiles)
        {
            bool valid = p != null && !string.IsNullOrWhiteSpace(p.profile_id) && ids.Add(p.profile_id)
                && EquipmentStealthOperationKinds.TryParse(p.operation, out var operation)
                && p.duration_tu >= 0 && p.radius >= 0 && p.perception_penalty >= 0
                && p.ap_cost_override >= -1 && p.rear_attack_bonus >= 0
                && p.target_hp_percent_exclusive >= 0 && p.target_hp_percent_exclusive <= 100
                && (!p.once_per_accepted_action || !string.IsNullOrWhiteSpace(p.usage_group_id))
                && (operation == EquipmentStealthOperationKind.None || p.skill_id != "")
                && (operation is EquipmentStealthOperationKind.None or EquipmentStealthOperationKind.Search || p.duration_tu > 0
                    || (operation == EquipmentStealthOperationKind.SuppressSound && p.ends_after_next_action))
                && (!p.block_while_effect_active || p.effect_group_id != "")
                && (!p.ordinary_execution || (p.skill_id != "" && p.require_unaware_target && p.target_hp_percent_exclusive > 0))
                && (!p.ends_after_next_action || operation == EquipmentStealthOperationKind.SuppressSound)
                && (!p.require_observed_landing || p.skill_id != "")
                && (p.ap_cost_override < 0 || p.skill_id != "");
            if (p != null)
                valid &= (p.skill_id == "" || context.KnownSkillDefinitions.ContainsKey(p.skill_id))
                    && (p.required_status_id == "" || context.KnownStatusIds.Contains(p.required_status_id));
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_STEALTH_PROFILE_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".stealth_profiles",
                    "Stealth profiles require unique identifiers, a supported operation, consistent skill/usage and nonnegative limits.");
        }
    }
}
