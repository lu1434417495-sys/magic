using System;
using System.Collections.Generic;

internal sealed record EquipmentAbilityAmbushLevelStepImportModel(int MinCharacterLevel, int DiceCount);

internal sealed class EquipmentAbilityAmbushImportModel
{
    internal bool AllowRear { get; init; }
    internal bool OncePerAcceptedAction { get; init; }
    internal bool IgnoreAcceptedActionGroupConsumption { get; init; }
    internal int AgilityModifierMultiplier { get; init; }
    internal IReadOnlyList<EquipmentAbilityAmbushLevelStepImportModel> LevelDiceSteps { get; init; } = Array.Empty<EquipmentAbilityAmbushLevelStepImportModel>();
    internal int CompletionInvisibilityDurationTu { get; init; }
    internal string CompletionEffectGroupId { get; init; } = "";
    internal bool RequireUnseen { get; init; } = true;
    internal bool RequireOrdinaryCommand { get; init; }
    internal string ConsumeSourceStatusId { get; init; } = "";
    internal string CompletionDamageTag { get; init; } = "";
    internal string CompletionStatusId { get; init; } = "";
    internal int CompletionDurationTu { get; init; }
    internal string CompletionSaveAbility { get; init; } = "";
    internal string CompletionSaveTag { get; init; } = "";
    internal string CompletionSaveDcSourceAbility { get; init; } = "";
    internal int CompletionSaveDcBonus { get; init; }
    internal string CompletionAdditionalStatusId { get; init; } = "";
    internal int CompletionAdditionalDurationTu { get; init; }
    internal string MitigationBypassRequiredTraitId { get; init; } = "";
}
