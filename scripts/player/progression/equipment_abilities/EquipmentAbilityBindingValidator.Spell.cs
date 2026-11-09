using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateSpellModifiers(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in binding.spell_modifiers ?? Array.Empty<EquipmentSpellModifierImportModel>())
        {
            bool valid = v != null && !string.IsNullOrWhiteSpace(v.modifier_id) && ids.Add(v.modifier_id)
                && (v.damage_tag == "" || DamageTagContentRules.ToDamageTagKind(v.damage_tag) != DamageTagKind.Unknown)
                && ValidSpellMatch(v.qualified_damage_tags_any, v.qualified_effect_categories_any)
                && (v.damage_tag == "" || (v.qualified_damage_tags_any.Count == 0 && v.qualified_effect_categories_any.Count == 0))
                && v.refund_cap_kind is "fixed_amount" or "paid_cost_percent_only"
                && v.refund_trigger is "damaged_enemies" or "insight_consumed"
                && ((v.insight_duration_tu == 0 && v.insight_save_penalty == 0 && v.insight_equipment_skill_ids.Count == 0)
                    || (v.insight_duration_tu > 0 && v.insight_save_penalty > 0 && v.insight_save_penalty <= 10
                        && (v.qualified_damage_tags_any.Count > 0 || v.qualified_effect_categories_any.Count > 0)))
                && v.attack_bonus >= 0 && v.dynamic_save_dc_bonus >= 0
                && v.direct_heal_percent_bonus >= 0 && v.direct_heal_percent_bonus <= 500
                && v.damage_percent_bonus >= 0 && v.damage_percent_bonus <= 500
                && v.mp_cost_reduction_percent >= 0 && v.mp_cost_reduction_percent < 100
                && ((v.prepared_mp_cost_reduction_percent == 0 && v.prepared_max_uses_per_battle == 0 && v.prepared_usage_key == "")
                    || (v.prepared_mp_cost_reduction_percent > 0 && v.prepared_mp_cost_reduction_percent < 100
                        && v.prepared_max_uses_per_battle > 0 && !string.IsNullOrWhiteSpace(v.prepared_usage_key)))
                && ((v.completed_paid_spell_temporary_hp_amount == 0 && v.completed_paid_spell_temporary_hp_duration_tu == 0
                        && v.completed_paid_spell_temporary_hp_max_uses_per_battle == 0 && v.completed_paid_spell_temporary_hp_usage_key == "")
                    || (v.completed_paid_spell_temporary_hp_amount > 0 && v.completed_paid_spell_temporary_hp_duration_tu > 0
                        && v.completed_paid_spell_temporary_hp_max_uses_per_battle > 0 && !string.IsNullOrWhiteSpace(v.completed_paid_spell_temporary_hp_usage_key)))
                && v.main_damage_flat_bonus >= 0
                && ValidSpellDice(v.main_damage_dice_count, v.main_damage_dice_sides)
                && ValidSpellDice(v.followup_damage_dice_count, v.followup_damage_dice_sides)
                && ValidSpellDice(v.optional_damage_dice_count, v.optional_damage_dice_sides)
                && ((v.followup_damage_dice_count == 0 && v.followup_duration_tu == 0) || (v.followup_damage_dice_count > 0 && v.followup_duration_tu > 0))
                && ((v.next_cast_reduction_tu == 0 && v.next_cast_duration_tu == 0) || (v.next_cast_reduction_tu > 0 && v.next_cast_duration_tu > 0))
                && ((v.optional_damage_dice_count == 0 && v.optional_uses_per_day == 0 && v.optional_usage_key == "") || (v.optional_damage_dice_count > 0 && v.optional_uses_per_day > 0 && !string.IsNullOrWhiteSpace(v.optional_usage_key)))
                && ((v.refund_paid_mp_percent == 0 && v.refund_min_damaged_enemies == 0 && v.refund_max_mp == 0 && v.refund_cooldown_tu == 0 && v.refund_max_uses_per_battle == 0)
                    || (v.refund_paid_mp_percent > 0 && v.refund_paid_mp_percent <= 100
                        && (v.refund_trigger == "insight_consumed" ? v.refund_min_damaged_enemies == 0 : v.refund_min_damaged_enemies > 0)
                        && (v.refund_cap_kind == "paid_cost_percent_only" ? v.refund_max_mp == 0 : v.refund_max_mp > 0)
                        && v.refund_cooldown_tu > 0 && v.refund_max_uses_per_battle > 0));
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_SPELL_MODIFIER_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".spell_modifiers",
                    $"modifier {v?.modifier_id} requires a unique identity, known damage tag, and complete bounded modifier groups "
                    + $"(refund={v?.refund_trigger}/{v?.refund_cap_kind}, refund_values={v?.refund_paid_mp_percent}/{v?.refund_min_damaged_enemies}/{v?.refund_max_mp}/{v?.refund_cooldown_tu}/{v?.refund_max_uses_per_battle}, "
                    + $"insight={v?.insight_duration_tu}/{v?.insight_save_penalty}/{v?.insight_equipment_skill_ids.Count}, match={ValidSpellMatch(v?.qualified_damage_tags_any, v?.qualified_effect_categories_any)})");
        }
    }

    private static bool ValidSpellDice(int count, int sides) =>
        (count == 0 && sides == 0) || (count > 0 && count <= 20 && sides >= 2 && sides <= 100);

    internal static bool ValidSpellMatch(IReadOnlyList<Godot.StringName> tags, IReadOnlyList<Godot.StringName> categories)
    {
        if (tags == null || categories == null) return false;
        var seen = new HashSet<Godot.StringName>();
        foreach (var tag in tags)
            if (!seen.Add(tag) || DamageTagContentRules.ToDamageTagKind(tag) == DamageTagKind.Unknown) return false;
        seen.Clear();
        foreach (var category in categories)
            if (!seen.Add(category) || !CombatEffectCategoryContentRules.IsKnownCategory(category)) return false;
        return true;
    }
}
