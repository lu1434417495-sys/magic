#nullable enable
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class CoordinatedWeaponAttacksActionPayloadJsonDto
{
    [JsonPropertyName("actor_selector"), JsonRequired]
    public string ActorSelector { get; init; } = "";
    [JsonPropertyName("target_selector"), JsonRequired]
    public string TargetSelector { get; init; } = "";
    [JsonPropertyName("actor_radius"), JsonRequired]
    public int ActorRadius { get; init; }
    [JsonPropertyName("min_actors"), JsonRequired]
    public int MinActors { get; init; }
    [JsonPropertyName("max_actors"), JsonRequired]
    public int MaxActors { get; init; }
    [JsonPropertyName("require_actor_weapon_range"), JsonRequired]
    public bool RequireActorWeaponRange { get; init; }
    [JsonPropertyName("require_actor_line_of_sight"), JsonRequired]
    public bool RequireActorLineOfSight { get; init; }
    [JsonPropertyName("required_source_status_id")]
    public string RequiredSourceStatusId { get; init; } = "";
}

internal sealed class CoordinatedWeaponAttacksActionPayloadImportModel : IEquipmentAbilityActionPayloadImportModel
{
    internal string actor_selector { get; init; } = "";
    internal string target_selector { get; init; } = "";
    internal int actor_radius { get; init; }
    internal int min_actors { get; init; }
    internal int max_actors { get; init; }
    internal bool require_actor_weapon_range { get; init; }
    internal bool require_actor_line_of_sight { get; init; }
    internal string required_source_status_id { get; init; } = "";
}
