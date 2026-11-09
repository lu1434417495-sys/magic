using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleGridService
{
    internal bool CanPhaseStep(BattleState state, BattleUnitState unit, Vector2I from, Vector2I to, int wallBudget, out int wallsUsed)
    {
        wallsUsed = 0;
        if (!BattleEquipmentSpatialRules.IsPhaseActive(unit, BattleObservationRules.Now(state)) || GetDistance(from, to) != 1) return false;
        Vector2I delta = to - from;
        var oldCells = GetUnitTargetCoords(unit, from).ToHashSet();
        var newCells = GetUnitTargetCoords(unit, to).ToHashSet();
        foreach (var cellCoord in newCells)
        {
            var cell = GetCell(state, cellCoord);
            var previous = GetCell(state, cellCoord - delta);
            if (cell == null || previous == null || !CanUnitEnterCell(cell, unit) || Math.Abs(cell.current_height - previous.current_height) > 1) return false;
            foreach (var direction in new[] { Vector2I.Right, Vector2I.Down })
                if (newCells.Contains(cellCoord + direction) && EdgeBlocksOccupancyBetween(state, cellCoord, cellCoord + direction)
                    && !IsExplicitPhaseEdge(state, cellCoord, cellCoord + direction)) return false;
            if (oldCells.Contains(cellCoord)) continue;
            Vector2I origin = cellCoord - delta;
            if (CanCrossEdgeBetween(state, origin, cellCoord)) continue;
            if (!IsExplicitPhaseEdge(state, origin, cellCoord)) return false;
            wallsUsed++;
        }
        return wallsUsed <= wallBudget;
    }

    private bool IsExplicitPhaseEdge(BattleState state, Vector2I from, Vector2I to)
    {
        if (BattleBarrierBoundaryRules.HasActiveBarrierBoundaryBetween(state, this, from, to)) return false;
        var face = GetEdgeFace(state, from, to);
        if (face == null || face.height_difference > 1 || !face.feature_blocks_move
            || !BattleTemporaryEdgeFeatureState.TryNormalizeEdge(from, to, out var origin, out var direction)) return false;
        var overlays = state.GetTemporaryEdgeFeaturesForProjection().Where(x => x.OriginCoord == origin && x.Direction == direction).ToArray();
        return overlays.Length > 0 && overlays.Where(x => x.Feature.blocks_move || x.Feature.blocks_occupancy)
            .All(x => x.Feature.phase_passable && x.Feature.FeatureKind == BattleEdgeFeatureKind.Wall);
    }

    internal BattleMovePathResult ResolvePhaseMovePath(BattleState state, BattleUnitState unit, Vector2I from, Vector2I to,
        int maxCost, Func<BattleUnitState, Vector2I, Vector2I, int> costProvider, int maxNodes = 0)
    {
        if (!IsInside(state, from) || !IsInside(state, to) || !CanPlaceFootprint(state, to, unit.GetFootprintSize(), unit.unit_id, unit))
            return MovePathResult(false, 0, Array.Empty<Vector2I>(), "目标区域不可放置当前单位。");
        var start = (Cell: from, Walls: BattleEquipmentSpatialRules.WallBudget(unit, BattleObservationRules.Now(state)));
        var costs = new Dictionary<(Vector2I Cell, int Walls), int> { [start] = 0 };
        var previous = new Dictionary<(Vector2I Cell, int Walls), (Vector2I Cell, int Walls)>();
        var queue = new PriorityQueue<(Vector2I Cell, int Walls), (int Cost, int Y, int X, int Walls)>();
        queue.Enqueue(start, (0, from.Y, from.X, -start.Walls));
        int visited = 0;
        while (queue.TryDequeue(out var node, out var priority))
        {
            if (costs[node] != priority.Cost) continue;
            if (maxNodes > 0 && ++visited > maxNodes) return MovePathResult(false, 0, Array.Empty<Vector2I>(), "路径搜索预算已耗尽。");
            if (node.Cell == to)
            {
                var path = new List<Vector2I> { to };
                var cursor = node;
                while (previous.TryGetValue(cursor, out var parent)) { path.Add(parent.Cell); cursor = parent; }
                path.Reverse();
                return MovePathResult(true, priority.Cost, path, "可移动。");
            }
            foreach (var next in GetNeighbors4(state, node.Cell))
            {
                if (!CanPhaseStep(state, unit, node.Cell, next, node.Walls, out int used)) continue;
                int step = costProvider?.Invoke(unit, node.Cell, next) ?? GetUnitMoveCost(state, unit, next);
                int cost = priority.Cost + Math.Max(step, 1);
                var key = (Cell: next, Walls: node.Walls - used);
                if (cost > maxCost || costs.TryGetValue(key, out int best) && best <= cost) continue;
                costs[key] = cost;
                previous[key] = node;
                queue.Enqueue(key, (cost, next.Y, next.X, -key.Walls));
            }
        }
        return MovePathResult(false, 0, Array.Empty<Vector2I>(), "目标地格当前不可到达，或移动力不足。");
    }
}
