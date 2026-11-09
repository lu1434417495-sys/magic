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
                && (operation is EquipmentStealthOperationKind.None or EquipmentStealthOperationKind.BonusStep || p.skill_id != "")
                && (operation is EquipmentStealthOperationKind.None or EquipmentStealthOperationKind.Search or EquipmentStealthOperationKind.BonusStep || p.duration_tu > 0
                    || (operation == EquipmentStealthOperationKind.SuppressSound && p.ends_after_next_action))
                && (!p.block_while_effect_active || p.effect_group_id != "")
                && (!p.ordinary_execution || (p.skill_id != "" && p.require_unaware_target && p.target_hp_percent_exclusive > 0))
                && (!p.ends_after_next_action || operation == EquipmentStealthOperationKind.SuppressSound)
                && (!p.require_observed_landing || p.skill_id != "")
                && (operation != EquipmentStealthOperationKind.SeeInvisible || p.radius > 0)
                && (p.ap_cost_override < 0 || p.skill_id != "")
                && p.smoke_duration_tu >= 0
                && (operation != EquipmentStealthOperationKind.SmokeHide || (p.smoke_duration_tu > 0 && p.radius >= 0))
                && (p.smoke_duration_tu == 0 || operation == EquipmentStealthOperationKind.SmokeHide)
                && (p.smoke_subgroup_id == "" || p.smoke_group_id != "")
                && (p.ignore_own_smoke_group_id == "" || operation == EquipmentStealthOperationKind.None)
                && (operation == EquipmentStealthOperationKind.BonusStep
                    ? p.bonus_step != null && p.skill_id == "" && p.usage_group_id != ""
                        && p.bonus_step.max_distance > 0 && p.bonus_step.cooldown_tu > 0
                        && p.bonus_step.smoke_radius >= 0 && p.bonus_step.smoke_duration_tu >= 0
                        && (p.bonus_step.smoke_duration_tu == 0 || p.bonus_step.smoke_group_id != "")
                        && (p.bonus_step.smoke_subgroup_id == "" || p.bonus_step.smoke_group_id != "")
                    : p.bonus_step == null);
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
