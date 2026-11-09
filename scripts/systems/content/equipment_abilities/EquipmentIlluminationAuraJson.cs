#nullable enable
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentIlluminationAuraJsonDto
{
    [JsonPropertyName("aura_id"), JsonRequired] public string AuraId { get; init; } = "";
    [JsonPropertyName("radius"), JsonRequired] public int Radius { get; init; }
    [JsonPropertyName("require_line_of_sight")] public bool RequireLineOfSight { get; init; } = true;
    [JsonPropertyName("suppress_magical_darkness")] public bool SuppressMagicalDarkness { get; init; }
}

internal sealed class EquipmentIlluminationAuraImportModel
{
    internal string aura_id { get; init; } = "";
    internal int radius { get; init; }
    internal bool require_line_of_sight { get; init; } = true;
    internal bool suppress_magical_darkness { get; init; }
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static EquipmentIlluminationAuraImportModel FromDto(EquipmentIlluminationAuraJsonDto x) => new()
    {
        aura_id = x.AuraId, radius = x.Radius,
        require_line_of_sight = x.RequireLineOfSight, suppress_magical_darkness = x.SuppressMagicalDarkness,
    };
    internal static EquipmentIlluminationAuraJsonDto ToDto(EquipmentIlluminationAuraImportModel x) => new()
    {
        AuraId = x.aura_id, Radius = x.radius,
        RequireLineOfSight = x.require_line_of_sight, SuppressMagicalDarkness = x.suppress_magical_darkness,
    };
}
