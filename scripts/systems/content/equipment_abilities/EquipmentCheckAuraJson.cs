#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentCheckAuraJsonDto
{
    [JsonPropertyName("aura_id"), JsonRequired]
    public string AuraId { get; init; } = "";
    [JsonPropertyName("replacement_group_id"), JsonRequired]
    public string ReplacementGroupId { get; init; } = "";
    [JsonPropertyName("radius"), JsonRequired]
    public int Radius { get; init; }
    [JsonPropertyName("self_only")]
    public bool SelfOnly { get; init; }
    [JsonPropertyName("attack_bonus")]
    public int AttackBonus { get; init; }
    [JsonPropertyName("save_bonus")]
    public int SaveBonus { get; init; }
    [JsonPropertyName("environment_tag")]
    public string EnvironmentTag { get; init; } = "";
    [JsonPropertyName("required_status_id")]
    public string RequiredStatusId { get; init; } = "";
    [JsonPropertyName("attack_target_creature_tags")]
    public IReadOnlyList<string> AttackTargetCreatureTags { get; init; } = Array.Empty<string>();
    [JsonPropertyName("save_tags")]
    public IReadOnlyList<string> SaveTags { get; init; } = Array.Empty<string>();
}

internal sealed class EquipmentCheckAuraImportModel
{
    internal string aura_id { get; init; } = "";
    internal string replacement_group_id { get; init; } = "";
    internal int radius { get; init; }
    internal bool self_only { get; init; }
    internal int attack_bonus { get; init; }
    internal int save_bonus { get; init; }
    internal string environment_tag { get; init; } = "";
    internal string required_status_id { get; init; } = "";
    internal IReadOnlyList<string> attack_target_creature_tags { get; init; } = Array.Empty<string>();
    internal IReadOnlyList<string> save_tags { get; init; } = Array.Empty<string>();
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentCheckAuraImportModel FromDto(EquipmentCheckAuraJsonDto value) => new()
    {
        aura_id = value.AuraId ?? "", replacement_group_id = value.ReplacementGroupId ?? "",
        radius = value.Radius, self_only = value.SelfOnly,
        attack_bonus = value.AttackBonus, save_bonus = value.SaveBonus,
        environment_tag = value.EnvironmentTag ?? "", required_status_id = value.RequiredStatusId ?? "",
        attack_target_creature_tags = MapStringNames(value.AttackTargetCreatureTags),
        save_tags = MapStringNames(value.SaveTags),
    };
    private static EquipmentCheckAuraJsonDto ToDto(EquipmentCheckAuraImportModel value) => new()
    {
        AuraId = value.aura_id, ReplacementGroupId = value.replacement_group_id,
        Radius = value.radius, SelfOnly = value.self_only,
        AttackBonus = value.attack_bonus, SaveBonus = value.save_bonus,
        EnvironmentTag = value.environment_tag, RequiredStatusId = value.required_status_id,
        AttackTargetCreatureTags = value.attack_target_creature_tags,
        SaveTags = value.save_tags,
    };
}
