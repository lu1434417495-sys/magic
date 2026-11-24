using Godot;

/// <summary>Battle-environment-dependent equipment modifiers.</summary>
public sealed class EquipmentEnvironmentalModifierDefinition
{
    public StringName ModifierId { get; init; } = "";
    public StringName ReplacementGroupId { get; init; } = "";
    public StringName ConditionKind { get; init; } = "";
    public StringName ConditionValue { get; init; } = "";
    public int ArmorClassBonus { get; init; }
    public int AttackRollBonus { get; init; }
    public bool IgnoreDimLightRangedPenalty { get; init; }
}
