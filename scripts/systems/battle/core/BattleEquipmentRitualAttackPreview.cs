using System;
using System.Collections.Generic;
using Godot;

internal sealed record BattleEquipmentRitualTargetPreview(
    StringName TargetUnitId, int PreparationExpectedHpDamage, int PreparationMinimumHpDamage,
    int PreparationMaximumHpDamage, StringName StatusId, int StatusDurationTu,
    int OnHitStatusProbabilityBasisPoints);

internal sealed class BattleEquipmentRitualAttackPreview
{
    internal IReadOnlyList<BattleEquipmentRitualTargetPreview> Targets { get; init; } =
        Array.Empty<BattleEquipmentRitualTargetPreview>();
}

public partial class BattlePreview
{
    internal BattleEquipmentRitualAttackPreview RitualAttackPreview { get; set; }
}
