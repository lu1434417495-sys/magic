using System;
using System.Collections.Generic;

public sealed record EquipmentAbilityAmbushLevelStep(int MinCharacterLevel, int DiceCount);

public sealed class EquipmentAbilityAmbushDefinition
{
    public bool AllowRear { get; init; }
    public bool OncePerAcceptedAction { get; init; }
    public int AgilityModifierMultiplier { get; init; }
    public IReadOnlyList<EquipmentAbilityAmbushLevelStep> LevelDiceSteps { get; init; } = Array.Empty<EquipmentAbilityAmbushLevelStep>();
    public int CompletionInvisibilityDurationTu { get; init; }
    public string CompletionEffectGroupId { get; init; } = "";

    public int ResolveDiceCount(int characterLevel, int baseCount)
    {
        int count = baseCount;
        foreach (var step in LevelDiceSteps)
            if (characterLevel >= step.MinCharacterLevel) count = step.DiceCount;
        return count;
    }
}
