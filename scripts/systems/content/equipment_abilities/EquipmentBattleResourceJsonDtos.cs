#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentBattleResourceProfileJsonDto
{
    [JsonPropertyName("profile_id")]
    public string ProfileId { get; init; } = "";
    [JsonPropertyName("display_name")]
    public string DisplayName { get; init; } = "";
    [JsonPropertyName("gear_set_id")]
    public string GearSetId { get; init; } = "";
    [JsonPropertyName("pool_id")]
    public string PoolId { get; init; } = "";
    [JsonPropertyName("capacity")]
    public int Capacity { get; init; }
    [JsonPropertyName("initial_amount")]
    public int InitialAmount { get; init; }
    [JsonPropertyName("gain_amount")]
    public int GainAmount { get; init; }
    [JsonPropertyName("gain_cooldown_tu")]
    public int GainCooldownTu { get; init; }
    [JsonPropertyName("form_required_trait_id")]
    public string FormRequiredTraitId { get; init; } = "";
    [JsonPropertyName("form_status_id")]
    public string FormStatusId { get; init; } = "";
    [JsonPropertyName("form_duration_tu")]
    public int FormDurationTu { get; init; }
    [JsonPropertyName("cooling_duration_tu")]
    public int CoolingDurationTu { get; init; }
    [JsonPropertyName("form_cost_reduction")]
    public int FormCostReduction { get; init; }
    [JsonPropertyName("minimum_cost")]
    public int MinimumCost { get; init; }
    [JsonPropertyName("form_temp_hp")]
    public int FormTempHp { get; init; }
    [JsonPropertyName("form_armor_class_bonus")]
    public int FormArmorClassBonus { get; init; }
    [JsonPropertyName("form_attack_bonus")]
    public int FormAttackBonus { get; init; }
    [JsonPropertyName("form_status_immunity_id")]
    public string FormStatusImmunityId { get; init; } = "";
    [JsonPropertyName("actions")]
    public IReadOnlyList<EquipmentBattleResourceActionJsonDto> Actions { get; init; } = Array.Empty<EquipmentBattleResourceActionJsonDto>();
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentBattleResourceActionJsonDto
{
    [JsonPropertyName("granted_action_id")]
    public string GrantedActionId { get; init; } = "";
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "";
    [JsonPropertyName("required_trait_id")]
    public string RequiredTraitId { get; init; } = "";
    [JsonPropertyName("resource_cost")]
    public int ResourceCost { get; init; }
    [JsonPropertyName("gain_amount")]
    public int GainAmount { get; init; }
    [JsonPropertyName("cooldown_tu")]
    public int CooldownTu { get; init; }
    [JsonPropertyName("upgrade_required_trait_id")]
    public string UpgradeRequiredTraitId { get; init; } = "";
    [JsonPropertyName("amount")]
    public int Amount { get; init; }
    [JsonPropertyName("upgrade_amount")]
    public int UpgradeAmount { get; init; }
    [JsonPropertyName("duration_tu")]
    public int DurationTu { get; init; }
    [JsonPropertyName("range")]
    public int Range { get; init; }
    [JsonPropertyName("upgrade_range")]
    public int UpgradeRange { get; init; }
    [JsonPropertyName("move_bonus")]
    public int MoveBonus { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentNormalWeaponHitBonusJsonDto
{
    [JsonPropertyName("profile_id")]
    public string ProfileId { get; init; } = "";
    [JsonPropertyName("priority")]
    public int Priority { get; init; }
    [JsonPropertyName("dice_count")]
    public int DiceCount { get; init; }
    [JsonPropertyName("dice_sides")]
    public int DiceSides { get; init; }
    [JsonPropertyName("damage_tag")]
    public string DamageTag { get; init; } = "";
    [JsonPropertyName("required_status_id")]
    public string RequiredStatusId { get; init; } = "";
    [JsonPropertyName("required_trait_id")]
    public string RequiredTraitId { get; init; } = "";
    [JsonPropertyName("ranged_only")]
    public bool RangedOnly { get; init; } = false;
    [JsonPropertyName("require_weapon_dice")]
    [ContentJsonSchemaDisallowExplicitNull]
    public bool? RequireWeaponDice { get; init; } = true;
    [JsonPropertyName("replacement_group_id")]
    public string ReplacementGroupId { get; init; } = "";
    [JsonPropertyName("minimum_height_advantage")]
    public int MinimumHeightAdvantage { get; init; } = 0;
    [JsonPropertyName("high_ground_dice_count")]
    public int HighGroundDiceCount { get; init; } = 0;
    [JsonPropertyName("mark_logical_group_id")]
    public string MarkLogicalGroupId { get; init; } = "";
    [JsonPropertyName("marked_bonus_dice_count")]
    public int MarkedBonusDiceCount { get; init; } = 0;
}
