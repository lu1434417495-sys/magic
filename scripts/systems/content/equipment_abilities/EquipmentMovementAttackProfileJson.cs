#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentMovementAttackProfileJsonDto
{
    [JsonPropertyName("profile_id")] public string ProfileId { get; set; } = "";
    [JsonPropertyName("group_id")] public string GroupId { get; set; } = "";
    [JsonPropertyName("replacement_priority")] public int ReplacementPriority { get; init; } = 0;
    [JsonPropertyName("min_steps")] public int MinSteps { get; init; } = 0;
    [JsonPropertyName("dice_sides")] public int DiceSides { get; set; } = 6;
    [JsonPropertyName("agility_modifier_multiplier")] public int AgilityModifierMultiplier { get; init; } = 0;
    [JsonPropertyName("damage_tag")] public string DamageTag { get; set; } = "";
    [JsonPropertyName("required_status_id")] public string RequiredStatusId { get; set; } = "";
    [JsonPropertyName("preserve_preparation_skill_id")] public string PreservePreparationSkillId { get; set; } = "";
    [JsonPropertyName("allow_locked_movement")] public bool AllowLockedMovement { get; init; } = false;
    [JsonPropertyName("bleed_status_id")] public string BleedStatusId { get; set; } = "";
    [JsonPropertyName("bleed_straight_steps")] public int BleedStraightSteps { get; init; } = 0;
    [JsonPropertyName("bleed_duration_tu")] public int BleedDurationTu { get; init; } = 0;
    [JsonPropertyName("bleed_tick_interval_tu")] public int BleedTickIntervalTu { get; init; } = 0;
    [JsonPropertyName("bleed_dice_count")] public int BleedDiceCount { get; init; } = 0;
    [JsonPropertyName("bleed_dice_sides")] public int BleedDiceSides { get; init; } = 0;
    [JsonPropertyName("bleed_cooldown_tu")] public int BleedCooldownTu { get; init; } = 0;
    [JsonPropertyName("side_step_skill_id")] public string SideStepSkillId { get; set; } = "";
    [JsonPropertyName("followup_skill_id")] public string FollowupSkillId { get; set; } = "";
    [JsonPropertyName("form_activation_skill_id")] public string FormActivationSkillId { get; set; } = "";
    [JsonPropertyName("max_followups")] public int MaxFollowups { get; init; } = 0;
    [JsonPropertyName("max_bonus_move_distance")] public int MaxBonusMoveDistance { get; init; } = 0;
    [JsonPropertyName("level_dice_steps")] public IReadOnlyList<EquipmentAbilityAmbushLevelStepJsonDto> LevelDiceSteps { get; set; } = Array.Empty<EquipmentAbilityAmbushLevelStepJsonDto>();
}

internal sealed class EquipmentMovementAttackProfileImportModel
{
    internal string profile_id { get; init; } = "";
    internal string group_id { get; init; } = "";
    internal int replacement_priority { get; init; } = 0;
    internal int min_steps { get; init; } = 0;
    internal int dice_sides { get; init; } = 6;
    internal int agility_modifier_multiplier { get; init; } = 0;
    internal string damage_tag { get; init; } = "";
    internal string required_status_id { get; init; } = "";
    internal string preserve_preparation_skill_id { get; init; } = "";
    internal bool allow_locked_movement { get; init; } = false;
    internal string bleed_status_id { get; init; } = "";
    internal int bleed_straight_steps { get; init; } = 0;
    internal int bleed_duration_tu { get; init; } = 0;
    internal int bleed_tick_interval_tu { get; init; } = 0;
    internal int bleed_dice_count { get; init; } = 0;
    internal int bleed_dice_sides { get; init; } = 0;
    internal int bleed_cooldown_tu { get; init; } = 0;
    internal string side_step_skill_id { get; init; } = "";
    internal string followup_skill_id { get; init; } = "";
    internal string form_activation_skill_id { get; init; } = "";
    internal int max_followups { get; init; } = 0;
    internal int max_bonus_move_distance { get; init; } = 0;
    internal IReadOnlyList<EquipmentAbilityAmbushLevelStepImportModel> level_dice_steps { get; init; } = Array.Empty<EquipmentAbilityAmbushLevelStepImportModel>();
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentMovementAttackProfileImportModel FromDto(EquipmentMovementAttackProfileJsonDto v) => new()
    {
        profile_id = v.ProfileId ?? "",
        group_id = v.GroupId ?? "",
        replacement_priority = v.ReplacementPriority,
        min_steps = v.MinSteps,
        dice_sides = v.DiceSides,
        agility_modifier_multiplier = v.AgilityModifierMultiplier,
        damage_tag = v.DamageTag ?? "",
        required_status_id = v.RequiredStatusId ?? "",
        preserve_preparation_skill_id = v.PreservePreparationSkillId ?? "",
        allow_locked_movement = v.AllowLockedMovement,
        bleed_status_id = v.BleedStatusId ?? "",
        bleed_straight_steps = v.BleedStraightSteps,
        bleed_duration_tu = v.BleedDurationTu,
        bleed_tick_interval_tu = v.BleedTickIntervalTu,
        bleed_dice_count = v.BleedDiceCount,
        bleed_dice_sides = v.BleedDiceSides,
        bleed_cooldown_tu = v.BleedCooldownTu,
        side_step_skill_id = v.SideStepSkillId ?? "",
        followup_skill_id = v.FollowupSkillId ?? "",
        form_activation_skill_id = v.FormActivationSkillId ?? "",
        max_followups = v.MaxFollowups,
        max_bonus_move_distance = v.MaxBonusMoveDistance,
        level_dice_steps = Array.AsReadOnly((v.LevelDiceSteps ?? Array.Empty<EquipmentAbilityAmbushLevelStepJsonDto>()).Select(s => new EquipmentAbilityAmbushLevelStepImportModel(s?.MinCharacterLevel ?? 0, s?.DiceCount ?? 0)).ToArray()),
    };
    private static EquipmentMovementAttackProfileJsonDto ToDto(EquipmentMovementAttackProfileImportModel v) => new()
    {
        ProfileId = v.profile_id,
        GroupId = v.group_id,
        ReplacementPriority = v.replacement_priority,
        MinSteps = v.min_steps,
        DiceSides = v.dice_sides,
        AgilityModifierMultiplier = v.agility_modifier_multiplier,
        DamageTag = v.damage_tag,
        RequiredStatusId = v.required_status_id,
        PreservePreparationSkillId = v.preserve_preparation_skill_id,
        AllowLockedMovement = v.allow_locked_movement,
        BleedStatusId = v.bleed_status_id,
        BleedStraightSteps = v.bleed_straight_steps,
        BleedDurationTu = v.bleed_duration_tu,
        BleedTickIntervalTu = v.bleed_tick_interval_tu,
        BleedDiceCount = v.bleed_dice_count,
        BleedDiceSides = v.bleed_dice_sides,
        BleedCooldownTu = v.bleed_cooldown_tu,
        SideStepSkillId = v.side_step_skill_id,
        FollowupSkillId = v.followup_skill_id,
        FormActivationSkillId = v.form_activation_skill_id,
        MaxFollowups = v.max_followups,
        MaxBonusMoveDistance = v.max_bonus_move_distance,
        LevelDiceSteps = v.level_dice_steps.Select(s => new EquipmentAbilityAmbushLevelStepJsonDto { MinCharacterLevel = s.MinCharacterLevel, DiceCount = s.DiceCount }).ToArray(),
    };
}
