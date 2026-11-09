#nullable enable
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentRetaliationJsonDto
{
    [JsonPropertyName("reaction_id")]
    public string ReactionId { get; init; } = "";
    [JsonPropertyName("replacement_group_id")]
    public string ReplacementGroupId { get; init; } = "";
    [JsonPropertyName("priority")]
    public int Priority { get; init; }
    [JsonPropertyName("requires_melee_hit")]
    public bool RequiresMeleeHit { get; init; }
    [JsonPropertyName("require_actual_hp_loss")]
    public bool RequireActualHpLoss { get; init; }
    [JsonPropertyName("radius")]
    public int Radius { get; init; }
    [JsonPropertyName("target_team_filter")]
    public string TargetTeamFilter { get; init; } = "";
    [JsonPropertyName("damage_dice_count")]
    public int DamageDiceCount { get; init; }
    [JsonPropertyName("damage_dice_sides")]
    public int DamageDiceSides { get; init; }
    [JsonPropertyName("damage_tag")]
    public string DamageTag { get; init; } = "";
    [JsonPropertyName("usage_key")]
    public string UsageKey { get; init; } = "";
    [JsonPropertyName("usage_period_kind")]
    public string UsagePeriodKind { get; init; } = "";
    [JsonPropertyName("max_uses_per_period")]
    public int MaxUsesPerPeriod { get; init; }
    [JsonPropertyName("target_cooldown_tu")]
    public int TargetCooldownTu { get; init; }
    [JsonPropertyName("mitigation_bypass_required_trait_id")]
    public string MitigationBypassRequiredTraitId { get; init; } = "";
}

internal sealed class EquipmentRetaliationImportModel
{
    internal string reaction_id { get; init; } = "";
    internal string replacement_group_id { get; init; } = "";
    internal int priority { get; init; }
    internal bool requires_melee_hit { get; init; }
    internal bool require_actual_hp_loss { get; init; }
    internal int radius { get; init; }
    internal string target_team_filter { get; init; } = "";
    internal int damage_dice_count { get; init; }
    internal int damage_dice_sides { get; init; }
    internal string damage_tag { get; init; } = "";
    internal string usage_key { get; init; } = "";
    internal string usage_period_kind { get; init; } = "";
    internal int max_uses_per_period { get; init; }
    internal int target_cooldown_tu { get; init; }
    internal string mitigation_bypass_required_trait_id { get; init; } = "";
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentRetaliationImportModel FromDto(EquipmentRetaliationJsonDto value) =>
        new()
        {
            reaction_id = value.ReactionId ?? "",
            replacement_group_id = value.ReplacementGroupId ?? "",
            priority = value.Priority,
            requires_melee_hit = value.RequiresMeleeHit,
            require_actual_hp_loss = value.RequireActualHpLoss,
            radius = value.Radius,
            target_team_filter = value.TargetTeamFilter ?? "",
            damage_dice_count = value.DamageDiceCount,
            damage_dice_sides = value.DamageDiceSides,
            damage_tag = value.DamageTag ?? "",
            usage_key = value.UsageKey ?? "",
            usage_period_kind = value.UsagePeriodKind ?? "",
            max_uses_per_period = value.MaxUsesPerPeriod,
            target_cooldown_tu = value.TargetCooldownTu,
            mitigation_bypass_required_trait_id = value.MitigationBypassRequiredTraitId ?? "",
        };

    private static EquipmentRetaliationJsonDto ToDto(EquipmentRetaliationImportModel value) =>
        new()
        {
            ReactionId = value.reaction_id,
            ReplacementGroupId = value.replacement_group_id,
            Priority = value.priority,
            RequiresMeleeHit = value.requires_melee_hit,
            RequireActualHpLoss = value.require_actual_hp_loss,
            Radius = value.radius,
            TargetTeamFilter = value.target_team_filter,
            DamageDiceCount = value.damage_dice_count,
            DamageDiceSides = value.damage_dice_sides,
            DamageTag = value.damage_tag,
            UsageKey = value.usage_key,
            UsagePeriodKind = value.usage_period_kind,
            MaxUsesPerPeriod = value.max_uses_per_period,
            TargetCooldownTu = value.target_cooldown_tu,
            MitigationBypassRequiredTraitId = value.mitigation_bypass_required_trait_id,
        };
}
