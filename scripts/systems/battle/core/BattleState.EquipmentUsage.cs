using System;
using System.Collections.Generic;
using Godot;

internal readonly record struct BattleEquipmentPeriodUsageKey(StringName InstanceId, StringName UsageId);
internal readonly record struct BattleEquipmentPeriodUsageSnapshot(BattleEquipmentPeriodUsageKey Key, int UsedCount);

public partial class BattleState
{
    // Instance-owned battle allowances survive unequip, transfer and owner removal.
    // The lifetime is exactly this battle; detached preview states own independent copies.
    private readonly Dictionary<BattleEquipmentPeriodUsageKey, int> _equipmentPeriodUses = new();

    internal int GetEquipmentPeriodUses(StringName instanceId, StringName usageId) =>
        _equipmentPeriodUses.GetValueOrDefault(new(instanceId, usageId));

    internal bool TryCommitEquipmentPeriodUse(StringName instanceId, StringName usageId, int maximum)
    {
        if (instanceId == "" || usageId == "" || maximum <= 0) return false;
        var key = new BattleEquipmentPeriodUsageKey(instanceId, usageId);
        int used = _equipmentPeriodUses.GetValueOrDefault(key);
        if (used >= maximum) return false;
        _equipmentPeriodUses[key] = used + 1;
        return true;
    }

    internal IReadOnlyList<BattleEquipmentPeriodUsageSnapshot> CaptureEquipmentPeriodUses()
    {
        var result = new List<BattleEquipmentPeriodUsageSnapshot>();
        foreach (var entry in _equipmentPeriodUses) result.Add(new(entry.Key, entry.Value));
        result.Sort((a,b) =>
        {
            int order = string.CompareOrdinal(a.Key.InstanceId.ToString(), b.Key.InstanceId.ToString());
            return order != 0 ? order : string.CompareOrdinal(a.Key.UsageId.ToString(), b.Key.UsageId.ToString());
        });
        return result.AsReadOnly();
    }

    internal void CopyEquipmentPeriodUsesFrom(BattleState source)
    {
        _equipmentPeriodUses.Clear();
        if (source == null) return;
        foreach (var entry in source._equipmentPeriodUses) _equipmentPeriodUses.Add(entry.Key, entry.Value);
    }

    internal void ClearEquipmentPeriodUses() => _equipmentPeriodUses.Clear();
}
