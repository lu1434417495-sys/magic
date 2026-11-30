using System;
using System.Collections.Generic;
using Godot;
using Godot.Collections;
using AiProbe = BattleAiDecisionProbe;

internal sealed partial class BattleMovementQueryService : IDisposable
{
    private static readonly StringName QueryReachable = "reachable_anchors";
    private static readonly StringName QueryDistanceBand = "distance_band_destinations";
    private static readonly StringName QueryDistanceBandPathCost = "distance_band_path_cost";
    private static readonly StringName QueryPathTarget = "current_turn_path_target";
    private static readonly StringName EmptyStringName = "";
    private static readonly Vector2I InvalidCoord = new(-1, -1);
    private const int InfiniteCost = int.MaxValue / 4;
    private const int MaxCachedActorNavGrids = 256;

    private BattleState _state;
    private BattleGridService _gridService;
    private Func<StringName, Vector2I, Vector2I, int> _moveCostProvider;
    private IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> _equipmentBindingsRef;
    private int _equipmentBindingsCount = -1;
    private ActorNavigationGrid.ActiveEquipmentBindingIndex _equipmentBindingIndex;
    private IBattleEquipmentMovementQuery _equipmentMovementQueryForTests;
    private bool _boardHasEquipmentSourcesKnown;
    private bool _boardHasEquipmentSources;

    private Vector2I _mapSize = Vector2I.Zero;
    private readonly System.Collections.Generic.Dictionary<StringName, UnitInfo> _units = new();
    private readonly System.Collections.Generic.Dictionary<DistanceFromAnchorToTargetKey, int> _distanceFromAnchorToTargetCache =
        new();
    private readonly System.Collections.Generic.Dictionary<PathTargetQueryCacheKey, CachedPathTarget> _pathTargetQueryCache =
        new();
    private readonly System.Collections.Generic.Dictionary<ActorPathWorkspaceKey, ActorPathWorkspace> _actorPathWorkspaces =
        new();
    private readonly System.Collections.Generic.Dictionary<StringName, long> _moveCostSignatureCache =
        new();

    private readonly MacroNavigationField _macroNavigationField;
    // L2 per-activation pre-baked ActorNavigationGrid cache (invalidates on TerrainTopologyRevision / OccupancyRevision / CurrentTu / MoveCostSig).
    private readonly System.Collections.Generic.Dictionary<ActorNavGridCacheKey, ActorNavigationGrid> _actorNavGrids =
        new();

    private long _snapshotRevision = long.MinValue;
    private long _battleEpoch = long.MinValue;
    private bool _decisionBound;
    private long _snapshotRebuildCount;
    private long _pathTargetCacheHitCount;
    private long _pathTargetCacheMissCount;
    private long _actorPathWorkspaceBuildCount;
    private long _actorPathWorkspaceReuseCount;
    private WeakReference<BattleState> _battleStateIdentity;
    private WeakReference<BattleGridService> _gridServiceIdentity;
    private WeakReference<Func<StringName, Vector2I, Vector2I, int>> _moveCostProviderIdentity;
    private bool _disposed;

    internal readonly record struct CacheDiagnostics(
        long BattleEpoch,
        long SnapshotRevision,
        long SnapshotRebuildCount,
        long PathTargetCacheHitCount,
        long PathTargetCacheMissCount,
        int PathTargetCacheEntryCount,
        long ActorPathWorkspaceBuildCount,
        long ActorPathWorkspaceReuseCount,
        int ActorPathWorkspaceEntryCount,
        bool DecisionBound
    );

    private readonly record struct ActorNavGridCacheKey(
        StringName UnitId,
        long TerrainTopologyRevision,
        long OccupancyRevision,
        int CurrentTu,
        long MoveCostSignature,
        bool UsesCustomProvider,
        bool IsPhaseActive,
        int PhaseWallBudget
    );

    private readonly record struct PathTargetQueryCacheKey(
        StringName UnitId,
        StringName FocusTargetId,
        long MoveCostSignature,
        int MinDistance,
        int MaxDistance,
        int MaxCost,
        int MaxNodes,
        int MaxDestinations,
        int PathTreeMinDestinationCount,
        bool IncludeOrigin,
        bool PreferProgress,
        bool UseBoundedCrossTurn
    );

    private readonly record struct CachedPathTarget(MovementPathTargetResult Result, long BuiltInDecision);

    private readonly record struct ActorPathWorkspaceKey(
        StringName UnitId,
        Vector2I FromCoord,
        Vector2I FootprintSize,
        long MoveCostSignature,
        int MaxCost
    );

    private readonly record struct DistanceFromAnchorToTargetKey(
        Vector2I AnchorCoord,
        Vector2I AnchorFootprintSize,
        StringName TargetUnitId
    );

    private sealed class UnitInfo
    {
        public StringName UnitId = EmptyStringName;
        public Vector2I Coord = Vector2I.Zero;
        public Vector2I FootprintSize = Vector2I.One;
        public readonly List<Vector2I> OccupiedCoords = new();
    }

    internal readonly record struct PathSearchBudget(
        int MaxCost,
        int MaxNodes,
        int MaxDestinations,
        int PathTreeMinDestinationCount,
        bool IncludeOrigin,
        bool PreferProgress
    )
    {
        public PathSearchBudgetSnapshot ToSnapshot()
        {
            return new PathSearchBudgetSnapshot(
                MaxCost,
                MaxNodes,
                MaxDestinations,
                PathTreeMinDestinationCount,
                IncludeOrigin,
                PreferProgress
            );
        }
    }

    internal readonly record struct PathSearchBudgetSnapshot(
        int MaxCost,
        int MaxNodes,
        int MaxDestinations,
        int PathTreeMinDestinationCount,
        bool IncludeOrigin,
        bool PreferProgress
    );

    internal sealed class MovementQueryOptions
    {
        public int MaxCandidateCount;
        public bool IncludeOrigin;
        public bool PreferProgress;
        public bool HasIncludeOrigin;
        public bool HasPreferProgress;

        public static MovementQueryOptions ForPathSearchBudget(
            int maxCandidateCount,
            bool includeOrigin,
            bool preferProgress
        )
        {
            return new MovementQueryOptions
            {
                MaxCandidateCount = Math.Max(maxCandidateCount, 0),
                IncludeOrigin = includeOrigin,
                PreferProgress = preferProgress,
                HasIncludeOrigin = true,
                HasPreferProgress = true,
            };
        }
    }

    private readonly record struct PathSearchResult(
        bool Ok,
        StringName RejectReason,
        List<Vector2I> Path,
        int Cost,
        int VisitedCount
    )
    {
        public static PathSearchResult Failure(StringName reason, int visitedCount = 0)
        {
            return new PathSearchResult(false, reason, new List<Vector2I>(), 0, visitedCount);
        }

        public static PathSearchResult Success(List<Vector2I> path, int cost, int visitedCount)
        {
            return new PathSearchResult(true, EmptyStringName, path, cost, visitedCount);
        }
    }

    private readonly record struct PathTargetCandidate(
        Vector2I DestinationCoord,
        Vector2I TargetCoord,
        int PathCost,
        int PathLength,
        int SpentCost,
        int DistanceToTarget,
        int DistanceGap
    );

    private readonly record struct PathSearchNode(Vector2I Coord, int Cost);

    private readonly record struct PathTargetNodeMeta(
        bool HasValue,
        int Cost,
        Vector2I LandingCoord,
        int SpentCost,
        int PathLength,
        Vector2I ParentCoord
    );

    private sealed class ActorPathWorkspace
    {
        public PathTargetNodeMeta[] MetaByIndex = System.Array.Empty<PathTargetNodeMeta>();
        public bool[] SettledByIndex = System.Array.Empty<bool>();
        public readonly PriorityQueue<PathSearchNode, int> Frontier = new();
        public readonly List<Vector2I> SettlementOrder = new();
        public bool HasPendingExpansion;
        public PathSearchNode PendingExpansion;
        public int MaxCost;
        public bool Exhausted;
        public bool InvalidMoveCost;
    }

    private sealed class PathTargetSearchResult
    {
        public readonly List<PathTargetCandidate> Candidates = new();
        public int VisitedCount;
        public int ReachedDestinationCount;
        public int SkippedOriginCount;
        public int RelaxCount;
        public bool BudgetExhausted;
        public bool InvalidMoveCost;
    }

    internal BattleMovementQueryService()
    {
        _macroNavigationField = new MacroNavigationField(ClearActorNavGrids);
    }

    internal void BeginBattle(long battleEpoch)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (battleEpoch == long.MinValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(battleEpoch),
                "Battle movement query cache requires a concrete battle epoch."
            );
        }
        if (_battleEpoch == battleEpoch)
        {
            return;
        }

        ClearRuntimeBindings();
        ClearBattleCacheCore();
        ClearBattleIdentity();
        _battleEpoch = battleEpoch;
    }

    internal void Setup(
        long battleEpoch,
        BattleState state,
        BattleGridService grid_service,
        Func<StringName, Vector2I, Vector2I, int> move_cost_provider
    )
    {
        BeginBattle(battleEpoch);
        if (BattleIdentityChanged(state, grid_service, move_cost_provider))
            ClearBattleCacheCore();
        CaptureBattleIdentity(state, grid_service, move_cost_provider);
        _state = state;
        _gridService = grid_service;
        _moveCostProvider = move_cost_provider;
        _decisionBound = state != null && grid_service != null;
        _moveCostSignatureCache.Clear();
        _boardHasEquipmentSourcesKnown = false;
        using (new BattleAiTraceSpan("movement_query_setup:ensure_snapshot"))
        {
            EnsureSnapshotFresh();
        }
    }

    internal void SetEquipmentAbilityBindings(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    )
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int count = bindings?.Count ?? -1;
        if (ReferenceEquals(_equipmentBindingsRef, bindings) && _equipmentBindingsCount == count)
            return;
        _equipmentBindingsRef = bindings;
        _equipmentBindingsCount = count;
        _equipmentBindingIndex = new ActorNavigationGrid.ActiveEquipmentBindingIndex(bindings);
        ClearActorNavGrids();
    }

    internal void SetEquipmentMovementQueryForTests(IBattleEquipmentMovementQuery query)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (ReferenceEquals(_equipmentMovementQueryForTests, query))
            return;
        _equipmentMovementQueryForTests = query;
        ClearActorNavGrids();
        _moveCostSignatureCache.Clear();
    }

    internal void ClearRuntimeBindings()
    {
        _decisionBound = false;
        _state = null;
        _gridService = null;
        _moveCostProvider = null;
        _equipmentMovementQueryForTests = null;
        _moveCostSignatureCache.Clear();
        _boardHasEquipmentSourcesKnown = false;
    }

    internal void EndBattle()
    {
        ClearRuntimeBindings();
        ClearBattleCacheCore();
        ClearBattleIdentity();
        _equipmentBindingsRef = null;
        _equipmentBindingsCount = -1;
        _equipmentBindingIndex = default;
        _battleEpoch = long.MinValue;
    }

    internal CacheDiagnostics CaptureCacheDiagnostics() =>
        new(
            _battleEpoch,
            _snapshotRevision,
            _snapshotRebuildCount,
            _pathTargetCacheHitCount,
            _pathTargetCacheMissCount,
            _pathTargetQueryCache.Count,
            _actorPathWorkspaceBuildCount,
            _actorPathWorkspaceReuseCount,
            _actorPathWorkspaces.Count,
            _decisionBound
        );

    internal MacroNavigationDiagnostics CaptureMacroNavigationDiagnostics() =>
        _macroNavigationField.CaptureDiagnostics();

    internal ActorNavigationGrid GetOrBakeActorNavigationGrid(StringName unitId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureSnapshotFresh();
        if (!_decisionBound || _state == null || _gridService == null)
            return null;
        StringName normalizedId = ToStringName(unitId);
        if (!_state.TryResolveUnitReadOnly(normalizedId, out BattleUnitState actor) || actor == null)
            return null;

        bool useBakedCosts = ShouldUseBakedActorCosts();
        long costSig = BuildMoveCostCacheSignature(normalizedId);
        int currentTu = BattleObservationRules.Now(_state);
        bool isPhaseActive = BattleEquipmentSpatialRules.IsPhaseActive(actor, currentTu);
        int phaseWallBudget = isPhaseActive
            ? Math.Max(BattleEquipmentSpatialRules.WallBudget(actor, currentTu), 0)
            : 0;
        var key = new ActorNavGridCacheKey(
            normalizedId,
            _state.TerrainTopologyRevision,
            _state.OccupancyRevision,
            currentTu,
            costSig,
            UsesCustomProvider: !useBakedCosts,
            IsPhaseActive: isPhaseActive,
            PhaseWallBudget: phaseWallBudget
        );
        if (_actorNavGrids.TryGetValue(key, out ActorNavigationGrid existing))
            return existing;

        if (_actorNavGrids.Count >= MaxCachedActorNavGrids)
            ClearActorNavGrids();

        Func<StringName, Vector2I, Vector2I, int> customProvider = useBakedCosts
            ? null
            : _moveCostProvider;
        using AiProbe.Sample bake = AiProbe.BeginStage(AiProbe.Stage.ActorGridBake);
        // Never materialize dirty derived edge faces onto a live root BattleState during read-only AI queries.
        BattleState bakeState = _state.runtime_edges_dirty
            ? BattleDetachedPreviewState.Create(_state).State
            : _state;
        ActorNavigationGrid baked = ActorNavigationGrid.Bake(
            bakeState,
            _gridService,
            actor,
            _macroNavigationField,
            _equipmentBindingIndex,
            _equipmentMovementQueryForTests,
            customProvider
        );
        _actorNavGrids[key] = baked;
        return baked;
    }

    internal bool CollectReachableAnchorCosts(
        StringName unitId,
        Vector2I fromCoord,
        int maxCost,
        System.Collections.Generic.Dictionary<Vector2I, int> outCosts,
        bool includeOrigin = false,
        BattleVirtualBoardOverlay overlay = null
    )
    {
        outCosts.Clear();
        ActorNavigationGrid navGrid = GetOrBakeActorNavigationGrid(unitId);
        if (navGrid == null)
            return false;
        return navGrid.CollectReachableAnchorCosts(
            fromCoord,
            maxCost,
            outCosts,
            out _,
            includeOrigin,
            overlay
        );
    }

    internal List<ActorNavigationGrid.CrossTurnApproachCandidate> FindCrossTurnApproachTargets(
        StringName unitId,
        StringName focusTargetId,
        int minDistance,
        int maxDistance,
        int currentTurnMoveBudget,
        int maxNodes = ActorNavigationGrid.DefaultCrossTurnMaxNodes,
        int allyCrowdPenalty = ActorNavigationGrid.DefaultCrossTurnAllyCrowdPenalty,
        bool includeOrigin = false
    )
    {
        EnsureSnapshotFresh();
        if (
            !TryGetUnit(unitId, out UnitInfo unit)
            || !TryGetUnit(focusTargetId, out UnitInfo target)
        )
        {
            return new List<ActorNavigationGrid.CrossTurnApproachCandidate>();
        }
        ActorNavigationGrid navGrid = GetOrBakeActorNavigationGrid(unitId);
        if (navGrid == null)
            return new List<ActorNavigationGrid.CrossTurnApproachCandidate>();

        int resolvedMin = Math.Max(minDistance, 0);
        int resolvedMax = Math.Max(maxDistance, resolvedMin);
        List<Vector2I> goalAnchors = CollectDistanceBandDestinationList(
            unit,
            target,
            resolvedMin,
            resolvedMax,
            0,
            overlay: null,
            out _
        );
        if (goalAnchors.Count == 0)
            return new List<ActorNavigationGrid.CrossTurnApproachCandidate>();

        return SearchCrossTurnApproach(
            navGrid, unit, target, goalAnchors, resolvedMin, resolvedMax,
            currentTurnMoveBudget, maxNodes, allyCrowdPenalty, includeOrigin
        ).Candidates;
    }

    private ActorNavigationGrid.CrossTurnApproachSearchResult SearchCrossTurnApproach(
        ActorNavigationGrid navGrid,
        UnitInfo unit,
        UnitInfo target,
        IReadOnlyList<Vector2I> goalAnchors,
        int resolvedMin,
        int resolvedMax,
        int currentTurnMoveBudget,
        int maxNodes,
        int allyCrowdPenalty,
        bool includeOrigin
    )
    {
        MacroNavigationField.MacroDistanceField macroField = null;
        if (!navGrid.IsPhaseActive && !navGrid.UsesCustomMoveCostProvider && navGrid.MacroTopology != null)
        {
            var goalKey = new MacroGoalFieldKey(
                target.Coord,
                target.FootprintSize,
                resolvedMin,
                resolvedMax
            );
            macroField = _macroNavigationField.GetOrBuildDistanceField(
                navGrid.MacroTopology,
                goalKey,
                goalAnchors
            );
        }

        using AiProbe.Sample search = AiProbe.BeginStage(AiProbe.Stage.Search);
        return navGrid.FindCrossTurnApproachTargets(
            unit.Coord,
            goalAnchors,
            currentTurnMoveBudget,
            macroField,
            maxNodes,
            allyCrowdPenalty,
            includeOrigin
        );
    }

    internal int ResolveScreeningPathCost(
        StringName threatUnitId,
        IReadOnlyList<Vector2I> destinations,
        int maxCost,
        in ActorNavigationGrid.VirtualOccupancySpec virtualOccupancy
    )
    {
        ActorNavigationGrid navGrid = GetOrBakeActorNavigationGrid(threatUnitId);
        if (navGrid == null)
            return int.MaxValue;
        return navGrid.ResolveScreeningPathCost(
            navGrid.ActorOriginCoord,
            destinations,
            maxCost,
            in virtualOccupancy
        );
    }

    internal ActorNavigationGrid.LocalApproachResult ComputeLocalApproachCost(
        StringName unitId,
        IReadOnlyCollection<Vector2I> goals,
        IReadOnlyDictionary<int, int> destTerrainCostOverrides = null,
        HashSet<int> markedAnchorIndices = null,
        int maxNodes = ActorNavigationGrid.DefaultCrossTurnMaxNodes,
        bool restrictToLocalWindow = false,
        int windowMinX = 0,
        int windowMaxX = int.MaxValue,
        int windowMinY = 0,
        int windowMaxY = int.MaxValue
    )
    {
        ActorNavigationGrid navGrid = GetOrBakeActorNavigationGrid(unitId);
        if (navGrid == null)
            return new ActorNavigationGrid.LocalApproachResult(int.MaxValue, false, 0);
        return navGrid.ComputeBoundedApproachCost(
            navGrid.ActorOriginCoord,
            goals,
            destTerrainCostOverrides,
            markedAnchorIndices,
            maxNodes,
            restrictToLocalWindow,
            windowMinX,
            windowMaxX,
            windowMinY,
            windowMaxY
        );
    }

    private void ClearBattleCacheCore()
    {
        _mapSize = Vector2I.Zero;
        _units.Clear();
        _distanceFromAnchorToTargetCache.Clear();
        _pathTargetQueryCache.Clear();
        _actorPathWorkspaces.Clear();
        _moveCostSignatureCache.Clear();
        ClearActorNavGrids();
        _macroNavigationField.Clear();
        _snapshotRevision = long.MinValue;
        _snapshotRebuildCount = 0;
        _pathTargetCacheHitCount = 0;
        _pathTargetCacheMissCount = 0;
        _actorPathWorkspaceBuildCount = 0;
        _actorPathWorkspaceReuseCount = 0;
        _boardHasEquipmentSourcesKnown = false;
    }

    private void ClearActorNavGrids()
    {
        foreach (ActorNavigationGrid grid in _actorNavGrids.Values)
            grid?.Dispose();
        _actorNavGrids.Clear();
    }

    private bool BattleIdentityChanged(
        BattleState state,
        BattleGridService gridService,
        Func<StringName, Vector2I, Vector2I, int> moveCostProvider
    )
    {
        if (
            _battleStateIdentity == null
            && _gridServiceIdentity == null
            && _moveCostProviderIdentity == null
        )
        {
            return false;
        }
        return !WeakReferenceMatches(_battleStateIdentity, state)
            || !WeakReferenceMatches(_gridServiceIdentity, gridService)
            || !WeakDelegateMatches(_moveCostProviderIdentity, moveCostProvider);
    }

    private void CaptureBattleIdentity(
        BattleState state,
        BattleGridService gridService,
        Func<StringName, Vector2I, Vector2I, int> moveCostProvider
    )
    {
        _battleStateIdentity = state != null ? new WeakReference<BattleState>(state) : null;
        _gridServiceIdentity =
            gridService != null ? new WeakReference<BattleGridService>(gridService) : null;
        _moveCostProviderIdentity =
            moveCostProvider != null
                ? new WeakReference<Func<StringName, Vector2I, Vector2I, int>>(moveCostProvider)
                : null;
    }

    private void ClearBattleIdentity()
    {
        _battleStateIdentity = null;
        _gridServiceIdentity = null;
        _moveCostProviderIdentity = null;
    }

    private static bool WeakReferenceMatches<T>(WeakReference<T> reference, T value)
        where T : class
    {
        return reference == null
            ? value == null
            : reference.TryGetTarget(out T target) && ReferenceEquals(target, value);
    }

    private static bool WeakDelegateMatches<T>(WeakReference<T> reference, T value)
        where T : Delegate
    {
        return reference == null
            ? value == null
            : reference.TryGetTarget(out T target) && target == value;
    }

    internal void DisposeRuntime() => EndBattle();

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        EndBattle();
        _macroNavigationField.Dispose();
    }

    internal MovementReachabilityResult CollectReachableAnchors(
        StringName unit_id,
        Vector2I from_coord,
        int max_cost,
        BattleVirtualBoardOverlay overlay = null,
        MovementQueryOptions options = null
    )
    {
        EnsureSnapshotFresh();
        if (!TryGetUnit(unit_id, out UnitInfo unit))
        {
            return MovementReachabilityResult.Failure(QueryReachable, "missing_unit");
        }
        MovementQueryOptions queryOptions = options ?? new MovementQueryOptions();
        if (!TryResolveBudget(unit, queryOptions, out PathSearchBudget budget))
        {
            return MovementReachabilityResult.Failure(QueryReachable, "invalid_options");
        }

        ActorNavigationGrid navGrid = GetOrBakeActorNavigationGrid(unit.UnitId);
        if (navGrid == null)
        {
            return MovementReachabilityResult.Failure(QueryReachable, "missing_unit");
        }

        var costMap = new System.Collections.Generic.Dictionary<Vector2I, int>();
        bool ok = navGrid.CollectReachableAnchorCosts(
            from_coord,
            Math.Max(max_cost, 0),
            costMap,
            out int visitedCount,
            budget.IncludeOrigin,
            overlay
        );
        if (!ok)
        {
            Fail("move_cost_provider must return int >= 1.");
            return MovementReachabilityResult.Failure(QueryReachable, "invalid_move_cost");
        }

        var coords = new List<Vector2I>(costMap.Keys);
        coords.Sort(
            (left, right) =>
            {
                int distanceCompare = GetDistance(from_coord, right)
                    .CompareTo(GetDistance(from_coord, left));
                if (distanceCompare != 0)
                    return distanceCompare;
                int yCompare = left.Y.CompareTo(right.Y);
                return yCompare != 0 ? yCompare : left.X.CompareTo(right.X);
            }
        );
        if (budget.MaxDestinations > 0 && coords.Count > budget.MaxDestinations)
        {
            coords.RemoveRange(budget.MaxDestinations, coords.Count - budget.MaxDestinations);
        }

        return ReachabilitySuccess(
            QueryReachable,
            coords,
            InvalidCoord,
            new List<Vector2I>(),
            0,
            visitedCount,
            false,
            overlay
        );
    }

    internal MovementDistanceBandResult CollectDistanceBandDestinations(
        StringName unit_id,
        StringName focus_target_id,
        int min_distance,
        int max_distance,
        BattleVirtualBoardOverlay overlay = null,
        MovementQueryOptions options = null
    )
    {
        EnsureSnapshotFresh();
        if (
            !TryGetUnit(unit_id, out UnitInfo unit)
            || !TryGetUnit(focus_target_id, out UnitInfo target)
        )
        {
            return MovementDistanceBandResult.Failure(QueryDistanceBand, "missing_unit");
        }
        MovementQueryOptions queryOptions = options ?? new MovementQueryOptions();
        if (!TryResolveBudget(unit, queryOptions, out PathSearchBudget budget))
        {
            return MovementDistanceBandResult.Failure(QueryDistanceBand, "invalid_options");
        }

        List<Vector2I> coords = CollectDistanceBandDestinationList(
            unit,
            target,
            min_distance,
            max_distance,
            budget.MaxDestinations,
            overlay,
            out int visitedCount
        );
        return DistanceBandSuccess(
            QueryDistanceBand,
            coords,
            InvalidCoord,
            new List<Vector2I>(),
            0,
            visitedCount,
            false,
            overlay
        );
    }

    internal MovementPathTargetResult CollectDistanceBandPathTargets(
        StringName unit_id,
        StringName focus_target_id,
        int min_distance,
        int max_distance,
        int max_cost,
        BattleVirtualBoardOverlay overlay = null,
        MovementQueryOptions options = null
    )
    {
        EnsureSnapshotFresh();
        if (
            !TryGetUnit(unit_id, out UnitInfo unit)
            || !TryGetUnit(focus_target_id, out UnitInfo target)
        )
        {
            return MovementPathTargetResult.Failure("missing_unit");
        }
        MovementQueryOptions queryOptions = options ?? new MovementQueryOptions();
        if (!TryResolveBudget(unit, queryOptions, out PathSearchBudget budget))
        {
            return MovementPathTargetResult.Failure("invalid_options");
        }
        return CollectDistanceBandPathTargetsFromBudget(
            unit,
            target,
            min_distance,
            max_distance,
            max_cost,
            overlay,
            budget
        );
    }

    internal MovementPathTargetResult CollectDistanceBandPathTargetsTyped(
        StringName unitId,
        StringName focusTargetId,
        int minDistance,
        int maxDistance,
        int maxCost,
        int maxNodes,
        int maxDestinations,
        int pathTreeMinDestinationCount,
        bool includeOrigin,
        bool preferProgress,
        BattleVirtualBoardOverlay overlay = null,
        bool useBoundedCrossTurn = false
    )
    {
        using AiProbe.Sample probe = AiProbe.BeginDistanceBand();
        AiTraceRecorder.Enter("movement:distance_band_path_targets");
        try
        {
            return CollectDistanceBandPathTargetsTypedImpl(
                unitId,
                focusTargetId,
                minDistance,
                maxDistance,
                maxCost,
                maxNodes,
                maxDestinations,
                pathTreeMinDestinationCount,
                includeOrigin,
                preferProgress,
                overlay,
                useBoundedCrossTurn
            );
        }
        finally
        {
            AiTraceRecorder.Exit("movement:distance_band_path_targets");
        }
    }

    private MovementPathTargetResult CollectDistanceBandPathTargetsTypedImpl(
        StringName unitId,
        StringName focusTargetId,
        int minDistance,
        int maxDistance,
        int maxCost,
        int maxNodes,
        int maxDestinations,
        int pathTreeMinDestinationCount,
        bool includeOrigin,
        bool preferProgress,
        BattleVirtualBoardOverlay overlay,
        bool useBoundedCrossTurn
    )
    {
        EnsureSnapshotFresh();
        if (!TryGetUnit(unitId, out UnitInfo unit) || !TryGetUnit(focusTargetId, out UnitInfo target))
        {
            return MovementPathTargetResult.Failure("missing_unit");
        }

        var budget = new PathSearchBudget(
            Math.Max(maxCost, 0),
            Math.Max(maxNodes, 0),
            Math.Max(maxDestinations, 0),
            Math.Max(pathTreeMinDestinationCount, 0),
            includeOrigin,
            preferProgress
        );
        PathTargetQueryCacheKey cacheKey = default;
        bool canUseCache = overlay == null && !HasSpatialMovement(unit);
        long moveCostSignature = 0;
        if (canUseCache)
        {
            moveCostSignature = BuildMoveCostCacheSignature(unitId);
            cacheKey = new PathTargetQueryCacheKey(
                unitId,
                focusTargetId,
                moveCostSignature,
                minDistance,
                maxDistance,
                maxCost,
                maxNodes,
                maxDestinations,
                pathTreeMinDestinationCount,
                includeOrigin,
                preferProgress,
                useBoundedCrossTurn
            );
            if (_pathTargetQueryCache.TryGetValue(cacheKey, out CachedPathTarget cached))
            {
                _pathTargetCacheHitCount += 1;
                AiProbe.RecordCache(AiProbe.Cache.PathResult, hit: true, cached.BuiltInDecision);
                return ClonePathTargetResult(cached.Result);
            }
            _pathTargetCacheMissCount += 1;
            AiProbe.RecordCache(AiProbe.Cache.PathResult, hit: false);
        }
        MovementPathTargetResult result = CollectDistanceBandPathTargetsFromBudget(
            unit,
            target,
            minDistance,
            maxDistance,
            maxCost,
            overlay,
            budget,
            useActorPathWorkspace: canUseCache && budget.MaxNodes == 0,
            moveCostSignature: moveCostSignature,
            useBoundedCrossTurn: useBoundedCrossTurn
        );
        CachePathTargetResult(canUseCache, cacheKey, result);
        return result;
    }

    private MovementPathTargetResult CollectDistanceBandPathTargetsFromBudget(
        UnitInfo unit,
        UnitInfo target,
        int minDistance,
        int maxDistance,
        int maxCost,
        BattleVirtualBoardOverlay overlay,
        PathSearchBudget budget,
        bool useActorPathWorkspace = false,
        long moveCostSignature = 0,
        bool useBoundedCrossTurn = false
    )
    {
        List<Vector2I> destinations = CollectDistanceBandDestinationList(
            unit,
            target,
            minDistance,
            maxDistance,
            0,
            overlay,
            out int visitedDestinationCount
        );
        int resolvedMin = Math.Max(minDistance, 0);
        int resolvedMax = Math.Max(maxDistance, resolvedMin);
        int currentDistance = DistanceFromAnchorToTarget(unit.Coord, unit.FootprintSize, target);
        if (destinations.Count == 0)
        {
            using AiProbe.Sample materialize = AiProbe.BeginStage(AiProbe.Stage.Materialize);
            return new MovementPathTargetResult
            {
                Ok = true,
                RejectReason = EmptyStringName,
                DestinationCount = 0,
                ReachedDestinationCount = 0,
                UnreachableDestinationCount = 0,
                PathRejectCount = 0,
                SkippedOriginCount = 0,
                VisitedCount = visitedDestinationCount,
                DestinationScanCount = visitedDestinationCount,
            };
        }

        ActorNavigationGrid navGrid = GetOrBakeActorNavigationGrid(unit.UnitId);
        if (navGrid == null)
        {
            return MovementPathTargetResult.Failure("missing_unit");
        }

        bool useCrossTurnSearch = useBoundedCrossTurn
            && overlay == null
            && !navGrid.IsPhaseActive
            && !navGrid.UsesCustomMoveCostProvider;
        PathTargetSearchResult searchResult;
        if (useCrossTurnSearch)
        {
            searchResult = BuildBoundedCrossTurnPathTargets(
                navGrid, unit, target, destinations, budget, currentDistance, resolvedMin, resolvedMax
            );
        }
        else if (navGrid.IsPhaseActive)
        {
            using AiProbe.Sample search = AiProbe.BeginStage(AiProbe.Stage.Search);
            searchResult = BuildSpatialPathTargets(
                navGrid, unit, target, destinations, maxCost, overlay, budget, resolvedMin, resolvedMax
            );
        }
        else
        {
            using AiProbe.Sample search = AiProbe.BeginStage(AiProbe.Stage.Search);
            var destinationSet = new HashSet<Vector2I>(destinations);
            searchResult = useActorPathWorkspace
                ? BuildPathTargetCandidatesFromActorWorkspace(
                    navGrid,
                    unit,
                    target,
                    destinationSet,
                    maxCost,
                    budget,
                    currentDistance,
                    resolvedMin,
                    resolvedMax,
                    moveCostSignature
                )
                : BuildPathTargetCandidates(
                    navGrid,
                    unit,
                    target,
                    unit.Coord,
                    destinationSet,
                    maxCost,
                    overlay,
                    budget,
                    currentDistance,
                    resolvedMin,
                    resolvedMax
                );
        }
        AiProbe.AddExpandedNodes(searchResult.VisitedCount);
        if (searchResult.InvalidMoveCost)
        {
            return MovementPathTargetResult.Failure("invalid_move_cost");
        }
        if (searchResult.BudgetExhausted && !useCrossTurnSearch)
        {
            return MovementPathTargetResult.Failure("budget_exhausted");
        }

        // A bounded AI search can still offer reached goals. Unvisited goals have unknown reachability.
        int unreachable = searchResult.BudgetExhausted
            ? 0
            : Math.Max(destinations.Count - searchResult.ReachedDestinationCount, 0);
        using (AiProbe.BeginStage(AiProbe.Stage.Sort))
        {
            searchResult.Candidates.Sort(
                (left, right) =>
                    ComparePathTargetCandidates(
                        left,
                        right,
                        currentDistance,
                        resolvedMin,
                        resolvedMax,
                        budget.PreferProgress
                    )
            );
        }

        using AiProbe.Sample materialization = AiProbe.BeginStage(AiProbe.Stage.Materialize);
        var result = new MovementPathTargetResult
        {
            Ok = true,
            RejectReason = EmptyStringName,
            DestinationCount = destinations.Count,
            ReachedDestinationCount = searchResult.ReachedDestinationCount,
            UnreachableDestinationCount = unreachable,
            PathRejectCount = unreachable,
            SkippedOriginCount = searchResult.SkippedOriginCount,
            VisitedCount = visitedDestinationCount + searchResult.VisitedCount,
            SearchVisitedCount = searchResult.VisitedCount,
            DestinationScanCount = visitedDestinationCount,
            RelaxCount = searchResult.RelaxCount,
            BudgetExhausted = searchResult.BudgetExhausted,
        };

        int maxCandidates = Math.Max(budget.MaxDestinations, 0);
        foreach (PathTargetCandidate candidate in searchResult.Candidates)
        {
            if (maxCandidates > 0 && result.Candidates.Count >= maxCandidates)
            {
                break;
            }
            result.Candidates.Add(
                new MovementPathTargetCandidate
                {
                    DestinationCoord = candidate.DestinationCoord,
                    Coord = candidate.TargetCoord,
                    PathCost = candidate.PathCost,
                    PathLength = candidate.PathLength,
                    SpentCost = candidate.SpentCost,
                }
            );
        }
        return result;
    }

    private PathTargetSearchResult BuildBoundedCrossTurnPathTargets(
        ActorNavigationGrid navGrid,
        UnitInfo unit,
        UnitInfo target,
        IReadOnlyList<Vector2I> destinations,
        PathSearchBudget budget,
        int currentDistance,
        int resolvedMin,
        int resolvedMax
    )
    {
        using BattleAiTraceSpan trace = new("movement:distance_band_cross_turn");
        int maxNodes = budget.MaxNodes > 0
            ? Math.Min(budget.MaxNodes, ActorNavigationGrid.DefaultCrossTurnMaxNodes)
            : ActorNavigationGrid.DefaultCrossTurnMaxNodes;
        ActorNavigationGrid.CrossTurnApproachSearchResult search = SearchCrossTurnApproach(
            navGrid, unit, target, destinations, resolvedMin, resolvedMax,
            budget.MaxCost, maxNodes, ActorNavigationGrid.DefaultCrossTurnAllyCrowdPenalty,
            budget.IncludeOrigin
        );
        var result = new PathTargetSearchResult
        {
            VisitedCount = search.VisitedCount,
            ReachedDestinationCount = search.ReachedGoalCount,
            SkippedOriginCount = search.SkippedOriginCount,
            RelaxCount = search.RelaxCount,
            BudgetExhausted = search.BudgetExhausted,
        };
        var bestByLanding = new System.Collections.Generic.Dictionary<Vector2I, PathTargetCandidate>();
        foreach (ActorNavigationGrid.CrossTurnApproachCandidate approach in search.Candidates)
        {
            Vector2I landing = approach.CurrentTurnLandingCoord;
            int distance = DistanceFromAnchorToTarget(landing, unit.FootprintSize, target);
            var candidate = new PathTargetCandidate(
                approach.DestinationCoord,
                landing,
                approach.TotalPathCost,
                approach.TotalPathLength,
                approach.CurrentTurnSpentCost,
                distance,
                GetDistanceGap(distance, resolvedMin, resolvedMax)
            );
            if (
                !bestByLanding.TryGetValue(landing, out PathTargetCandidate existing)
                || IsBetterPathTargetCandidate(
                    candidate, existing, currentDistance, resolvedMin, resolvedMax, budget.PreferProgress
                )
            )
            {
                bestByLanding[landing] = candidate;
            }
        }
        result.Candidates.AddRange(bestByLanding.Values);
        return result;
    }

    private void CachePathTargetResult(
        bool canUseCache,
        PathTargetQueryCacheKey cacheKey,
        MovementPathTargetResult result
    )
    {
        if (!canUseCache || result == null)
        {
            return;
        }
        if (_pathTargetQueryCache.Count > 256)
        {
            _pathTargetQueryCache.Clear();
        }
        _pathTargetQueryCache[cacheKey] = new CachedPathTarget(
            ClonePathTargetResult(result),
            AiProbe.CurrentDecisionId
        );
    }

    private static MovementPathTargetResult ClonePathTargetResult(
        MovementPathTargetResult source
    )
    {
        using AiProbe.Sample materialization = AiProbe.BeginStage(AiProbe.Stage.Materialize);
        if (source == null)
        {
            return null;
        }
        var clone = new MovementPathTargetResult
        {
            Ok = source.Ok,
            RejectReason = source.RejectReason,
            DestinationCount = source.DestinationCount,
            ReachedDestinationCount = source.ReachedDestinationCount,
            UnreachableDestinationCount = source.UnreachableDestinationCount,
            PathRejectCount = source.PathRejectCount,
            SkippedOriginCount = source.SkippedOriginCount,
            VisitedCount = source.VisitedCount,
            SearchVisitedCount = source.SearchVisitedCount,
            DestinationScanCount = source.DestinationScanCount,
            RelaxCount = source.RelaxCount,
            BudgetExhausted = source.BudgetExhausted,
        };
        foreach (MovementPathTargetCandidate candidate in source.Candidates)
        {
            if (candidate == null)
            {
                continue;
            }
            clone.Candidates.Add(
                new MovementPathTargetCandidate
                {
                    DestinationCoord = candidate.DestinationCoord,
                    Coord = candidate.Coord,
                    PathCost = candidate.PathCost,
                    PathLength = candidate.PathLength,
                    SpentCost = candidate.SpentCost,
                }
            );
        }
        return clone;
    }

    internal MovementDistanceBandResult resolve_distance_band_path_cost(
        StringName unit_id,
        StringName focus_target_id,
        int min_distance,
        int max_distance,
        BattleVirtualBoardOverlay overlay = null,
        MovementQueryOptions options = null
    )
    {
        EnsureSnapshotFresh();
        if (
            !TryGetUnit(unit_id, out UnitInfo unit)
            || !TryGetUnit(focus_target_id, out UnitInfo target)
        )
        {
            return MovementDistanceBandResult.Failure(QueryDistanceBandPathCost, "missing_unit");
        }
        MovementQueryOptions queryOptions = options ?? new MovementQueryOptions();
        if (!TryResolveBudget(unit, queryOptions, out PathSearchBudget budget))
        {
            return MovementDistanceBandResult.Failure(QueryDistanceBandPathCost, "invalid_options");
        }

        int resolvedMin = Math.Max(min_distance, 0);
        int resolvedMax = Math.Max(max_distance, resolvedMin);
        PathSearchResult pathResult = FindNearestDistanceBandPathCost(
            unit,
            target,
            resolvedMin,
            resolvedMax,
            overlay,
            budget.MaxNodes
        );
        int visitedCount = pathResult.VisitedCount;
        if (!pathResult.Ok)
        {
            return MovementDistanceBandResult.Failure(
                QueryDistanceBandPathCost,
                pathResult.RejectReason
            );
        }

        return DistanceBandSuccess(
            QueryDistanceBandPathCost,
            new List<Vector2I>(),
            pathResult.Path.Count > 0 ? pathResult.Path[^1] : InvalidCoord,
            pathResult.Path,
            pathResult.Cost,
            visitedCount,
            true,
            overlay
        );
    }

    internal MovementReachabilityResult resolve_current_turn_path_target(
        StringName unit_id,
        Vector2I from_coord,
        Vector2I destination_coord,
        int max_cost,
        BattleVirtualBoardOverlay overlay = null,
        MovementQueryOptions options = null
    )
    {
        EnsureSnapshotFresh();
        if (!TryGetUnit(unit_id, out UnitInfo unit))
        {
            return MovementReachabilityResult.Failure(QueryPathTarget, "missing_unit");
        }
        MovementQueryOptions queryOptions = options ?? new MovementQueryOptions();
        ActorNavigationGrid navGrid = GetOrBakeActorNavigationGrid(unit.UnitId);
        if (navGrid == null)
        {
            return MovementReachabilityResult.Failure(QueryPathTarget, "missing_unit");
        }

        PathSearchResult pathResult = FindPath(
            navGrid,
            unit,
            from_coord,
            destination_coord,
            overlay,
            queryOptions
        );
        if (!pathResult.Ok)
        {
            return MovementReachabilityResult.Failure(QueryPathTarget, pathResult.RejectReason);
        }

        List<Vector2I> path = pathResult.Path;
        int spent = 0;
        Vector2I targetCoord = from_coord;
        int costLimit = Math.Max(max_cost, 0);
        for (int index = 1; index < path.Count; index++)
        {
            Vector2I nextCoord = path[index];
            int stepCost = GetGridStepCost(navGrid, path[index - 1], nextCoord);
            if (stepCost <= 0)
            {
                return MovementReachabilityResult.Failure(QueryPathTarget, "invalid_move_cost");
            }
            if (spent + stepCost > costLimit)
            {
                break;
            }
            spent += stepCost;
            if (navGrid.CanPlaceWithOverlay(nextCoord, overlay, allowUnitTransit: false))
            {
                targetCoord = nextCoord;
            }
        }
        return ReachabilitySuccess(
            QueryPathTarget,
            new List<Vector2I>(),
            targetCoord,
            path,
            pathResult.Cost,
            pathResult.VisitedCount,
            true,
            overlay
        );
    }

    private List<Vector2I> CollectDistanceBandDestinationList(
        UnitInfo unit,
        UnitInfo target,
        int minDistance,
        int maxDistance,
        int maxDestinations,
        BattleVirtualBoardOverlay overlay,
        out int visitedCount
    )
    {
        int resolvedMin = Math.Max(minDistance, 0);
        int resolvedMax = Math.Max(maxDistance, resolvedMin);
        var seen = new HashSet<Vector2I>();
        var coords = new List<Vector2I>();
        ActorNavigationGrid navGrid = GetOrBakeActorNavigationGrid(unit.UnitId);
        if (navGrid == null)
        {
            visitedCount = 0;
            return coords;
        }

        using (AiProbe.BeginStage(AiProbe.Stage.EnumerateGoals))
        {
            foreach (Vector2I occupiedCoord in target.OccupiedCoords)
            {
                for (int y = occupiedCoord.Y - resolvedMax; y <= occupiedCoord.Y + resolvedMax; y++)
                {
                    for (int x = occupiedCoord.X - resolvedMax; x <= occupiedCoord.X + resolvedMax; x++)
                    {
                        var coord = new Vector2I(x, y);
                        if (!seen.Add(coord))
                        {
                            continue;
                        }
                        if (!navGrid.CanPlaceWithOverlay(coord, overlay, allowUnitTransit: false))
                        {
                            continue;
                        }
                        int distance = DistanceFromAnchorToTarget(coord, unit.FootprintSize, target);
                        if (distance < resolvedMin || distance > resolvedMax)
                        {
                            continue;
                        }
                        coords.Add(coord);
                        if (maxDestinations > 0 && coords.Count >= maxDestinations)
                        {
                            visitedCount = seen.Count;
                            return coords;
                        }
                    }
                }
            }
        }
        using AiProbe.Sample sort = AiProbe.BeginStage(AiProbe.Stage.SortGoals);
        coords.Sort(
            (left, right) =>
            {
                int distanceCompare = GetDistance(unit.Coord, left)
                    .CompareTo(GetDistance(unit.Coord, right));
                if (distanceCompare != 0)
                {
                    return distanceCompare;
                }
                int yCompare = left.Y.CompareTo(right.Y);
                return yCompare != 0 ? yCompare : left.X.CompareTo(right.X);
            }
        );
        visitedCount = seen.Count;
        return coords;
    }

    internal bool TryBuildPathSearchBudgetTyped(
        StringName unitId,
        MovementQueryOptions queryOptions,
        out PathSearchBudgetSnapshot budget
    )
    {
        budget = default;
        EnsureSnapshotFresh();
        queryOptions ??= new MovementQueryOptions();
        if (!TryGetUnit(unitId, out UnitInfo unit))
        {
            unit = null;
        }
        if (!TryResolveBudget(unit, queryOptions, out PathSearchBudget resolvedBudget))
        {
            return false;
        }
        budget = resolvedBudget.ToSnapshot();
        return true;
    }

    private void RebuildSnapshot()
    {
        using BattleAiTraceSpan trace = new("movement_query_setup:rebuild_snapshot");
        _snapshotRebuildCount += 1;
        _mapSize = _state != null ? _state.map_size : Vector2I.Zero;
        _units.Clear();
        _distanceFromAnchorToTargetCache.Clear();
        _pathTargetQueryCache.Clear();
        _actorPathWorkspaces.Clear();
        _moveCostSignatureCache.Clear();
        ClearActorNavGrids();
        _boardHasEquipmentSourcesKnown = false;
        // L1 owns static topology and validates any cached distance field against the current goals.

        if (_state == null)
        {
            _snapshotRevision = 0;
            return;
        }

        foreach (BattleUnitState unitObject in _state.EnumerateUnitsReadOnly())
        {
            UnitInfo unit = BuildUnitInfo(unitObject);
            if (unit != null && unit.UnitId != EmptyStringName)
            {
                _units[unit.UnitId] = unit;
            }
        }

        _snapshotRevision = GetCurrentSnapshotRevision();
    }

    private void EnsureSnapshotFresh()
    {
        if (!_decisionBound)
        {
            return;
        }
        if (GetCurrentSnapshotRevision() != _snapshotRevision)
        {
            RebuildSnapshot();
        }
    }

    private long GetCurrentSnapshotRevision()
    {
        return _state?.MovementGeometryRevision ?? 0;
    }

    private bool ShouldUseBakedActorCosts()
    {
        if (_equipmentMovementQueryForTests != null)
            return true;
        if (_moveCostProvider == null)
            return true;
        if (
            string.Equals(
                _moveCostProvider.Method?.Name,
                "_get_ai_move_query_cost",
                StringComparison.Ordinal
            )
        )
        {
            if (_equipmentBindingIndex.HasBindings || !BoardHasAnyEquipmentAbilitySources())
                return true;
        }
        return false;
    }

    private bool BoardHasAnyEquipmentAbilitySources()
    {
        if (_boardHasEquipmentSourcesKnown)
            return _boardHasEquipmentSources;

        _boardHasEquipmentSourcesKnown = true;
        _boardHasEquipmentSources = false;
        if (_state == null)
            return false;

        foreach (BattleUnitState u in _state.EnumerateUnitsReadOnly())
        {
            if (u == null || !u.IsAlive())
                continue;
            BattleEquipmentAbilitySourceListReadView sources =
                u.GetEquipmentAbilitySourcesReadViewTyped();
            if (sources.IsPresent && sources.Count > 0)
            {
                _boardHasEquipmentSources = true;
                return true;
            }
        }
        return false;
    }

    private long BuildMoveCostCacheSignature(StringName unitId)
    {
        if (_state == null)
        {
            return 0;
        }
        StringName normalizedUnitId = ToStringName(unitId);
        if (_moveCostSignatureCache.TryGetValue(normalizedUnitId, out long cachedSignature))
        {
            return cachedSignature;
        }
        using AiProbe.Sample compute = AiProbe.BeginStage(AiProbe.Stage.MoveCostSignature);
        long signature = ComputeMoveCostCacheSignature(normalizedUnitId);
        _moveCostSignatureCache[normalizedUnitId] = signature;
        return signature;
    }

    private long ComputeMoveCostCacheSignature(StringName unitId)
    {
        unchecked
        {
            long hash = 1469598103934665603;
            BattleUnitState unit = GetStateUnit(unitId);
            hash = MixHash(hash, HashStringName(unitId));
            if (unit != null)
            {
                hash = MixHash(hash, HashStringName(unit.faction_id));
                foreach (StringName statusId in unit.GetSortedStatusEffectIdsTyped())
                {
                    BattleStatusEffectState statusEntry = unit.GetStatusEffect(statusId);
                    if (statusEntry == null)
                    {
                        continue;
                    }
                    hash = MixHash(hash, HashStringName(statusId));
                    hash = MixHash(hash, statusEntry.power);
                    hash = MixHash(hash, statusEntry.stacks);
                    hash = MixHash(hash, statusEntry.duration);
                    hash = MixHash(hash, statusEntry.tick_interval_tu);
                    hash = MixHash(hash, statusEntry.next_tick_at_tu);
                    hash = MixHash(hash, BattleStatusSemanticTable.GetMoveCostDelta(statusEntry));
                }
            }

            foreach (StringName sourceUnitId in _state.GetUnitIdsTyped(sorted: true))
            {
                BattleUnitState sourceUnit = GetStateUnit(sourceUnitId);
                hash = MixHash(hash, HashStringName(sourceUnitId));
                if (sourceUnit == null)
                    continue;
                hash = MixHash(hash, BattleObservationRules.CanTarget(_state, _gridService, unit, sourceUnit) ? 1 : 0);
                hash = MixHash(hash, sourceUnit.IsAlive() ? 1 : 0);
                Vector2I sourceCoord = sourceUnit.GetAnchorCoord();
                hash = MixHash(hash, sourceCoord.X);
                hash = MixHash(hash, sourceCoord.Y);
                Vector2I footprintSize = sourceUnit.GetFootprintSize();
                hash = MixHash(hash, footprintSize.X);
                hash = MixHash(hash, footprintSize.Y);
                foreach (StringName sourceStatusId in sourceUnit.GetSortedStatusEffectIdsTyped())
                {
                    BattleStatusEffectState sourceStatus = sourceUnit.GetStatusEffect(sourceStatusId);
                    hash = MixHash(hash, HashStringName(sourceStatusId));
                    hash = MixHash(hash, sourceStatus?.power ?? 0);
                    hash = MixHash(hash, sourceStatus?.stacks ?? 0);
                    hash = MixHash(hash, sourceStatus?.duration ?? 0);
                }
                BattleEquipmentAbilitySourceListReadView sources =
                    sourceUnit.GetEquipmentAbilitySourcesReadViewTyped();
                hash = MixHash(hash, sources.IsPresent ? 1 : 0);
                hash = MixHash(hash, sources.Count);
                foreach (BattleEquipmentAbilitySourceReadView source in sources)
                {
                    if (source == null)
                    {
                        hash = MixHash(hash, 0);
                        continue;
                    }
                    hash = MixHash(hash, HashStringName(source.EffectiveInstanceKey));
                    hash = MixHash(hash, HashStringName(source.EquipmentDefId));
                    hash = MixHash(hash, HashStringName(source.SourceEquipmentInstanceId));
                    hash = MixHash(hash, (int)source.SourceKind);
                    hash = MixHash(hash, source.AbilityIds?.Count ?? -1);
                    if (source.AbilityIds != null)
                    {
                        foreach (StringName abilityId in source.AbilityIds)
                            hash = MixHash(hash, HashStringName(abilityId));
                    }
                }
            }

            var cellCoords = new List<Vector2I>();
            foreach (BattleState.BattleCellEntry entry in _state.EnumerateCellEntriesReadOnly())
            {
                BattleCellState cell = entry.Cell;
                if (cell?.timed_terrain_effects == null || cell.timed_terrain_effects.Count == 0)
                {
                    continue;
                }
                cellCoords.Add(entry.Coord);
            }
            if (cellCoords.Count > 0)
            {
                cellCoords.Sort(CompareCoordsYThenX);
                foreach (Vector2I coord in cellCoords)
                {
                    BattleCellState cell = _gridService?.GetCellState(_state, coord);
                    if (cell?.timed_terrain_effects == null || cell.timed_terrain_effects.Count == 0)
                    {
                        continue;
                    }
                    hash = MixHash(hash, coord.X);
                    hash = MixHash(hash, coord.Y);
                    hash = MixHash(hash, cell.timed_terrain_effects.Count);
                    foreach (BattleTerrainEffectState effectState in cell.timed_terrain_effects)
                    {
                        hash = MixTerrainMoveCostEffectHash(hash, effectState);
                    }
                }
            }
            return hash;
        }
    }

    private long MixTerrainMoveCostEffectHash(long hash, BattleTerrainEffectState effectState)
    {
        unchecked
        {
            if (effectState == null)
            {
                return MixHash(hash, 0);
            }
            BattleUnitState sourceUnit = GetStateUnit(effectState.source_unit_id);
            hash = MixHash(hash, HashStringName(effectState.field_instance_id));
            hash = MixHash(hash, HashStringName(effectState.effect_id));
            hash = MixHash(hash, HashStringName(effectState.effect_type));
            hash = MixHash(hash, HashStringName(effectState.lifetime_policy));
            hash = MixHash(hash, effectState.move_cost_delta);
            hash = MixHash(hash, HashStringName(effectState.source_unit_id));
            hash = MixHash(hash, HashStringName(sourceUnit?.faction_id ?? EmptyStringName));
            hash = MixHash(hash, HashStringName(effectState.target_team_filter));
            hash = MixHash(hash, effectState.remaining_tu);
            hash = MixHash(hash, HashStringName(effectState.does_not_stack_with_status_id));
            hash = MixHash(hash, effectState.does_not_stack_with_status_ids?.Count ?? 0);
            if (effectState.does_not_stack_with_status_ids != null)
            {
                foreach (StringName statusId in effectState.does_not_stack_with_status_ids)
                {
                    hash = MixHash(hash, HashStringName(statusId));
                }
            }
            return hash;
        }
    }

    private BattleUnitState GetStateUnit(StringName unitId)
    {
        return _state != null && _state.TryResolveUnitReadOnly(unitId, out BattleUnitState unit)
            ? unit
            : null;
    }

    private static long MixHash(long hash, int value)
    {
        unchecked
        {
            return (hash ^ value) * 1099511628211;
        }
    }

    private static int HashStringName(StringName value)
    {
        StringName normalized = ToStringName(value);
        return normalized == EmptyStringName ? 0 : normalized.GetHashCode();
    }

    private static int CompareCoordsYThenX(Vector2I left, Vector2I right)
    {
        int yCompare = left.Y.CompareTo(right.Y);
        return yCompare != 0 ? yCompare : left.X.CompareTo(right.X);
    }

    private UnitInfo BuildUnitInfo(BattleUnitState unitObject)
    {
        if (unitObject == null)
        {
            return null;
        }
        var unit = new UnitInfo
        {
            UnitId = unitObject.unit_id,
            Coord = unitObject.GetAnchorCoord(),
            FootprintSize = NormalizeFootprint(unitObject.GetFootprintSize()),
        };
        foreach (Vector2I coord in unitObject.GetOccupiedCoordsReadViewTyped())
        {
            unit.OccupiedCoords.Add(coord);
        }
        if (unit.OccupiedCoords.Count == 0)
        {
            unit.OccupiedCoords.AddRange(GetFootprintCoords(unit.Coord, unit.FootprintSize));
        }
        return unit;
    }

    private PathSearchResult FindPath(
        ActorNavigationGrid navGrid,
        UnitInfo unit,
        Vector2I fromCoord,
        Vector2I destinationCoord,
        BattleVirtualBoardOverlay overlay,
        MovementQueryOptions options
    )
    {
        if (!TryResolveBudget(unit, options, out PathSearchBudget budget))
        {
            return PathSearchResult.Failure("invalid_options");
        }
        MacroNavigationField.MacroDistanceField macroField = null;
        if (
            !navGrid.IsPhaseActive
            && !navGrid.UsesCustomMoveCostProvider
            && overlay == null
            && navGrid.MacroTopology != null
        )
        {
            var goalKey = new MacroGoalFieldKey(destinationCoord, Vector2I.One, 0, 0);
            macroField = _macroNavigationField.GetOrBuildDistanceField(
                navGrid.MacroTopology,
                goalKey,
                new[] { destinationCoord }
            );
        }

        ActorNavigationGrid.ShortestPathResult shortest = navGrid.FindShortestPath(
            fromCoord,
            destinationCoord,
            budget.MaxNodes,
            overlay,
            macroField
        );
        if (!shortest.Ok)
        {
            if (shortest.RejectReason == "invalid_move_cost")
                Fail("move_cost_provider must return int >= 1.");
            return PathSearchResult.Failure(shortest.RejectReason, shortest.VisitedCount);
        }
        return PathSearchResult.Success(shortest.Path, shortest.Cost, shortest.VisitedCount);
    }

    private PathSearchResult FindNearestDistanceBandPathCost(
        UnitInfo unit,
        UnitInfo target,
        int minDistance,
        int maxDistance,
        BattleVirtualBoardOverlay overlay,
        int maxNodes
    )
    {
        if (unit == null || target == null)
        {
            return PathSearchResult.Failure("missing_unit");
        }
        ActorNavigationGrid navGrid = GetOrBakeActorNavigationGrid(unit.UnitId);
        if (navGrid == null)
        {
            return PathSearchResult.Failure("missing_unit");
        }
        if (navGrid.IsPhaseActive)
        {
            List<Vector2I> destinations = CollectDistanceBandDestinationList(
                unit,
                target,
                minDistance,
                maxDistance,
                0,
                overlay,
                out _
            );
            PathSearchResult best = PathSearchResult.Failure("unreachable");
            foreach (Vector2I destination in destinations)
            {
                PathSearchResult path = FindSpatialPath(navGrid, unit, unit.Coord, destination, overlay, maxNodes);
                if (
                    path.Ok
                    && (
                        !best.Ok
                        || path.Cost < best.Cost
                        || (path.Cost == best.Cost && path.Path.Count < best.Path.Count)
                    )
                )
                {
                    best = path;
                }
            }
            return best;
        }

        int startDistance = DistanceFromAnchorToTarget(unit.Coord, unit.FootprintSize, target);
        if (startDistance >= minDistance && startDistance <= maxDistance)
        {
            return PathSearchResult.Success(new List<Vector2I> { unit.Coord }, 0, 1);
        }

        var costs = new System.Collections.Generic.Dictionary<Vector2I, int> { [unit.Coord] = 0 };
        var previous = new System.Collections.Generic.Dictionary<Vector2I, Vector2I>();
        var frontier = new PriorityQueue<PathSearchNode, int>();
        frontier.Enqueue(
            new PathSearchNode(unit.Coord, 0),
            EstimateDistanceBandCost(unit, target, unit.Coord, minDistance, maxDistance)
        );
        int visitedCount = 0;

        while (frontier.TryDequeue(out PathSearchNode node, out _))
        {
            Vector2I current = node.Coord;
            if (!costs.TryGetValue(current, out int currentCost) || node.Cost != currentCost)
            {
                continue;
            }
            visitedCount++;
            if (maxNodes > 0 && visitedCount > maxNodes)
            {
                return PathSearchResult.Failure("budget_exhausted", visitedCount);
            }
            int currentDistance = DistanceFromAnchorToTarget(current, unit.FootprintSize, target);
            if (
                currentDistance >= minDistance
                && currentDistance <= maxDistance
                && navGrid.CanPlaceWithOverlay(current, overlay, allowUnitTransit: false)
            )
            {
                List<Vector2I> path = ReconstructPath(previous, unit.Coord, current);
                return PathSearchResult.Success(path, currentCost, visitedCount);
            }

            int currentIdx = navGrid.ToIndex(current);
            foreach (Vector2I neighbor in GetNeighbors4(current))
            {
                if (!CanStepOnGrid(navGrid, currentIdx, current, neighbor, overlay))
                {
                    continue;
                }
                int stepCost = GetGridStepCost(navGrid, current, neighbor);
                if (stepCost <= 0)
                {
                    return PathSearchResult.Failure("invalid_move_cost", visitedCount);
                }
                int nextCost = currentCost + stepCost;
                if (costs.TryGetValue(neighbor, out int existingCost) && nextCost >= existingCost)
                {
                    continue;
                }
                costs[neighbor] = nextCost;
                previous[neighbor] = current;
                int priority =
                    nextCost
                    + EstimateDistanceBandCost(unit, target, neighbor, minDistance, maxDistance);
                frontier.Enqueue(new PathSearchNode(neighbor, nextCost), priority);
            }
        }

        return PathSearchResult.Failure("unreachable", visitedCount);
    }

    private int EstimateDistanceBandCost(
        UnitInfo unit,
        UnitInfo target,
        Vector2I anchorCoord,
        int minDistance,
        int maxDistance
    )
    {
        int distance = DistanceFromAnchorToTarget(anchorCoord, unit.FootprintSize, target);
        return GetDistanceGap(distance, minDistance, maxDistance);
    }

    private PathTargetSearchResult BuildPathTargetCandidatesFromActorWorkspace(
        ActorNavigationGrid navGrid,
        UnitInfo unit,
        UnitInfo target,
        HashSet<Vector2I> destinationSet,
        int maxCost,
        PathSearchBudget budget,
        int currentDistance,
        int resolvedMin,
        int resolvedMax,
        long moveCostSignature
    )
    {
        var result = new PathTargetSearchResult();
        int cellCount = _mapSize.X * _mapSize.Y;
        if (
            navGrid == null
            || unit == null
            || target == null
            || destinationSet == null
            || destinationSet.Count == 0
            || !IsInside(unit.Coord)
            || cellCount <= 0
        )
        {
            return result;
        }

        ActorPathWorkspace workspace = GetOrCreateActorPathWorkspace(
            unit,
            Math.Max(maxCost, 0),
            moveCostSignature,
            cellCount
        );
        if (workspace.InvalidMoveCost)
        {
            result.InvalidMoveCost = true;
            return result;
        }

        int remainingDestinationCount = 0;
        foreach (Vector2I destination in destinationSet)
        {
            if (!IsActorPathWorkspaceNodeSettled(workspace, destination, cellCount))
            {
                remainingDestinationCount++;
            }
        }

        if (remainingDestinationCount > 0 && !workspace.Exhausted)
        {
            if (workspace.HasPendingExpansion)
            {
                PathSearchNode pendingNode = workspace.PendingExpansion;
                workspace.HasPendingExpansion = false;
                if (!RelaxActorPathWorkspaceNode(navGrid, workspace, pendingNode, result))
                {
                    return result;
                }
            }

            while (
                remainingDestinationCount > 0
                && workspace.Frontier.TryDequeue(
                    out PathSearchNode currentNode,
                    out int currentPriority
                )
            )
            {
                Vector2I current = currentNode.Coord;
                if (!IsInside(current))
                {
                    continue;
                }
                int currentIndex = ToIndex(current);
                PathTargetNodeMeta currentMeta = workspace.MetaByIndex[currentIndex];
                if (
                    workspace.SettledByIndex[currentIndex]
                    || !currentMeta.HasValue
                    || currentNode.Cost != currentMeta.Cost
                    || currentPriority != currentMeta.Cost
                )
                {
                    continue;
                }

                workspace.SettledByIndex[currentIndex] = true;
                workspace.SettlementOrder.Add(current);
                result.VisitedCount++;
                if (destinationSet.Contains(current))
                {
                    remainingDestinationCount--;
                    if (remainingDestinationCount == 0)
                    {
                        workspace.HasPendingExpansion = true;
                        workspace.PendingExpansion = currentNode;
                        break;
                    }
                }

                if (!RelaxActorPathWorkspaceNode(navGrid, workspace, currentNode, result))
                {
                    return result;
                }
            }

            if (
                remainingDestinationCount > 0
                && !workspace.HasPendingExpansion
                && workspace.Frontier.Count == 0
            )
            {
                workspace.Exhausted = true;
            }
        }

        var bestByTargetCoord = new System.Collections.Generic.Dictionary<
            Vector2I,
            PathTargetCandidate
        >();
        foreach (Vector2I destination in workspace.SettlementOrder)
        {
            if (!destinationSet.Contains(destination))
            {
                continue;
            }
            result.ReachedDestinationCount++;
            PathTargetNodeMeta destinationMeta = workspace.MetaByIndex[ToIndex(destination)];
            if (destinationMeta.LandingCoord == unit.Coord)
            {
                result.SkippedOriginCount++;
                continue;
            }

            int targetDistance = DistanceFromAnchorToTarget(
                destinationMeta.LandingCoord,
                unit.FootprintSize,
                target
            );
            var candidate = new PathTargetCandidate(
                destination,
                destinationMeta.LandingCoord,
                destinationMeta.Cost,
                destinationMeta.PathLength,
                destinationMeta.SpentCost,
                targetDistance,
                GetDistanceGap(targetDistance, resolvedMin, resolvedMax)
            );
            if (
                !bestByTargetCoord.TryGetValue(
                    candidate.TargetCoord,
                    out PathTargetCandidate existing
                )
                || IsBetterPathTargetCandidate(
                    candidate,
                    existing,
                    currentDistance,
                    resolvedMin,
                    resolvedMax,
                    budget.PreferProgress
                )
            )
            {
                bestByTargetCoord[candidate.TargetCoord] = candidate;
            }
        }

        result.Candidates.AddRange(bestByTargetCoord.Values);
        return result;
    }

    private ActorPathWorkspace GetOrCreateActorPathWorkspace(
        UnitInfo unit,
        int maxCost,
        long moveCostSignature,
        int cellCount
    )
    {
        var key = new ActorPathWorkspaceKey(
            unit.UnitId,
            unit.Coord,
            unit.FootprintSize,
            moveCostSignature,
            Math.Max(maxCost, 0)
        );
        if (_actorPathWorkspaces.TryGetValue(key, out ActorPathWorkspace existing))
        {
            _actorPathWorkspaceReuseCount++;
            return existing;
        }

        if (_actorPathWorkspaces.Count >= 64)
        {
            _actorPathWorkspaces.Clear();
        }
        var workspace = new ActorPathWorkspace
        {
            MetaByIndex = new PathTargetNodeMeta[cellCount],
            SettledByIndex = new bool[cellCount],
            MaxCost = Math.Max(maxCost, 0),
        };
        int startIndex = ToIndex(unit.Coord);
        workspace.MetaByIndex[startIndex] = new PathTargetNodeMeta(
            true,
            0,
            unit.Coord,
            0,
            1,
            InvalidCoord
        );
        workspace.Frontier.Enqueue(new PathSearchNode(unit.Coord, 0), 0);
        _actorPathWorkspaces[key] = workspace;
        _actorPathWorkspaceBuildCount++;
        return workspace;
    }

    private bool RelaxActorPathWorkspaceNode(
        ActorNavigationGrid navGrid,
        ActorPathWorkspace workspace,
        PathSearchNode currentNode,
        PathTargetSearchResult result
    )
    {
        Vector2I current = currentNode.Coord;
        int currentIndex = ToIndex(current);
        PathTargetNodeMeta currentMeta = workspace.MetaByIndex[currentIndex];
        int width = navGrid.Width;
        int height = navGrid.Height;
        int curX = current.X;
        int curY = current.Y;

        for (int dir = 0; dir < 4; dir++)
        {
            int nx = curX;
            int ny = curY;
            bool edgeOk;
            switch (dir)
            {
                case 0:
                    if (curX <= 0) continue;
                    nx = curX - 1;
                    edgeOk = navGrid.CanStepWestMask.Test(currentIndex);
                    break;
                case 1:
                    if (curX + 1 >= width) continue;
                    nx = curX + 1;
                    edgeOk = navGrid.CanStepEastMask.Test(currentIndex);
                    break;
                case 2:
                    if (curY <= 0) continue;
                    ny = curY - 1;
                    edgeOk = navGrid.CanStepNorthMask.Test(currentIndex);
                    break;
                default:
                    if (curY + 1 >= height) continue;
                    ny = curY + 1;
                    edgeOk = navGrid.CanStepSouthMask.Test(currentIndex);
                    break;
            }
            if (!edgeOk)
                continue;

            int neighborIndex = ny * width + nx;
            if (!navGrid.CanPassAnchorMask.Test(neighborIndex))
                continue;

            Vector2I neighbor = new(nx, ny);
            int stepCost = GetGridStepCost(navGrid, current, neighbor);
            if (stepCost <= 0)
            {
                workspace.InvalidMoveCost = true;
                result.InvalidMoveCost = true;
                return false;
            }
            int nextCost = currentMeta.Cost + stepCost;
            PathTargetNodeMeta existingMeta = workspace.MetaByIndex[neighborIndex];
            if (existingMeta.HasValue && nextCost >= existingMeta.Cost)
            {
                continue;
            }

            bool canLand = nextCost <= workspace.MaxCost && navGrid.CanStandAnchorMask.Test(neighborIndex);
            Vector2I landingCoord = canLand ? neighbor : currentMeta.LandingCoord;
            int spentCost = canLand ? nextCost : currentMeta.SpentCost;
            workspace.MetaByIndex[neighborIndex] = new PathTargetNodeMeta(
                true,
                nextCost,
                landingCoord,
                spentCost,
                currentMeta.PathLength + 1,
                current
            );
            result.RelaxCount++;
            workspace.Frontier.Enqueue(new PathSearchNode(neighbor, nextCost), nextCost);
        }
        return true;
    }

    private bool IsActorPathWorkspaceNodeSettled(
        ActorPathWorkspace workspace,
        Vector2I coord,
        int cellCount
    )
    {
        return workspace != null
            && IsInside(coord)
            && workspace.SettledByIndex.Length == cellCount
            && workspace.SettledByIndex[ToIndex(coord)];
    }

    private PathTargetSearchResult BuildPathTargetCandidates(
        ActorNavigationGrid navGrid,
        UnitInfo unit,
        UnitInfo target,
        Vector2I fromCoord,
        HashSet<Vector2I> destinationSet,
        int maxCost,
        BattleVirtualBoardOverlay overlay,
        PathSearchBudget budget,
        int currentDistance,
        int resolvedMin,
        int resolvedMax
    )
    {
        var result = new PathTargetSearchResult();
        int cellCount = _mapSize.X * _mapSize.Y;
        if (
            navGrid == null
            || unit == null
            || target == null
            || destinationSet == null
            || destinationSet.Count == 0
            || !IsInside(fromCoord)
            || cellCount <= 0
        )
        {
            return result;
        }

        int costLimit = Math.Max(maxCost, 0);
        int maxNodes = budget.MaxNodes;
        var metaByIndex = new PathTargetNodeMeta[cellCount];
        var frontier = new PriorityQueue<PathSearchNode, int>();
        var reachedDestinations = new HashSet<Vector2I>();
        var bestByTargetCoord = new System.Collections.Generic.Dictionary<
            Vector2I,
            PathTargetCandidate
        >();

        int startIndex = ToIndex(fromCoord);
        metaByIndex[startIndex] = new PathTargetNodeMeta(true, 0, fromCoord, 0, 1, InvalidCoord);
        frontier.Enqueue(new PathSearchNode(fromCoord, 0), 0);

        while (frontier.TryDequeue(out PathSearchNode currentNode, out int currentPriority))
        {
            Vector2I current = currentNode.Coord;
            if (!IsInside(current))
            {
                continue;
            }
            int currentIdx = ToIndex(current);
            PathTargetNodeMeta currentMeta = metaByIndex[currentIdx];
            if (
                !currentMeta.HasValue
                || currentNode.Cost != currentMeta.Cost
                || currentPriority != currentMeta.Cost
            )
            {
                continue;
            }

            result.VisitedCount++;
            if (maxNodes > 0 && result.VisitedCount > maxNodes)
            {
                result.BudgetExhausted = true;
                return result;
            }

            if (destinationSet.Contains(current) && reachedDestinations.Add(current))
            {
                result.ReachedDestinationCount++;
                if (currentMeta.LandingCoord == unit.Coord)
                {
                    result.SkippedOriginCount++;
                }
                else
                {
                    int targetDistance = DistanceFromAnchorToTarget(
                        currentMeta.LandingCoord,
                        unit.FootprintSize,
                        target
                    );
                    var candidate = new PathTargetCandidate(
                        current,
                        currentMeta.LandingCoord,
                        currentMeta.Cost,
                        currentMeta.PathLength,
                        currentMeta.SpentCost,
                        targetDistance,
                        GetDistanceGap(targetDistance, resolvedMin, resolvedMax)
                    );
                    if (
                        !bestByTargetCoord.TryGetValue(
                            candidate.TargetCoord,
                            out PathTargetCandidate existing
                        )
                        || IsBetterPathTargetCandidate(
                            candidate,
                            existing,
                            currentDistance,
                            resolvedMin,
                            resolvedMax,
                            budget.PreferProgress
                        )
                    )
                    {
                        bestByTargetCoord[candidate.TargetCoord] = candidate;
                    }
                }

                if (result.ReachedDestinationCount >= destinationSet.Count)
                {
                    break;
                }
            }

            foreach (Vector2I neighbor in GetNeighbors4(current))
            {
                if (!CanStepOnGrid(navGrid, currentIdx, current, neighbor, overlay))
                {
                    continue;
                }
                int stepCost = GetGridStepCost(navGrid, current, neighbor);
                if (stepCost <= 0)
                {
                    result.InvalidMoveCost = true;
                    return result;
                }
                int nextCost = currentMeta.Cost + stepCost;
                int neighborIndex = ToIndex(neighbor);
                PathTargetNodeMeta existingMeta = metaByIndex[neighborIndex];
                if (existingMeta.HasValue && nextCost >= existingMeta.Cost)
                {
                    continue;
                }

                bool canLand =
                    nextCost <= costLimit
                    && navGrid.CanPlaceWithOverlay(neighbor, overlay, allowUnitTransit: false);
                Vector2I landingCoord = canLand ? neighbor : currentMeta.LandingCoord;
                int spentCost = canLand ? nextCost : currentMeta.SpentCost;
                metaByIndex[neighborIndex] = new PathTargetNodeMeta(
                    true,
                    nextCost,
                    landingCoord,
                    spentCost,
                    currentMeta.PathLength + 1,
                    current
                );
                result.RelaxCount++;
                frontier.Enqueue(new PathSearchNode(neighbor, nextCost), nextCost);
            }
        }

        result.Candidates.AddRange(bestByTargetCoord.Values);
        return result;
    }

    private static bool CanStepOnGrid(
        ActorNavigationGrid navGrid,
        int fromIdx,
        Vector2I fromCoord,
        Vector2I toCoord,
        BattleVirtualBoardOverlay overlay
    )
    {
        Vector2I delta = toCoord - fromCoord;
        if (!navGrid.CanStepEdge(fromIdx, delta))
            return false;
        if (overlay == null)
            return navGrid.CanPassAt(toCoord);
        return navGrid.CanPlaceWithOverlay(
            toCoord,
            overlay,
            allowUnitTransit: navGrid.IgnoreUnitObstacles
        );
    }

    private int GetGridStepCost(ActorNavigationGrid navGrid, Vector2I fromCoord, Vector2I toCoord)
    {
        int cost = navGrid.GetStepCost(fromCoord, toCoord);
        if (cost <= 0)
        {
            Fail("move_cost_provider must return int >= 1.");
            return -1;
        }
        return cost;
    }

    private static int ComparePathTargetCandidates(
        PathTargetCandidate left,
        PathTargetCandidate right,
        int currentDistance,
        int minDistance,
        int maxDistance,
        bool preferProgress
    )
    {
        if (left.DistanceGap != right.DistanceGap)
        {
            return left.DistanceGap.CompareTo(right.DistanceGap);
        }
        if (preferProgress)
        {
            int progressCompare = CompareProgressDistance(
                left.DistanceToTarget,
                right.DistanceToTarget,
                currentDistance,
                minDistance,
                maxDistance
            );
            if (progressCompare != 0)
            {
                return progressCompare;
            }
        }
        if (left.PathCost != right.PathCost)
        {
            return left.PathCost.CompareTo(right.PathCost);
        }
        if (left.SpentCost != right.SpentCost)
        {
            return right.SpentCost.CompareTo(left.SpentCost);
        }
        if (left.PathLength != right.PathLength)
        {
            return left.PathLength.CompareTo(right.PathLength);
        }
        int yCompare = left.TargetCoord.Y.CompareTo(right.TargetCoord.Y);
        return yCompare != 0 ? yCompare : left.TargetCoord.X.CompareTo(right.TargetCoord.X);
    }

    private static bool IsBetterPathTargetCandidate(
        PathTargetCandidate candidate,
        PathTargetCandidate existing,
        int currentDistance,
        int minDistance,
        int maxDistance,
        bool preferProgress
    )
    {
        return ComparePathTargetCandidates(
                candidate,
                existing,
                currentDistance,
                minDistance,
                maxDistance,
                preferProgress
            ) < 0;
    }

    private static int CompareProgressDistance(
        int leftDistance,
        int rightDistance,
        int currentDistance,
        int minDistance,
        int maxDistance
    )
    {
        if (currentDistance > maxDistance && leftDistance != rightDistance)
        {
            return leftDistance.CompareTo(rightDistance);
        }
        if (currentDistance < minDistance && leftDistance != rightDistance)
        {
            return rightDistance.CompareTo(leftDistance);
        }
        return 0;
    }

    private static int GetDistanceGap(int distance, int minDistance, int maxDistance)
    {
        if (distance < 0 || minDistance < 0 || maxDistance < minDistance)
        {
            return InfiniteCost;
        }
        if (distance < minDistance)
        {
            return minDistance - distance;
        }
        if (distance > maxDistance)
        {
            return distance - maxDistance;
        }
        return 0;
    }

    private static List<Vector2I> ReconstructPath(
        System.Collections.Generic.Dictionary<Vector2I, Vector2I> previous,
        Vector2I fromCoord,
        Vector2I destinationCoord
    )
    {
        var path = new List<Vector2I> { destinationCoord };
        Vector2I current = destinationCoord;
        while (current != fromCoord && previous.TryGetValue(current, out Vector2I prior))
        {
            current = prior;
            path.Insert(0, current);
        }
        return path;
    }

    private bool TryResolveBudget(
        UnitInfo unit,
        MovementQueryOptions options,
        out PathSearchBudget budget
    )
    {
        options ??= new MovementQueryOptions();
        budget = BuildDefaultBudget(unit, options);
        return true;
    }

    private PathSearchBudget BuildDefaultBudget(
        UnitInfo unit,
        MovementQueryOptions options
    )
    {
        options ??= new MovementQueryOptions();
        return new PathSearchBudget(
            ResolveCurrentMovePoints(unit?.UnitId ?? EmptyStringName),
            0,
            Math.Max(options.MaxCandidateCount, 0),
            0,
            options.HasIncludeOrigin && options.IncludeOrigin,
            options.HasPreferProgress && options.PreferProgress
        );
    }

    private int ResolveCurrentMovePoints(StringName unitId)
    {
        if (_state == null || unitId == EmptyStringName)
        {
            return 0;
        }
        return _state.TryResolveUnitReadOnly(unitId, out BattleUnitState unitState)
            ? Math.Max(unitState.GetCurrentMovePoints(), 0)
            : 0;
    }

    private MovementReachabilityResult ReachabilitySuccess(
        StringName queryKind,
        List<Vector2I> coords,
        Vector2I targetCoord,
        List<Vector2I> path,
        int cost,
        int visitedCount,
        bool targetCoordValid,
        BattleVirtualBoardOverlay overlay
    )
    {
        return MovementReachabilityResult.Success(
            queryKind,
            coords,
            targetCoord,
            path,
            cost,
            visitedCount,
            targetCoordValid,
            ResolveOverlayOverrideCount(overlay)
        );
    }

    private MovementDistanceBandResult DistanceBandSuccess(
        StringName queryKind,
        List<Vector2I> coords,
        Vector2I targetCoord,
        List<Vector2I> path,
        int cost,
        int visitedCount,
        bool targetCoordValid,
        BattleVirtualBoardOverlay overlay
    )
    {
        return MovementDistanceBandResult.Success(
            queryKind,
            coords,
            targetCoord,
            path,
            cost,
            visitedCount,
            targetCoordValid,
            ResolveOverlayOverrideCount(overlay)
        );
    }

    private static int ResolveOverlayOverrideCount(BattleVirtualBoardOverlay overlay)
    {
        int overlayOverrideCount = 0;
        Dictionary overlayDescription = overlay?.Describe();
        int parsedOverrideCount = 0;
        if (
            overlayDescription != null
            && overlayDescription.ContainsKey("override_count")
            && (parsedOverrideCount = overlayDescription["override_count"].AsInt32()) >= 0
        )
        {
            overlayOverrideCount = parsedOverrideCount;
        }
        return overlayOverrideCount;
    }

    private bool TryGetUnit(StringName unitId, out UnitInfo unit)
    {
        if (!_decisionBound)
        {
            unit = null;
            return false;
        }
        return _units.TryGetValue(unitId, out unit);
    }

    private int ToIndex(Vector2I coord)
    {
        return coord.Y * _mapSize.X + coord.X;
    }

    private bool IsInside(Vector2I coord)
    {
        return coord.X >= 0 && coord.Y >= 0 && coord.X < _mapSize.X && coord.Y < _mapSize.Y;
    }

    private IEnumerable<Vector2I> GetNeighbors4(Vector2I coord)
    {
        Vector2I left = coord + Vector2I.Left;
        if (IsInside(left))
            yield return left;
        Vector2I right = coord + Vector2I.Right;
        if (IsInside(right))
            yield return right;
        Vector2I up = coord + Vector2I.Up;
        if (IsInside(up))
            yield return up;
        Vector2I down = coord + Vector2I.Down;
        if (IsInside(down))
            yield return down;
    }

    private static List<Vector2I> GetFootprintCoords(Vector2I anchorCoord, Vector2I footprintSize)
    {
        Vector2I normalized = NormalizeFootprint(footprintSize);
        var coords = new List<Vector2I>(normalized.X * normalized.Y);
        for (int y = 0; y < normalized.Y; y++)
        {
            for (int x = 0; x < normalized.X; x++)
            {
                coords.Add(anchorCoord + new Vector2I(x, y));
            }
        }
        return coords;
    }

    private static Vector2I NormalizeFootprint(Vector2I footprintSize)
    {
        return new Vector2I(Math.Max(footprintSize.X, 1), Math.Max(footprintSize.Y, 1));
    }

    private static int GetDistance(Vector2I fromCoord, Vector2I toCoord)
    {
        return Math.Abs(fromCoord.X - toCoord.X) + Math.Abs(fromCoord.Y - toCoord.Y);
    }

    private int DistanceFromAnchorToTarget(
        Vector2I anchorCoord,
        Vector2I anchorFootprintSize,
        UnitInfo target
    )
    {
        if (target == null || target.UnitId == EmptyStringName)
        {
            return -1;
        }
        Vector2I normalizedFootprint = NormalizeFootprint(anchorFootprintSize);
        var cacheKey = new DistanceFromAnchorToTargetKey(
            anchorCoord,
            normalizedFootprint,
            target.UnitId
        );
        if (_distanceFromAnchorToTargetCache.TryGetValue(cacheKey, out int cachedDistance))
        {
            return cachedDistance;
        }

        int bestDistance = InfiniteCost;
        for (int y = 0; y < normalizedFootprint.Y; y++)
        {
            for (int x = 0; x < normalizedFootprint.X; x++)
            {
                Vector2I sourceCoord = anchorCoord + new Vector2I(x, y);
                foreach (Vector2I targetCoord in target.OccupiedCoords)
                {
                    bestDistance = Math.Min(bestDistance, GetDistance(sourceCoord, targetCoord));
                }
            }
        }
        int distance = bestDistance < InfiniteCost ? bestDistance : -1;
        _distanceFromAnchorToTargetCache[cacheKey] = distance;
        return distance;
    }

    private static StringName ToStringName(object rawValue) =>
        ProgressionDataUtils.to_string_name(rawValue);

    private bool Fail(string message)
    {
        return FailStatic(message);
    }

    private static bool FailStatic(string message)
    {
        GameLog.Error(message, "battle.movement.query_failed", "battle");
        return false;
    }
}
