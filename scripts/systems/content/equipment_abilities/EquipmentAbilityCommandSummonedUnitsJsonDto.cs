#nullable enable

using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class CommandSummonedUnitsActionPayloadJsonDto
{
    [JsonPropertyName("source_binding_id"), JsonRequired]
    public string SourceBindingId { get; init; } = "";

    [JsonPropertyName("state_key"), JsonRequired]
    public string StateKey { get; init; } = "";

    [JsonPropertyName("target_selector"), JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("maximum_target_range"), JsonRequired]
    public int MaximumTargetRange { get; init; }

    [JsonPropertyName("requires_source_los"), JsonRequired]
    public bool RequiresSourceLos { get; init; }
}
