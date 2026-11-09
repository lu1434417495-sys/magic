#nullable enable
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAttackAttemptRetaliationJsonDto
{
    [JsonPropertyName("reaction_id")]
    public string ReactionId { get; init; } = "";
    [JsonPropertyName("priority")]
    public int Priority { get; init; }
    [JsonPropertyName("radius")]
    public int Radius { get; init; }
    [JsonPropertyName("target_team_filter")]
    public string TargetTeamFilter { get; init; } = "";
    [JsonPropertyName("chance_basis_points")]
    public int ChanceBasisPoints { get; init; }
    [JsonPropertyName("target_cooldown_tu")]
    public int TargetCooldownTu { get; init; }
    [JsonPropertyName("save_dc")]
    public int SaveDc { get; init; }
    [JsonPropertyName("save_dc_mode")]
    public string SaveDcMode { get; init; } = "";
    [JsonPropertyName("save_dc_source_ability")]
    public string SaveDcSourceAbility { get; init; } = "";
    [JsonPropertyName("save_dc_bonus")]
    public int SaveDcBonus { get; init; }
    [JsonPropertyName("save_ability")]
    public string SaveAbility { get; init; } = "";
    [JsonPropertyName("save_tag")]
    public string SaveTag { get; init; } = "";
    [JsonPropertyName("damage_dice_count")]
    public int DamageDiceCount { get; init; }
    [JsonPropertyName("damage_dice_sides")]
    public int DamageDiceSides { get; init; }
    [JsonPropertyName("damage_tag")]
    public string DamageTag { get; init; } = "";
    [JsonPropertyName("half_damage_on_save_success")]
    public bool HalfDamageOnSaveSuccess { get; init; }
}

internal sealed class EquipmentAttackAttemptRetaliationImportModel
{
    internal string reaction_id { get; init; } = "";
    internal int priority { get; init; }
    internal int radius { get; init; }
    internal string target_team_filter { get; init; } = "";
    internal int chance_basis_points { get; init; }
    internal int target_cooldown_tu { get; init; }
    internal int save_dc { get; init; }
    internal string save_dc_mode { get; init; } = "";
    internal string save_dc_source_ability { get; init; } = "";
    internal int save_dc_bonus { get; init; }
    internal string save_ability { get; init; } = "";
    internal string save_tag { get; init; } = "";
    internal int damage_dice_count { get; init; }
    internal int damage_dice_sides { get; init; }
    internal string damage_tag { get; init; } = "";
    internal bool half_damage_on_save_success { get; init; }
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentAttackAttemptRetaliationImportModel FromDto(
        EquipmentAttackAttemptRetaliationJsonDto value
    ) => new()
    {
        reaction_id = value.ReactionId ?? "",
        priority = value.Priority,
        radius = value.Radius,
        target_team_filter = value.TargetTeamFilter ?? "",
        chance_basis_points = value.ChanceBasisPoints,
        target_cooldown_tu = value.TargetCooldownTu,
        save_dc = value.SaveDc,
        save_dc_mode = value.SaveDcMode ?? "",
        save_dc_source_ability = value.SaveDcSourceAbility ?? "",
        save_dc_bonus = value.SaveDcBonus,
        save_ability = value.SaveAbility ?? "",
        save_tag = value.SaveTag ?? "",
        damage_dice_count = value.DamageDiceCount,
        damage_dice_sides = value.DamageDiceSides,
        damage_tag = value.DamageTag ?? "",
        half_damage_on_save_success = value.HalfDamageOnSaveSuccess,
    };

    private static EquipmentAttackAttemptRetaliationJsonDto ToDto(
        EquipmentAttackAttemptRetaliationImportModel value
    ) => new()
    {
        ReactionId = value.reaction_id,
        Priority = value.priority,
        Radius = value.radius,
        TargetTeamFilter = value.target_team_filter,
        ChanceBasisPoints = value.chance_basis_points,
        TargetCooldownTu = value.target_cooldown_tu,
        SaveDc = value.save_dc,
        SaveDcMode = value.save_dc_mode,
        SaveDcSourceAbility = value.save_dc_source_ability,
        SaveDcBonus = value.save_dc_bonus,
        SaveAbility = value.save_ability,
        SaveTag = value.save_tag,
        DamageDiceCount = value.damage_dice_count,
        DamageDiceSides = value.damage_dice_sides,
        DamageTag = value.damage_tag,
        HalfDamageOnSaveSuccess = value.half_damage_on_save_success,
    };
}
