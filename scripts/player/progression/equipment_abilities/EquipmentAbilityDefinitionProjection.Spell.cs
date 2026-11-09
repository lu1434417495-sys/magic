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
                QualifiedDamageTagsAny = v.qualified_damage_tags_any,
                QualifiedEffectCategoriesAny = v.qualified_effect_categories_any,
                AttackBonus = v.attack_bonus,
                InsightDurationTu = v.insight_duration_tu,
                InsightSavePenalty = v.insight_save_penalty,
                InsightEquipmentSkillIds = v.insight_equipment_skill_ids,
                RefundTrigger = v.refund_trigger == "insight_consumed"
                    ? EquipmentSpellRefundTrigger.InsightConsumed : EquipmentSpellRefundTrigger.DamagedEnemies,
                DamageSaveOnly = v.damage_save_only,
                DynamicSaveDcBonus = v.dynamic_save_dc_bonus,
                DamagePercentBonus = v.damage_percent_bonus,
                DirectHealPercentBonus = v.direct_heal_percent_bonus,
                MpCostReductionPercent = v.mp_cost_reduction_percent,
                PreparedMpCostReductionPercent = v.prepared_mp_cost_reduction_percent,
                PreparedMaxUsesPerBattle = v.prepared_max_uses_per_battle,
                PreparedUsageKey = v.prepared_usage_key,
                CompletedPaidSpellTemporaryHpAmount = v.completed_paid_spell_temporary_hp_amount,
                CompletedPaidSpellTemporaryHpDurationTu = v.completed_paid_spell_temporary_hp_duration_tu,
                CompletedPaidSpellTemporaryHpMaxUsesPerBattle = v.completed_paid_spell_temporary_hp_max_uses_per_battle,
                CompletedPaidSpellTemporaryHpUsageKey = v.completed_paid_spell_temporary_hp_usage_key,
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
                RefundCapKind = v.refund_cap_kind == "paid_cost_percent_only"
                    ? EquipmentSpellRefundCapKind.PaidCostPercentOnly : EquipmentSpellRefundCapKind.FixedAmount,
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
