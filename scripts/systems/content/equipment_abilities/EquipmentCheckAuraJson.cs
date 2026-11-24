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
    [JsonPropertyName("radius")]
    public int Radius { get; init; }
    [JsonPropertyName("self_only")]
    public bool SelfOnly { get; init; }
    [JsonPropertyName("exclude_source_unit")]
    public bool ExcludeSourceUnit { get; init; }
    [JsonPropertyName("attack_bonus")]
    public int AttackBonus { get; init; }
    [JsonPropertyName("save_bonus")]
    public int SaveBonus { get; init; }
    [JsonPropertyName("armor_class_bonus")]
    public int ArmorClassBonus { get; init; }
    [JsonPropertyName("damage_reduction")]
    public int DamageReduction { get; init; }
    [JsonPropertyName("require_line_of_sight")]
    public bool RequireLineOfSight { get; init; }
    [JsonPropertyName("require_stationary")]
    public bool RequireStationary { get; init; }
    [JsonPropertyName("attack_target_lower_cr")]
    public bool AttackTargetLowerCr { get; init; }
    [JsonPropertyName("hostile_armor_class_penalty")]
    public int HostileArmorClassPenalty { get; init; }
    [JsonPropertyName("hostile_attack_penalty")]
    public int HostileAttackPenalty { get; init; }
    [JsonPropertyName("hostile_target_lower_cr")]
    public bool HostileTargetLowerCr { get; init; }
    [JsonPropertyName("environment_tag")]
    public string EnvironmentTag { get; set; } = "";
    [JsonPropertyName("required_status_id")]
    public string RequiredStatusId { get; set; } = "";
    [JsonPropertyName("attack_target_creature_tags")]
    public IReadOnlyList<string> AttackTargetCreatureTags { get; set; } = Array.Empty<string>();
    [JsonPropertyName("hostile_creature_tags")]
    public IReadOnlyList<string> HostileCreatureTags { get; set; } = Array.Empty<string>();
    [JsonPropertyName("damage_tags")]
    public IReadOnlyList<string> DamageTags { get; set; } = Array.Empty<string>();
    [JsonPropertyName("save_tags")]
    public IReadOnlyList<string> SaveTags { get; set; } = Array.Empty<string>();
}

internal sealed class EquipmentCheckAuraImportModel
{
    internal string aura_id { get; init; } = "";
    internal string replacement_group_id { get; init; } = "";
    internal int radius { get; init; }
    internal bool self_only { get; init; }
    internal bool exclude_source_unit { get; init; }
    internal int attack_bonus { get; init; }
    internal int save_bonus { get; init; }
    internal int armor_class_bonus { get; init; }
    internal int damage_reduction { get; init; }
    internal bool require_line_of_sight { get; init; }
    internal bool require_stationary { get; init; }
    internal bool attack_target_lower_cr { get; init; }
    internal int hostile_armor_class_penalty { get; init; }
    internal int hostile_attack_penalty { get; init; }
    internal bool hostile_target_lower_cr { get; init; }
    internal string environment_tag { get; init; } = "";
    internal string required_status_id { get; init; } = "";
    internal IReadOnlyList<string> attack_target_creature_tags { get; init; } = Array.Empty<string>();
    internal IReadOnlyList<string> hostile_creature_tags { get; init; } = Array.Empty<string>();
    internal IReadOnlyList<string> damage_tags { get; init; } = Array.Empty<string>();
    internal IReadOnlyList<string> save_tags { get; init; } = Array.Empty<string>();
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentCheckAuraImportModel FromDto(EquipmentCheckAuraJsonDto value) => new()
    {
        aura_id = value.AuraId ?? "", replacement_group_id = value.ReplacementGroupId ?? "",
        radius = value.Radius, self_only = value.SelfOnly, exclude_source_unit = value.ExcludeSourceUnit,
        attack_bonus = value.AttackBonus, save_bonus = value.SaveBonus,
        armor_class_bonus = value.ArmorClassBonus, damage_reduction = value.DamageReduction,
        require_line_of_sight = value.RequireLineOfSight,
        require_stationary = value.RequireStationary,
        attack_target_lower_cr = value.AttackTargetLowerCr,
        hostile_armor_class_penalty = value.HostileArmorClassPenalty,
        hostile_attack_penalty = value.HostileAttackPenalty,
        hostile_target_lower_cr = value.HostileTargetLowerCr,
        environment_tag = value.EnvironmentTag ?? "", required_status_id = value.RequiredStatusId ?? "",
        attack_target_creature_tags = MapStringNames(value.AttackTargetCreatureTags),
        hostile_creature_tags = MapStringNames(value.HostileCreatureTags),
        damage_tags = MapStringNames(value.DamageTags),
        save_tags = MapStringNames(value.SaveTags),
    };
    private static EquipmentCheckAuraJsonDto ToDto(EquipmentCheckAuraImportModel value) => new()
    {
        AuraId = value.aura_id, ReplacementGroupId = value.replacement_group_id,
        Radius = value.radius, SelfOnly = value.self_only, ExcludeSourceUnit = value.exclude_source_unit,
        AttackBonus = value.attack_bonus, SaveBonus = value.save_bonus,
        ArmorClassBonus = value.armor_class_bonus, DamageReduction = value.damage_reduction,
        RequireLineOfSight = value.require_line_of_sight,
        RequireStationary = value.require_stationary,
        AttackTargetLowerCr = value.attack_target_lower_cr,
        HostileArmorClassPenalty = value.hostile_armor_class_penalty,
        HostileAttackPenalty = value.hostile_attack_penalty,
        HostileTargetLowerCr = value.hostile_target_lower_cr,
        EnvironmentTag = value.environment_tag, RequiredStatusId = value.required_status_id,
        AttackTargetCreatureTags = value.attack_target_creature_tags,
        HostileCreatureTags = value.hostile_creature_tags,
        DamageTags = value.damage_tags,
        SaveTags = value.save_tags,
    };
}
