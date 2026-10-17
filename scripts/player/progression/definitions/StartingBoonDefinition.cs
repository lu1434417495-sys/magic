using System;
using Godot;

internal enum StartingBoonRewardKind
{
    Trait,
    Skill,
    Equipment,
    Gold,
}

internal sealed class StartingBoonDefinition
{
    internal StartingBoonDefinition(
        StringName id,
        StringName tierId,
        StringName raceId,
        string displayName,
        string description,
        string effectSummary,
        StartingBoonRewardKind rewardKind,
        StringName rewardId,
        int amount = 1,
        int skillLevel = 0,
        int initialAura = 0,
        int dailyAuraRecovery = 0,
        StringName supportWeaponId = default,
        bool bypassInitialLearningRequirements = false
    )
    {
        Id = id;
        TierId = tierId;
        RaceId = raceId;
        DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
        Description = description ?? throw new ArgumentNullException(nameof(description));
        EffectSummary = effectSummary ?? throw new ArgumentNullException(nameof(effectSummary));
        RewardKind = rewardKind;
        RewardId = rewardId;
        Amount = amount;
        SkillLevel = skillLevel;
        InitialAura = initialAura;
        DailyAuraRecovery = dailyAuraRecovery;
        SupportWeaponId = supportWeaponId;
        BypassInitialLearningRequirements = bypassInitialLearningRequirements;
    }

    internal StringName Id { get; }
    internal StringName TierId { get; }
    internal StringName RaceId { get; }
    internal string DisplayName { get; }
    internal string Description { get; }
    internal string EffectSummary { get; }
    internal StartingBoonRewardKind RewardKind { get; }
    internal StringName RewardId { get; }
    internal int Amount { get; }
    internal int SkillLevel { get; }
    internal int InitialAura { get; }
    internal int DailyAuraRecovery { get; }
    internal StringName SupportWeaponId { get; }
    internal bool BypassInitialLearningRequirements { get; }
}
