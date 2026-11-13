#nullable enable

using System.Text.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Linq;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentSpellModifierJsonDto
{
    [JsonPropertyName("modifier_id"), JsonRequired]
    public string ModifierId { get; init; } = "";
    [JsonPropertyName("damage_tag")]
    public string DamageTag { get; init; } = "";
    [JsonPropertyName("qualified_damage_tags_any")]
    public IReadOnlyList<string> QualifiedDamageTagsAny { get; init; } = Array.Empty<string>();
    [JsonPropertyName("qualified_effect_categories_any")]
    public IReadOnlyList<string> QualifiedEffectCategoriesAny { get; init; } = Array.Empty<string>();
    [JsonPropertyName("attack_bonus")]
    public int AttackBonus { get; init; } = 0;
    [JsonPropertyName("insight_duration_tu")]
    public int InsightDurationTu { get; init; }
    [JsonPropertyName("insight_save_penalty")]
    public int InsightSavePenalty { get; init; }
    [JsonPropertyName("insight_equipment_skill_ids")]
    public IReadOnlyList<string> InsightEquipmentSkillIds { get; init; } = Array.Empty<string>();
    [JsonPropertyName("refund_trigger")]
    public string RefundTrigger { get; init; } = "damaged_enemies";
    [JsonPropertyName("damage_save_only")]
    public bool DamageSaveOnly { get; init; }
    [JsonPropertyName("dynamic_save_dc_bonus")]
    public int DynamicSaveDcBonus { get; init; } = 0;
    [JsonPropertyName("direct_heal_percent_bonus")]
    public int DirectHealPercentBonus { get; init; }
    [JsonPropertyName("damage_percent_bonus")]
    public int DamagePercentBonus { get; init; } = 0;
    [JsonPropertyName("mp_cost_reduction_percent")]
    public int MpCostReductionPercent { get; init; } = 0;
    [JsonPropertyName("prepared_mp_cost_reduction_percent")]
    public int PreparedMpCostReductionPercent { get; init; }
    [JsonPropertyName("prepared_max_uses_per_battle")]
    public int PreparedMaxUsesPerBattle { get; init; }
    [JsonPropertyName("prepared_usage_key")]
    public string PreparedUsageKey { get; init; } = "";
    [JsonPropertyName("completed_paid_spell_temporary_hp_amount")]
    public int CompletedPaidSpellTemporaryHpAmount { get; init; }
    [JsonPropertyName("completed_paid_spell_temporary_hp_duration_tu")]
    public int CompletedPaidSpellTemporaryHpDurationTu { get; init; }
    [JsonPropertyName("completed_paid_spell_temporary_hp_max_uses_per_battle")]
    public int CompletedPaidSpellTemporaryHpMaxUsesPerBattle { get; init; }
    [JsonPropertyName("completed_paid_spell_temporary_hp_usage_key")]
    public string CompletedPaidSpellTemporaryHpUsageKey { get; init; } = "";
    [JsonPropertyName("main_damage_flat_bonus")]
    public int MainDamageFlatBonus { get; init; } = 0;
    [JsonPropertyName("main_damage_dice_count")]
    public int MainDamageDiceCount { get; init; } = 0;
    [JsonPropertyName("main_damage_dice_sides")]
    public int MainDamageDiceSides { get; init; } = 0;
    [JsonPropertyName("followup_damage_dice_count")]
    public int FollowupDamageDiceCount { get; init; } = 0;
    [JsonPropertyName("followup_damage_dice_sides")]
    public int FollowupDamageDiceSides { get; init; } = 0;
    [JsonPropertyName("followup_duration_tu")]
    public int FollowupDurationTu { get; init; } = 0;
    [JsonPropertyName("next_cast_reduction_tu")]
    public int NextCastReductionTu { get; init; } = 0;
    [JsonPropertyName("next_cast_duration_tu")]
    public int NextCastDurationTu { get; init; } = 0;
    [JsonPropertyName("refund_paid_mp_percent")]
    public int RefundPaidMpPercent { get; init; } = 0;
    [JsonPropertyName("refund_min_damaged_enemies")]
    public int RefundMinDamagedEnemies { get; init; } = 0;
    [JsonPropertyName("refund_max_mp")]
    public int RefundMaxMp { get; init; } = 0;
    [JsonPropertyName("refund_cap_kind")]
    public string RefundCapKind { get; init; } = "fixed_amount";
    [JsonPropertyName("refund_cooldown_tu")]
    public int RefundCooldownTu { get; init; } = 0;
    [JsonPropertyName("refund_max_uses_per_battle")]
    public int RefundMaxUsesPerBattle { get; init; } = 0;
    [JsonPropertyName("optional_damage_dice_count")]
    public int OptionalDamageDiceCount { get; init; } = 0;
    [JsonPropertyName("optional_damage_dice_sides")]
    public int OptionalDamageDiceSides { get; init; } = 0;
    [JsonPropertyName("optional_uses_per_day")]
    public int OptionalUsesPerDay { get; init; } = 0;
    [JsonPropertyName("ignore_half_resistance")]
    public bool IgnoreHalfResistance { get; init; } = false;
    [JsonPropertyName("optional_usage_key")]
    public string OptionalUsageKey { get; init; } = "";
}

internal sealed class EquipmentSpellModifierImportModel
{
    internal string modifier_id { get; init; } = "";
    internal string damage_tag { get; init; } = "";
    internal IReadOnlyList<StringName> qualified_damage_tags_any { get; init; } = Array.Empty<StringName>();
    internal IReadOnlyList<StringName> qualified_effect_categories_any { get; init; } = Array.Empty<StringName>();
    internal int attack_bonus { get; init; } = 0;
    internal int insight_duration_tu { get; init; }
    internal int insight_save_penalty { get; init; }
    internal IReadOnlyList<StringName> insight_equipment_skill_ids { get; init; } = Array.Empty<StringName>();
    internal string refund_trigger { get; init; } = "damaged_enemies";
    internal bool damage_save_only { get; init; }
    internal int dynamic_save_dc_bonus { get; init; } = 0;
    internal int damage_percent_bonus { get; init; } = 0;
    internal int direct_heal_percent_bonus { get; init; }
    internal int mp_cost_reduction_percent { get; init; } = 0;
    internal int prepared_mp_cost_reduction_percent { get; init; }
    internal int prepared_max_uses_per_battle { get; init; }
    internal string prepared_usage_key { get; init; } = "";
    internal int completed_paid_spell_temporary_hp_amount { get; init; }
    internal int completed_paid_spell_temporary_hp_duration_tu { get; init; }
    internal int completed_paid_spell_temporary_hp_max_uses_per_battle { get; init; }
    internal string completed_paid_spell_temporary_hp_usage_key { get; init; } = "";
    internal int main_damage_flat_bonus { get; init; } = 0;
    internal int main_damage_dice_count { get; init; } = 0;
    internal int main_damage_dice_sides { get; init; } = 0;
    internal int followup_damage_dice_count { get; init; } = 0;
    internal int followup_damage_dice_sides { get; init; } = 0;
    internal int followup_duration_tu { get; init; } = 0;
    internal int next_cast_reduction_tu { get; init; } = 0;
    internal int next_cast_duration_tu { get; init; } = 0;
    internal int refund_paid_mp_percent { get; init; } = 0;
    internal int refund_min_damaged_enemies { get; init; } = 0;
    internal int refund_max_mp { get; init; } = 0;
    internal string refund_cap_kind { get; init; } = "fixed_amount";
    internal int refund_cooldown_tu { get; init; } = 0;
    internal int refund_max_uses_per_battle { get; init; } = 0;
    internal int optional_damage_dice_count { get; init; } = 0;
    internal int optional_damage_dice_sides { get; init; } = 0;
    internal int optional_uses_per_day { get; init; } = 0;
    internal bool ignore_half_resistance { get; init; } = false;
    internal string optional_usage_key { get; init; } = "";
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentSpellModifierImportModel FromDto(EquipmentSpellModifierJsonDto v) => new()
    {
        modifier_id = v.ModifierId ?? "",
        damage_tag = v.DamageTag ?? "",
        qualified_damage_tags_any = MapStringNames(v.QualifiedDamageTagsAny).Select(s => new StringName(s)).ToArray(),
        qualified_effect_categories_any = MapStringNames(v.QualifiedEffectCategoriesAny).Select(s => new StringName(s)).ToArray(),
        attack_bonus = v.AttackBonus,
        insight_duration_tu = v.InsightDurationTu,
        insight_save_penalty = v.InsightSavePenalty,
        insight_equipment_skill_ids = MapStringNames(v.InsightEquipmentSkillIds).Select(s => new StringName(s)).ToArray(),
        refund_trigger = v.RefundTrigger ?? "damaged_enemies",
        damage_save_only = v.DamageSaveOnly,
        dynamic_save_dc_bonus = v.DynamicSaveDcBonus,
        damage_percent_bonus = v.DamagePercentBonus,
        direct_heal_percent_bonus = v.DirectHealPercentBonus,
        mp_cost_reduction_percent = v.MpCostReductionPercent,
        prepared_mp_cost_reduction_percent = v.PreparedMpCostReductionPercent,
        prepared_max_uses_per_battle = v.PreparedMaxUsesPerBattle,
        prepared_usage_key = v.PreparedUsageKey ?? "",
        completed_paid_spell_temporary_hp_amount = v.CompletedPaidSpellTemporaryHpAmount,
        completed_paid_spell_temporary_hp_duration_tu = v.CompletedPaidSpellTemporaryHpDurationTu,
        completed_paid_spell_temporary_hp_max_uses_per_battle = v.CompletedPaidSpellTemporaryHpMaxUsesPerBattle,
        completed_paid_spell_temporary_hp_usage_key = v.CompletedPaidSpellTemporaryHpUsageKey ?? "",
        main_damage_flat_bonus = v.MainDamageFlatBonus,
        main_damage_dice_count = v.MainDamageDiceCount,
        main_damage_dice_sides = v.MainDamageDiceSides,
        followup_damage_dice_count = v.FollowupDamageDiceCount,
        followup_damage_dice_sides = v.FollowupDamageDiceSides,
        followup_duration_tu = v.FollowupDurationTu,
        next_cast_reduction_tu = v.NextCastReductionTu,
        next_cast_duration_tu = v.NextCastDurationTu,
        refund_paid_mp_percent = v.RefundPaidMpPercent,
        refund_min_damaged_enemies = v.RefundMinDamagedEnemies,
        refund_max_mp = v.RefundMaxMp,
        refund_cap_kind = v.RefundCapKind ?? "fixed_amount",
        refund_cooldown_tu = v.RefundCooldownTu,
        refund_max_uses_per_battle = v.RefundMaxUsesPerBattle,
        optional_damage_dice_count = v.OptionalDamageDiceCount,
        optional_damage_dice_sides = v.OptionalDamageDiceSides,
        optional_uses_per_day = v.OptionalUsesPerDay,
        ignore_half_resistance = v.IgnoreHalfResistance,
        optional_usage_key = v.OptionalUsageKey ?? "",
    };
    private static EquipmentSpellModifierJsonDto ToDto(EquipmentSpellModifierImportModel v) => new()
    {
        ModifierId = v.modifier_id,
        DamageTag = v.damage_tag,
        QualifiedDamageTagsAny = v.qualified_damage_tags_any.Select(s => s.ToString()).ToArray(),
        QualifiedEffectCategoriesAny = v.qualified_effect_categories_any.Select(s => s.ToString()).ToArray(),
        AttackBonus = v.attack_bonus,
        InsightDurationTu = v.insight_duration_tu,
        InsightSavePenalty = v.insight_save_penalty,
        InsightEquipmentSkillIds = v.insight_equipment_skill_ids.Select(s => s.ToString()).ToArray(),
        RefundTrigger = v.refund_trigger,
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
        RefundCapKind = v.refund_cap_kind,
        RefundCooldownTu = v.refund_cooldown_tu,
        RefundMaxUsesPerBattle = v.refund_max_uses_per_battle,
        OptionalDamageDiceCount = v.optional_damage_dice_count,
        OptionalDamageDiceSides = v.optional_damage_dice_sides,
        OptionalUsesPerDay = v.optional_uses_per_day,
        IgnoreHalfResistance = v.ignore_half_resistance,
        OptionalUsageKey = v.optional_usage_key,
    };
}
