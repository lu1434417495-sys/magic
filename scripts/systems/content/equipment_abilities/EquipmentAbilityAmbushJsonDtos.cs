#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAbilityAmbushJsonDto
{
    [JsonPropertyName("allow_rear"), JsonRequired] public bool AllowRear { get; init; }
    [JsonPropertyName("once_per_accepted_action"), JsonRequired] public bool OncePerAcceptedAction { get; init; }
    [JsonPropertyName("agility_modifier_multiplier"), JsonRequired] public int AgilityModifierMultiplier { get; init; }
    [JsonPropertyName("level_dice_steps"), JsonRequired] public IReadOnlyList<EquipmentAbilityAmbushLevelStepJsonDto> LevelDiceSteps { get; init; } = Array.Empty<EquipmentAbilityAmbushLevelStepJsonDto>();
    [JsonPropertyName("completion_invisibility_duration_tu"), JsonRequired] public int CompletionInvisibilityDurationTu { get; init; }
    [JsonPropertyName("completion_effect_group_id"), JsonRequired] public string CompletionEffectGroupId { get; init; } = "";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAbilityAmbushLevelStepJsonDto
{
    [JsonPropertyName("min_character_level"), JsonRequired] public int MinCharacterLevel { get; init; }
    [JsonPropertyName("dice_count"), JsonRequired] public int DiceCount { get; init; }
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentAbilityAmbushImportModel? MapAmbush(EquipmentAbilityAmbushJsonDto? value) => value == null ? null : new()
    {
        AllowRear = value.AllowRear,
        OncePerAcceptedAction = value.OncePerAcceptedAction,
        AgilityModifierMultiplier = value.AgilityModifierMultiplier,
        CompletionInvisibilityDurationTu = value.CompletionInvisibilityDurationTu,
        CompletionEffectGroupId = value.CompletionEffectGroupId ?? "",
        LevelDiceSteps = Array.AsReadOnly((value.LevelDiceSteps ?? Array.Empty<EquipmentAbilityAmbushLevelStepJsonDto>()).Select(s => new EquipmentAbilityAmbushLevelStepImportModel(s?.MinCharacterLevel ?? 0, s?.DiceCount ?? 0)).ToArray()),
    };

    private static EquipmentAbilityAmbushJsonDto? MapAmbush(EquipmentAbilityAmbushImportModel? value) => value == null ? null : new()
    {
        AllowRear = value.AllowRear,
        OncePerAcceptedAction = value.OncePerAcceptedAction,
        AgilityModifierMultiplier = value.AgilityModifierMultiplier,
        CompletionInvisibilityDurationTu = value.CompletionInvisibilityDurationTu,
        CompletionEffectGroupId = value.CompletionEffectGroupId,
        LevelDiceSteps = value.LevelDiceSteps.Select(s => new EquipmentAbilityAmbushLevelStepJsonDto { MinCharacterLevel = s.MinCharacterLevel, DiceCount = s.DiceCount }).ToArray(),
    };
}
