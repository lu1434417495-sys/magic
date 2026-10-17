#nullable enable
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentIncomingDamageConversionJsonDto
{
    [JsonPropertyName("conversion_id"), JsonRequired]
    public string ConversionId { get; init; } = "";
    [JsonPropertyName("from_damage_tag"), JsonRequired]
    public string FromDamageTag { get; init; } = "";
    [JsonPropertyName("to_damage_tag"), JsonRequired]
    public string ToDamageTag { get; init; } = "";
    [JsonPropertyName("converted_percent_basis_points"), JsonRequired]
    public int ConvertedPercentBasisPoints { get; init; }
    [JsonPropertyName("priority"), JsonRequired]
    public int Priority { get; init; }
    [JsonPropertyName("main_direct_only"), JsonRequired]
    public bool MainDirectOnly { get; init; }
    [JsonPropertyName("chance_basis_points"), JsonRequired]
    public int ChanceBasisPoints { get; init; }
    [JsonPropertyName("usage_period_kind"), JsonRequired]
    public string UsagePeriodKind { get; init; } = "";
    [JsonPropertyName("max_uses_per_period"), JsonRequired]
    public int MaxUsesPerPeriod { get; init; }
    [JsonPropertyName("usage_key"), JsonRequired]
    public string UsageKey { get; init; } = "";
}

internal sealed class EquipmentIncomingDamageConversionImportModel
{
    internal string conversion_id { get; init; } = "";
    internal string from_damage_tag { get; init; } = "";
    internal string to_damage_tag { get; init; } = "";
    internal int converted_percent_basis_points { get; init; }
    internal int priority { get; init; }
    internal bool main_direct_only { get; init; }
    internal int chance_basis_points { get; init; }
    internal string usage_period_kind { get; init; } = "";
    internal int max_uses_per_period { get; init; }
    internal string usage_key { get; init; } = "";
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentIncomingDamageConversionImportModel FromDto(EquipmentIncomingDamageConversionJsonDto value) => new()
    {
        conversion_id = value.ConversionId,
        from_damage_tag = value.FromDamageTag,
        to_damage_tag = value.ToDamageTag,
        converted_percent_basis_points = value.ConvertedPercentBasisPoints,
        priority = value.Priority,
        main_direct_only = value.MainDirectOnly,
        chance_basis_points = value.ChanceBasisPoints,
        usage_period_kind = value.UsagePeriodKind,
        max_uses_per_period = value.MaxUsesPerPeriod,
        usage_key = value.UsageKey,
    };

    private static EquipmentIncomingDamageConversionJsonDto ToDto(EquipmentIncomingDamageConversionImportModel value) => new()
    {
        ConversionId = value.conversion_id,
        FromDamageTag = value.from_damage_tag,
        ToDamageTag = value.to_damage_tag,
        ConvertedPercentBasisPoints = value.converted_percent_basis_points,
        Priority = value.priority,
        MainDirectOnly = value.main_direct_only,
        ChanceBasisPoints = value.chance_basis_points,
        UsagePeriodKind = value.usage_period_kind,
        MaxUsesPerPeriod = value.max_uses_per_period,
        UsageKey = value.usage_key,
    };
}
