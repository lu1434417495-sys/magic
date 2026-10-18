#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentMovingAreaJsonDto
{
    [JsonPropertyName("area_id")]
    public string AreaId { get; init; } = "";
    [JsonPropertyName("activation_skill_id")]
    public string ActivationSkillId { get; init; } = "";
    [JsonPropertyName("required_trait_id")]
    public string RequiredTraitId { get; init; } = "";
    [JsonPropertyName("required_status_id")]
    public string RequiredStatusId { get; init; } = "";
    [JsonPropertyName("activated_source_status_id")]
    public string ActivatedSourceStatusId { get; init; } = "";
    [JsonPropertyName("replacement_group_id")]
    public string ReplacementGroupId { get; init; } = "";
    [JsonPropertyName("priority")]
    public int Priority { get; init; }
    [JsonPropertyName("radius")]
    public int Radius { get; init; }
    [JsonPropertyName("duration_tu")]
    public int DurationTu { get; init; }
    [JsonPropertyName("contact_interval_tu")]
    public int ContactIntervalTu { get; init; }
    [JsonPropertyName("target_team_filter")]
    public string TargetTeamFilter { get; init; } = "";
    [JsonPropertyName("damage_dice_count")]
    public int DamageDiceCount { get; init; }
    [JsonPropertyName("damage_dice_sides")]
    public int DamageDiceSides { get; init; }
    [JsonPropertyName("damage_tag")]
    public string DamageTag { get; init; } = "";
    [JsonPropertyName("requires_save")]
    public bool RequiresSave { get; init; }
    [JsonPropertyName("save_ability")]
    public string SaveAbility { get; init; } = "";
    [JsonPropertyName("save_tag")]
    public string SaveTag { get; init; } = "";
    [JsonPropertyName("save_dc_mode")]
    public string SaveDcMode { get; init; } = "";
    [JsonPropertyName("save_dc_source_ability")]
    public string SaveDcSourceAbility { get; init; } = "";
    [JsonPropertyName("save_dc_bonus")]
    public int SaveDcBonus { get; init; }
    [JsonPropertyName("half_damage_on_save_success")]
    public bool HalfDamageOnSaveSuccess { get; init; }
    [JsonPropertyName("ignore_half_resistance")]
    public bool IgnoreHalfResistance { get; init; }
    [JsonPropertyName("save_failure_status_id")]
    public string SaveFailureStatusId { get; init; } = "";
    [JsonPropertyName("save_failure_status_duration_tu")]
    public int SaveFailureStatusDurationTu { get; init; }
    [JsonPropertyName("movement_capacity_delta")]
    public int MovementCapacityDelta { get; init; }
    [JsonPropertyName("source_armor_class_bonus")]
    public int SourceArmorClassBonus { get; init; }
}
internal sealed class EquipmentMovingAreaImportModel
{
    internal string area_id { get; init; } = "";
    internal string activation_skill_id { get; init; } = "";
    internal string required_trait_id { get; init; } = "";
    internal string required_status_id { get; init; } = "";
    internal string activated_source_status_id { get; init; } = "";
    internal string replacement_group_id { get; init; } = "";
    internal int priority { get; init; }
    internal int radius { get; init; }
    internal int duration_tu { get; init; }
    internal int contact_interval_tu { get; init; }
    internal string target_team_filter { get; init; } = "";
    internal int damage_dice_count { get; init; }
    internal int damage_dice_sides { get; init; }
    internal string damage_tag { get; init; } = "";
    internal bool requires_save { get; init; }
    internal string save_ability { get; init; } = "";
    internal string save_tag { get; init; } = "";
    internal string save_dc_mode { get; init; } = "";
    internal string save_dc_source_ability { get; init; } = "";
    internal int save_dc_bonus { get; init; }
    internal bool half_damage_on_save_success { get; init; }
    internal bool ignore_half_resistance { get; init; }
    internal string save_failure_status_id { get; init; } = "";
    internal int save_failure_status_duration_tu { get; init; }
    internal int movement_capacity_delta { get; init; }
    internal int source_armor_class_bonus { get; init; }
}
internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentMovingAreaImportModel FromDto(EquipmentMovingAreaJsonDto v) => new()
    {
        area_id = v.AreaId,
        activation_skill_id = v.ActivationSkillId,
        required_trait_id = v.RequiredTraitId ?? "",
        required_status_id = v.RequiredStatusId ?? "",
        activated_source_status_id = v.ActivatedSourceStatusId ?? "",
        replacement_group_id = v.ReplacementGroupId,
        priority = v.Priority,
        radius = v.Radius,
        duration_tu = v.DurationTu,
        contact_interval_tu = v.ContactIntervalTu,
        target_team_filter = v.TargetTeamFilter,
        damage_dice_count = v.DamageDiceCount,
        damage_dice_sides = v.DamageDiceSides,
        damage_tag = v.DamageTag,
        requires_save = v.RequiresSave,
        save_ability = v.SaveAbility ?? "",
        save_tag = v.SaveTag ?? "",
        save_dc_mode = v.SaveDcMode ?? "",
        save_dc_source_ability = v.SaveDcSourceAbility ?? "",
        save_dc_bonus = v.SaveDcBonus,
        half_damage_on_save_success = v.HalfDamageOnSaveSuccess,
        ignore_half_resistance = v.IgnoreHalfResistance,
        save_failure_status_id = v.SaveFailureStatusId ?? "",
        save_failure_status_duration_tu = v.SaveFailureStatusDurationTu,
        movement_capacity_delta = v.MovementCapacityDelta,
        source_armor_class_bonus = v.SourceArmorClassBonus,
    };
    private static EquipmentMovingAreaJsonDto ToDto(EquipmentMovingAreaImportModel v) => new()
    {
        AreaId = v.area_id,
        ActivationSkillId = v.activation_skill_id,
        RequiredTraitId = v.required_trait_id,
        RequiredStatusId = v.required_status_id,
        ActivatedSourceStatusId = v.activated_source_status_id,
        ReplacementGroupId = v.replacement_group_id,
        Priority = v.priority,
        Radius = v.radius,
        DurationTu = v.duration_tu,
        ContactIntervalTu = v.contact_interval_tu,
        TargetTeamFilter = v.target_team_filter,
        DamageDiceCount = v.damage_dice_count,
        DamageDiceSides = v.damage_dice_sides,
        DamageTag = v.damage_tag,
        RequiresSave = v.requires_save,
        SaveAbility = v.save_ability,
        SaveTag = v.save_tag,
        SaveDcMode = v.save_dc_mode,
        SaveDcSourceAbility = v.save_dc_source_ability,
        SaveDcBonus = v.save_dc_bonus,
        HalfDamageOnSaveSuccess = v.half_damage_on_save_success,
        IgnoreHalfResistance = v.ignore_half_resistance,
        SaveFailureStatusId = v.save_failure_status_id,
        SaveFailureStatusDurationTu = v.save_failure_status_duration_tu,
        MovementCapacityDelta = v.movement_capacity_delta,
        SourceArmorClassBonus = v.source_armor_class_bonus,
    };
}
