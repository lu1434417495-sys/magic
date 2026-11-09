using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentAuraActivationPreview
{
    // Hypothetical source only: root-settled survival remains a condition, never a promise.
    internal BattleUnitState SourceAfter { get; init; }
    internal int DurationTu { get; init; }
    internal IReadOnlyList<BattleEquipmentAuraBenefitPreview> Benefits { get; init; } = Array.Empty<BattleEquipmentAuraBenefitPreview>();
}

internal sealed record BattleEquipmentAuraBenefitPreview(
    StringName TargetUnitId, StringName DamageTag, int PreviousReduction, int ActivatedReduction,
    int PreviousDamageAt100, int ActivatedDamageAt100, StringName SaveTag,
    int PreviousSaveBonus, int ActivatedSaveBonus);
