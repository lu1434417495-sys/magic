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
    [JsonPropertyName("ignore_accepted_action_group_consumption")] public bool IgnoreAcceptedActionGroupConsumption { get; init; }
    [JsonPropertyName("agility_modifier_multiplier"), JsonRequired] public int AgilityModifierMultiplier { get; init; }
    [JsonPropertyName("level_dice_steps"), JsonRequired] public IReadOnlyList<EquipmentAbilityAmbushLevelStepJsonDto> LevelDiceSteps { get; init; } = Array.Empty<EquipmentAbilityAmbushLevelStepJsonDto>();
    [JsonPropertyName("completion_invisibility_duration_tu"), JsonRequired] public int CompletionInvisibilityDurationTu { get; init; }
    [JsonPropertyName("completion_effect_group_id"), JsonRequired] public string CompletionEffectGroupId { get; init; } = "";
    [JsonPropertyName("require_unseen")] public bool RequireUnseen { get; init; } = true;
    [JsonPropertyName("require_ordinary_command")] public bool RequireOrdinaryCommand { get; init; }
    [JsonPropertyName("consume_source_status_id")] public string ConsumeSourceStatusId { get; init; } = "";
    [JsonPropertyName("completion_damage_tag")] public string CompletionDamageTag { get; init; } = "";
    [JsonPropertyName("completion_status_id")] public string CompletionStatusId { get; init; } = "";
    [JsonPropertyName("completion_duration_tu")] public int CompletionDurationTu { get; init; }
    [JsonPropertyName("completion_save_ability")] public string CompletionSaveAbility { get; init; } = "";
    [JsonPropertyName("completion_save_tag")] public string CompletionSaveTag { get; init; } = "";
    [JsonPropertyName("completion_save_dc_source_ability")] public string CompletionSaveDcSourceAbility { get; init; } = "";
    [JsonPropertyName("completion_save_dc_bonus")] public int CompletionSaveDcBonus { get; init; }
    [JsonPropertyName("completion_additional_status_id")] public string CompletionAdditionalStatusId { get; init; } = "";
    [JsonPropertyName("completion_additional_duration_tu")] public int CompletionAdditionalDurationTu { get; init; }
    [JsonPropertyName("mitigation_bypass_required_trait_id")] public string MitigationBypassRequiredTraitId { get; init; } = "";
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
        IgnoreAcceptedActionGroupConsumption = value.IgnoreAcceptedActionGroupConsumption,
        AgilityModifierMultiplier = value.AgilityModifierMultiplier,
        CompletionInvisibilityDurationTu = value.CompletionInvisibilityDurationTu,
        CompletionEffectGroupId = value.CompletionEffectGroupId ?? "",
        RequireUnseen = value.RequireUnseen,
        RequireOrdinaryCommand = value.RequireOrdinaryCommand,
        ConsumeSourceStatusId = value.ConsumeSourceStatusId ?? "",
        CompletionDamageTag = value.CompletionDamageTag ?? "",
        CompletionStatusId = value.CompletionStatusId ?? "",
        CompletionDurationTu = value.CompletionDurationTu,
        CompletionSaveAbility = value.CompletionSaveAbility ?? "",
        CompletionSaveTag = value.CompletionSaveTag ?? "",
        CompletionSaveDcSourceAbility = value.CompletionSaveDcSourceAbility ?? "",
        CompletionSaveDcBonus = value.CompletionSaveDcBonus,
        CompletionAdditionalStatusId = value.CompletionAdditionalStatusId ?? "",
        CompletionAdditionalDurationTu = value.CompletionAdditionalDurationTu,
        MitigationBypassRequiredTraitId = value.MitigationBypassRequiredTraitId ?? "",
        LevelDiceSteps = Array.AsReadOnly((value.LevelDiceSteps ?? Array.Empty<EquipmentAbilityAmbushLevelStepJsonDto>()).Select(s => new EquipmentAbilityAmbushLevelStepImportModel(s?.MinCharacterLevel ?? 0, s?.DiceCount ?? 0)).ToArray()),
    };

    private static EquipmentAbilityAmbushJsonDto? MapAmbush(EquipmentAbilityAmbushImportModel? value) => value == null ? null : new()
    {
        AllowRear = value.AllowRear,
        OncePerAcceptedAction = value.OncePerAcceptedAction,
        IgnoreAcceptedActionGroupConsumption = value.IgnoreAcceptedActionGroupConsumption,
        AgilityModifierMultiplier = value.AgilityModifierMultiplier,
        CompletionInvisibilityDurationTu = value.CompletionInvisibilityDurationTu,
        CompletionEffectGroupId = value.CompletionEffectGroupId,
        RequireUnseen = value.RequireUnseen,
        RequireOrdinaryCommand = value.RequireOrdinaryCommand,
        ConsumeSourceStatusId = value.ConsumeSourceStatusId,
        CompletionDamageTag = value.CompletionDamageTag,
        CompletionStatusId = value.CompletionStatusId,
        CompletionDurationTu = value.CompletionDurationTu,
        CompletionSaveAbility = value.CompletionSaveAbility,
        CompletionSaveTag = value.CompletionSaveTag,
        CompletionSaveDcSourceAbility = value.CompletionSaveDcSourceAbility,
        CompletionSaveDcBonus = value.CompletionSaveDcBonus,
        CompletionAdditionalStatusId = value.CompletionAdditionalStatusId,
        CompletionAdditionalDurationTu = value.CompletionAdditionalDurationTu,
        MitigationBypassRequiredTraitId = value.MitigationBypassRequiredTraitId,
        LevelDiceSteps = value.LevelDiceSteps.Select(s => new EquipmentAbilityAmbushLevelStepJsonDto { MinCharacterLevel = s.MinCharacterLevel, DiceCount = s.DiceCount }).ToArray(),
    };
}
