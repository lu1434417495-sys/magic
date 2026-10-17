using Godot;

public sealed class EquipmentIncomingDamageConversionDefinition
{
    public StringName ConversionId { get; init; } = "";
    public StringName FromDamageTag { get; init; } = "";
    public StringName ToDamageTag { get; init; } = "";
    public int ConvertedPercentBasisPoints { get; init; }
    public int Priority { get; init; }
    public bool MainDirectOnly { get; init; }
    public int ChanceBasisPoints { get; init; }
    public EquipmentAbilityUsagePeriodKind UsagePeriodKind { get; init; }
    public int MaxUsesPerPeriod { get; init; }
    public StringName UsageKey { get; init; } = "";
}
