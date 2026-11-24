using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentRangedModifierDefinition> ProjectRangedModifiers(IReadOnlyList<EquipmentRangedModifierImportModel> values)
    {
        var result = new List<EquipmentRangedModifierDefinition>();
        foreach (var v in values ?? Array.Empty<EquipmentRangedModifierImportModel>())
            result.Add(new EquipmentRangedModifierDefinition
            {
                ModifierId = v.modifier_id,
                MinimumHeightAdvantage = v.minimum_height_advantage,
                BurstUsageGroupId = v.burst_usage_group_id,
                BurstUsageKey = v.burst_usage_key,
                BurstUsesPerBattle = v.burst_uses_per_battle,
                BurstMinimumHeightAdvantage = v.burst_minimum_height_advantage,
                BurstWeaponDiceCopies = v.burst_weapon_dice_copies,
                BurstBonusDice = ProjectDice(v.burst_bonus_dice),
                BurstDamageTag = v.burst_damage_tag,
                AttackRollBonus = v.attack_roll_bonus,
                AttackRangeBonus = v.attack_range_bonus,
                NaturalD20CritThresholdReduction = v.natural_d20_crit_threshold_reduction,
                MainDirectDamageMultiplierPercent = v.main_direct_damage_multiplier_percent,
                FirstHitBonusDice = ProjectDice(v.first_hit_bonus_dice),
                BonusDamageTag = v.bonus_damage_tag,
                MarkDurationTu = v.mark_duration_tu,
                MarkCooldownTu = v.mark_cooldown_tu,
                MarkDamageFlatBonus = v.mark_damage_flat_bonus,
                MarkBonusDice = ProjectDice(v.mark_bonus_dice),
                MarkDamageTag = v.mark_damage_tag,
                MarkDisplayLabel = v.mark_display_label,
                VolleyUsageKey = v.volley_usage_key,
                VolleyDisplayLabel = v.volley_display_label,
                VolleyUsesPerBattle = v.volley_uses_per_battle,
                FocusDice = ProjectDice(v.focus_dice),
                EnhancedFocusDice = ProjectDice(v.enhanced_focus_dice),
                ScatterDice = ProjectDice(v.scatter_dice),
                EnhancedScatterDice = ProjectDice(v.enhanced_scatter_dice),
                ScatterRadius = v.scatter_radius,
                ScatterAdditionalTargetLimit = v.scatter_additional_target_limit,
            });
        return result.AsReadOnly();
    }
}
