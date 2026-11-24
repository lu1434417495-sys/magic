using System;
using System.Collections.Generic;
using Godot;

public sealed class EquipmentMovementAttackProfileDefinition
{
    public StringName ProfileId { get; init; } = "";
    public StringName GroupId { get; init; } = "";
    public int ReplacementPriority { get; init; }
    public int MinSteps { get; init; }
    public IReadOnlyList<EquipmentAbilityAmbushLevelStep> LevelDiceSteps { get; init; } = Array.Empty<EquipmentAbilityAmbushLevelStep>();
    public int DiceSides { get; init; } = 6;
    public int AgilityModifierMultiplier { get; init; }
    public StringName DamageTag { get; init; } = "";
    public StringName RequiredStatusId { get; init; } = "";
    public StringName PreservePreparationSkillId { get; init; } = "";
    public bool AllowLockedMovement { get; init; }
    public StringName BleedStatusId { get; init; } = "";
    public int BleedStraightSteps { get; init; }
    public int BleedDurationTu { get; init; }
    public int BleedTickIntervalTu { get; init; }
    public int BleedDiceCount { get; init; }
    public int BleedDiceSides { get; init; }
    public int BleedCooldownTu { get; init; }
    public StringName SideStepSkillId { get; init; } = "";
    public StringName FollowupSkillId { get; init; } = "";
    public StringName FormActivationSkillId { get; init; } = "";
    public int MaxFollowups { get; init; }
    public int MaxBonusMoveDistance { get; init; }

    public int ResolveDiceCount(int characterLevel)
    {
        int count = 0;
        foreach (var step in LevelDiceSteps)
            if (characterLevel >= step.MinCharacterLevel) count = step.DiceCount;
        return count;
    }
}
