#nullable enable
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentRescueRelocationJsonDto
{
    [JsonPropertyName("relocation_id"), JsonRequired]
    public string RelocationId { get; init; } = "";
    [JsonPropertyName("damage_tag"), JsonRequired]
    public string DamageTag { get; init; } = "";
    [JsonPropertyName("radius"), JsonRequired]
    public int Radius { get; init; }
    [JsonPropertyName("usage_period_kind"), JsonRequired]
    public string UsagePeriodKind { get; init; } = "";
    [JsonPropertyName("max_uses_per_period"), JsonRequired]
    public int MaxUsesPerPeriod { get; init; }
    [JsonPropertyName("usage_key"), JsonRequired]
    public string UsageKey { get; init; } = "";
}

internal sealed class EquipmentRescueRelocationImportModel
{
    internal string relocation_id { get; init; } = "";
    internal string damage_tag { get; init; } = "";
    internal int radius { get; init; }
    internal string usage_period_kind { get; init; } = "";
    internal int max_uses_per_period { get; init; }
    internal string usage_key { get; init; } = "";
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentRescueRelocationImportModel FromDto(EquipmentRescueRelocationJsonDto value) => new()
    {
        relocation_id = value.RelocationId, damage_tag = value.DamageTag, radius = value.Radius,
        usage_period_kind = value.UsagePeriodKind, max_uses_per_period = value.MaxUsesPerPeriod,
        usage_key = value.UsageKey,
    };
    private static EquipmentRescueRelocationJsonDto ToDto(EquipmentRescueRelocationImportModel value) => new()
    {
        RelocationId = value.relocation_id, DamageTag = value.damage_tag, Radius = value.radius,
        UsagePeriodKind = value.usage_period_kind, MaxUsesPerPeriod = value.max_uses_per_period,
        UsageKey = value.usage_key,
    };
}
