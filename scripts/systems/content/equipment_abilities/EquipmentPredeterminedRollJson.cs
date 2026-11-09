#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentPredeterminedRollProfileJsonDto
{
    [JsonPropertyName("kind")]
    [JsonRequired]
    public string Kind { get; init; } = "";

    [JsonPropertyName("profile_id")]
    [JsonRequired]
    public string ProfileId { get; init; } = "";

    [JsonPropertyName("pool_id")]
    [JsonRequired]
    public string PoolId { get; init; } = "";

    [JsonPropertyName("display_name")]
    [JsonRequired]
    public string DisplayName { get; init; } = "";

    [JsonPropertyName("priority")]
    [JsonRequired]
    public int Priority { get; init; }

    [JsonPropertyName("range")]
    [JsonRequired]
    public int Range { get; init; }

    [JsonPropertyName("duration_tu")]
    [JsonRequired]
    public int DurationTu { get; init; }

    [JsonPropertyName("slots")]
    [JsonRequired]
    public IReadOnlyList<EquipmentPredeterminedRollSlotJsonDto> Slots { get; init; } =
        Array.Empty<EquipmentPredeterminedRollSlotJsonDto>();

    [JsonPropertyName("natural_roll")]
    [JsonRequired]
    public int NaturalRoll { get; init; }

    [JsonPropertyName("mp_recovery")]
    [JsonRequired]
    public int MpRecovery { get; init; }

    [JsonPropertyName("allow_enemy_save")]
    [JsonRequired]
    public bool AllowEnemySave { get; init; }

    [JsonPropertyName("usage_group_id")]
    [JsonRequired]
    public string UsageGroupId { get; init; } = "";

    [JsonPropertyName("usage_period_kind")]
    [JsonRequired]
    public string UsagePeriodKind { get; init; } = "";

    [JsonPropertyName("max_uses_per_period")]
    [JsonRequired]
    public int MaxUsesPerPeriod { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentPredeterminedRollSlotJsonDto
{
    [JsonPropertyName("slot_id")]
    [JsonRequired]
    public string SlotId { get; init; } = "";

    [JsonPropertyName("natural_roll")]
    [JsonRequired]
    public int NaturalRoll { get; init; }
}
