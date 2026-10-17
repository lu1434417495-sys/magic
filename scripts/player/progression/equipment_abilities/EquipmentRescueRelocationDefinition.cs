using Godot;

/// <summary>A source-owned escape after a canonical fatal protection has rescued its wearer.</summary>
public sealed class EquipmentRescueRelocationDefinition
{
    public StringName RelocationId { get; init; } = "";
    public StringName DamageTag { get; init; } = "";
    public int Radius { get; init; }
    public EquipmentAbilityUsagePeriodKind UsagePeriodKind { get; init; }
    public int MaxUsesPerPeriod { get; init; }
    public StringName UsageKey { get; init; } = "";
}
