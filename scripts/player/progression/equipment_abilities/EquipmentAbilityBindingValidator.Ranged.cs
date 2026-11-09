using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateRangedModifiers(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in binding.ranged_modifiers ?? Array.Empty<EquipmentRangedModifierImportModel>())
        {
            bool valid = v != null && !string.IsNullOrWhiteSpace(v.modifier_id) && ids.Add(v.modifier_id)
                && v.attack_roll_bonus >= 0 && v.attack_roll_bonus <= 20
                && v.attack_range_bonus >= 0 && v.attack_range_bonus <= 20
                && v.minimum_height_advantage >= 0 && v.minimum_height_advantage <= 13
                && (v.minimum_height_advantage == 0 || v.attack_roll_bonus > 0)
                && v.mark_damage_flat_bonus >= 0 && v.mark_damage_flat_bonus <= 100
                && v.natural_d20_crit_threshold_reduction >= 0 && v.natural_d20_crit_threshold_reduction <= 4
                && v.main_direct_damage_multiplier_percent >= 100 && v.main_direct_damage_multiplier_percent <= 500
                && ((v.first_hit_bonus_dice == null && v.bonus_damage_tag == "")
                    || (ValidRangedDice(v.first_hit_bonus_dice) && KnownRangedDamageTag(v.bonus_damage_tag)))
                && ((v.mark_bonus_dice == null && v.mark_duration_tu == 0 && v.mark_cooldown_tu == 0 && v.mark_damage_tag == "")
                    || (ValidRangedDice(v.mark_bonus_dice) && KnownRangedDamageTag(v.mark_damage_tag)
                        && v.mark_duration_tu > 0 && v.mark_cooldown_tu >= v.mark_duration_tu))
                && ((v.volley_uses_per_battle == 0 && v.volley_usage_key == "" && v.focus_dice == null
                        && v.enhanced_focus_dice == null && v.scatter_dice == null && v.enhanced_scatter_dice == null
                        && v.scatter_radius == 0 && v.scatter_additional_target_limit == 0)
                    || (v.volley_uses_per_battle > 0 && v.volley_uses_per_battle <= 100 && !string.IsNullOrWhiteSpace(v.volley_usage_key)
                        && KnownRangedDamageTag(v.bonus_damage_tag)
                        && ValidRangedDice(v.focus_dice) && ValidRangedDice(v.enhanced_focus_dice)
                        && ValidRangedDice(v.scatter_dice) && ValidRangedDice(v.enhanced_scatter_dice)
                        && v.scatter_radius > 0 && v.scatter_radius <= 20
                        && v.scatter_additional_target_limit > 0 && v.scatter_additional_target_limit <= 8))
                && ((v.burst_usage_key == "" && v.burst_usage_group_id == "" && v.burst_uses_per_battle == 0
                        && v.burst_minimum_height_advantage == 0 && v.burst_weapon_dice_copies == 0
                        && v.burst_bonus_dice == null && v.burst_damage_tag == "")
                    || (!string.IsNullOrWhiteSpace(v.burst_usage_key) && !string.IsNullOrWhiteSpace(v.burst_usage_group_id)
                        && v.burst_uses_per_battle > 0 && v.burst_uses_per_battle <= 100
                        && v.burst_minimum_height_advantage > 0 && v.burst_minimum_height_advantage <= 13
                        && v.burst_weapon_dice_copies > 0 && v.burst_weapon_dice_copies <= 8
                        && ValidRangedDice(v.burst_bonus_dice) && KnownRangedDamageTag(v.burst_damage_tag)
                        && v.volley_uses_per_battle == 0 && v.mark_duration_tu == 0
                        && v.first_hit_bonus_dice == null && v.main_direct_damage_multiplier_percent == 100));
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_RANGED_MODIFIER_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".ranged_modifiers",
                    $"modifier {v?.modifier_id} requires a unique identity and complete bounded ranged modifier groups (main multiplier={v?.main_direct_damage_multiplier_percent}, mark duration/cooldown={v?.mark_duration_tu}/{v?.mark_cooldown_tu}, volley uses={v?.volley_uses_per_battle})");
        }
    }

    private static bool KnownRangedDamageTag(string tag) =>
        !string.IsNullOrWhiteSpace(tag) && DamageTagContentRules.ToDamageTagKind(tag) != DamageTagKind.Unknown;

    private static bool ValidRangedDice(DiceExpressionImportModel dice)
    {
        if (dice == null || dice.terms == null || dice.terms.Count != 1 || dice.flat_bonus != 0 || dice.preview_policy != "")
            return false;
        long count = 0;
        foreach (var term in dice.terms)
        {
            if (term == null || term.dice_count <= 0 || term.dice_sides < 2 || term.dice_sides > 100
                || term.count_bonus_fact != null || term.count_bonus_multiplier != 0 || term.max_dice_count != 0)
                return false;
            count += term.dice_count;
        }
        return count <= 64;
    }
}
