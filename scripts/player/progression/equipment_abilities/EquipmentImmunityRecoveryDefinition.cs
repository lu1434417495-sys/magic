using System;
using System.Collections.Generic;
using Godot;

public sealed class EquipmentImmunityRecoveryDefinition
{
    public StringName RecoveryId { get; init; } = "";
    public StringName DamageTag { get; init; } = "";
    public StringName RequiredStatusId { get; init; } = "";
    public IReadOnlyList<StringName> ImmunityBindingIds { get; init; } = Array.Empty<StringName>();
    public int MultiplierPercent { get; init; }
    public EquipmentHealingCapKind CapKind { get; init; }
    public int MaxAmount { get; init; }
    public int MaxHpPercentBasisPoints { get; init; }
    public int MinimumCap { get; init; }
}
