using System;
using System.Collections.Generic;
using Godot;

public enum EquipmentPredeterminedRollProfileKind
{
    Pool,
    Fixed,
    Recovery,
}

internal static class EquipmentPredeterminedRollProfileKinds
{
    internal static bool TryParse(
        string value,
        out EquipmentPredeterminedRollProfileKind kind
    )
    {
        kind = value switch
        {
            "fixed" => EquipmentPredeterminedRollProfileKind.Fixed,
            "recovery" => EquipmentPredeterminedRollProfileKind.Recovery,
            _ => EquipmentPredeterminedRollProfileKind.Pool,
        };
        return value is "pool" or "fixed" or "recovery";
    }

    internal static string ToWireId(EquipmentPredeterminedRollProfileKind kind) =>
        kind switch
        {
            EquipmentPredeterminedRollProfileKind.Fixed => "fixed",
            EquipmentPredeterminedRollProfileKind.Recovery => "recovery",
            _ => "pool",
        };
}

public sealed record EquipmentPredeterminedRollSlotDefinition
{
    public StringName SlotId { get; init; } = "";
    public int NaturalRoll { get; init; }
}

public sealed record EquipmentPredeterminedRollProfileDefinition
{
    public EquipmentPredeterminedRollProfileKind Kind { get; init; }
    public StringName ProfileId { get; init; } = "";
    public StringName PoolId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public int Priority { get; init; }
    public int Range { get; init; }
    public int DurationTu { get; init; }
    public IReadOnlyList<EquipmentPredeterminedRollSlotDefinition> Slots { get; init; } =
        Array.Empty<EquipmentPredeterminedRollSlotDefinition>();
    public int NaturalRoll { get; init; }
    public int MpRecovery { get; init; }
    public bool AllowEnemySave { get; init; }
    public StringName UsageGroupId { get; init; } = "";
    public EquipmentAbilityUsagePeriodKind UsagePeriodKind { get; init; }
    public int MaxUsesPerPeriod { get; init; }
}
