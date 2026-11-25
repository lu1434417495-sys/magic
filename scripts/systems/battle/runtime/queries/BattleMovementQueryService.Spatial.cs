using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleMovementQueryService
{
    private bool HasSpatialMovement(UnitInfo unit) =>
        unit != null
        && BattleEquipmentSpatialRules.IsPhaseActive(
            _state?.GetUnit(unit.UnitId),
            BattleObservationRules.Now(_state)
        );

    private PathSearchResult FindSpatialPath(
        ActorNavigationGrid navGrid,
        UnitInfo unit,
        Vector2I from,
        Vector2I destination,
        BattleVirtualBoardOverlay overlay,
        int maxNodes = 0
    )
    {
        if (navGrid == null || unit == null)
            return PathSearchResult.Failure("missing_unit");
        ActorNavigationGrid.ShortestPathResult shortest = navGrid.FindShortestPath(
            from,
            destination,
            maxNodes,
            overlay
        );
        return shortest.Ok
            ? PathSearchResult.Success(shortest.Path, shortest.Cost, shortest.VisitedCount)
            : PathSearchResult.Failure(shortest.RejectReason, shortest.VisitedCount);
    }

    private (Vector2I Target, int Spent) SpatialReachablePrefix(
        ActorNavigationGrid navGrid,
        UnitInfo unit,
        IReadOnlyList<Vector2I> path,
        int maxCost,
        BattleVirtualBoardOverlay overlay
    )
    {
        Vector2I target = path.Count > 0 ? path[0] : unit.Coord;
        if (navGrid == null || unit == null)
            return (target, 0);
        int total = 0;
        int spent = 0;
        int costLimit = Math.Max(maxCost, 0);
        for (int i = 1; i < path.Count; i++)
        {
            int stepCost = GetGridStepCost(navGrid, path[i - 1], path[i]);
            if (stepCost <= 0)
                break;
            total += stepCost;
            if (total > costLimit)
                break;
            if (navGrid.CanPlaceWithOverlay(path[i], overlay, allowUnitTransit: false))
            {
                target = path[i];
                spent = total;
            }
        }
        return (target, spent);
    }

    private PathTargetSearchResult BuildSpatialPathTargets(
        ActorNavigationGrid navGrid,
        UnitInfo unit,
        UnitInfo target,
        IReadOnlyList<Vector2I> destinations,
        int maxCost,
        BattleVirtualBoardOverlay overlay,
        PathSearchBudget budget,
        int minDistance,
        int maxDistance
    )
    {
        var result = new PathTargetSearchResult();
        if (navGrid == null || unit == null || target == null)
            return result;

        foreach (Vector2I destination in destinations)
        {
            PathSearchResult path = FindSpatialPath(
                navGrid,
                unit,
                unit.Coord,
                destination,
                overlay,
                budget.MaxNodes
            );
            result.VisitedCount += path.VisitedCount;
            if (!path.Ok)
            {
                result.BudgetExhausted |= path.RejectReason == "budget_exhausted";
                result.InvalidMoveCost |= path.RejectReason == "invalid_move_cost";
                continue;
            }
            result.ReachedDestinationCount++;
            (Vector2I landingCoord, int spentCost) = SpatialReachablePrefix(
                navGrid,
                unit,
                path.Path,
                maxCost,
                overlay
            );
            if (!budget.IncludeOrigin && landingCoord == unit.Coord)
            {
                result.SkippedOriginCount++;
                continue;
            }
            int distance = DistanceFromAnchorToTarget(landingCoord, unit.FootprintSize, target);
            int gap = distance < minDistance
                ? minDistance - distance
                : Math.Max(distance - maxDistance, 0);
            result.Candidates.Add(
                new PathTargetCandidate(
                    destination,
                    landingCoord,
                    path.Cost,
                    path.Path.Count,
                    spentCost,
                    distance,
                    gap
                )
            );
        }
        return result;
    }
}
