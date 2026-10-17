#nullable enable

using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentSpellModifierJsonDto
{
    [JsonPropertyName("modifier_id"), JsonRequired]
    public string ModifierId { get; init; } = "";
    [JsonPropertyName("damage_tag")]
    public string DamageTag { get; init; } = "";
    [JsonPropertyName("attack_bonus")]
    public int AttackBonus { get; init; } = 0;
    [JsonPropertyName("damage_save_only")]
    public bool DamageSaveOnly { get; init; }
    [JsonPropertyName("dynamic_save_dc_bonus")]
    public int DynamicSaveDcBonus { get; init; } = 0;
    [JsonPropertyName("damage_percent_bonus")]
    public int DamagePercentBonus { get; init; } = 0;
    [JsonPropertyName("mp_cost_reduction_percent")]
    public int MpCostReductionPercent { get; init; } = 0;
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
    internal int attack_bonus { get; init; } = 0;
    internal bool damage_save_only { get; init; }
    internal int dynamic_save_dc_bonus { get; init; } = 0;
    internal int damage_percent_bonus { get; init; } = 0;
    internal int mp_cost_reduction_percent { get; init; } = 0;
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
        attack_bonus = v.AttackBonus,
        damage_save_only = v.DamageSaveOnly,
        dynamic_save_dc_bonus = v.DynamicSaveDcBonus,
        damage_percent_bonus = v.DamagePercentBonus,
        mp_cost_reduction_percent = v.MpCostReductionPercent,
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
    };
}
