using System;
using System.Linq;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static EquipmentAbilityAmbushDefinition ProjectAmbush(EquipmentAbilityAmbushImportModel value) => value == null ? null : new()
    {
        AllowRear = value.AllowRear,
        OncePerAcceptedAction = value.OncePerAcceptedAction,
        AgilityModifierMultiplier = value.AgilityModifierMultiplier,
        CompletionInvisibilityDurationTu = value.CompletionInvisibilityDurationTu,
        CompletionEffectGroupId = value.CompletionEffectGroupId,
        LevelDiceSteps = Array.AsReadOnly(value.LevelDiceSteps.Select(s => new EquipmentAbilityAmbushLevelStep(s.MinCharacterLevel, s.DiceCount)).ToArray()),
    };
}
