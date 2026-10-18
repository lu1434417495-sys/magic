using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleEquipmentAreaVisualSnapshot(StringName SourceUnitId, StringName DamageTag,
    int RemainingTu, IReadOnlyList<Vector2I> Cells);

internal static class BattleEquipmentAreaVisualSnapshotCapture
{
    internal static IReadOnlyList<BattleEquipmentAreaVisualSnapshot> Capture(BattleState state)
    {
        var result = new List<BattleEquipmentAreaVisualSnapshot>();
        if (state == null) return result.AsReadOnly();
        using var grid = new BattleGridService();
        int now = state.timeline?.current_tu ?? 0;
        foreach (var area in state.EquipmentMovingAreaState.Activations.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Value))
        {
            var source = state.GetUnit(area.SourceUnitId);
            if (source?.IsAlive() != true || area.ExpiresAtTu <= now) continue;
            if (!BattleObservationRules.ResolveForFaction(state, grid,
                    BattleObservationRules.GetPlayerFaction(state), source).CanTarget) continue;
            var cells = new List<Vector2I>();
            foreach (var cell in state.Cells())
                if (BattleEquipmentMovingAreaRules.CoversCell(state, grid, source, cell.coord, area.Radius))
                    cells.Add(cell.coord);
            result.Add(new(source.unit_id, area.DamageTag, area.ExpiresAtTu - now, cells.AsReadOnly()));
        }
        return result.AsReadOnly();
    }
}
