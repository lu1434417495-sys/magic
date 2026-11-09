using Godot;

public sealed class EquipmentSummonLevelScalingDefinition
{
    public int HpPerRank { get; init; }
    public int ArmorClassRankDivisor { get; init; }
    public int AttackBonusRankDivisor { get; init; }
    public int WeaponDamageRankDivisor { get; init; }
    public int ActionThresholdTu { get; init; }
    public int Strength { get; init; }
    public int Agility { get; init; }
    public int Constitution { get; init; }
    public int Intelligence { get; init; }
    public int Willpower { get; init; }
    public int Perception { get; init; }
    public StringName ResistanceDamageTag { get; init; } = "";
    public StringName ResistanceKind { get; init; } = "";
}

public sealed class EquipmentRitualProfileDefinition
{
    public StringName OrdinaryAttackSkillId { get; init; } = "";
    public StringName EndSaveAbility { get; init; } = "";
    public int EndSaveDc { get; init; }
    public int HpMaxPenalty { get; init; }
    public int PreparationDurationTu { get; init; }
    public int PreparationMaxUses { get; init; }
    public int PreparationCooldownTu { get; init; }
    public int PreparationDiceCount { get; init; }
    public int PreparationDiceSides { get; init; }
    public StringName PreparationDamageTag { get; init; } = "";
    public int ObservationRadius { get; init; }
    public bool SeeInvisible { get; init; }
    public bool IgnoreMagicalDarkness { get; init; }
    public bool UnderwaterBreathing { get; init; }
    public StringName OnHitStatusId { get; init; } = "";
    public StringName OnHitSaveAbility { get; init; } = "";
    public int OnHitSaveDcBonus { get; init; }
    public int OnHitStatusDurationTu { get; init; }
    public int OnHitCooldownTu { get; init; }
}
