using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentInsightState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "equipment_insight_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentInsightState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset() => Marks.Clear();
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    internal Dictionary<StringName, int> Marks { get; } = new();
    internal BattleEquipmentInsightState Clone()
    {
        var copy = new BattleEquipmentInsightState();
        foreach (var pair in Marks) copy.Marks.Add(pair.Key, pair.Value);
        return copy;
    }
    internal Dictionary<string, object> ToPlainSnapshot()
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var pair in Marks) result.Add(pair.Key.ToString(), pair.Value);
        return result;
    }
}

public partial class BattleUnitState
{
    internal BattleEquipmentInsightState EquipmentInsightState { get; set; } = new();
}
