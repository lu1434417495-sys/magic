#nullable enable
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PrepareTargetedMovementActionPayloadJsonDto
{
    [JsonPropertyName("replacement_group_id"), JsonRequired]
    public string ReplacementGroupId { get; init; } = "";
    [JsonPropertyName("duration_tu"), JsonRequired]
    public int DurationTu { get; init; }
    [JsonPropertyName("actor_radius"), JsonRequired]
    public int ActorRadius { get; init; }
    [JsonPropertyName("max_other_allies"), JsonRequired]
    public int MaxOtherAllies { get; init; }
    [JsonPropertyName("include_source"), JsonRequired]
    public bool IncludeSource { get; init; }
    [JsonPropertyName("require_recipient"), JsonRequired]
    public bool RequireRecipient { get; init; }
    [JsonPropertyName("max_distance"), JsonRequired]
    public int MaxDistance { get; init; }
    [JsonPropertyName("enhanced_max_distance"), JsonRequired]
    public int EnhancedMaxDistance { get; init; }
    [JsonPropertyName("enhancement_status_id"), JsonRequired]
    public string EnhancementStatusId { get; init; } = "";
    [JsonPropertyName("required_source_trait_id"), JsonRequired]
    public string RequiredSourceTraitId { get; init; } = "";
}

internal sealed class PrepareTargetedMovementActionPayloadImportModel : IEquipmentAbilityActionPayloadImportModel
{
    internal string replacement_group_id { get; init; } = "";
    internal int duration_tu { get; init; }
    internal int actor_radius { get; init; }
    internal int max_other_allies { get; init; }
    internal bool include_source { get; init; }
    internal bool require_recipient { get; init; }
    internal int max_distance { get; init; }
    internal int enhanced_max_distance { get; init; }
    internal string enhancement_status_id { get; init; } = "";
    internal string required_source_trait_id { get; init; } = "";
}
