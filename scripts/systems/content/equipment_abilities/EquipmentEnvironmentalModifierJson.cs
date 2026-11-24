#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentEnvironmentalModifierJsonDto
{
    [JsonPropertyName("modifier_id"), JsonRequired]
    public string ModifierId { get; init; } = "";

    [JsonPropertyName("replacement_group_id")]
    public string ReplacementGroupId { get; set; } = "";

    [JsonPropertyName("condition_kind"), JsonRequired]
    public string ConditionKind { get; init; } = "";

    [JsonPropertyName("condition_value")]
    public string ConditionValue { get; set; } = "";

    [JsonPropertyName("armor_class_bonus")]
    public int ArmorClassBonus { get; init; }

    [JsonPropertyName("attack_roll_bonus")]
    public int AttackRollBonus { get; init; }

    [JsonPropertyName("ignore_dim_light_ranged_penalty")]
    public bool IgnoreDimLightRangedPenalty { get; init; }
}

internal sealed class EquipmentEnvironmentalModifierImportModel
{
    internal string modifier_id { get; init; } = "";
    internal string replacement_group_id { get; init; } = "";
    internal string condition_kind { get; init; } = "";
    internal string condition_value { get; init; } = "";
    internal int armor_class_bonus { get; init; }
    internal int attack_roll_bonus { get; init; }
    internal bool ignore_dim_light_ranged_penalty { get; init; }
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentEnvironmentalModifierImportModel FromDto(
        EquipmentEnvironmentalModifierJsonDto value
    ) => new()
    {
        modifier_id = value?.ModifierId ?? "",
        replacement_group_id = value?.ReplacementGroupId ?? "",
        condition_kind = value?.ConditionKind ?? "",
        condition_value = value?.ConditionValue ?? "",
        armor_class_bonus = value?.ArmorClassBonus ?? 0,
        attack_roll_bonus = value?.AttackRollBonus ?? 0,
        ignore_dim_light_ranged_penalty = value?.IgnoreDimLightRangedPenalty ?? false,
    };

    private static EquipmentEnvironmentalModifierJsonDto ToDto(
        EquipmentEnvironmentalModifierImportModel value
    ) => new()
    {
        ModifierId = value?.modifier_id ?? "",
        ReplacementGroupId = value?.replacement_group_id ?? "",
        ConditionKind = value?.condition_kind ?? "",
        ConditionValue = value?.condition_value ?? "",
        ArmorClassBonus = value?.armor_class_bonus ?? 0,
        AttackRollBonus = value?.attack_roll_bonus ?? 0,
        IgnoreDimLightRangedPenalty = value?.ignore_dim_light_ranged_penalty ?? false,
    };
}
