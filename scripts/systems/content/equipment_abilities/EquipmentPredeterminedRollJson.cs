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
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("priority")]
    [JsonRequired]
    public int Priority { get; init; }

    [JsonPropertyName("range")]
    public int Range { get; init; }

    [JsonPropertyName("duration_tu")]
    public int DurationTu { get; init; }

    [JsonPropertyName("slots")]
    public IReadOnlyList<EquipmentPredeterminedRollSlotJsonDto> Slots { get; set; } =
        Array.Empty<EquipmentPredeterminedRollSlotJsonDto>();

    [JsonPropertyName("natural_roll")]
    public int NaturalRoll { get; init; }

    [JsonPropertyName("mp_recovery")]
    public int MpRecovery { get; init; }

    [JsonPropertyName("allow_enemy_save")]
    public bool AllowEnemySave { get; init; }

    [JsonPropertyName("usage_group_id")]
    public string UsageGroupId { get; set; } = "";

    [JsonPropertyName("usage_period_kind")]
    public string UsagePeriodKind { get; set; } = "";

    [JsonPropertyName("max_uses_per_period")]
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
