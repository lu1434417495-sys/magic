#nullable enable
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PrepareCommandSupportActionPayloadJsonDto
{
    [JsonPropertyName("preparation_kind"), JsonRequired]
    public string PreparationKind { get; init; } = "";

    [JsonPropertyName("duration_tu"), JsonRequired]
    public int DurationTu { get; init; }

    [JsonPropertyName("attack_roll_bonus")]
    public int AttackRollBonus { get; init; }

    [JsonPropertyName("replacement_group_id"), JsonRequired]
    public string ReplacementGroupId { get; init; } = "";
}

internal sealed class PrepareCommandSupportActionPayloadImportModel
    : IEquipmentAbilityActionPayloadImportModel
{
    internal string preparation_kind { get; init; } = "";
    internal int duration_tu { get; init; }
    internal int attack_roll_bonus { get; init; }
    internal string replacement_group_id { get; init; } = "";
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static PrepareCommandSupportActionPayloadImportModel
        FromPrepareCommandSupportDto(
            PrepareCommandSupportActionPayloadJsonDto value
        ) => new()
        {
            preparation_kind = value?.PreparationKind ?? "",
            duration_tu = value?.DurationTu ?? 0,
            attack_roll_bonus = value?.AttackRollBonus ?? 0,
            replacement_group_id = value?.ReplacementGroupId ?? "",
        };

    internal static PrepareCommandSupportActionPayloadJsonDto
        ToPrepareCommandSupportDto(
            PrepareCommandSupportActionPayloadImportModel value
        ) => new()
        {
            PreparationKind = value?.preparation_kind ?? "",
            DurationTu = value?.duration_tu ?? 0,
            AttackRollBonus = value?.attack_roll_bonus ?? 0,
            ReplacementGroupId = value?.replacement_group_id ?? "",
        };
}
