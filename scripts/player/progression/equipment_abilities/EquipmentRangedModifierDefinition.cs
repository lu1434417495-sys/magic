using Godot;

/// <summary>Modifiers for normal commands delivered by an effective ranged weapon.</summary>
public sealed class EquipmentRangedModifierDefinition
{
    public StringName ModifierId { get; init; } = "";
    public int AttackRollBonus { get; init; } = 0;
    public int AttackRangeBonus { get; init; } = 0;
    public int NaturalD20CritThresholdReduction { get; init; } = 0;
    public int MainDirectDamageMultiplierPercent { get; init; } = 100;
    public DiceExpressionDefinition FirstHitBonusDice { get; init; } = null;
    public StringName BonusDamageTag { get; init; } = "";
    public int MarkDurationTu { get; init; } = 0;
    public int MarkCooldownTu { get; init; } = 0;
    public int MarkDamageFlatBonus { get; init; } = 0;
    public DiceExpressionDefinition MarkBonusDice { get; init; } = null;
    public StringName MarkDamageTag { get; init; } = "";
    public string MarkDisplayLabel { get; init; } = "";
    public StringName VolleyUsageKey { get; init; } = "";
    public string VolleyDisplayLabel { get; init; } = "";
    public int VolleyUsesPerBattle { get; init; } = 0;
    public DiceExpressionDefinition FocusDice { get; init; } = null;
    public DiceExpressionDefinition EnhancedFocusDice { get; init; } = null;
    public DiceExpressionDefinition ScatterDice { get; init; } = null;
    public DiceExpressionDefinition EnhancedScatterDice { get; init; } = null;
    public int ScatterRadius { get; init; } = 0;
    public int ScatterAdditionalTargetLimit { get; init; } = 0;
    public int MinimumHeightAdvantage { get; init; } = 0;
    public StringName BurstUsageGroupId { get; init; } = "";
    public StringName BurstUsageKey { get; init; } = "";
    public int BurstUsesPerBattle { get; init; } = 0;
    public int BurstMinimumHeightAdvantage { get; init; } = 0;
    public int BurstWeaponDiceCopies { get; init; } = 0;
    public DiceExpressionDefinition BurstBonusDice { get; init; } = null;
    public StringName BurstDamageTag { get; init; } = "";
}
