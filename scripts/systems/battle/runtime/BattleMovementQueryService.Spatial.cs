using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleMovementQueryService
{
    private bool HasSpatialMovement(UnitInfo unit) => BattleEquipmentSpatialRules.IsPhaseActive(_state?.GetUnit(unit.UnitId), BattleObservationRules.Now(_state));
    private BattleState SpatialBoard(BattleVirtualBoardOverlay overlay)
    {
        if (overlay == null) return _state;
        var copy = BattleDetachedPreviewState.Create(_state).State;
        foreach (var cell in copy.Cells()) cell.occupant_unit_id = overlay.GetOccupant(cell.coord, cell.occupant_unit_id);
        return copy;
    }
    private PathSearchResult FindSpatialPath(UnitInfo unit, Vector2I from, Vector2I destination, BattleVirtualBoardOverlay overlay, int maxNodes = 0)
    {
        var board = SpatialBoard(overlay);
        var actor = board.GetUnit(unit.UnitId);
        var path = _gridService.ResolvePhaseMovePath(board, actor, from, destination, InfiniteCost,
            (_, a, b) => GetMoveCost(unit.UnitId, a, b), maxNodes);
        return path.Allowed ? PathSearchResult.Success(path.Path.ToList(), path.Cost, path.Path.Count)
            : PathSearchResult.Failure(path.Message == "路径搜索预算已耗尽。" ? "budget_exhausted" : "unreachable");
    }
    private (Vector2I Target, int Spent) SpatialReachablePrefix(UnitInfo unit, IReadOnlyList<Vector2I> path, int maxCost, BattleVirtualBoardOverlay overlay)
    {
        var board = SpatialBoard(overlay);
        var actor = board.GetUnit(unit.UnitId);
        Vector2I target = path.Count > 0 ? path[0] : unit.Coord;
        int total = 0, spent = 0;
        for (int i = 1; i < path.Count; i++)
        {
            total += GetMoveCost(unit.UnitId, path[i - 1], path[i]);
            if (total > maxCost) break;
            if (_gridService.CanPlaceFootprint(board, path[i], actor.GetFootprintSize(), actor.unit_id, actor)) { target = path[i]; spent = total; }
        }
        return (target, spent);
    }
    private MovementReachabilityResult CollectSpatialReachable(UnitInfo unit, Vector2I origin, int maxCost, BattleVirtualBoardOverlay overlay, PathSearchBudget budget)
    {
        var coords = new List<Vector2I>();
        int visited = 0;
        foreach (var cell in _state.Cells())
        {
            if (cell.coord == origin && !budget.IncludeOrigin) continue;
            var path = FindSpatialPath(unit, origin, cell.coord, overlay, budget.MaxNodes);
            visited += path.VisitedCount;
            if (path.Ok && path.Cost <= maxCost) coords.Add(cell.coord);
        }
        coords = coords.OrderByDescending(c => GetDistance(origin, c)).ThenBy(c => c.Y).ThenBy(c => c.X).ToList();
        if (budget.MaxDestinations > 0) coords = coords.Take(budget.MaxDestinations).ToList();
        return ReachabilitySuccess(QueryReachable, coords, InvalidCoord, new(), 0, visited, false, overlay);
    }
    private PathTargetSearchResult BuildSpatialPathTargets(UnitInfo unit, UnitInfo target, IReadOnlyList<Vector2I> destinations,
        int maxCost, BattleVirtualBoardOverlay overlay, PathSearchBudget budget, int minDistance, int maxDistance)
    {
        var result = new PathTargetSearchResult();
        foreach (var destination in destinations)
        {
            var path = FindSpatialPath(unit, unit.Coord, destination, overlay, budget.MaxNodes);
            result.VisitedCount += path.VisitedCount;
            if (!path.Ok) { result.BudgetExhausted |= path.RejectReason == "budget_exhausted"; continue; }
            result.ReachedDestinationCount++;
            var prefix = SpatialReachablePrefix(unit, path.Path, maxCost, overlay);
            if (!budget.IncludeOrigin && prefix.Target == unit.Coord) { result.SkippedOriginCount++; continue; }
            int distance = DistanceFromAnchorToTarget(prefix.Target, unit.FootprintSize, target);
            int gap = distance < minDistance ? minDistance - distance : Math.Max(distance - maxDistance, 0);
            result.Candidates.Add(new(destination, prefix.Target, path.Cost, path.Path.Count, prefix.Spent, distance, gap));
        }
        return result;
    }
}
