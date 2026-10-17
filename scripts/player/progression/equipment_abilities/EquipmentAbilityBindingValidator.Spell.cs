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
                && v.attack_bonus >= 0 && v.dynamic_save_dc_bonus >= 0
                && v.damage_percent_bonus >= 0 && v.damage_percent_bonus <= 500
                && v.mp_cost_reduction_percent >= 0 && v.mp_cost_reduction_percent < 100
                && v.main_damage_flat_bonus >= 0
                && ValidSpellDice(v.main_damage_dice_count, v.main_damage_dice_sides)
                && ValidSpellDice(v.followup_damage_dice_count, v.followup_damage_dice_sides)
                && ValidSpellDice(v.optional_damage_dice_count, v.optional_damage_dice_sides)
                && ((v.followup_damage_dice_count == 0 && v.followup_duration_tu == 0) || (v.followup_damage_dice_count > 0 && v.followup_duration_tu > 0))
                && ((v.next_cast_reduction_tu == 0 && v.next_cast_duration_tu == 0) || (v.next_cast_reduction_tu > 0 && v.next_cast_duration_tu > 0))
                && ((v.optional_damage_dice_count == 0 && v.optional_uses_per_day == 0 && v.optional_usage_key == "") || (v.optional_damage_dice_count > 0 && v.optional_uses_per_day > 0 && !string.IsNullOrWhiteSpace(v.optional_usage_key)))
                && ((v.refund_paid_mp_percent == 0 && v.refund_min_damaged_enemies == 0 && v.refund_max_mp == 0 && v.refund_cooldown_tu == 0 && v.refund_max_uses_per_battle == 0)
                    || (v.refund_paid_mp_percent > 0 && v.refund_paid_mp_percent <= 100 && v.refund_min_damaged_enemies > 0 && v.refund_max_mp > 0 && v.refund_cooldown_tu > 0 && v.refund_max_uses_per_battle > 0));
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_SPELL_MODIFIER_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".spell_modifiers",
                    $"modifier {v?.modifier_id} requires a unique identity, known damage tag, and complete bounded modifier groups");
        }
    }

    private static bool ValidSpellDice(int count, int sides) =>
        (count == 0 && sides == 0) || (count > 0 && count <= 20 && sides >= 2 && sides <= 100);
}
