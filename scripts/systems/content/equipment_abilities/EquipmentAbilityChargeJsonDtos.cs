#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentChargeProfileJsonDto
{
    [JsonPropertyName("profile_id")]
    public string ProfileId { get; init; } = "";
    [JsonPropertyName("pool_id")]
    public string PoolId { get; init; } = "";
    [JsonPropertyName("capacity")]
    public int Capacity { get; init; }
    [JsonPropertyName("initial_tokens")]
    public int InitialTokens { get; init; }
    [JsonPropertyName("move_min_distance")]
    public int MoveMinDistance { get; init; }
    [JsonPropertyName("move_cooldown_tu")]
    public int MoveCooldownTu { get; init; }
    [JsonPropertyName("incoming_damage_tag")]
    public string IncomingDamageTag { get; init; } = "";
    [JsonPropertyName("gain_on_hp_damage")]
    public bool GainOnHpDamage { get; init; }
    [JsonPropertyName("absorb_chance_basis_points")]
    public int AbsorbChanceBasisPoints { get; init; }
    [JsonPropertyName("allows_discharge")]
    public bool AllowsDischarge { get; init; }
    [JsonPropertyName("discharge_dice_count")]
    public int DischargeDiceCount { get; init; }
    [JsonPropertyName("discharge_dice_sides")]
    public int DischargeDiceSides { get; init; }
    [JsonPropertyName("discharge_damage_tag")]
    public string DischargeDamageTag { get; init; } = "";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentMeleeBurstJsonDto
{
    [JsonPropertyName("modifier_id")]
    public string ModifierId { get; init; } = "";
    [JsonPropertyName("damage_tag")]
    public string DamageTag { get; init; } = "";
    [JsonPropertyName("dice_count")]
    public int DiceCount { get; init; }
    [JsonPropertyName("dice_sides")]
    public int DiceSides { get; init; }
    [JsonPropertyName("usage_key")]
    public string UsageKey { get; init; } = "";
    [JsonPropertyName("usage_period")]
    public string UsagePeriod { get; init; } = "";
    [JsonPropertyName("max_uses")]
    public int MaxUses { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentDamageResonanceJsonDto
{
    [JsonPropertyName("modifier_id")]
    public string ModifierId { get; init; } = "";
    [JsonPropertyName("parent_damage_tag")]
    public string ParentDamageTag { get; init; } = "";
    [JsonPropertyName("damage_tag")]
    public string DamageTag { get; init; } = "";
    [JsonPropertyName("dice_count")]
    public int DiceCount { get; init; }
    [JsonPropertyName("dice_sides")]
    public int DiceSides { get; init; }
    [JsonPropertyName("environment_tag")]
    public string EnvironmentTag { get; init; } = "";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentTemporalProfileJsonDto
{
    [JsonPropertyName("profile_id")]
    public string ProfileId { get; init; } = "";
    [JsonPropertyName("required_status_id")]
    public string RequiredStatusId { get; init; } = "";
    [JsonPropertyName("initial_action_progress")]
    public int InitialActionProgress { get; init; }
    [JsonPropertyName("refill_charge_pool_id")]
    public string RefillChargePoolId { get; init; } = "";
    [JsonPropertyName("refill_on_skill_id")]
    public string RefillOnSkillId { get; init; } = "";
    [JsonPropertyName("prepared_move_skill_id")]
    public string PreparedMoveSkillId { get; init; } = "";
    [JsonPropertyName("prepared_move_bonus")]
    public int PreparedMoveBonus { get; init; }
    [JsonPropertyName("movement_capacity_bonus")]
    public int MovementCapacityBonus { get; init; }
    [JsonPropertyName("environment_tag")]
    public string EnvironmentTag { get; init; } = "";
    [JsonPropertyName("replacement_group_id")]
    public string ReplacementGroupId { get; init; } = "";
    [JsonPropertyName("damage_aura_radius")]
    public int DamageAuraRadius { get; init; }
    [JsonPropertyName("damage_aura_dice_count")]
    public int DamageAuraDiceCount { get; init; }
    [JsonPropertyName("damage_aura_dice_sides")]
    public int DamageAuraDiceSides { get; init; }
    [JsonPropertyName("damage_aura_tag")]
    public string DamageAuraTag { get; init; } = "";
    [JsonPropertyName("damage_aura_interval_tu")]
    public int DamageAuraIntervalTu { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentExplorationModifierJsonDto
{
    [JsonPropertyName("required_target_creature_tag")]
    public string RequiredTargetCreatureTag { get; init; } = "";
    [JsonPropertyName("modifier_id")]
    public string ModifierId { get; init; } = "";
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "";
    [JsonPropertyName("check_kind")]
    public string CheckKind { get; init; } = "";
    [JsonPropertyName("bonus")]
    public int Bonus { get; init; }
    [JsonPropertyName("environment_tag")]
    public string EnvironmentTag { get; init; } = "";
    [JsonPropertyName("replacement_group_id")]
    public string ReplacementGroupId { get; init; } = "";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentSaveModifierJsonDto
{
    [JsonPropertyName("modifier_id")]
    public string ModifierId { get; init; } = "";
    [JsonPropertyName("required_damage_tags")]
    public IReadOnlyList<string> RequiredDamageTags { get; init; } = Array.Empty<string>();
    [JsonPropertyName("required_save_tags")]
    public IReadOnlyList<string> RequiredSaveTags { get; init; } = Array.Empty<string>();
    [JsonPropertyName("source_team_filter")]
    public string SourceTeamFilter { get; init; } = "";
    [JsonPropertyName("grant_advantage")]
    public bool GrantAdvantage { get; init; }
    [JsonPropertyName("reroll_on_failure")]
    public bool RerollOnFailure { get; init; }
    [JsonPropertyName("priority")]
    public int Priority { get; init; }
    [JsonPropertyName("usage_period")]
    public string UsagePeriod { get; init; } = "";
    [JsonPropertyName("max_uses")]
    public int MaxUses { get; init; }
}
