using System;
using System.Linq;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static EquipmentAbilityAmbushDefinition ProjectAmbush(EquipmentAbilityAmbushImportModel value) => value == null ? null : new()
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
        LevelDiceSteps = Array.AsReadOnly(value.LevelDiceSteps.Select(s => new EquipmentAbilityAmbushLevelStep(s.MinCharacterLevel, s.DiceCount)).ToArray()),
    };
}
