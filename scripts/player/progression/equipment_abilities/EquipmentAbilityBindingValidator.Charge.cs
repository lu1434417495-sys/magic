using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateChargeProfiles(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        void Error(string field) => EquipmentAbilityContentRegistry.AddError(errors,
            "EQA_CHARGE_PROFILE_INVALID", EquipmentAbilityContentRegistry.BindingPath(binding) + "." + field,
            "Profile requires a unique id, supported tags and consistent positive limits/dice.");
        bool Tag(string tag) => DamageTagContentRules.ToDamageTagKind(tag) != DamageTagKind.Unknown;
        bool Dice(int count, int sides) => count > 0 && sides > 1;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in binding.charge_profiles)
        {
            if (p == null || p.profile_id == "" || !ids.Add(p.profile_id) || p.pool_id == ""
                || p.capacity <= 0 || p.initial_tokens < 0 || p.initial_tokens > p.capacity
                || p.move_min_distance < 0 || p.move_cooldown_tu < 0
                || (p.move_min_distance > 0 && p.move_cooldown_tu == 0)
                || p.absorb_chance_basis_points < 0 || p.absorb_chance_basis_points > 10000
                || ((p.gain_on_hp_damage || p.absorb_chance_basis_points > 0) && !Tag(p.incoming_damage_tag))
                || (p.allows_discharge && (!Dice(p.discharge_dice_count, p.discharge_dice_sides) || !Tag(p.discharge_damage_tag))))
                Error("charge_profiles");
        }
        ids.Clear();
        foreach (var p in binding.melee_bursts)
            if (p == null || p.modifier_id == "" || !ids.Add(p.modifier_id) || !Tag(p.damage_tag)
                || !Dice(p.dice_count, p.dice_sides) || p.usage_key == "" || p.max_uses <= 0
                || !EquipmentAbilityUsagePeriodKinds.TryParse(p.usage_period, out var period)
                || period == EquipmentAbilityUsagePeriodKind.None) Error("melee_bursts");
        ids.Clear();
        foreach (var p in binding.damage_resonances)
            if (p == null || p.modifier_id == "" || !ids.Add(p.modifier_id) || !Tag(p.damage_tag)
                || !Tag(p.parent_damage_tag) || !Dice(p.dice_count,p.dice_sides)
                || p.environment_tag == "") Error("damage_resonances");
        ids.Clear();
        foreach (var p in binding.temporal_profiles)
            if (p == null || p.profile_id == "" || !ids.Add(p.profile_id) || p.initial_action_progress < 0
                || p.prepared_move_bonus < 0 || p.movement_capacity_bonus < 0
                || (p.refill_on_skill_id != "" && p.refill_charge_pool_id == "")
                || (p.prepared_move_skill_id != "" && p.prepared_move_bonus <= 0)
                || (p.damage_aura_radius > 0 && (!Dice(p.damage_aura_dice_count,p.damage_aura_dice_sides)
                    || !Tag(p.damage_aura_tag) || p.damage_aura_interval_tu <= 0))) Error("temporal_profiles");
        ids.Clear();
        foreach (var p in binding.exploration_modifiers)
            if (p == null || p.modifier_id == "" || !ids.Add(p.modifier_id)
                || (p.kind != "ability_check_bonus" && p.kind != "weather_forecast")
                || (p.required_target_creature_tag != "" && string.IsNullOrWhiteSpace(p.required_target_creature_tag))
                || (p.kind == "weather_forecast" && (p.check_kind != "" || p.bonus != 0 || p.environment_tag != "" || p.replacement_group_id != "" || p.required_target_creature_tag != ""))
                || (p.kind == "ability_check_bonus" && p.bonus == 0)
                || (p.kind == "ability_check_bonus" && p.check_kind is not ("strength" or "athletics" or "perception" or "arcana" or "nature" or "intimidation" or "persuasion" or "religion" or "stealth" or "sleight_of_hand" or "survival" or "medicine" or "insight" or "deception" or "performance"))
                || (p.replacement_group_id != "" && string.IsNullOrWhiteSpace(p.replacement_group_id))) Error("exploration_modifiers");
        ids.Clear();
        foreach (var p in binding.save_modifiers)
        {
            bool valid = p != null && p.modifier_id != "" && ids.Add(p.modifier_id)
                && p.source_team_filter is "enemy" or "ally" or "any"
                && p.grant_advantage != p.reroll_on_failure
                && p.priority >= 0
                && EquipmentAbilityUsagePeriodKinds.TryParse(p.usage_period,out var period)
                && ((period == EquipmentAbilityUsagePeriodKind.None && p.max_uses == 0) || p.max_uses > 0)
                && (!p.reroll_on_failure || period != EquipmentAbilityUsagePeriodKind.None);
            if (p != null)
            {
                valid &= p.required_damage_tags != null && p.required_save_tags != null;
                if (p.required_damage_tags != null)
                    foreach (var tag in p.required_damage_tags) valid &= Tag(tag);
                if (p.required_save_tags != null)
                {
                    var saveTags = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var tag in p.required_save_tags)
                        valid &= !string.IsNullOrWhiteSpace(tag)
                            && saveTags.Add(tag)
                            && BattleSaveContentRules.IsValidSaveTag(tag);
                }
            }
            if (!valid) Error("save_modifiers");
        }
    }
}
