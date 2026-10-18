using System;
using System.Collections.Generic;

internal sealed record EquipmentAbilityAmbushLevelStepImportModel(int MinCharacterLevel, int DiceCount);

internal sealed class EquipmentAbilityAmbushImportModel
{
    internal bool AllowRear { get; init; }
    internal bool OncePerAcceptedAction { get; init; }
    internal int AgilityModifierMultiplier { get; init; }
    internal IReadOnlyList<EquipmentAbilityAmbushLevelStepImportModel> LevelDiceSteps { get; init; } = Array.Empty<EquipmentAbilityAmbushLevelStepImportModel>();
    internal int CompletionInvisibilityDurationTu { get; init; }
    internal string CompletionEffectGroupId { get; init; } = "";
}
