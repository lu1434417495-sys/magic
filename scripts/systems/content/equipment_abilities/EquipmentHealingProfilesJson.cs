#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentHealingAreaJsonDto
{
    [JsonPropertyName("profile_id")] public string ProfileId { get; set; } = "";
    [JsonPropertyName("activation_skill_id")] public string ActivationSkillId { get; set; } = "";
    [JsonPropertyName("required_summon_state_key")] public string RequiredSummonStateKey { get; set; } = "";
    [JsonPropertyName("radius")] public int Radius { get; init; }
    [JsonPropertyName("duration_tu")] public int DurationTu { get; init; }
    [JsonPropertyName("tick_interval_tu")] public int TickIntervalTu { get; init; }
    [JsonPropertyName("heal_max_hp_percent")] public int HealMaxHpPercent { get; init; }
    [JsonPropertyName("max_targets")] public int MaxTargets { get; init; }
}
internal sealed class EquipmentHealingAreaImportModel
{
    internal string profile_id { get; init; } = "";
    internal string activation_skill_id { get; init; } = "";
    internal string required_summon_state_key { get; init; } = "";
    internal int radius { get; init; }
    internal int duration_tu { get; init; }
    internal int tick_interval_tu { get; init; }
    internal int heal_max_hp_percent { get; init; }
    internal int max_targets { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentStationaryHealingJsonDto
{
    [JsonPropertyName("profile_id")] public string ProfileId { get; set; } = "";
    [JsonPropertyName("tick_interval_tu")] public int TickIntervalTu { get; init; }
    [JsonPropertyName("heal_amount")] public int HealAmount { get; init; }
}
internal sealed class EquipmentStationaryHealingImportModel
{
    internal string profile_id { get; init; } = "";
    internal int tick_interval_tu { get; init; }
    internal int heal_amount { get; init; }
}
internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentHealingAreaImportModel FromDto(EquipmentHealingAreaJsonDto v) => new()
    {
        profile_id = v.ProfileId ?? "",
        activation_skill_id = v.ActivationSkillId ?? "",
        required_summon_state_key = v.RequiredSummonStateKey ?? "",
        radius = v.Radius,
        duration_tu = v.DurationTu,
        tick_interval_tu = v.TickIntervalTu,
        heal_max_hp_percent = v.HealMaxHpPercent,
        max_targets = v.MaxTargets,
    };
    private static EquipmentHealingAreaJsonDto ToDto(EquipmentHealingAreaImportModel v) => new()
    {
        ProfileId = v.profile_id,
        ActivationSkillId = v.activation_skill_id,
        RequiredSummonStateKey = v.required_summon_state_key,
        Radius = v.radius,
        DurationTu = v.duration_tu,
        TickIntervalTu = v.tick_interval_tu,
        HealMaxHpPercent = v.heal_max_hp_percent,
        MaxTargets = v.max_targets,
    };
    private static EquipmentStationaryHealingImportModel FromDto(EquipmentStationaryHealingJsonDto v) => new()
    {
        profile_id = v.ProfileId ?? "",
        tick_interval_tu = v.TickIntervalTu,
        heal_amount = v.HealAmount,
    };
    private static EquipmentStationaryHealingJsonDto ToDto(EquipmentStationaryHealingImportModel v) => new()
    {
        ProfileId = v.profile_id,
        TickIntervalTu = v.tick_interval_tu,
        HealAmount = v.heal_amount,
    };
}
