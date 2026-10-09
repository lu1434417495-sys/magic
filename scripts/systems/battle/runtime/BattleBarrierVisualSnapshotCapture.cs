using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleBarrierVisualSnapshotCapture
{
    internal static BattleBarrierVisualSnapshot Capture(BattleState state, BattleBarrierInstanceState barrier)
    {
        if (state == null || barrier == null) return null;
        var cells = BattleBarrierBoundaryRules.GetBarrierCoords(state, new BattleGridService(), barrier)
            .Select(coord => new BattleBarrierVisualCell(coord, state.GetCell(coord)?.current_height ?? 0));
        return new(barrier.BarrierInstanceId, barrier.SourceUnitId, barrier.DisplayName,
            barrier.AnchorCoord, state.GetCell(barrier.AnchorCoord)?.current_height ?? 0,
            barrier.RemainingTu, cells, barrier.Layers.Where(layer => layer != null)
                .Select(layer => new BattleBarrierVisualLayer(layer.LayerId, layer.DisplayName, layer.Order, layer.Broken)));
    }

    internal static IReadOnlyList<BattleBarrierVisualSnapshot> CaptureAll(BattleState state)
    {
        var result = new List<BattleBarrierVisualSnapshot>();
        foreach (StringName key in state.LayeredBarrierStore.SortedKeys())
            if (state.TryGetLayeredBarrierField(key, out var barrier) && barrier.RemainingTu > 0)
                result.Add(Capture(state, barrier));
        return result.AsReadOnly();
    }
}
