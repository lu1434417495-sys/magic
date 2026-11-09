using System;
using System.Collections.Generic;

public sealed record EquipmentAbilityAmbushLevelStep(int MinCharacterLevel, int DiceCount);

public sealed class EquipmentAbilityAmbushDefinition
{
    public bool AllowRear { get; init; }
    public bool OncePerAcceptedAction { get; init; }
    public bool IgnoreAcceptedActionGroupConsumption { get; init; }
    internal bool ChecksAcceptedActionBudget => !IgnoreAcceptedActionGroupConsumption;
    public int AgilityModifierMultiplier { get; init; }
    public IReadOnlyList<EquipmentAbilityAmbushLevelStep> LevelDiceSteps { get; init; } = Array.Empty<EquipmentAbilityAmbushLevelStep>();
    public int CompletionInvisibilityDurationTu { get; init; }
    public string CompletionEffectGroupId { get; init; } = "";
    public bool RequireUnseen { get; init; } = true;
    public bool RequireOrdinaryCommand { get; init; }
    public string ConsumeSourceStatusId { get; init; } = "";
    public string CompletionDamageTag { get; init; } = "";
    public string CompletionStatusId { get; init; } = "";
    public int CompletionDurationTu { get; init; }
    public string CompletionSaveAbility { get; init; } = "";
    public string CompletionSaveTag { get; init; } = "";
    public string CompletionSaveDcSourceAbility { get; init; } = "";
    public int CompletionSaveDcBonus { get; init; }
    public string CompletionAdditionalStatusId { get; init; } = "";
    public int CompletionAdditionalDurationTu { get; init; }
    public string MitigationBypassRequiredTraitId { get; init; } = "";

    public int ResolveDiceCount(int characterLevel, int baseCount)
    {
        int count = baseCount;
        foreach (var step in LevelDiceSteps)
            if (characterLevel >= step.MinCharacterLevel) count = step.DiceCount;
        return count;
    }
}
