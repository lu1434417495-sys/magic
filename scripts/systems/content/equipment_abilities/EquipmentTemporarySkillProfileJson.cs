#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentTemporarySkillProfileJsonDto
{
    [JsonPropertyName("profile_id"), JsonRequired] public string ProfileId { get; init; } = "";
    [JsonPropertyName("observation_radius"), JsonRequired] public int ObservationRadius { get; init; } = 0;
    [JsonPropertyName("observation_capacity"), JsonRequired] public int ObservationCapacity { get; init; } = 0;
    [JsonPropertyName("mode_gear_set_id"), JsonRequired] public string ModeGearSetId { get; init; } = "";
    [JsonPropertyName("mode_required_trait_id"), JsonRequired] public string ModeRequiredTraitId { get; init; } = "";
    [JsonPropertyName("mode_usage_id"), JsonRequired] public string ModeUsageId { get; init; } = "";
    [JsonPropertyName("mode_max_pages"), JsonRequired] public int ModeMaxPages { get; init; }
    [JsonPropertyName("allowed_skill_ids"), JsonRequired] public IReadOnlyList<string> AllowedSkillIds { get; init; } = Array.Empty<string>();
    [JsonPropertyName("actions"), JsonRequired] public IReadOnlyList<EquipmentTemporarySkillActionJsonDto> Actions { get; init; } = Array.Empty<EquipmentTemporarySkillActionJsonDto>();
}
internal sealed class EquipmentTemporarySkillProfileImportModel
{
    internal string profile_id { get; init; } = "";
    internal int observation_radius { get; init; } = 0;
    internal int observation_capacity { get; init; } = 0;
    internal string mode_gear_set_id { get; init; } = "";
    internal string mode_required_trait_id { get; init; } = "";
    internal string mode_usage_id { get; init; } = "";
    internal int mode_max_pages { get; init; }
    internal IReadOnlyList<string> allowed_skill_ids { get; init; } = Array.Empty<string>();
    internal IReadOnlyList<EquipmentTemporarySkillActionImportModel> actions { get; init; } = Array.Empty<EquipmentTemporarySkillActionImportModel>();
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentTemporarySkillActionJsonDto
{
    [JsonPropertyName("granted_action_id"), JsonRequired] public string GrantedActionId { get; init; } = "";
    [JsonPropertyName("kind"), JsonRequired] public string Kind { get; init; } = "";
    [JsonPropertyName("skill_id"), JsonRequired] public string SkillId { get; init; } = "";
    [JsonPropertyName("level"), JsonRequired] public int Level { get; init; } = 0;
    [JsonPropertyName("max_uses"), JsonRequired] public int MaxUses { get; init; } = 0;
    [JsonPropertyName("duration_tu"), JsonRequired] public int DurationTu { get; init; } = 0;
    [JsonPropertyName("upgrade_required_trait_id"), JsonRequired] public string UpgradeRequiredTraitId { get; init; } = "";
    [JsonPropertyName("upgraded_level"), JsonRequired] public int UpgradedLevel { get; init; } = 0;
    [JsonPropertyName("upgraded_max_uses"), JsonRequired] public int UpgradedMaxUses { get; init; } = 0;
    [JsonPropertyName("upgraded_duration_tu"), JsonRequired] public int UpgradedDurationTu { get; init; } = 0;
}
internal sealed class EquipmentTemporarySkillActionImportModel
{
    internal string granted_action_id { get; init; } = "";
    internal string kind { get; init; } = "";
    internal string skill_id { get; init; } = "";
    internal int level { get; init; } = 0;
    internal int max_uses { get; init; } = 0;
    internal int duration_tu { get; init; } = 0;
    internal string upgrade_required_trait_id { get; init; } = "";
    internal int upgraded_level { get; init; } = 0;
    internal int upgraded_max_uses { get; init; } = 0;
    internal int upgraded_duration_tu { get; init; } = 0;
}
internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static EquipmentTemporarySkillProfileImportModel FromTemporarySkillProfileDto(EquipmentTemporarySkillProfileJsonDto value) => new()
    {
        profile_id = value.ProfileId,
        observation_radius = value.ObservationRadius,
        observation_capacity = value.ObservationCapacity,
        mode_gear_set_id = value.ModeGearSetId, mode_required_trait_id = value.ModeRequiredTraitId,
        mode_usage_id = value.ModeUsageId, mode_max_pages = value.ModeMaxPages,
        allowed_skill_ids = value.AllowedSkillIds,
        actions = value.Actions.Select(FromTemporarySkillActionDto).ToArray(),
    };
    internal static EquipmentTemporarySkillProfileJsonDto ToTemporarySkillProfileDto(EquipmentTemporarySkillProfileImportModel value) => new()
    {
        ProfileId = value.profile_id,
        ObservationRadius = value.observation_radius,
        ObservationCapacity = value.observation_capacity,
        ModeGearSetId = value.mode_gear_set_id, ModeRequiredTraitId = value.mode_required_trait_id,
        ModeUsageId = value.mode_usage_id, ModeMaxPages = value.mode_max_pages,
        AllowedSkillIds = value.allowed_skill_ids,
        Actions = value.actions.Select(ToTemporarySkillActionDto).ToArray(),
    };
    internal static EquipmentTemporarySkillActionImportModel FromTemporarySkillActionDto(EquipmentTemporarySkillActionJsonDto value) => new()
    {
        granted_action_id = value.GrantedActionId,
        kind = value.Kind,
        skill_id = value.SkillId,
        level = value.Level,
        max_uses = value.MaxUses,
        duration_tu = value.DurationTu,
        upgrade_required_trait_id = value.UpgradeRequiredTraitId,
        upgraded_level = value.UpgradedLevel,
        upgraded_max_uses = value.UpgradedMaxUses,
        upgraded_duration_tu = value.UpgradedDurationTu,
    };
    internal static EquipmentTemporarySkillActionJsonDto ToTemporarySkillActionDto(EquipmentTemporarySkillActionImportModel value) => new()
    {
        GrantedActionId = value.granted_action_id,
        Kind = value.kind,
        SkillId = value.skill_id,
        Level = value.level,
        MaxUses = value.max_uses,
        DurationTu = value.duration_tu,
        UpgradeRequiredTraitId = value.upgrade_required_trait_id,
        UpgradedLevel = value.upgraded_level,
        UpgradedMaxUses = value.upgraded_max_uses,
        UpgradedDurationTu = value.upgraded_duration_tu,
    };
}
