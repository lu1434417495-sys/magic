#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentRangedModifierJsonDto
{
    [JsonPropertyName("modifier_id"), JsonRequired]
    public string ModifierId { get; init; } = "";
    [JsonPropertyName("attack_roll_bonus")]
    public int AttackRollBonus { get; init; } = 0;
    [JsonPropertyName("attack_range_bonus")]
    public int AttackRangeBonus { get; init; } = 0;
    [JsonPropertyName("natural_d20_crit_threshold_reduction")]
    public int NaturalD20CritThresholdReduction { get; init; } = 0;
    [JsonPropertyName("main_direct_damage_multiplier_percent")]
    public int MainDirectDamageMultiplierPercent { get; set; } = 100;
    [JsonPropertyName("first_hit_bonus_dice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DiceExpressionJsonDto FirstHitBonusDice { get; init; } = null!;
    [JsonPropertyName("bonus_damage_tag")]
    public string BonusDamageTag { get; init; } = "";
    [JsonPropertyName("mark_duration_tu")]
    public int MarkDurationTu { get; init; } = 0;
    [JsonPropertyName("mark_cooldown_tu")]
    public int MarkCooldownTu { get; init; } = 0;
    [JsonPropertyName("mark_damage_flat_bonus")]
    public int MarkDamageFlatBonus { get; init; } = 0;
    [JsonPropertyName("mark_bonus_dice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DiceExpressionJsonDto MarkBonusDice { get; init; } = null!;
    [JsonPropertyName("mark_damage_tag")]
    public string MarkDamageTag { get; init; } = "";
    [JsonPropertyName("mark_display_label")]
    public string MarkDisplayLabel { get; init; } = "";
    [JsonPropertyName("volley_usage_key")]
    public string VolleyUsageKey { get; init; } = "";
    [JsonPropertyName("volley_display_label")]
    public string VolleyDisplayLabel { get; init; } = "";
    [JsonPropertyName("volley_uses_per_battle")]
    public int VolleyUsesPerBattle { get; init; } = 0;
    [JsonPropertyName("focus_dice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DiceExpressionJsonDto FocusDice { get; init; } = null!;
    [JsonPropertyName("enhanced_focus_dice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DiceExpressionJsonDto EnhancedFocusDice { get; init; } = null!;
    [JsonPropertyName("scatter_dice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DiceExpressionJsonDto ScatterDice { get; init; } = null!;
    [JsonPropertyName("enhanced_scatter_dice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DiceExpressionJsonDto EnhancedScatterDice { get; init; } = null!;
    [JsonPropertyName("scatter_radius")]
    public int ScatterRadius { get; init; } = 0;
    [JsonPropertyName("scatter_additional_target_limit")]
    public int ScatterAdditionalTargetLimit { get; init; } = 0;
    [JsonPropertyName("minimum_height_advantage")]
    public int MinimumHeightAdvantage { get; init; } = 0;
    [JsonPropertyName("burst_usage_group_id")]
    public string BurstUsageGroupId { get; init; } = "";
    [JsonPropertyName("burst_usage_key")]
    public string BurstUsageKey { get; init; } = "";
    [JsonPropertyName("burst_uses_per_battle")]
    public int BurstUsesPerBattle { get; init; } = 0;
    [JsonPropertyName("burst_minimum_height_advantage")]
    public int BurstMinimumHeightAdvantage { get; init; } = 0;
    [JsonPropertyName("burst_weapon_dice_copies")]
    public int BurstWeaponDiceCopies { get; init; } = 0;
    [JsonPropertyName("burst_bonus_dice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DiceExpressionJsonDto BurstBonusDice { get; init; } = null!;
    [JsonPropertyName("burst_damage_tag")]
    public string BurstDamageTag { get; init; } = "";
}

internal sealed class EquipmentRangedModifierImportModel
{
    internal string modifier_id { get; init; } = "";
    internal int attack_roll_bonus { get; init; } = 0;
    internal int attack_range_bonus { get; init; } = 0;
    internal int natural_d20_crit_threshold_reduction { get; init; } = 0;
    internal int main_direct_damage_multiplier_percent { get; init; } = 100;
    internal DiceExpressionImportModel first_hit_bonus_dice { get; init; } = null!;
    internal string bonus_damage_tag { get; init; } = "";
    internal int mark_duration_tu { get; init; } = 0;
    internal int mark_cooldown_tu { get; init; } = 0;
    internal int mark_damage_flat_bonus { get; init; } = 0;
    internal DiceExpressionImportModel mark_bonus_dice { get; init; } = null!;
    internal string mark_damage_tag { get; init; } = "";
    internal string mark_display_label { get; init; } = "";
    internal string volley_usage_key { get; init; } = "";
    internal string volley_display_label { get; init; } = "";
    internal int volley_uses_per_battle { get; init; } = 0;
    internal DiceExpressionImportModel focus_dice { get; init; } = null!;
    internal DiceExpressionImportModel enhanced_focus_dice { get; init; } = null!;
    internal DiceExpressionImportModel scatter_dice { get; init; } = null!;
    internal DiceExpressionImportModel enhanced_scatter_dice { get; init; } = null!;
    internal int scatter_radius { get; init; } = 0;
    internal int scatter_additional_target_limit { get; init; } = 0;
    internal int minimum_height_advantage { get; init; } = 0;
    internal string burst_usage_group_id { get; init; } = "";
    internal string burst_usage_key { get; init; } = "";
    internal int burst_uses_per_battle { get; init; } = 0;
    internal int burst_minimum_height_advantage { get; init; } = 0;
    internal int burst_weapon_dice_copies { get; init; } = 0;
    internal DiceExpressionImportModel burst_bonus_dice { get; init; } = null!;
    internal string burst_damage_tag { get; init; } = "";
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentRangedModifierImportModel FromDto(EquipmentRangedModifierJsonDto v,
        JsonContentEntryContext context, string pointer, List<ContentJsonDiagnostic> diagnostics) => new()
    {
        modifier_id = v.ModifierId ?? "",
        minimum_height_advantage = v.MinimumHeightAdvantage,
        burst_usage_group_id = v.BurstUsageGroupId ?? "",
        burst_usage_key = v.BurstUsageKey ?? "",
        burst_uses_per_battle = v.BurstUsesPerBattle,
        burst_minimum_height_advantage = v.BurstMinimumHeightAdvantage,
        burst_weapon_dice_copies = v.BurstWeaponDiceCopies,
        burst_bonus_dice = v.BurstBonusDice == null ? null! : FromDto(v.BurstBonusDice, context, $"{pointer}/burst_bonus_dice", diagnostics),
        burst_damage_tag = v.BurstDamageTag ?? "",
        attack_roll_bonus = v.AttackRollBonus,
        attack_range_bonus = v.AttackRangeBonus,
        natural_d20_crit_threshold_reduction = v.NaturalD20CritThresholdReduction,
        main_direct_damage_multiplier_percent = v.MainDirectDamageMultiplierPercent,
        first_hit_bonus_dice = v.FirstHitBonusDice == null ? null! : FromDto(v.FirstHitBonusDice, context, $"{pointer}/first_hit_bonus_dice", diagnostics),
        bonus_damage_tag = v.BonusDamageTag ?? "",
        mark_duration_tu = v.MarkDurationTu,
        mark_cooldown_tu = v.MarkCooldownTu,
        mark_damage_flat_bonus = v.MarkDamageFlatBonus,
        mark_bonus_dice = v.MarkBonusDice == null ? null! : FromDto(v.MarkBonusDice, context, $"{pointer}/mark_bonus_dice", diagnostics),
        mark_damage_tag = v.MarkDamageTag ?? "",
        mark_display_label = v.MarkDisplayLabel ?? "",
        volley_usage_key = v.VolleyUsageKey ?? "",
        volley_display_label = v.VolleyDisplayLabel ?? "",
        volley_uses_per_battle = v.VolleyUsesPerBattle,
        focus_dice = v.FocusDice == null ? null! : FromDto(v.FocusDice, context, $"{pointer}/focus_dice", diagnostics),
        enhanced_focus_dice = v.EnhancedFocusDice == null ? null! : FromDto(v.EnhancedFocusDice, context, $"{pointer}/enhanced_focus_dice", diagnostics),
        scatter_dice = v.ScatterDice == null ? null! : FromDto(v.ScatterDice, context, $"{pointer}/scatter_dice", diagnostics),
        enhanced_scatter_dice = v.EnhancedScatterDice == null ? null! : FromDto(v.EnhancedScatterDice, context, $"{pointer}/enhanced_scatter_dice", diagnostics),
        scatter_radius = v.ScatterRadius,
        scatter_additional_target_limit = v.ScatterAdditionalTargetLimit,
    };

    private static EquipmentRangedModifierJsonDto ToDto(EquipmentRangedModifierImportModel v) => new()
    {
        ModifierId = v.modifier_id,
        MinimumHeightAdvantage = v.minimum_height_advantage,
        BurstUsageGroupId = v.burst_usage_group_id,
        BurstUsageKey = v.burst_usage_key,
        BurstUsesPerBattle = v.burst_uses_per_battle,
        BurstMinimumHeightAdvantage = v.burst_minimum_height_advantage,
        BurstWeaponDiceCopies = v.burst_weapon_dice_copies,
        BurstBonusDice = v.burst_bonus_dice == null ? null! : ToDto(v.burst_bonus_dice),
        BurstDamageTag = v.burst_damage_tag,
        AttackRollBonus = v.attack_roll_bonus,
        AttackRangeBonus = v.attack_range_bonus,
        NaturalD20CritThresholdReduction = v.natural_d20_crit_threshold_reduction,
        MainDirectDamageMultiplierPercent = v.main_direct_damage_multiplier_percent,
        FirstHitBonusDice = v.first_hit_bonus_dice == null ? null! : ToDto(v.first_hit_bonus_dice),
        BonusDamageTag = v.bonus_damage_tag,
        MarkDurationTu = v.mark_duration_tu,
        MarkCooldownTu = v.mark_cooldown_tu,
        MarkDamageFlatBonus = v.mark_damage_flat_bonus,
        MarkBonusDice = v.mark_bonus_dice == null ? null! : ToDto(v.mark_bonus_dice),
        MarkDamageTag = v.mark_damage_tag,
        MarkDisplayLabel = v.mark_display_label,
        VolleyUsageKey = v.volley_usage_key,
        VolleyDisplayLabel = v.volley_display_label,
        VolleyUsesPerBattle = v.volley_uses_per_battle,
        FocusDice = v.focus_dice == null ? null! : ToDto(v.focus_dice),
        EnhancedFocusDice = v.enhanced_focus_dice == null ? null! : ToDto(v.enhanced_focus_dice),
        ScatterDice = v.scatter_dice == null ? null! : ToDto(v.scatter_dice),
        EnhancedScatterDice = v.enhanced_scatter_dice == null ? null! : ToDto(v.enhanced_scatter_dice),
        ScatterRadius = v.scatter_radius,
        ScatterAdditionalTargetLimit = v.scatter_additional_target_limit,
    };
}
