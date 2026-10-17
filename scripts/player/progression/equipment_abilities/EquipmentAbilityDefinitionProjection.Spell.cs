using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentSpellModifierDefinition> ProjectSpellModifiers(IReadOnlyList<EquipmentSpellModifierImportModel> values)
    {
        var result = new List<EquipmentSpellModifierDefinition>();
        foreach (var v in values ?? Array.Empty<EquipmentSpellModifierImportModel>())
            result.Add(new EquipmentSpellModifierDefinition
            {
                ModifierId = v.modifier_id,
                DamageTag = v.damage_tag,
                AttackBonus = v.attack_bonus,
                DamageSaveOnly = v.damage_save_only,
                DynamicSaveDcBonus = v.dynamic_save_dc_bonus,
                DamagePercentBonus = v.damage_percent_bonus,
                MpCostReductionPercent = v.mp_cost_reduction_percent,
                MainDamageFlatBonus = v.main_damage_flat_bonus,
                MainDamageDiceCount = v.main_damage_dice_count,
                MainDamageDiceSides = v.main_damage_dice_sides,
                FollowupDamageDiceCount = v.followup_damage_dice_count,
                FollowupDamageDiceSides = v.followup_damage_dice_sides,
                FollowupDurationTu = v.followup_duration_tu,
                NextCastReductionTu = v.next_cast_reduction_tu,
                NextCastDurationTu = v.next_cast_duration_tu,
                RefundPaidMpPercent = v.refund_paid_mp_percent,
                RefundMinDamagedEnemies = v.refund_min_damaged_enemies,
                RefundMaxMp = v.refund_max_mp,
                RefundCooldownTu = v.refund_cooldown_tu,
                RefundMaxUsesPerBattle = v.refund_max_uses_per_battle,
                OptionalDamageDiceCount = v.optional_damage_dice_count,
                OptionalDamageDiceSides = v.optional_damage_dice_sides,
                OptionalUsesPerDay = v.optional_uses_per_day,
                IgnoreHalfResistance = v.ignore_half_resistance,
                OptionalUsageKey = v.optional_usage_key,
            });
        return result.AsReadOnly();
    }
}
