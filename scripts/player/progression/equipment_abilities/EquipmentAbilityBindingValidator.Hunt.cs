using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateHuntProfiles(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".hunt_profiles";
        if (binding.hunt_profiles == null)
        {
            EquipmentAbilityContentRegistry.AddError(errors, "EQA_HUNT_MISSING", path, "hunt_profiles must be a non-null list");
            return;
        }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in binding.hunt_profiles)
            if (p == null || string.IsNullOrWhiteSpace(p.profile_id) || !ids.Add(p.profile_id)
                || string.IsNullOrWhiteSpace(p.logical_group_id) || string.IsNullOrWhiteSpace(p.mark_binding_id)
                || string.IsNullOrWhiteSpace(p.mark_state_key) || p.mark_duration_tu < 0
                || p.designate_range <= 0 || p.aura_radius < 0
                || p.retarget_policy is not ("next_normal_action" or "preserve_mark_expiry")
                || (p.retarget_policy == "next_normal_action" && p.retarget_token_duration_tu != 0)
                || (p.retarget_policy == "preserve_mark_expiry" && (!p.grant_retarget_token
                    || p.retarget_token_duration_tu <= 0))
                || p.progress_capacity < 0 || p.progress_capacity > 100 || p.required_progress < 0
                || p.weapon_progress_gain < 0 || p.control_progress_gain < 0
                || p.progress_capacity == 0 && (p.weapon_progress_gain != 0 || p.control_progress_gain != 0 || p.control_progress_status_id != "")
                || p.progress_capacity > 0 && (p.weapon_progress_gain <= 0 || p.weapon_progress_gain > p.progress_capacity
                    || p.control_progress_gain <= 0 || p.control_progress_gain > p.progress_capacity || string.IsNullOrWhiteSpace(p.control_progress_status_id))
                || p.capture_battle_limit < 0 || p.capture_complete_cost < 0 || p.capture_quick_cost < 0
                || p.capture_attack_bonus < 0 || p.capture_quick_max_hp_percent < 0 || p.capture_quick_max_hp_percent > 100
                || p.capture_complete_dice_count < 0 || p.capture_complete_dice_count_level_11 < 0 || p.capture_complete_dice_count_level_17 < 0
                || p.capture_quick_dice_count < 0 || p.capture_quick_dice_count_level_11 < 0 || p.capture_quick_dice_count_level_17 < 0
                || p.capture_battle_limit > 0 && (!p.capture_first_weapon_stage_only || p.capture_complete_cost <= 0
                    || p.capture_quick_cost <= 0 || p.capture_quick_cost >= p.capture_complete_cost
                    || p.capture_quick_max_hp_percent <= 0 || p.capture_complete_dice_count <= 0
                    || p.capture_complete_dice_count_level_11 < p.capture_complete_dice_count
                    || p.capture_complete_dice_count_level_17 < p.capture_complete_dice_count_level_11
                    || p.capture_quick_dice_count <= 0 || p.capture_quick_dice_count_level_11 < p.capture_quick_dice_count
                    || p.capture_quick_dice_count_level_17 < p.capture_quick_dice_count_level_11
                    || p.bonus_replacement_group == "" || DamageTagContentRules.ToDamageTagKind(p.bonus_damage_type) == DamageTagKind.Unknown)
                || p.capture_battle_limit == 0 && (p.capture_complete_cost != 0 || p.capture_quick_cost != 0
                    || p.capture_complete_dice_count != 0 || p.capture_complete_dice_count_level_11 != 0 || p.capture_complete_dice_count_level_17 != 0
                    || p.capture_quick_dice_count != 0 || p.capture_quick_dice_count_level_11 != 0 || p.capture_quick_dice_count_level_17 != 0
                    || p.capture_first_weapon_stage_only || p.retarget_requires_capture || p.retarget_expires_after_next_normal_action)
                || p.retarget_requires_capture && !p.grant_retarget_token
                || p.retarget_expires_after_next_normal_action && (!p.grant_retarget_token || p.retarget_policy != "preserve_mark_expiry")
                || p.lowest_visible_hp_attack_bonus < 0 || p.allied_prey_attack_bonus < 0
                || p.allied_prey_kill_heal_dice_count < 0 || p.allied_prey_kill_heal_dice_sides < 2
                || p.attack_bonus < 0 || p.specialized_attack_bonus < 0 || p.bonus_dice_count < 0
                || p.dice_count_level_11 < 0 || p.dice_count_level_17 < 0 || p.bonus_dice_sides < 2
                || p.specialized_bonus_dice_count < 0 || p.conditional_armor_class_bonus < 0
                || p.periodic_healing_multiplier_percent is < 0 or > 100
                || p.specialized_periodic_healing_multiplier_percent is < 0 or > 100
                || p.wound_duration_tu <= 0 || (p.designate_skill_id != "" && p.mark_duration_tu <= 0)
                || (p.bonus_dice_count > 0 && (p.bonus_replacement_group == ""
                    || DamageTagContentRules.ToDamageTagKind(p.bonus_damage_type) == DamageTagKind.Unknown)))
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_HUNT_INVALID", path,
                    "hunt profiles require unique ids, logical mark owner, nonnegative bonuses, valid dice/damage, positive duration and percentages 0..100");
    }
}
