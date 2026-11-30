using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Whitelist navigation & terrain-field bridge for battle AI evaluators.
/// All calls take SanitizedBattleView / BattleAiContext / IBattleAiScoreContext so AI evaluators
/// never touch raw BattleState or implement ad-hoc BFS/Dijkstra loops.
/// </summary>
internal static class BattleAiSanitizedNavBridge
{
    private static readonly StringName EmptyStringName = "";
    private static readonly StringName TagFly = "fly";
    private static readonly StringName TargetTeamFilterAny = "any";
    private static readonly StringName RouteSkillAttackPreview = "skill_attack_preview";
    private static readonly StringName TraceSourceAiGroundCandidate = "ai_ground_candidate";

    internal readonly record struct DistanceBandApproachCandidate(
        Vector2I DestinationCoord,
        Vector2I CurrentTurnLandingCoord,
        int PathCost,
        int PathLength,
        int CurrentTurnMoveCost
    );

    internal static SanitizedBattleView GetSanitizedView(BattleAiContext context) =>
        context != null ? ((IBattleAiScoreContext)context).SanitizedView : default;

    internal static SanitizedBattleView GetSanitizedView(IBattleAiScoreContext context) =>
        context != null ? context.SanitizedView : default;

    private static (
        BattleAiContext AiContext,
        BattleAiScoreContextAdapter ScoreAdapter
    ) UnwrapRootScoreContext(IBattleAiScoreContext context)
    {
        IBattleAiScoreContext current = context;
        for (int depth = 0; depth < 8 && current != null; depth++)
        {
            if (current is BattleAiContext aiContext)
                return (aiContext, null);
            if (current is BattleAiScoreContextAdapter scoreAdapter)
                return (null, scoreAdapter);
            if (current is BattleAiSelectedSkillScoreContext selected)
                current = selected.SourceContext;
            else
                break;
        }
        return (null, null);
    }

    internal static bool IsInside(SanitizedBattleView view, Vector2I coord)
    {
        Vector2I mapSize = view.MapSize;
        return coord.X >= 0 && coord.Y >= 0 && coord.X < mapSize.X && coord.Y < mapSize.Y;
    }

    internal static int GetCellHeight(
        SanitizedBattleView view,
        Vector2I coord,
        int fallback = 0
    )
    {
        BattleCellReadView cell = view.GetCell(coord);
        return cell.IsValid ? cell.CurrentHeight : fallback;
    }

    internal static bool CanPlaceFootprint(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I coord,
        Vector2I footprintSize,
        StringName ignoredUnitId,
        BattleUnitState unitState
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && grid.CanPlaceFootprint(state, coord, footprintSize, ignoredUnitId, unitState);
    }

    internal static bool CanPlaceUnit(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState unitState,
        Vector2I targetCoord,
        bool ignoreHeight = false
    ) => BattleAiSanitizedGridBridge.CanPlaceUnit(view, grid, unitState, targetCoord, ignoreHeight);

    internal static bool PlaceDetachedUnitForPreview(
        SanitizedBattleView detachedView,
        BattleGridService grid,
        BattleUnitState unitState,
        Vector2I targetCoord
    )
    {
        if (!detachedView.IsValid || !detachedView.IsDetachedObservedCopy || grid == null)
        {
            return false;
        }
        BattleState detachedState = BattleAiSanitizedBridge.UnwrapState(detachedView);
        return detachedState != null
            && grid.PlaceUnit(
                detachedState,
                unitState,
                targetCoord,
                ignore_height: true,
                notifyPosition: false
            );
    }

    internal static List<BattleUnitState> GetAliveUnits(SanitizedBattleView view)
    {
        var result = new List<BattleUnitState>();
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        if (state == null)
            return result;
        foreach (BattleUnitState unit in state.EnumerateUnitsReadOnly())
        {
            if (unit != null && unit.IsAlive())
                result.Add(unit);
        }
        return result;
    }

    internal static List<BattleUnitState> GetAliveObservableHostiles(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState observer
    )
    {
        var result = new List<BattleUnitState>();
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        if (state == null || observer == null)
            return result;
        foreach (BattleUnitState unit in state.EnumerateUnitsReadOnly())
        {
            if (unit == null || !unit.IsAlive() || unit.faction_id == observer.faction_id)
                continue;
            if (grid != null && !BattleObservationRules.CanTarget(state, grid, observer, unit))
                continue;
            result.Add(unit);
        }
        return result;
    }

    internal static bool IsPhaseActive(SanitizedBattleView view, BattleUnitState unit) =>
        unit != null && BattleEquipmentSpatialRules.IsPhaseActive(unit, view.CurrentTu);

    internal static BattleMovementQueryService EnsureMovementQueryBindings(BattleAiContext context)
    {
        BattleMovementQueryService movementService = context
            ?.GetAiQueryService()
            ?.GetMovementQueryService();
        if (movementService != null)
        {
            movementService.SetEquipmentAbilityBindings(
                context.GetEquipmentAbilityBindingIndexTyped()
            );
        }
        return movementService;
    }

    internal static bool HasCustomContextMoveCostOverride(BattleAiContext context)
    {
        if (context == null)
            return false;
        if (
            context.move_cost_callback != null
            && !string.Equals(
                context.move_cost_callback.Method?.Name,
                "_get_ai_move_cost",
                StringComparison.Ordinal
            )
            && !string.Equals(
                context.move_cost_callback.Method?.Name,
                "_get_move_cost_for_unit_target",
                StringComparison.Ordinal
            )
        )
        {
            return true;
        }
        if (
            context.move_edge_cost_callback != null
            && context.move_edge_cost_callback.Target?.GetType().DeclaringType?.Name
                != "BattleAiDecisionBindingBridgeService"
            && context.move_edge_cost_callback.Target?.GetType().DeclaringType?.Name
                != "BattleRuntimeServices"
            && !string.Equals(
                context.move_edge_cost_callback.Method?.Name,
                "_get_ai_move_query_cost",
                StringComparison.Ordinal
            )
        )
        {
            return true;
        }
        return false;
    }

    /// <summary>
    /// Collects cheapest accumulated current-turn move costs for all reachable standable anchors
    /// using L2 ActorNavigationGrid (zero wild BFS, zero BattleState exposure).
    /// </summary>
    internal static Dictionary<Vector2I, int> CollectReachableAnchorCosts(
        BattleAiContext context,
        BattleUnitState actor,
        int maxMovePoints,
        bool includeOrigin = false
    )
    {
        var reachable = new Dictionary<Vector2I, int>();
        if (context == null || actor == null || maxMovePoints <= 0)
            return reachable;

        SanitizedBattleView view = GetSanitizedView(context);
        BattleGridService grid = context.grid_service;
        if (!view.IsValid || grid == null)
            return reachable;

        bool hasCustomOverride = HasCustomContextMoveCostOverride(context);
        if (!hasCustomOverride)
        {
            BattleMovementQueryService movementService = EnsureMovementQueryBindings(context);
            if (movementService != null)
            {
                if (
                    movementService.CollectReachableAnchorCosts(
                        actor.unit_id,
                        actor.GetAnchorCoord(),
                        maxMovePoints,
                        reachable,
                        includeOrigin
                    )
                )
                {
                    return reachable;
                }
                reachable.Clear();
            }
        }

        // Fallback for unit-test contexts without a bound BattleMovementQueryService or with a custom move_cost_callback.
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        if (state == null)
            return reachable;

        var bindingIndex = new ActorNavigationGrid.ActiveEquipmentBindingIndex(
            context.GetEquipmentAbilityBindingIndexTyped()
        );
        Func<StringName, Vector2I, Vector2I, int> customProvider = hasCustomOverride
            ? (_, fromCoord, toCoord) => Math.Max(context.GetMoveCost(actor, fromCoord, toCoord), 1)
            : null;
        using ActorNavigationGrid navGrid = ActorNavigationGrid.Bake(
            state,
            grid,
            actor,
            macroField: null,
            bindingIndex: bindingIndex,
            customMoveCostProvider: customProvider
        );
        navGrid.CollectReachableAnchorCosts(
            actor.GetAnchorCoord(),
            maxMovePoints,
            reachable,
            out _,
            includeOrigin
        );
        return reachable;
    }

    /// <summary>
    /// Collects legal screening contact destinations around protectedUnit for threatUnit under
    /// read-only virtual occupancy (zero BattleState mutation).
    /// </summary>
    internal static List<Vector2I> CollectScreeningContactDestinations(
        BattleAiContext context,
        BattleUnitState threatUnit,
        BattleUnitState protectedUnit,
        int contactRange,
        in ActorNavigationGrid.VirtualOccupancySpec occupancy
    )
    {
        var destinations = new List<Vector2I>();
        SanitizedBattleView view = GetSanitizedView(context);
        BattleGridService grid = context?.grid_service;
        if (!view.IsValid || grid == null || threatUnit == null || protectedUnit == null)
            return destinations;

        BattleMovementQueryService movementService = EnsureMovementQueryBindings(context);
        ActorNavigationGrid cachedNav = movementService?.GetOrBakeActorNavigationGrid(threatUnit.unit_id);
        ActorNavigationGrid ownedNav = null;
        ActorNavigationGrid navGrid = cachedNav;
        try
        {
            if (navGrid == null)
            {
                BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
                if (state == null)
                    return destinations;
                ownedNav = ActorNavigationGrid.Bake(
                    state,
                    grid,
                    threatUnit,
                    macroField: null,
                    bindingIndex: new ActorNavigationGrid.ActiveEquipmentBindingIndex(
                        context.GetEquipmentAbilityBindingIndexTyped()
                    )
                );
                navGrid = ownedNav;
            }

            int resolvedContactRange = Math.Max(contactRange, 1);
            var seen = new HashSet<Vector2I>();
            foreach (Vector2I occupiedCoord in protectedUnit.GetOccupiedCoordsReadViewTyped())
            {
                for (int y = occupiedCoord.Y - resolvedContactRange; y <= occupiedCoord.Y + resolvedContactRange; y++)
                {
                    for (int x = occupiedCoord.X - resolvedContactRange; x <= occupiedCoord.X + resolvedContactRange; x++)
                    {
                        Vector2I coord = new(x, y);
                        if (!seen.Add(coord) || !navGrid.IsInside(coord))
                            continue;
                        int distance = BattleAiActionEvaluatorUtilities.DistanceFromAnchorToUnit(
                            context,
                            threatUnit,
                            coord,
                            protectedUnit
                        );
                        if (distance <= 0 || distance > resolvedContactRange)
                            continue;
                        if (!navGrid.CanPlaceWithVirtualOccupancy(coord, in occupancy, allowUnitTransit: false))
                            continue;
                        destinations.Add(coord);
                    }
                }
            }

            Vector2I threatCoord = threatUnit.GetAnchorCoord();
            destinations.Sort(
                (left, right) =>
                {
                    int leftDistance = grid.GetDistance(threatCoord, left);
                    int rightDistance = grid.GetDistance(threatCoord, right);
                    if (leftDistance != rightDistance)
                        return leftDistance.CompareTo(rightDistance);
                    if (left.Y != right.Y)
                        return left.Y.CompareTo(right.Y);
                    return left.X.CompareTo(right.X);
                }
            );
            return destinations;
        }
        finally
        {
            ownedNav?.Dispose();
        }
    }

    /// <summary>
    /// Computes read-only screening threat path cost via ActorNavigationGrid with virtual occupancy.
    /// </summary>
    internal static int ResolveScreeningThreatPathCost(
        BattleAiContext context,
        BattleUnitState threatUnit,
        IReadOnlyList<Vector2I> destinations,
        int maxCost,
        in ActorNavigationGrid.VirtualOccupancySpec occupancy
    )
    {
        if (context == null || threatUnit == null || destinations == null || destinations.Count == 0)
            return int.MaxValue;

        bool hasCustomOverride = HasCustomContextMoveCostOverride(context);
        if (!hasCustomOverride)
        {
            BattleMovementQueryService movementService = EnsureMovementQueryBindings(context);
            if (movementService != null)
            {
                return movementService.ResolveScreeningPathCost(
                    threatUnit.unit_id,
                    destinations,
                    maxCost,
                    in occupancy
                );
            }
        }

        SanitizedBattleView view = GetSanitizedView(context);
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        BattleGridService grid = context.grid_service;
        if (state == null || grid == null)
            return int.MaxValue;

        Func<StringName, Vector2I, Vector2I, int> customProvider = hasCustomOverride
            ? (_, fromCoord, toCoord) => Math.Max(context.GetMoveCost(threatUnit, fromCoord, toCoord), 1)
            : null;
        using ActorNavigationGrid navGrid = ActorNavigationGrid.Bake(
            state,
            grid,
            threatUnit,
            macroField: null,
            bindingIndex: new ActorNavigationGrid.ActiveEquipmentBindingIndex(
                context.GetEquipmentAbilityBindingIndexTyped()
            ),
            customMoveCostProvider: customProvider
        );
        return navGrid.ResolveScreeningPathCost(
            threatUnit.GetAnchorCoord(),
            destinations,
            maxCost,
            in occupancy
        );
    }

    /// <summary>
    /// Replaces uncached grid.BuildUnitMovePathTreeTyped / ResolveUnitMovePathTyped in
    /// BattleAiMoveToRangeActionEvaluator.BuildPathProgressDecisionImpl using BattleMovementQueryService /
    /// ActorNavigationGrid + MacroNavigationField.
    /// </summary>
    internal static List<DistanceBandApproachCandidate> CollectDistanceBandPathProgressCandidates(
        BattleAiContext context,
        BattleUnitState actor,
        BattleUnitState focusTarget,
        int minDistance,
        int maxDistance,
        int currentTurnMoveBudget,
        int pathSearchBudget,
        out int unreachableSkipCount
    )
    {
        unreachableSkipCount = 0;
        var results = new List<DistanceBandApproachCandidate>();
        SanitizedBattleView view = GetSanitizedView(context);
        BattleGridService grid = context?.grid_service;
        if (
            !view.IsValid
            || actor == null
            || focusTarget == null
            || grid == null
            || currentTurnMoveBudget <= 0
        )
        {
            return results;
        }

        bool hasCustomOverride = HasCustomContextMoveCostOverride(context);
        if (!hasCustomOverride)
        {
            BattleMovementQueryService movementService = EnsureMovementQueryBindings(context);
            if (movementService != null)
            {
                MovementPathTargetResult queryResult =
                    movementService.CollectDistanceBandPathTargetsTyped(
                        actor.unit_id,
                        focusTarget.unit_id,
                        minDistance,
                        maxDistance,
                        currentTurnMoveBudget,
                        maxNodes: 0,
                        maxDestinations: 0,
                        pathTreeMinDestinationCount: 0,
                        includeOrigin: false,
                        preferProgress: true,
                        useBoundedCrossTurn: true
                    );
                if (queryResult != null && (queryResult.Ok || queryResult.RejectReason != "missing_unit"))
                {
                    unreachableSkipCount = queryResult.UnreachableDestinationCount;
                    if (queryResult.Ok)
                    {
                        for (int i = 0; i < queryResult.Candidates.Count; i++)
                        {
                            MovementPathTargetCandidate c = queryResult.Candidates[i];
                            if (c == null || c.Coord == actor.GetAnchorCoord() || c.SpentCost <= 0)
                                continue;
                            results.Add(
                                new DistanceBandApproachCandidate(
                                    c.DestinationCoord,
                                    c.Coord,
                                    c.PathCost,
                                    c.PathLength,
                                    c.SpentCost
                                )
                            );
                        }
                    }
                    return results;
                }
            }
        }

        // Custom move_cost_callback override or unbound test context: use ActorNavigationGrid directly.
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        if (state == null)
            return results;

        Func<StringName, Vector2I, Vector2I, int> customProvider = hasCustomOverride
            ? (_, fromCoord, toCoord) => context.GetMoveCost(actor, fromCoord, toCoord)
            : null;
        using ActorNavigationGrid navGrid = ActorNavigationGrid.Bake(
            state,
            grid,
            actor,
            macroField: null,
            bindingIndex: new ActorNavigationGrid.ActiveEquipmentBindingIndex(
                context.GetEquipmentAbilityBindingIndexTyped()
            ),
            customMoveCostProvider: customProvider
        );

        int resolvedMin = Math.Max(minDistance, 0);
        int resolvedMax = Math.Max(maxDistance, resolvedMin);
        var seen = new HashSet<Vector2I>();
        var destinations = new List<Vector2I>();
        foreach (Vector2I occupiedCoord in focusTarget.GetOccupiedCoordsReadViewTyped())
        {
            for (int y = occupiedCoord.Y - resolvedMax; y <= occupiedCoord.Y + resolvedMax; y++)
            {
                for (int x = occupiedCoord.X - resolvedMax; x <= occupiedCoord.X + resolvedMax; x++)
                {
                    Vector2I coord = new(x, y);
                    if (!seen.Add(coord) || !navGrid.IsInside(coord))
                        continue;
                    int distance = BattleAiActionEvaluatorUtilities.DistanceFromAnchorToUnit(
                        context,
                        actor,
                        coord,
                        focusTarget
                    );
                    if (distance < resolvedMin || distance > resolvedMax)
                        continue;
                    destinations.Add(coord);
                }
            }
        }

        Vector2I actorOrigin = actor.GetAnchorCoord();
        destinations.Sort(
            (left, right) =>
            {
                int leftDist = grid.GetDistance(actorOrigin, left);
                int rightDist = grid.GetDistance(actorOrigin, right);
                if (leftDist != rightDist)
                    return leftDist.CompareTo(rightDist);
                if (left.Y != right.Y)
                    return left.Y.CompareTo(right.Y);
                return left.X.CompareTo(right.X);
            }
        );

        foreach (Vector2I destination in destinations)
        {
            ActorNavigationGrid.ShortestPathResult pathResult = navGrid.FindShortestPath(
                actorOrigin,
                destination,
                maxNodes: 0
            );
            if (!pathResult.Ok || pathResult.Cost > pathSearchBudget)
            {
                unreachableSkipCount++;
                continue;
            }
            IReadOnlyList<Vector2I> path = pathResult.Path;
            if (path == null || path.Count <= 1)
                continue;

            int spent = 0;
            Vector2I landing = actorOrigin;
            int landingSpent = 0;
            for (int i = 1; i < path.Count; i++)
            {
                Vector2I next = path[i];
                int stepCost = navGrid.GetStepCost(path[i - 1], next);
                if (spent + stepCost > currentTurnMoveBudget)
                    break;
                spent += stepCost;
                if (navGrid.CanStandAt(next))
                {
                    landing = next;
                    landingSpent = spent;
                }
            }
            if (landing == actorOrigin || landingSpent <= 0)
                continue;

            results.Add(
                new DistanceBandApproachCandidate(
                    destination,
                    landing,
                    pathResult.Cost,
                    path.Count,
                    landingSpent
                )
            );
        }

        return results;
    }

    internal static int ResolveThreatReadyInTu(SanitizedBattleView view, BattleUnitState threatUnit)
    {
        if (threatUnit == null)
            return int.MaxValue;
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        if (state?.timeline?.ready_unit_ids?.Contains(threatUnit.unit_id) == true)
            return 0;

        int ratePercent = BattleTemporalStatusService.GetActionProgressRatePercent(threatUnit);
        if (ratePercent <= 0)
            return int.MaxValue;

        int threshold = threatUnit.GetActionThresholdTyped();
        if (threshold <= 0)
            threshold = BattleUnitState.DefaultActionThreshold;
        int progress = Math.Clamp(
            threatUnit.GetActionProgressTyped(),
            0,
            Math.Max(threshold - 1, 0)
        );
        int remainingProgress = Math.Max(threshold - progress, 0);
        return (remainingProgress * 100 + ratePercent - 1) / ratePercent;
    }

    /// <summary>
    /// Computes marginal terrain approach-cost delta for candidate slow/impeding terrain fields
    /// using local-window bounded A* on ActorNavigationGrid (zero BattleState cloning, zero
    private sealed class GroundFieldDecisionCache : BattleAiContext.IBattleAiDecisionCache
    {
        internal BattleState LiveState;
        internal BattleState ReadState;
        internal long TerrainTopologyRevision;
        internal long OccupancyRevision;
        internal int CurrentTu;
        internal uint RootWriteEpoch;
        internal StringName ActorUnitId = EmptyStringName;
        internal int AliveUnitCount;

        internal List<BattleUnitState> AliveUnits;
        internal Dictionary<StringName, HashSet<Vector2I>> FactionGoals;
        internal Dictionary<(StringName SourceId, StringName EffectId), List<Vector2I>> ExistingTerrainEffectCoords;
        internal Dictionary<StringName, CachedMoverApproachBaseline> ApproachBaselines;
        internal Dictionary<int, List<CachedShooterRayBaseline>> RayBaselinesByDuration;

        internal bool Matches(
            BattleState liveState,
            int currentTu,
            StringName actorUnitId
        )
        {
            return ReferenceEquals(LiveState, liveState)
                && TerrainTopologyRevision == liveState.TerrainTopologyRevision
                && OccupancyRevision == liveState.OccupancyRevision
                && CurrentTu == currentTu
                && RootWriteEpoch == liveState.CaptureRootWriteEpoch()
                && ActorUnitId == actorUnitId;
        }

        internal void Reset(BattleState liveState, int currentTu, StringName actorUnitId)
        {
            Clear();
            LiveState = liveState;
            ReadState = liveState.runtime_edges_dirty
                ? BattleDetachedPreviewState.Create(liveState).State
                : liveState;
            TerrainTopologyRevision = liveState.TerrainTopologyRevision;
            OccupancyRevision = liveState.OccupancyRevision;
            CurrentTu = currentTu;
            RootWriteEpoch = liveState.CaptureRootWriteEpoch();
            ActorUnitId = actorUnitId;

            AliveUnits = new List<BattleUnitState>();
            foreach (BattleUnitState u in ReadState.EnumerateUnitsReadOnly())
            {
                if (u != null && u.IsAlive())
                    AliveUnits.Add(u);
            }
            AliveUnitCount = AliveUnits.Count;
        }

        internal HashSet<Vector2I> GetOrBuildFactionGoals(StringName moverFactionId, BattleGridService grid)
        {
            FactionGoals ??= new Dictionary<StringName, HashSet<Vector2I>>();
            if (FactionGoals.TryGetValue(moverFactionId, out HashSet<Vector2I> cached))
                return cached;

            var goals = new HashSet<Vector2I>();
            for (int o = 0; o < AliveUnits.Count; o++)
            {
                BattleUnitState opponent = AliveUnits[o];
                if (opponent.faction_id == moverFactionId)
                    continue;
                foreach (Vector2I occ in opponent.GetOccupiedCoordsReadViewTyped())
                {
                    foreach (Vector2I neighbor in grid.GetNeighbors4(ReadState, occ))
                        goals.Add(neighbor);
                }
            }
            FactionGoals[moverFactionId] = goals;
            return goals;
        }

        internal IReadOnlyList<Vector2I> GetExistingTerrainEffectCoords(
            StringName sourceUnitId,
            StringName effectId
        )
        {
            if (ExistingTerrainEffectCoords == null)
            {
                ExistingTerrainEffectCoords =
                    new Dictionary<(StringName, StringName), List<Vector2I>>();
                var seenPerCell = new HashSet<(StringName, StringName)>();
                foreach (BattleState.BattleCellEntry entry in ReadState.EnumerateCellEntriesReadOnly())
                {
                    BattleCellState cell = entry.Cell;
                    if (cell?.timed_terrain_effects == null || cell.timed_terrain_effects.Count == 0)
                        continue;
                    seenPerCell.Clear();
                    for (int i = 0; i < cell.timed_terrain_effects.Count; i++)
                    {
                        BattleTerrainEffectState eff = cell.timed_terrain_effects[i];
                        if (eff == null)
                            continue;
                        var key = (eff.source_unit_id, eff.effect_id);
                        if (!seenPerCell.Add(key))
                            continue;
                        if (!ExistingTerrainEffectCoords.TryGetValue(key, out List<Vector2I> list))
                        {
                            list = new List<Vector2I>();
                            ExistingTerrainEffectCoords[key] = list;
                        }
                        list.Add(entry.Coord);
                    }
                }
            }
            return ExistingTerrainEffectCoords.TryGetValue((sourceUnitId, effectId), out List<Vector2I> coords)
                ? coords
                : Array.Empty<Vector2I>();
        }

        public void Clear()
        {
            LiveState = null;
            ReadState = null;
            AliveUnits = null;
            FactionGoals?.Clear();
            ExistingTerrainEffectCoords?.Clear();
            ApproachBaselines?.Clear();
            RayBaselinesByDuration?.Clear();
        }
    }

    private sealed class CachedMoverApproachBaseline
    {
        internal int Cost;
        internal HashSet<int> PathAnchorIndices;
        internal int PathMinX;
        internal int PathMaxX;
        internal int PathMinY;
        internal int PathMaxY;
    }

    private readonly struct CachedEligibleRay
    {
        internal CachedEligibleRay(
            BattleUnitState defender,
            SkillDefinition skill,
            IReadOnlyList<CombatEffectDefinition> roleEffects,
            int oldChance,
            int pairMinX,
            int pairMaxX,
            int pairMinY,
            int pairMaxY
        )
        {
            Defender = defender;
            Skill = skill;
            RoleEffects = roleEffects;
            OldChance = oldChance;
            PairMinX = pairMinX;
            PairMaxX = pairMaxX;
            PairMinY = pairMinY;
            PairMaxY = pairMaxY;
        }

        internal BattleUnitState Defender { get; }
        internal SkillDefinition Skill { get; }
        internal IReadOnlyList<CombatEffectDefinition> RoleEffects { get; }
        internal int OldChance { get; }
        internal int PairMinX { get; }
        internal int PairMaxX { get; }
        internal int PairMinY { get; }
        internal int PairMaxY { get; }
    }

    private sealed class CachedShooterRayBaseline
    {
        internal BattleUnitState Shooter;
        internal BattleUnitState Projected;
        internal int BestOldChance;
        internal List<CachedEligibleRay> EligibleRays;
        internal int UnionMinX;
        internal int UnionMaxX;
        internal int UnionMinY;
        internal int UnionMaxY;
    }

    private static GroundFieldDecisionCache ResolveGroundFieldDecisionCache(
        BattleAiContext rootAiContext,
        BattleAiScoreContextAdapter scoreAdapter,
        BattleMovementQueryService sharedMovementQuery,
        BattleState liveState,
        int currentTu,
        StringName actorUnitId
    )
    {
        bool isDecisionBound =
            sharedMovementQuery?.CaptureCacheDiagnostics().DecisionBound == true;
        if (isDecisionBound)
        {
            if (rootAiContext != null)
            {
                if (rootAiContext.GroundFieldDecisionCache is GroundFieldDecisionCache existing)
                {
                    if (existing.Matches(liveState, currentTu, actorUnitId))
                        return existing;
                    existing.Reset(liveState, currentTu, actorUnitId);
                    return existing;
                }
                var created = new GroundFieldDecisionCache();
                created.Reset(liveState, currentTu, actorUnitId);
                rootAiContext.GroundFieldDecisionCache = created;
                return created;
            }
            if (scoreAdapter != null)
            {
                if (scoreAdapter.GroundFieldDecisionCache is GroundFieldDecisionCache existing)
                {
                    if (existing.Matches(liveState, currentTu, actorUnitId))
                        return existing;
                    existing.Reset(liveState, currentTu, actorUnitId);
                    return existing;
                }
                var created = new GroundFieldDecisionCache();
                created.Reset(liveState, currentTu, actorUnitId);
                scoreAdapter.GroundFieldDecisionCache = created;
                return created;
            }
        }

        var transient = new GroundFieldDecisionCache();
        transient.Reset(liveState, currentTu, actorUnitId);
        return transient;
    }

    /// <summary>
    /// int.MaxValue/4 full-map double Dijkstra).
    /// </summary>
    internal static int EstimateTerrainApproachCostDelta(
        IBattleAiScoreContext context,
        BattleAiScoreInput input,
        IReadOnlyList<CombatEffectDefinition> moveCostEffects,
        int duration
    )
    {
        if (
            context == null
            || input == null
            || context.unit_state == null
            || context.grid_service == null
            || moveCostEffects == null
            || moveCostEffects.Count == 0
            || duration <= 0
        )
        {
            return 0;
        }

        SanitizedBattleView view = GetSanitizedView(context);
        BattleState liveState = BattleAiSanitizedBridge.UnwrapState(view);
        BattleGridService grid = context.grid_service;
        if (liveState == null)
            return 0;

        (BattleAiContext rootAiContext, BattleAiScoreContextAdapter scoreAdapter) =
            UnwrapRootScoreContext(context);
        BattleMovementQueryService sharedMovementQuery =
            rootAiContext?.GetAiQueryService()?.GetMovementQueryService()
            ?? scoreAdapter?.MovementQueryService;
        int currentTu = view.CurrentTu;
        GroundFieldDecisionCache cache = ResolveGroundFieldDecisionCache(
            rootAiContext,
            scoreAdapter,
            sharedMovementQuery,
            liveState,
            currentTu,
            context.unit_state.unit_id
        );
        BattleState state = cache.ReadState;

        Vector2I mapSize = state.map_size;
        int width = Math.Max(mapSize.X, 0);
        int height = Math.Max(mapSize.Y, 0);
        if (width <= 0 || height <= 0)
            return 0;

        // Collect valid distinct candidate coords.
        var candidateCoordSet = new HashSet<Vector2I>();
        var candidateCoords = new List<Vector2I>();
        foreach (Vector2I coord in input.ground_terrain_effect_coords)
        {
            if (state.ContainsCell(coord) && candidateCoordSet.Add(coord))
                candidateCoords.Add(coord);
        }
        if (candidateCoords.Count == 0)
            return 0;

        // Check if all move-cost effects require ground contact (fast skip for flying movers).
        bool allRequireGroundContact = true;
        bool anyReplacesExisting = false;
        var replacedEffectIds = new HashSet<StringName>();
        for (int i = 0; i < moveCostEffects.Count; i++)
        {
            CombatEffectDefinition eff = moveCostEffects[i];
            if (!eff.TerrainRequiresGroundContact)
                allRequireGroundContact = false;
            if (eff.TerrainReplaceExistingFromSource && eff.TerrainMaxActiveInstancesPerSource == 1)
            {
                anyReplacesExisting = true;
                replacedEffectIds.Add(eff.TerrainEffectId);
            }
        }

        // Collect coords of any same-source existing timed terrain effects that would be replaced (cached per decision).
        var removedCoords = new List<Vector2I>();
        if (anyReplacesExisting)
        {
            StringName casterId = context.unit_state.unit_id;
            var removedDedup = new HashSet<Vector2I>();
            foreach (StringName replacedId in replacedEffectIds)
            {
                IReadOnlyList<Vector2I> existingCoords = cache.GetExistingTerrainEffectCoords(
                    casterId,
                    replacedId
                );
                for (int i = 0; i < existingCoords.Count; i++)
                {
                    if (removedDedup.Add(existingCoords[i]))
                        removedCoords.Add(existingCoords[i]);
                }
            }
        }

        bool hasRemovedCoords = removedCoords.Count > 0;
        var allTouchedCellCoords = new HashSet<Vector2I>(candidateCoords);
        for (int i = 0; i < removedCoords.Count; i++)
            allTouchedCellCoords.Add(removedCoords[i]);

        // Bounding box of touched cells for fast path-intersection precheck.
        int fieldMinX = width;
        int fieldMaxX = -1;
        int fieldMinY = height;
        int fieldMaxY = -1;
        foreach (Vector2I c in allTouchedCellCoords)
        {
            if (c.X < fieldMinX) fieldMinX = c.X;
            if (c.X > fieldMaxX) fieldMaxX = c.X;
            if (c.Y < fieldMinY) fieldMinY = c.Y;
            if (c.Y > fieldMaxY) fieldMaxY = c.Y;
        }

        List<BattleUnitState> aliveUnits = cache.AliveUnits;
        if (aliveUnits.Count < 2)
            return 0;

        if (sharedMovementQuery != null)
            sharedMovementQuery.SetEquipmentAbilityBindings(context.equipment_ability_bindings);
        ActorNavigationGrid.ActiveEquipmentBindingIndex? lazyBindingIndex = null;

        StringName casterFaction = context.unit_state.faction_id;
        cache.ApproachBaselines ??= new Dictionary<StringName, CachedMoverApproachBaseline>();
        List<int> pathScratch = null;
        int result = 0;

        for (int m = 0; m < aliveUnits.Count; m++)
        {
            BattleUnitState mover = aliveUnits[m];
            if (ResolveThreatReadyInTu(view, mover) >= duration)
                continue;

            bool moverHasFly = mover.HasMovementTag(TagFly);
            if (allRequireGroundContact && moverHasFly)
                continue;

            HashSet<Vector2I> goals = cache.GetOrBuildFactionGoals(mover.faction_id, grid);
            if (goals.Count == 0)
                continue;

            ActorNavigationGrid cachedNav = sharedMovementQuery?.GetOrBakeActorNavigationGrid(mover.unit_id);
            ActorNavigationGrid ownedNav = null;
            ActorNavigationGrid navGrid = cachedNav;
            try
            {
                if (navGrid == null)
                {
                    lazyBindingIndex ??= new ActorNavigationGrid.ActiveEquipmentBindingIndex(
                        context.equipment_ability_bindings
                    );
                    ownedNav = ActorNavigationGrid.Bake(
                        state,
                        grid,
                        mover,
                        macroField: null,
                        bindingIndex: lazyBindingIndex.Value
                    );
                    navGrid = ownedNav;
                }

                // Resolve or compute mover's baseline shortest approach ONCE per decision.
                if (!cache.ApproachBaselines.TryGetValue(mover.unit_id, out CachedMoverApproachBaseline beforeBaseline))
                {
                    pathScratch ??= new List<int>(64);
                    ActorNavigationGrid.LocalApproachResult beforeRes = navGrid.ComputeBoundedApproachCost(
                        mover.GetAnchorCoord(),
                        goals,
                        destTerrainCostOverrides: null,
                        markedAnchorIndices: null,
                        maxNodes: ActorNavigationGrid.DefaultCrossTurnMaxNodes,
                        restrictToLocalWindow: false,
                        outPathAnchorIndices: pathScratch
                    );
                    beforeBaseline = new CachedMoverApproachBaseline
                    {
                        Cost = beforeRes.Cost,
                    };
                    if (beforeRes.Cost != int.MaxValue && pathScratch.Count > 0)
                    {
                        var pathSet = new HashSet<int>(pathScratch.Count);
                        int pMinX = width;
                        int pMaxX = -1;
                        int pMinY = height;
                        int pMaxY = -1;
                        for (int pi = 0; pi < pathScratch.Count; pi++)
                        {
                            int idx = pathScratch[pi];
                            pathSet.Add(idx);
                            int px = idx % width;
                            int py = idx / width;
                            if (px < pMinX) pMinX = px;
                            if (px > pMaxX) pMaxX = px;
                            if (py < pMinY) pMinY = py;
                            if (py > pMaxY) pMaxY = py;
                        }
                        beforeBaseline.PathAnchorIndices = pathSet;
                        beforeBaseline.PathMinX = pMinX;
                        beforeBaseline.PathMaxX = pMaxX;
                        beforeBaseline.PathMinY = pMinY;
                        beforeBaseline.PathMaxY = pMaxY;
                    }
                    cache.ApproachBaselines[mover.unit_id] = beforeBaseline;
                }

                if (beforeBaseline.Cost == int.MaxValue)
                    continue;

                // Exact zero-allocation fast-skip when no existing field is removed:
                // all candidate effects add positive move_cost_delta, so if mover's optimal before-path
                // bounding box cannot intersect any anchor whose footprint touches candidateCoords,
                // mover's shortest path cost is mathematically guaranteed unchanged (delta == 0).
                if (!hasRemovedCoords && beforeBaseline.PathAnchorIndices != null)
                {
                    int fpX = navGrid.FootprintSize.X;
                    int fpY = navGrid.FootprintSize.Y;
                    int affMinX = Math.Max(0, fieldMinX - fpX + 1);
                    int affMaxX = Math.Min(width - fpX, fieldMaxX);
                    int affMinY = Math.Max(0, fieldMinY - fpY + 1);
                    int affMaxY = Math.Min(height - fpY, fieldMaxY);
                    if (
                        beforeBaseline.PathMaxX < affMinX
                        || beforeBaseline.PathMinX > affMaxX
                        || beforeBaseline.PathMaxY < affMinY
                        || beforeBaseline.PathMinY > affMaxY
                    )
                    {
                        continue;
                    }
                }

                // Compute affected anchor indices & counterfactual DestTerrainCost overrides for this mover.
                Dictionary<int, int> afterOverrides = BuildCounterfactualDestCostOverrides(
                    state,
                    navGrid,
                    context.unit_state,
                    mover,
                    moverHasFly,
                    currentTu,
                    candidateCoordSet,
                    allTouchedCellCoords,
                    moveCostEffects,
                    replacedEffectIds,
                    out bool anyCostDecreased
                );
                if (afterOverrides.Count == 0)
                    continue;

                // Exact short-circuit: if no cell cost decreased and no overridden anchor lies on
                // mover's optimal before-path, the optimal path cost is guaranteed unchanged.
                if (!anyCostDecreased && beforeBaseline.PathAnchorIndices != null)
                {
                    bool touchesPath = false;
                    foreach (int overriddenIdx in afterOverrides.Keys)
                    {
                        if (beforeBaseline.PathAnchorIndices.Contains(overriddenIdx))
                        {
                            touchesPath = true;
                            break;
                        }
                    }
                    if (!touchesPath)
                        continue;
                }

                ActorNavigationGrid.LocalApproachResult afterApproach = navGrid.ComputeBoundedApproachCost(
                    mover.GetAnchorCoord(),
                    goals,
                    destTerrainCostOverrides: afterOverrides,
                    markedAnchorIndices: null,
                    maxNodes: ActorNavigationGrid.DefaultCrossTurnMaxNodes,
                    restrictToLocalWindow: false
                );
                if (afterApproach.Cost == int.MaxValue)
                    continue;

                int delta = afterApproach.Cost - beforeBaseline.Cost;
                result += mover.faction_id == casterFaction ? -delta : delta;
            }
            finally
            {
                ownedNav?.Dispose();
            }
        }

        return result;
    }

    private static Dictionary<int, int> BuildCounterfactualDestCostOverrides(
        BattleState state,
        ActorNavigationGrid navGrid,
        BattleUnitState caster,
        BattleUnitState mover,
        bool moverHasFly,
        int currentTu,
        HashSet<Vector2I> addedCoords,
        HashSet<Vector2I> allTouchedCellCoords,
        IReadOnlyList<CombatEffectDefinition> moveCostEffects,
        HashSet<StringName> replacedEffectIds,
        out bool anyCostDecreased
    )
    {
        var overrides = new Dictionary<int, int>();
        anyCostDecreased = false;
        int width = navGrid.Width;
        int height = navGrid.Height;
        int fpX = navGrid.FootprintSize.X;
        int fpY = navGrid.FootprintSize.Y;
        StringName casterId = caster.unit_id;

        // Collect all anchors whose footprint intersects any touched cell.
        var affectedAnchors = new HashSet<Vector2I>();
        foreach (Vector2I cellCoord in allTouchedCellCoords)
        {
            int minAx = Math.Max(0, cellCoord.X - fpX + 1);
            int maxAx = Math.Min(width - fpX, cellCoord.X);
            int minAy = Math.Max(0, cellCoord.Y - fpY + 1);
            int maxAy = Math.Min(height - fpY, cellCoord.Y);
            for (int ay = minAy; ay <= maxAy; ay++)
            {
                for (int ax = minAx; ax <= maxAx; ax++)
                    affectedAnchors.Add(new Vector2I(ax, ay));
            }
        }

        ushort[] staticBase = navGrid.MacroTopology?.StaticBaseTerrainCost;
        if (staticBase == null)
            return overrides;

        foreach (Vector2I anchor in affectedAnchors)
        {
            int anchorIdx = anchor.Y * width + anchor.X;
            int maxAfterTimed = 0;

            for (int dy = 0; dy < fpY; dy++)
            {
                for (int dx = 0; dx < fpX; dx++)
                {
                    Vector2I c = new(anchor.X + dx, anchor.Y + dy);
                    if (!state.TryResolveCellReadOnly(c, out BattleCellState cell) || cell == null)
                        continue;

                    // Existing timed effects (minus replaced same-source effects)
                    if (cell.timed_terrain_effects != null)
                    {
                        for (int i = 0; i < cell.timed_terrain_effects.Count; i++)
                        {
                            BattleTerrainEffectState eff = cell.timed_terrain_effects[i];
                            if (eff == null)
                                continue;
                            if (
                                replacedEffectIds.Count > 0
                                && eff.source_unit_id == casterId
                                && replacedEffectIds.Contains(eff.effect_id)
                            )
                            {
                                continue;
                            }
                            if (
                                eff.remaining_tu <= 0
                                && CombatEffectContentRules.ToLifetimePolicy(eff.lifetime_policy)
                                    != CombatEffectLifetimePolicy.Battle
                            )
                            {
                                continue;
                            }
                            if (eff.move_cost_delta <= maxAfterTimed)
                                continue;
                            if (!eff.IsActiveAt(currentTu))
                                continue;
                            if (eff.terrain_requires_ground_contact && moverHasFly)
                                continue;
                            BattleUnitState src = null;
                            if (eff.source_unit_id != EmptyStringName)
                                state.TryResolveUnitReadOnly(eff.source_unit_id, out src);
                            if (!BattleTargetTeamRules.IsUnitValidForFilter(src, mover, eff.target_team_filter))
                                continue;
                            if (IsBlockedByNonstackingStatus(mover, eff.does_not_stack_with_status_id, eff.does_not_stack_with_status_ids))
                                continue;
                            maxAfterTimed = eff.move_cost_delta;
                        }
                    }

                    // Candidate added effects on this cell
                    if (addedCoords.Contains(c))
                    {
                        for (int i = 0; i < moveCostEffects.Count; i++)
                        {
                            CombatEffectDefinition eff = moveCostEffects[i];
                            if (eff.MoveCostDelta <= maxAfterTimed)
                                continue;
                            if (eff.TerrainRequiresGroundContact && moverHasFly)
                                continue;
                            StringName filter =
                                eff.EffectTargetTeamFilter == null || eff.EffectTargetTeamFilter.IsEmpty
                                    ? TargetTeamFilterAny
                                    : eff.EffectTargetTeamFilter;
                            if (!BattleTargetTeamRules.IsUnitValidForFilter(caster, mover, filter))
                                continue;
                            if (IsBlockedByNonstackingStatus(mover, eff.DoesNotStackWithStatusId, eff.DoesNotStackWithStatusIds))
                                continue;
                            maxAfterTimed = eff.MoveCostDelta;
                        }
                    }
                }
            }

            int afterDestCost = staticBase[anchorIdx] + maxAfterTimed;
            int beforeDestCost = navGrid.GetDestTerrainCost(anchor);
            if (afterDestCost != beforeDestCost)
            {
                overrides[anchorIdx] = afterDestCost;
                if (afterDestCost < beforeDestCost)
                    anyCostDecreased = true;
            }
        }

        return overrides;
    }

    private static bool IsBlockedByNonstackingStatus(
        BattleUnitState mover,
        StringName singleStatusId,
        IReadOnlyList<StringName> statusIds
    )
    {
        if (singleStatusId != EmptyStringName && mover.HasStatusEffect(singleStatusId))
            return true;
        if (statusIds != null)
        {
            for (int i = 0; i < statusIds.Count; i++)
            {
                StringName id = statusIds[i];
                if (id != EmptyStringName && mover.HasStatusEffect(id))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Evaluates ray-disadvantage delta for candidate sand/smoke terrain fields using CoW detached
    /// branches inside the sanitized bridge (zero BattleState exposure to AI evaluators).
    /// Caches baseline eligible (shooter, defender, skill) rays once per decision and only
    /// re-evaluates individual rays whose bounding box overlaps the modified terrain cells.
    /// </summary>
    internal static int EstimateTerrainRayDisadvantageDelta(
        IBattleAiScoreContext context,
        BattleAiScoreInput input,
        IReadOnlyList<CombatEffectDefinition> effects,
        int duration,
        int sourceSkillLevel,
        int terrainWeight,
        Func<BattleUnitState, int, BattleUnitState> buildThreatActivationProjection,
        Func<IBattleAiScoreContext, BattleUnitState, BattleUnitState, SkillDefinition, int, bool> canThreatUseSkillAtActivation,
        Func<BattleUnitState, SkillDefinition, ISkillCatalog, IReadOnlyList<CombatEffectDefinition>> collectRoleThreatEffects
    )
    {
        if (
            context == null
            || input == null
            || context.unit_state == null
            || context.grid_service == null
            || effects == null
            || effects.Count == 0
            || duration <= 0
        )
        {
            return 0;
        }

        SanitizedBattleView view = GetSanitizedView(context);
        BattleState liveSanitized = BattleAiSanitizedBridge.UnwrapState(view);
        if (liveSanitized == null)
            return 0;

        (BattleAiContext rootAiContext, BattleAiScoreContextAdapter scoreAdapter) =
            UnwrapRootScoreContext(context);
        BattleMovementQueryService sharedMovementQuery =
            rootAiContext?.GetAiQueryService()?.GetMovementQueryService()
            ?? scoreAdapter?.MovementQueryService;
        int now = view.CurrentTu;
        GroundFieldDecisionCache cache = ResolveGroundFieldDecisionCache(
            rootAiContext,
            scoreAdapter,
            sharedMovementQuery,
            liveSanitized,
            now,
            context.unit_state.unit_id
        );
        BattleState before = cache.ReadState;
        List<BattleUnitState> aliveUnits = cache.AliveUnits;
        if (aliveUnits.Count < 2)
            return 0;

        // Collect modified cells & their bounding box BEFORE creating any CoW branch.
        var candidateCoords = new List<Vector2I>();
        var candidateDedup = new HashSet<Vector2I>();
        foreach (Vector2I c in input.ground_terrain_effect_coords)
        {
            if (before.ContainsCell(c) && candidateDedup.Add(c))
                candidateCoords.Add(c);
        }
        if (candidateCoords.Count == 0)
            return 0;

        int modMinX = int.MaxValue;
        int modMaxX = int.MinValue;
        int modMinY = int.MaxValue;
        int modMaxY = int.MinValue;
        for (int i = 0; i < candidateCoords.Count; i++)
        {
            Vector2I c = candidateCoords[i];
            if (c.X < modMinX) modMinX = c.X;
            if (c.X > modMaxX) modMaxX = c.X;
            if (c.Y < modMinY) modMinY = c.Y;
            if (c.Y > modMaxY) modMaxY = c.Y;
        }

        List<(StringName EffectId, IReadOnlyList<Vector2I> Coords)> replacements = null;
        for (int i = 0; i < effects.Count; i++)
        {
            CombatEffectDefinition effect = effects[i];
            if (
                effect.TerrainReplaceExistingFromSource
                && effect.TerrainMaxActiveInstancesPerSource == 1
            )
            {
                IReadOnlyList<Vector2I> remCoords = cache.GetExistingTerrainEffectCoords(
                    context.unit_state.unit_id,
                    effect.TerrainEffectId
                );
                if (remCoords.Count > 0)
                {
                    replacements ??= new List<(StringName, IReadOnlyList<Vector2I>)>();
                    replacements.Add((effect.TerrainEffectId, remCoords));
                    for (int r = 0; r < remCoords.Count; r++)
                    {
                        Vector2I rc = remCoords[r];
                        if (rc.X < modMinX) modMinX = rc.X;
                        if (rc.X > modMaxX) modMaxX = rc.X;
                        if (rc.Y < modMinY) modMinY = rc.Y;
                        if (rc.Y > modMaxY) modMaxY = rc.Y;
                    }
                }
            }
        }

        if (modMinX > modMaxX)
            return 0;

        // Build or reuse the exact per-decision baseline of eligible (shooter, defender, skill) rays.
        cache.RayBaselinesByDuration ??= new Dictionary<int, List<CachedShooterRayBaseline>>();
        if (!cache.RayBaselinesByDuration.TryGetValue(duration, out List<CachedShooterRayBaseline> rayBaselines))
        {
            rayBaselines = BuildShooterRayBaselines(
                context,
                view,
                before,
                aliveUnits,
                duration,
                buildThreatActivationProjection,
                canThreatUseSkillAtActivation,
                collectRoleThreatEffects
            );
            cache.RayBaselinesByDuration[duration] = rayBaselines;
        }
        if (rayBaselines.Count == 0)
            return 0;

        // Fast exact precheck: if NO eligible (shooter, defender) ray overlaps [modMinX..modMaxX, modMinY..modMaxY],
        // every ray has newCheck == oldCheck -> delta is guaranteed 0 with ZERO CoW allocations!
        List<CachedShooterRayBaseline> affectedShooters = null;
        for (int s = 0; s < rayBaselines.Count; s++)
        {
            CachedShooterRayBaseline baseline = rayBaselines[s];
            if (
                baseline.UnionMaxX < modMinX
                || baseline.UnionMinX > modMaxX
                || baseline.UnionMaxY < modMinY
                || baseline.UnionMinY > modMaxY
            )
            {
                continue;
            }
            bool anyRayOverlaps = false;
            List<CachedEligibleRay> rays = baseline.EligibleRays;
            for (int r = 0; r < rays.Count; r++)
            {
                CachedEligibleRay ray = rays[r];
                if (
                    ray.PairMaxX >= modMinX
                    && ray.PairMinX <= modMaxX
                    && ray.PairMaxY >= modMinY
                    && ray.PairMinY <= modMaxY
                )
                {
                    anyRayOverlaps = true;
                    break;
                }
            }
            if (anyRayOverlaps)
            {
                affectedShooters ??= new List<CachedShooterRayBaseline>();
                affectedShooters.Add(baseline);
            }
        }
        if (affectedShooters == null || affectedShooters.Count == 0)
            return 0;

        // Lazily create CoW branch ONLY for candidates that actually overlap at least one eligible ray.
        BattleState after = BattleDetachedPreviewState.Create(liveSanitized).State;
        if (replacements != null)
        {
            for (int ri = 0; ri < replacements.Count; ri++)
            {
                (StringName effectId, IReadOnlyList<Vector2I> remCoords) = replacements[ri];
                for (int r = 0; r < remCoords.Count; r++)
                {
                    BattleCellState writeCell = after.GetCellForWrite(remCoords[r]);
                    writeCell?.timed_terrain_effects.RemoveAll(e =>
                        e.source_unit_id == context.unit_state.unit_id
                        && e.effect_id == effectId
                    );
                }
            }
        }

        for (int i = 0; i < effects.Count; i++)
        {
            CombatEffectDefinition effect = effects[i];
            long sequence = after.AllocateTerrainFieldCreationSequence();
            StringName candidateFieldInstanceId = new($"ai_candidate_{sequence}");
            StringName candidateTargetTeamFilter =
                effect.EffectTargetTeamFilter == null || effect.EffectTargetTeamFilter.IsEmpty
                    ? TargetTeamFilterAny
                    : effect.EffectTargetTeamFilter;
            for (int cIdx = 0; cIdx < candidateCoords.Count; cIdx++)
            {
                Vector2I coord = candidateCoords[cIdx];
                BattleCellState writeCell = after.GetCellForWrite(coord);
                if (writeCell == null)
                    continue;
                writeCell.timed_terrain_effects.Add(
                    new BattleTerrainEffectState
                    {
                        field_instance_id = candidateFieldInstanceId,
                        effect_id = effect.TerrainEffectId,
                        source_unit_id = context.unit_state.unit_id,
                        source_skill_id = input.skill_id,
                        source_skill_level = sourceSkillLevel,
                        field_created_tu = now,
                        field_lifetime_updated_tu = now,
                        field_creation_sequence = sequence,
                        placement_height = writeCell.current_height,
                        remaining_tu = effect.DurationTu,
                        lifetime_policy = effect.LifetimePolicy,
                        move_cost_delta = effect.MoveCostDelta,
                        terrain_requires_ground_contact = effect.TerrainRequiresGroundContact,
                        target_team_filter = candidateTargetTeamFilter,
                        does_not_stack_with_status_id = effect.DoesNotStackWithStatusId,
                        does_not_stack_with_status_ids = new List<StringName>(effect.DoesNotStackWithStatusIds),
                        accuracy_modifier_spec = effect.AccuracyModifierSpec?.Clone(),
                    }
                );
            }
        }

        using var hit = new BattleHitResolver();
        var policy = new BattleAttackCheckPolicyService();
        policy.Setup(hit);
        try
        {
            int result = 0;
            for (int sIdx = 0; sIdx < affectedShooters.Count; sIdx++)
            {
                CachedShooterRayBaseline baseline = affectedShooters[sIdx];
                int bestOldChance = baseline.BestOldChance;
                int bestNewChance = 0;
                bool anyInvalid = false;
                List<CachedEligibleRay> rays = baseline.EligibleRays;

                for (int r = 0; r < rays.Count; r++)
                {
                    CachedEligibleRay ray = rays[r];
                    if (
                        ray.PairMaxX < modMinX
                        || ray.PairMinX > modMaxX
                        || ray.PairMaxY < modMinY
                        || ray.PairMinY > modMaxY
                    )
                    {
                        if (ray.OldChance > bestNewChance)
                            bestNewChance = ray.OldChance;
                        continue;
                    }

                    BattleAttackCheckPolicyContext newContext = policy.BuildSkillDefinitionAttackContext(
                        after,
                        baseline.Projected,
                        ray.Defender,
                        ray.Skill,
                        RouteSkillAttackPreview,
                        TraceSourceAiGroundCandidate,
                        false,
                        ray.RoleEffects
                    );
                    AttackCheckInput newCheck = policy.BuildAttackCheck(newContext, 0, 0);
                    if (newCheck.Invalid)
                    {
                        anyInvalid = true;
                        continue;
                    }
                    newCheck = hit.BuildFateAwareAttackCheckPreview(
                        after,
                        newContext.attacker_view,
                        newContext.target_view,
                        newCheck
                    );
                    if (newCheck.SuccessRatePercent > bestNewChance)
                        bestNewChance = newCheck.SuccessRatePercent;
                }

                if (anyInvalid)
                {
                    bestOldChance = 0;
                    for (int r = 0; r < rays.Count; r++)
                    {
                        CachedEligibleRay ray = rays[r];
                        if (
                            ray.PairMaxX >= modMinX
                            && ray.PairMinX <= modMaxX
                            && ray.PairMaxY >= modMinY
                            && ray.PairMinY <= modMaxY
                        )
                        {
                            BattleAttackCheckPolicyContext recheckCtx = policy.BuildSkillDefinitionAttackContext(
                                after,
                                baseline.Projected,
                                ray.Defender,
                                ray.Skill,
                                RouteSkillAttackPreview,
                                TraceSourceAiGroundCandidate,
                                false,
                                ray.RoleEffects
                            );
                            if (policy.BuildAttackCheck(recheckCtx, 0, 0).Invalid)
                                continue;
                        }
                        if (ray.OldChance > bestOldChance)
                            bestOldChance = ray.OldChance;
                    }
                }

                int weighted = (int)Math.Round(
                    (bestOldChance - bestNewChance) * (double)Math.Max(terrainWeight, 0) / 100.0,
                    MidpointRounding.AwayFromZero
                );
                result += baseline.Shooter.faction_id == context.unit_state.faction_id ? -weighted : weighted;
            }
            return result;
        }
        finally
        {
            policy.Dispose();
        }
    }

    private static List<CachedShooterRayBaseline> BuildShooterRayBaselines(
        IBattleAiScoreContext context,
        SanitizedBattleView view,
        BattleState before,
        List<BattleUnitState> aliveUnits,
        int duration,
        Func<BattleUnitState, int, BattleUnitState> buildThreatActivationProjection,
        Func<IBattleAiScoreContext, BattleUnitState, BattleUnitState, SkillDefinition, int, bool> canThreatUseSkillAtActivation,
        Func<BattleUnitState, SkillDefinition, ISkillCatalog, IReadOnlyList<CombatEffectDefinition>> collectRoleThreatEffects
    )
    {
        var baselines = new List<CachedShooterRayBaseline>();
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefs = context.skill_definitions;
        if (skillDefs == null)
            return baselines;

        using var hit = new BattleHitResolver();
        using var resolution = new BattleSkillResolutionRules();
        var policy = new BattleAttackCheckPolicyService();
        policy.Setup(hit);
        try
        {
            var skills = new HashSet<StringName>();
            var usableSkills = new List<SkillDefinition>();
            for (int sIdx = 0; sIdx < aliveUnits.Count; sIdx++)
            {
                BattleUnitState shooter = aliveUnits[sIdx];
                int ready = ResolveThreatReadyInTu(view, shooter);
                if (ready >= duration)
                    continue;

                skills.Clear();
                foreach (StringName known in shooter.GetKnownActiveSkillsViewTyped())
                    skills.Add(known);
                if (context.basic_attack_skill_id != EmptyStringName)
                    skills.Add(context.basic_attack_skill_id);
                if (skills.Count == 0)
                    continue;

                BattleUnitState projected = buildThreatActivationProjection(shooter, ready);
                usableSkills.Clear();
                foreach (StringName skillId in skills)
                {
                    if (
                        !skillDefs.TryGetValue(skillId, out SkillDefinition skill)
                        || skill?.CombatProfile?.TargetModeKind != BattleTargetMode.Unit
                        || !canThreatUseSkillAtActivation(context, shooter, projected, skill, ready)
                        || resolution.IsForceHitNoCritSkill(skill, projected)
                    )
                    {
                        continue;
                    }
                    usableSkills.Add(skill);
                }
                if (usableSkills.Count == 0)
                    continue;

                Vector2I shooterAnchor = shooter.GetAnchorCoord();
                Vector2I shooterFootprint = shooter.GetGeometryReadViewTyped().FootprintSize;
                int sMinX = shooterAnchor.X;
                int sMaxX = shooterAnchor.X + Math.Max(shooterFootprint.X, 1) - 1;
                int sMinY = shooterAnchor.Y;
                int sMaxY = shooterAnchor.Y + Math.Max(shooterFootprint.Y, 1) - 1;

                List<CachedEligibleRay> eligibleRays = null;
                int bestOldChance = 0;
                int unionMinX = int.MaxValue;
                int unionMaxX = int.MinValue;
                int unionMinY = int.MaxValue;
                int unionMaxY = int.MinValue;

                for (int dIdx = 0; dIdx < aliveUnits.Count; dIdx++)
                {
                    BattleUnitState defender = aliveUnits[dIdx];
                    if (defender.faction_id == shooter.faction_id)
                        continue;

                    Vector2I dAnchor = defender.GetAnchorCoord();
                    Vector2I dFootprint = defender.GetGeometryReadViewTyped().FootprintSize;
                    int pairMinX = Math.Min(sMinX, dAnchor.X);
                    int pairMaxX = Math.Max(sMaxX, dAnchor.X + Math.Max(dFootprint.X, 1) - 1);
                    int pairMinY = Math.Min(sMinY, dAnchor.Y);
                    int pairMaxY = Math.Max(sMaxY, dAnchor.Y + Math.Max(dFootprint.Y, 1) - 1);

                    for (int k = 0; k < usableSkills.Count; k++)
                    {
                        SkillDefinition skill = usableSkills[k];
                        if (context.projected_skill_target_allowed_callback?.Invoke(projected, defender, skill) != true)
                            continue;
                        IReadOnlyList<CombatEffectDefinition> roleEffects = collectRoleThreatEffects(
                            projected,
                            skill,
                            context.skill_catalog
                        );
                        if (!resolution.ShouldResolveUnitSkillAsFateAttack(projected, defender, skill, roleEffects))
                            continue;

                        BattleAttackCheckPolicyContext oldContext = policy.BuildSkillDefinitionAttackContext(
                            before,
                            projected,
                            defender,
                            skill,
                            RouteSkillAttackPreview,
                            TraceSourceAiGroundCandidate,
                            false,
                            roleEffects
                        );
                        AttackCheckInput oldCheck = policy.BuildAttackCheck(oldContext, 0, 0);
                        if (oldCheck.Invalid)
                            continue;
                        oldCheck = hit.BuildFateAwareAttackCheckPreview(
                            before,
                            oldContext.attacker_view,
                            oldContext.target_view,
                            oldCheck
                        );

                        int oldChance = oldCheck.SuccessRatePercent;
                        if (oldChance > bestOldChance)
                            bestOldChance = oldChance;
                        if (pairMinX < unionMinX) unionMinX = pairMinX;
                        if (pairMaxX > unionMaxX) unionMaxX = pairMaxX;
                        if (pairMinY < unionMinY) unionMinY = pairMinY;
                        if (pairMaxY > unionMaxY) unionMaxY = pairMaxY;

                        eligibleRays ??= new List<CachedEligibleRay>();
                        eligibleRays.Add(
                            new CachedEligibleRay(
                                defender,
                                skill,
                                roleEffects,
                                oldChance,
                                pairMinX,
                                pairMaxX,
                                pairMinY,
                                pairMaxY
                            )
                        );
                    }
                }

                if (eligibleRays != null && eligibleRays.Count > 0)
                {
                    baselines.Add(
                        new CachedShooterRayBaseline
                        {
                            Shooter = shooter,
                            Projected = projected,
                            BestOldChance = bestOldChance,
                            EligibleRays = eligibleRays,
                            UnionMinX = unionMinX,
                            UnionMaxX = unionMaxX,
                            UnionMinY = unionMinY,
                            UnionMaxY = unionMaxY,
                        }
                    );
                }
            }
            return baselines;
        }
        finally
        {
            policy.Dispose();
        }
    }
}
