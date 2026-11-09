#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class AuthoredMindReadFactsJsonDto
{
    [JsonPropertyName("emotion"), JsonRequired] public string Emotion { get; init; } = "";
    [JsonPropertyName("intent"), JsonRequired] public string Intent { get; init; } = "";
    [JsonPropertyName("memory_fragments"), JsonRequired] public IReadOnlyList<string> MemoryFragments { get; init; } = Array.Empty<string>();
    internal AuthoredMindReadFactsDefinition Project() => new(Emotion, Intent, MemoryFragments);
    internal bool IsValid() => Emotion != null && Intent != null && MemoryFragments != null
        && MemoryFragments.All(value => !string.IsNullOrWhiteSpace(value))
        && MemoryFragments.Distinct(StringComparer.Ordinal).Count() == MemoryFragments.Count;
}
