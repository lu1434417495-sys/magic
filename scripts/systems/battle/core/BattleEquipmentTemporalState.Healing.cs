using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleEquipmentTemporalState
{
    internal Dictionary<string, EquipmentHealingAreaClock> HealingAreas { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, EquipmentStationaryHealingClock> StationaryHealing { get; } = new(StringComparer.Ordinal);
    private void CopyHealingTo(BattleEquipmentTemporalState copy)
    {
        foreach (var pair in HealingAreas) copy.HealingAreas.Add(pair.Key, pair.Value with { });
        foreach (var pair in StationaryHealing) copy.StationaryHealing.Add(pair.Key, pair.Value with { });
    }
    private object HealingSnapshot()
    {
        var areas = new List<object>();
        foreach (string key in SortedKeys(HealingAreas))
        {
            var a = HealingAreas[key];
            areas.Add(new Dictionary<string, object> { ["key"] = key, ["x"] = a.Center.X, ["y"] = a.Center.Y,
                ["next_tu"] = a.NextTu, ["expires_tu"] = a.ExpiresTu, ["radius"] = a.Radius, ["interval_tu"] = a.IntervalTu, ["heal_percent"] = a.HealPercent, ["max_targets"] = a.MaxTargets });
        }
        var stationary = new List<object>();
        foreach (string key in SortedKeys(StationaryHealing))
        {
            var a = StationaryHealing[key];
            stationary.Add(new Dictionary<string, object> { ["key"] = key, ["x"] = a.Position.X, ["y"] = a.Position.Y,
                ["next_tu"] = a.NextTu, ["interval_tu"] = a.IntervalTu, ["heal_amount"] = a.HealAmount, ["movement_epoch"] = a.MovementEpoch });
        }
        return new Dictionary<string, object> { ["areas"] = areas, ["stationary"] = stationary };
    }
}
internal sealed record EquipmentHealingAreaClock(Vector2I Center, int NextTu, int ExpiresTu,
    int Radius, int IntervalTu, int HealPercent, int MaxTargets);
internal sealed record EquipmentStationaryHealingClock(Vector2I Position, long MovementEpoch, int NextTu, int IntervalTu, int HealAmount);
