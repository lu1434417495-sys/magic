#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentSpatialProfileJsonDto
{
    [JsonPropertyName("profile_id")] public string ProfileId { get; init; } = "";
    [JsonPropertyName("group_id")] public string GroupId { get; init; } = "";
    [JsonPropertyName("kind")] public string Kind { get; init; } = "";
    [JsonPropertyName("activation_skill_id")] public string ActivationSkillId { get; init; } = "";
    [JsonPropertyName("end_skill_id")] public string EndSkillId { get; init; } = "";
    [JsonPropertyName("status_id")] public string StatusId { get; init; } = "";
    [JsonPropertyName("duration_tu")] public int DurationTu { get; init; }
    [JsonPropertyName("cooldown_tu")] public int CooldownTu { get; init; }
    [JsonPropertyName("radius")] public int Radius { get; init; }
    [JsonPropertyName("uses_per_battle")] public int UsesPerBattle { get; init; }
    [JsonPropertyName("check_interval_tu")] public int CheckIntervalTu { get; init; }
    [JsonPropertyName("save_dc")] public int SaveDc { get; init; }
    [JsonPropertyName("check_status_duration_tu")] public int CheckStatusDurationTu { get; init; }
    [JsonPropertyName("damage_percent")] public int DamagePercent { get; init; }
}
internal sealed class EquipmentSpatialProfileImportModel
{
    internal string profile_id { get; init; } = "";
    internal string group_id { get; init; } = "";
    internal string kind { get; init; } = "";
    internal string activation_skill_id { get; init; } = "";
    internal string end_skill_id { get; init; } = "";
    internal string status_id { get; init; } = "";
    internal int duration_tu { get; init; }
    internal int cooldown_tu { get; init; }
    internal int radius { get; init; }
    internal int uses_per_battle { get; init; }
    internal int check_interval_tu { get; init; }
    internal int save_dc { get; init; }
    internal int check_status_duration_tu { get; init; }
    internal int damage_percent { get; init; }
}
internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static EquipmentSpatialProfileImportModel FromSpatialProfileDto(EquipmentSpatialProfileJsonDto x) => new()
    {
        profile_id = x.ProfileId,
        group_id = x.GroupId,
        kind = x.Kind,
        activation_skill_id = x.ActivationSkillId,
        end_skill_id = x.EndSkillId,
        status_id = x.StatusId,
        duration_tu = x.DurationTu,
        cooldown_tu = x.CooldownTu,
        radius = x.Radius,
        uses_per_battle = x.UsesPerBattle,
        check_interval_tu = x.CheckIntervalTu,
        save_dc = x.SaveDc,
        check_status_duration_tu = x.CheckStatusDurationTu,
        damage_percent = x.DamagePercent,
    };
    internal static EquipmentSpatialProfileJsonDto ToSpatialProfileDto(EquipmentSpatialProfileImportModel x) => new()
    {
        ProfileId = x.profile_id,
        GroupId = x.group_id,
        Kind = x.kind,
        ActivationSkillId = x.activation_skill_id,
        EndSkillId = x.end_skill_id,
        StatusId = x.status_id,
        DurationTu = x.duration_tu,
        CooldownTu = x.cooldown_tu,
        Radius = x.radius,
        UsesPerBattle = x.uses_per_battle,
        CheckIntervalTu = x.check_interval_tu,
        SaveDc = x.save_dc,
        CheckStatusDurationTu = x.check_status_duration_tu,
        DamagePercent = x.damage_percent,
    };
}
