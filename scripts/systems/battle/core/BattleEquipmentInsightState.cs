using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentInsightState
{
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
