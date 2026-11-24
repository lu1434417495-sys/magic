#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ProfessionRankFeatureJsonDto
{
    [JsonPropertyName("feature_id"), JsonRequired] public string FeatureId { get; init; } = "";
    [JsonPropertyName("display_name"), JsonRequired] public string DisplayName { get; init; } = "";
    [JsonPropertyName("description"), JsonRequired] public string Description { get; init; } = "";
    // Match the current-schema omitted-default contract used by gear-set DTOs:
    // source-generated .NET 8 deserialization preserves initializers for setters.
    [JsonPropertyName("attribute_growth")] public IReadOnlyList<ProfessionAttributeGrowthJsonDto> AttributeGrowth { get; set; } = Array.Empty<ProfessionAttributeGrowthJsonDto>();
    [JsonPropertyName("physical_reduction")] public IReadOnlyList<ProfessionPhysicalReductionJsonDto> PhysicalReduction { get; set; } = Array.Empty<ProfessionPhysicalReductionJsonDto>();
    [JsonPropertyName("stamina_discount")] public IReadOnlyList<ProfessionStaminaDiscountJsonDto> StaminaDiscount { get; set; } = Array.Empty<ProfessionStaminaDiscountJsonDto>();
    [JsonPropertyName("save_bonus")] public IReadOnlyList<ProfessionSaveBonusJsonDto> SaveBonus { get; set; } = Array.Empty<ProfessionSaveBonusJsonDto>();
    [JsonPropertyName("low_health_recovery")] public IReadOnlyList<ProfessionLowHealthRecoveryJsonDto> LowHealthRecovery { get; set; } = Array.Empty<ProfessionLowHealthRecoveryJsonDto>();
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ProfessionAttributeGrowthJsonDto
{
    [JsonPropertyName("from_rank"), JsonRequired] public int FromRank { get; init; }
    [JsonPropertyName("to_rank"), JsonRequired] public int ToRank { get; init; }
    [JsonPropertyName("hp_per_rank"), JsonRequired] public int HpPerRank { get; init; }
    [JsonPropertyName("stamina_per_rank"), JsonRequired] public int StaminaPerRank { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ProfessionPhysicalReductionJsonDto
{
    [JsonPropertyName("min_rank"), JsonRequired] public int MinRank { get; init; }
    [JsonPropertyName("amount"), JsonRequired] public int Amount { get; init; }
    [JsonPropertyName("interval_tu"), JsonRequired] public int IntervalTu { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ProfessionStaminaDiscountJsonDto
{
    [JsonPropertyName("min_rank"), JsonRequired] public int MinRank { get; init; }
    [JsonPropertyName("percent"), JsonRequired] public int Percent { get; init; }
    [JsonPropertyName("required_skill_tag"), JsonRequired] public string RequiredSkillTag { get; init; } = "";
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ProfessionSaveBonusJsonDto
{
    [JsonPropertyName("min_rank"), JsonRequired] public int MinRank { get; init; }
    [JsonPropertyName("bonus"), JsonRequired] public int Bonus { get; init; }
    [JsonPropertyName("save_tags"), JsonRequired] public IReadOnlyList<string> SaveTags { get; init; } = Array.Empty<string>();
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ProfessionLowHealthRecoveryJsonDto
{
    [JsonPropertyName("min_rank"), JsonRequired] public int MinRank { get; init; }
    [JsonPropertyName("threshold_percent"), JsonRequired] public int ThresholdPercent { get; init; }
    [JsonPropertyName("hp"), JsonRequired] public int Hp { get; init; }
    [JsonPropertyName("stamina"), JsonRequired] public int Stamina { get; init; }
}
