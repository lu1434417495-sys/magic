using System;
using System.Collections.Generic;
using Godot;

public sealed record BattleEquipmentInsightTargetOption(StringName UnitId, string Label, int RemainingTu);
public sealed record BattleEquipmentInsightSelection(StringName SelectedTargetId, IReadOnlyList<BattleEquipmentInsightTargetOption> Targets)
{
    public static readonly BattleEquipmentInsightSelection Empty = new("", Array.Empty<BattleEquipmentInsightTargetOption>());
}
