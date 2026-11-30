using System;
using System.Buffers;
using System.Collections.Generic;
using Godot;
using AiProbe = BattleAiDecisionProbe;

internal readonly record struct MacroNavigationTopologyKey(
    long TerrainTopologyRevision,
    uint MovementTraitSignature,
    Vector2I FootprintSize
);

internal readonly record struct MacroGoalFieldKey(
    Vector2I TargetAnchorCoord,
    Vector2I TargetFootprintSize,
    int MinDistance,
    int MaxDistance
);

internal readonly record struct MacroNavigationDiagnostics(
    long TopologyCacheHits,
    long TopologyCacheMisses,
    long DistanceFieldCacheHits,
    long DistanceFieldCacheMisses,
    long TotalMacroCacheHits,
    long TotalMacroCacheMisses,
    int CachedTopologyCount,
    int CachedDistanceFieldCount
);

/// <summary>
/// L1 static terrain topology & admissible reverse-Dijkstra distance field cache.
/// Static topology survives ordinary occupancy changes. Distance fields also match the current goal anchors.
/// </summary>
internal sealed class MacroNavigationField : IDisposable
{
    internal const int UnreachableCost = int.MaxValue / 4;
    private const int MaxCachedTopologies = 32;
    private const int MaxDistanceFieldsPerTopology = 32;

    internal const uint TraitFly = 1u << 0;
    internal const uint TraitWade = 1u << 1;
    internal const uint TraitAmphibious = 1u << 2;
    internal const uint TraitSwim = 1u << 3;
    internal const uint TraitWaterWalk = 1u << 4;
    internal const uint TraitClimb = 1u << 5;
    internal const uint ExemptIce = 1u << 6;
    internal const uint ExemptSnow = 1u << 7;
    internal const uint ExemptMud = 1u << 8;
    internal const uint ExemptShallowWater = 1u << 9;

    private static readonly StringName TagFly = "fly";
    private static readonly StringName TagWade = "wade";
    private static readonly StringName TagAmphibious = "amphibious";
    private static readonly StringName TagSwim = "swim";
    private static readonly StringName TagWaterWalk = "water_walk";
    private static readonly StringName TagClimb = "climb";
    private static readonly StringName TerrainIce = "ice";
    private static readonly StringName TerrainSnow = "snow";
    private static readonly StringName TerrainMud = "mud";
    private static readonly StringName TerrainShallowWater = "shallow_water";

    private readonly Dictionary<MacroNavigationTopologyKey, MacroTopologyEntry> _topologies = new();
    private readonly Action _releaseTopologyBorrowers;
    private long _lastObservedTerrainRevision = long.MinValue;
    private long _topologyHits;
    private long _topologyMisses;
    private long _distanceFieldHits;
    private long _distanceFieldMisses;
    private bool _disposed;

    internal MacroNavigationField(Action releaseTopologyBorrowers = null)
    {
        _releaseTopologyBorrowers = releaseTopologyBorrowers;
    }

    internal sealed class MacroDistanceField : IDisposable
    {
        private int[] _distances;
        private readonly int _width;
        private readonly int _height;
        private readonly int _cellCount;
        private bool _disposed;

        internal MacroDistanceField(int width, int height, int[] rentedDistances)
        {
            _width = width;
            _height = height;
            _cellCount = width * height;
            _distances = rentedDistances;
        }

        internal int Width => _width;
        internal int Height => _height;
        internal int CellCount => _cellCount;
        internal long BuiltInDecision { get; } = AiProbe.CurrentDecisionId;

        internal int GetDistance(int cellIndex)
        {
            if (_disposed || _distances == null || (uint)cellIndex >= (uint)_cellCount)
                return UnreachableCost;
            return _distances[cellIndex];
        }

        internal int GetDistance(Vector2I coord)
        {
            if (
                _disposed
                || _distances == null
                || (uint)coord.X >= (uint)_width
                || (uint)coord.Y >= (uint)_height
            )
            {
                return UnreachableCost;
            }
            return _distances[coord.Y * _width + coord.X];
        }

        internal int GetAdmissibleHeuristic(int cellIndex)
        {
            int dist = GetDistance(cellIndex);
            return dist >= UnreachableCost ? UnreachableCost : dist;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            int[] distances = _distances;
            _distances = null;
            if (distances != null)
                ArrayPool<int>.Shared.Return(distances, clearArray: false);
        }
    }

    internal sealed class MacroTopologyEntry : IDisposable
    {
        private ushort[] _staticBaseTerrainCost;
        private DynamicBitPlane _staticAnchorPassableMask;
        private DynamicBitPlane _staticStepEastMask;
        private DynamicBitPlane _staticStepWestMask;
        private DynamicBitPlane _staticStepSouthMask;
        private DynamicBitPlane _staticStepNorthMask;
        private readonly Dictionary<MacroGoalFieldKey, (HashSet<Vector2I> Goals, MacroDistanceField Field)> _distanceFields =
            new();
        private readonly RadixBucketQueue _reverseQueue = new(maxStepCost: 32, initialEntryCapacity: 128);
        private bool _disposed;

        internal MacroTopologyEntry(
            MacroNavigationTopologyKey key,
            int width,
            int height,
            ushort[] staticBaseTerrainCost,
            DynamicBitPlane staticAnchorPassableMask,
            DynamicBitPlane staticStepEastMask,
            DynamicBitPlane staticStepWestMask,
            DynamicBitPlane staticStepSouthMask,
            DynamicBitPlane staticStepNorthMask
        )
        {
            Key = key;
            Width = width;
            Height = height;
            CellCount = width * height;
            _staticBaseTerrainCost = staticBaseTerrainCost;
            _staticAnchorPassableMask = staticAnchorPassableMask;
            _staticStepEastMask = staticStepEastMask;
            _staticStepWestMask = staticStepWestMask;
            _staticStepSouthMask = staticStepSouthMask;
            _staticStepNorthMask = staticStepNorthMask;
        }

        internal MacroNavigationTopologyKey Key { get; }
        internal long BuiltInDecision { get; } = AiProbe.CurrentDecisionId;
        internal int Width { get; }
        internal int Height { get; }
        internal int CellCount { get; }
        internal int CachedDistanceFieldCount => _distanceFields.Count;
        internal ushort[] StaticBaseTerrainCost => _staticBaseTerrainCost;
        internal ref readonly DynamicBitPlane StaticAnchorPassableMask => ref _staticAnchorPassableMask;
        internal ref readonly DynamicBitPlane StaticStepEastMask => ref _staticStepEastMask;
        internal ref readonly DynamicBitPlane StaticStepWestMask => ref _staticStepWestMask;
        internal ref readonly DynamicBitPlane StaticStepSouthMask => ref _staticStepSouthMask;
        internal ref readonly DynamicBitPlane StaticStepNorthMask => ref _staticStepNorthMask;

        internal bool TryGetDistanceField(
            MacroGoalFieldKey key,
            IReadOnlyList<Vector2I> goalAnchors,
            out MacroDistanceField field
        )
        {
            if (_distanceFields.TryGetValue(key, out var cached) && cached.Goals.SetEquals(goalAnchors))
            {
                field = cached.Field;
                return true;
            }
            field = null;
            return false;
        }

        internal MacroDistanceField BuildAndCacheDistanceField(
            MacroGoalFieldKey key,
            IReadOnlyList<Vector2I> goalAnchors
        )
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var goals = new HashSet<Vector2I>(goalAnchors);
            MacroDistanceField field = BuildReverseDistanceField(goalAnchors);
            if (_distanceFields.TryGetValue(key, out var previous))
                previous.Field.Dispose();
            else if (_distanceFields.Count >= MaxDistanceFieldsPerTopology)
                ClearDistanceFields();

            _distanceFields[key] = (goals, field);
            return field;
        }

        internal MacroDistanceField BuildReverseDistanceField(IReadOnlyList<Vector2I> goalAnchors)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            int cellCount = CellCount;
            if (cellCount <= 0)
                return new MacroDistanceField(0, 0, null);

            int[] dist = ArrayPool<int>.Shared.Rent(cellCount);
            Array.Fill(dist, UnreachableCost, 0, cellCount);
            _reverseQueue.Clear();

            int width = Width;
            int height = Height;
            if (goalAnchors != null)
            {
                for (int i = 0; i < goalAnchors.Count; i++)
                {
                    Vector2I goal = goalAnchors[i];
                    if ((uint)goal.X >= (uint)width || (uint)goal.Y >= (uint)height)
                        continue;
                    int idx = goal.Y * width + goal.X;
                    if (!_staticAnchorPassableMask.Test(idx))
                        continue;
                    if (dist[idx] == 0)
                        continue;
                    dist[idx] = 0;
                    _reverseQueue.Push(idx, 0);
                }
            }

            while (_reverseQueue.TryPop(out int toIdx, out int curDist))
            {
                if (curDist != dist[toIdx])
                    continue;

                // Forward step u -> toIdx has admissible lower-bound cost StaticBaseTerrainCost[toIdx].
                int enterCost = Math.Max((int)_staticBaseTerrainCost[toIdx], 1);
                int nextDist = curDist + enterCost;
                int toX = toIdx % width;
                int toY = toIdx / width;

                // Predecessor u = (toX - 1, toY) stepping East into toIdx
                if (toX > 0)
                {
                    int fromIdx = toIdx - 1;
                    if (
                        nextDist < dist[fromIdx]
                        && _staticStepEastMask.Test(fromIdx)
                        && _staticAnchorPassableMask.Test(fromIdx)
                    )
                    {
                        dist[fromIdx] = nextDist;
                        _reverseQueue.Push(fromIdx, nextDist);
                    }
                }

                // Predecessor u = (toX + 1, toY) stepping West into toIdx
                if (toX + 1 < width)
                {
                    int fromIdx = toIdx + 1;
                    if (
                        nextDist < dist[fromIdx]
                        && _staticStepWestMask.Test(fromIdx)
                        && _staticAnchorPassableMask.Test(fromIdx)
                    )
                    {
                        dist[fromIdx] = nextDist;
                        _reverseQueue.Push(fromIdx, nextDist);
                    }
                }

                // Predecessor u = (toX, toY - 1) stepping South into toIdx
                if (toY > 0)
                {
                    int fromIdx = toIdx - width;
                    if (
                        nextDist < dist[fromIdx]
                        && _staticStepSouthMask.Test(fromIdx)
                        && _staticAnchorPassableMask.Test(fromIdx)
                    )
                    {
                        dist[fromIdx] = nextDist;
                        _reverseQueue.Push(fromIdx, nextDist);
                    }
                }

                // Predecessor u = (toX, toY + 1) stepping North into toIdx
                if (toY + 1 < height)
                {
                    int fromIdx = toIdx + width;
                    if (
                        nextDist < dist[fromIdx]
                        && _staticStepNorthMask.Test(fromIdx)
                        && _staticAnchorPassableMask.Test(fromIdx)
                    )
                    {
                        dist[fromIdx] = nextDist;
                        _reverseQueue.Push(fromIdx, nextDist);
                    }
                }
            }

            return new MacroDistanceField(width, height, dist);
        }

        private void ClearDistanceFields()
        {
            foreach (var cached in _distanceFields.Values)
                cached.Field.Dispose();
            _distanceFields.Clear();
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            ClearDistanceFields();
            _reverseQueue.Dispose();
            ushort[] baseCost = _staticBaseTerrainCost;
            _staticBaseTerrainCost = null;
            if (baseCost != null)
                ArrayPool<ushort>.Shared.Return(baseCost, clearArray: false);
            _staticAnchorPassableMask.Dispose();
            _staticStepEastMask.Dispose();
            _staticStepWestMask.Dispose();
            _staticStepSouthMask.Dispose();
            _staticStepNorthMask.Dispose();
        }
    }

    internal static uint ComputeMovementTraitSignature(
        BattleMovementTagReadView movementTags,
        IReadOnlySet<StringName> ignoredTerrainSurchargeIds
    )
    {
        uint sig = 0u;
        if (movementTags.Contains(TagFly)) sig |= TraitFly;
        if (movementTags.Contains(TagWade)) sig |= TraitWade;
        if (movementTags.Contains(TagAmphibious)) sig |= TraitAmphibious;
        if (movementTags.Contains(TagSwim)) sig |= TraitSwim;
        if (movementTags.Contains(TagWaterWalk)) sig |= TraitWaterWalk;
        if (movementTags.Contains(TagClimb)) sig |= TraitClimb;
        if (ignoredTerrainSurchargeIds != null && ignoredTerrainSurchargeIds.Count > 0)
        {
            if (ignoredTerrainSurchargeIds.Contains(TerrainIce)) sig |= ExemptIce;
            if (ignoredTerrainSurchargeIds.Contains(TerrainSnow)) sig |= ExemptSnow;
            if (ignoredTerrainSurchargeIds.Contains(TerrainMud)) sig |= ExemptMud;
            if (ignoredTerrainSurchargeIds.Contains(TerrainShallowWater)) sig |= ExemptShallowWater;
        }
        return sig;
    }

    internal static uint ComputeMovementTraitSignature(
        IEnumerable<StringName> movementTags,
        IReadOnlySet<StringName> ignoredTerrainSurchargeIds
    )
    {
        uint sig = 0u;
        if (movementTags != null)
        {
            foreach (StringName tag in movementTags)
            {
                if (tag == TagFly) sig |= TraitFly;
                else if (tag == TagWade) sig |= TraitWade;
                else if (tag == TagAmphibious) sig |= TraitAmphibious;
                else if (tag == TagSwim) sig |= TraitSwim;
                else if (tag == TagWaterWalk) sig |= TraitWaterWalk;
                else if (tag == TagClimb) sig |= TraitClimb;
            }
        }
        if (ignoredTerrainSurchargeIds != null && ignoredTerrainSurchargeIds.Count > 0)
        {
            if (ignoredTerrainSurchargeIds.Contains(TerrainIce)) sig |= ExemptIce;
            if (ignoredTerrainSurchargeIds.Contains(TerrainSnow)) sig |= ExemptSnow;
            if (ignoredTerrainSurchargeIds.Contains(TerrainMud)) sig |= ExemptMud;
            if (ignoredTerrainSurchargeIds.Contains(TerrainShallowWater)) sig |= ExemptShallowWater;
        }
        return sig;
    }

    internal static bool CanEnterTerrainForSignature(StringName terrainId, uint traitSig)
    {
        if ((traitSig & TraitFly) != 0u)
            return true;
        return BattleTerrainRules.ToTerrainKind(terrainId) != BattleTerrainKind.DeepWater
            || (traitSig & (TraitAmphibious | TraitSwim | TraitWaterWalk)) != 0u;
    }

    internal static int GetBaseMoveCostForSignature(StringName terrainId, uint traitSig)
    {
        BattleTerrainKind kind = BattleTerrainRules.ToTerrainKind(terrainId);
        bool isWater = kind is BattleTerrainKind.Water
            or BattleTerrainKind.ShallowWater
            or BattleTerrainKind.FlowingWater
            or BattleTerrainKind.DeepWater;

        int cost;
        if ((traitSig & (TraitWaterWalk | TraitFly)) != 0u && isWater)
        {
            cost = 1;
        }
        else if (kind == BattleTerrainKind.ShallowWater)
        {
            cost = (traitSig & (TraitAmphibious | TraitSwim | TraitWade)) != 0u ? 1 : 2;
        }
        else if (kind == BattleTerrainKind.FlowingWater)
        {
            if ((traitSig & (TraitAmphibious | TraitSwim)) != 0u)
                cost = 1;
            else if ((traitSig & TraitWade) != 0u)
                cost = 2;
            else
                cost = 3;
        }
        else if (kind == BattleTerrainKind.DeepWater)
        {
            cost = (traitSig & (TraitAmphibious | TraitSwim)) != 0u ? 2 : 999999;
        }
        else if (kind is BattleTerrainKind.Mud or BattleTerrainKind.Spike or BattleTerrainKind.Snow)
        {
            cost = 2;
        }
        else
        {
            cost = 1;
        }

        if (cost > 1)
        {
            bool exempt = kind switch
            {
                BattleTerrainKind.Ice => (traitSig & ExemptIce) != 0u,
                BattleTerrainKind.Snow => (traitSig & ExemptSnow) != 0u,
                BattleTerrainKind.Mud => (traitSig & ExemptMud) != 0u,
                BattleTerrainKind.ShallowWater => (traitSig & ExemptShallowWater) != 0u,
                _ => false,
            };
            if (exempt)
                return 1;
        }
        return cost;
    }

    internal MacroTopologyEntry GetOrBuildTopology(
        BattleState state,
        BattleGridService gridService,
        uint movementTraitSignature,
        Vector2I footprintSize
    )
    {
        using AiProbe.Sample lookup = AiProbe.BeginStage(AiProbe.Stage.TopologyLookup);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (state == null || gridService == null)
            return null;

        long terrainRev = state.TerrainTopologyRevision;
        if (_lastObservedTerrainRevision != terrainRev)
        {
            ClearTopologies();
            _lastObservedTerrainRevision = terrainRev;
        }

        Vector2I normalizedFootprint = new(Math.Max(footprintSize.X, 1), Math.Max(footprintSize.Y, 1));
        var key = new MacroNavigationTopologyKey(terrainRev, movementTraitSignature, normalizedFootprint);
        if (_topologies.TryGetValue(key, out MacroTopologyEntry existing))
        {
            _topologyHits++;
            AiProbe.RecordCache(AiProbe.Cache.Topology, hit: true, existing.BuiltInDecision);
            return existing;
        }

        _topologyMisses++;
        AiProbe.RecordCache(AiProbe.Cache.Topology, hit: false);
        if (_topologies.Count >= MaxCachedTopologies)
            ClearTopologies();

        MacroTopologyEntry built = BakeTopology(state, gridService, key);
        _topologies[key] = built;
        return built;
    }

    internal MacroDistanceField GetOrBuildDistanceField(
        MacroTopologyEntry topology,
        MacroGoalFieldKey goalKey,
        IReadOnlyList<Vector2I> goalAnchors
    )
    {
        using AiProbe.Sample lookup = AiProbe.BeginStage(AiProbe.Stage.DistanceFieldLookup);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (topology == null)
            return null;

        goalAnchors ??= Array.Empty<Vector2I>();
        if (topology.TryGetDistanceField(goalKey, goalAnchors, out MacroDistanceField existing))
        {
            _distanceFieldHits++;
            AiProbe.RecordCache(AiProbe.Cache.DistanceField, hit: true, existing.BuiltInDecision);
            return existing;
        }

        _distanceFieldMisses++;
        AiProbe.RecordCache(AiProbe.Cache.DistanceField, hit: false);
        return topology.BuildAndCacheDistanceField(goalKey, goalAnchors);
    }

    internal MacroNavigationDiagnostics CaptureDiagnostics()
    {
        int totalDistanceFields = 0;
        foreach (MacroTopologyEntry entry in _topologies.Values)
            totalDistanceFields += entry.CachedDistanceFieldCount;

        return new MacroNavigationDiagnostics(
            _topologyHits,
            _topologyMisses,
            _distanceFieldHits,
            _distanceFieldMisses,
            _topologyHits + _distanceFieldHits,
            _topologyMisses + _distanceFieldMisses,
            _topologies.Count,
            totalDistanceFields
        );
    }

    internal void Clear()
    {
        ClearTopologies();
        _lastObservedTerrainRevision = long.MinValue;
        _topologyHits = 0;
        _topologyMisses = 0;
        _distanceFieldHits = 0;
        _distanceFieldMisses = 0;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ClearTopologies();
    }

    private void ClearTopologies()
    {
        if (_topologies.Count == 0)
            return;

        // L2 grids borrow these planes and must release their references before the buffers return to the pool.
        _releaseTopologyBorrowers?.Invoke();
        foreach (MacroTopologyEntry entry in _topologies.Values)
            entry?.Dispose();
        _topologies.Clear();
    }

    private static MacroTopologyEntry BakeTopology(
        BattleState state,
        BattleGridService gridService,
        MacroNavigationTopologyKey key
    )
    {
        Vector2I mapSize = state.map_size;
        int width = Math.Max(mapSize.X, 0);
        int height = Math.Max(mapSize.Y, 0);
        int cellCount = width * height;
        if (cellCount <= 0)
        {
            return new MacroTopologyEntry(
                key,
                0,
                0,
                Array.Empty<ushort>(),
                DynamicBitPlane.Rent(0),
                DynamicBitPlane.Rent(0),
                DynamicBitPlane.Rent(0),
                DynamicBitPlane.Rent(0),
                DynamicBitPlane.Rent(0)
            );
        }

        // Ensure derived edge faces are materialized once before reading ProjectRuntimeEdgeFaces().
        if (width > 1)
            gridService.GetEdgeFace(state, Vector2I.Zero, Vector2I.Right);
        else if (height > 1)
            gridService.GetEdgeFace(state, Vector2I.Zero, Vector2I.Down);

        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces = state.ProjectRuntimeEdgeFaces();
        int fpX = key.FootprintSize.X;
        int fpY = key.FootprintSize.Y;
        uint traitSig = key.MovementTraitSignature;
        bool canClimb = (traitSig & TraitClimb) != 0u;

        // Per-cell arrays rented from TransientEvalArena for O(WH) scratch.
        using var arena = new TransientEvalArena();
        byte[] cellExists = arena.RentByteArray(cellCount, clear: true);
        byte[] cellEnterable = arena.RentByteArray(cellCount, clear: true);
        int[] cellHeights = arena.RentIntArray(cellCount, clear: true);
        ushort[] cellBaseCost = arena.RentUShortArray(cellCount, clear: false);
        Array.Fill(cellBaseCost, (ushort)1, 0, cellCount);

        foreach (BattleState.BattleCellEntry entry in state.EnumerateCellEntriesReadOnly())
        {
            Vector2I c = entry.Coord;
            if ((uint)c.X >= (uint)width || (uint)c.Y >= (uint)height || entry.Cell == null)
                continue;
            int idx = c.Y * width + c.X;
            cellExists[idx] = 1;
            cellHeights[idx] = entry.Cell.current_height;
            if (CanEnterTerrainForSignature(entry.Cell.base_terrain, traitSig))
                cellEnterable[idx] = 1;
            int baseCost = GetBaseMoveCostForSignature(entry.Cell.base_terrain, traitSig);
            cellBaseCost[idx] = (ushort)Math.Clamp(baseCost, 1, ushort.MaxValue);
        }

        // Per-cell edge flags for East (dir 0) and South (dir 1).
        byte[] occOkEast = arena.RentByteArray(cellCount, clear: true);
        byte[] occOkSouth = arena.RentByteArray(cellCount, clear: true);
        byte[] stepCrossOkEast = arena.RentByteArray(cellCount, clear: true);
        byte[] stepCrossOkSouth = arena.RentByteArray(cellCount, clear: true);
        byte[] heightOkEast = arena.RentByteArray(cellCount, clear: true);
        byte[] heightOkSouth = arena.RentByteArray(cellCount, clear: true);

        for (int y = 0; y < height; y++)
        {
            int rowBase = y * width;
            for (int x = 0; x < width; x++)
            {
                int idx = rowBase + x;
                if (x + 1 < width)
                {
                    BattleEdgeFaceState eastFace = null;
                    if (edgeFaces != null)
                        edgeFaces.TryGetValue(new Vector3I(x, y, 0), out eastFace);
                    if (eastFace != null)
                    {
                        bool climbable = canClimb && eastFace.IsClimbable();
                        if (!eastFace.BlocksOccupancy() && eastFace.height_difference <= 1)
                            occOkEast[idx] = 1;
                        if ((!eastFace.BlocksMove() && eastFace.height_difference <= 1) || climbable)
                            stepCrossOkEast[idx] = 1;
                        if (
                            cellExists[idx] != 0
                            && cellExists[idx + 1] != 0
                            && (Math.Abs(cellHeights[idx] - cellHeights[idx + 1]) <= 1 || climbable)
                        )
                        {
                            heightOkEast[idx] = 1;
                        }
                    }
                }
                if (y + 1 < height)
                {
                    BattleEdgeFaceState southFace = null;
                    if (edgeFaces != null)
                        edgeFaces.TryGetValue(new Vector3I(x, y, 1), out southFace);
                    if (southFace != null)
                    {
                        bool climbable = canClimb && southFace.IsClimbable();
                        if (!southFace.BlocksOccupancy() && southFace.height_difference <= 1)
                            occOkSouth[idx] = 1;
                        if ((!southFace.BlocksMove() && southFace.height_difference <= 1) || climbable)
                            stepCrossOkSouth[idx] = 1;
                        if (
                            cellExists[idx] != 0
                            && cellExists[idx + width] != 0
                            && (Math.Abs(cellHeights[idx] - cellHeights[idx + width]) <= 1 || climbable)
                        )
                        {
                            heightOkSouth[idx] = 1;
                        }
                    }
                }
            }
        }

        // Separable 2D monotonic-queue sliding-window MAX for StaticBaseTerrainCost (floor 1).
        ushort[] staticBaseCost = ArrayPool<ushort>.Shared.Rent(cellCount);
        ComputeSlidingWindowMax2D(cellBaseCost, staticBaseCost, width, height, fpX, fpY, minFloor: 1, arena);

        // Bake bitplanes for StaticAnchorPassableMask & 4 directional step masks.
        DynamicBitPlane anchorMask = DynamicBitPlane.Rent(cellCount);
        DynamicBitPlane stepEastMask = DynamicBitPlane.Rent(cellCount);
        DynamicBitPlane stepWestMask = DynamicBitPlane.Rent(cellCount);
        DynamicBitPlane stepSouthMask = DynamicBitPlane.Rent(cellCount);
        DynamicBitPlane stepNorthMask = DynamicBitPlane.Rent(cellCount);

        int maxAnchorX = width - fpX;
        int maxAnchorY = height - fpY;

        if (fpX == 1 && fpY == 1)
        {
            for (int y = 0; y < height; y++)
            {
                int rowBase = y * width;
                for (int x = 0; x < width; x++)
                {
                    int idx = rowBase + x;
                    if (cellEnterable[idx] != 0)
                        anchorMask.Set(idx);
                    if (x + 1 < width && stepCrossOkEast[idx] != 0 && heightOkEast[idx] != 0)
                    {
                        stepEastMask.Set(idx);
                        stepWestMask.Set(idx + 1);
                    }
                    if (y + 1 < height && stepCrossOkSouth[idx] != 0 && heightOkSouth[idx] != 0)
                    {
                        stepSouthMask.Set(idx);
                        stepNorthMask.Set(idx + width);
                    }
                }
            }
        }
        else
        {
            // Multi-cell footprints (1x1..5x5 and arbitrary rectangular):
            // Use O(WH) 2D prefix sums of failure counts for anchor & height-pair windows.
            int pWidth = width + 1;
            int pSize = (height + 1) * pWidth;
            int[] enterBadPrefix = arena.RentIntArray(pSize, clear: true);
            int[] occEastBadPrefix = arena.RentIntArray(pSize, clear: true);
            int[] occSouthBadPrefix = arena.RentIntArray(pSize, clear: true);
            int[] heightEastBadPrefix = arena.RentIntArray(pSize, clear: true);
            int[] heightSouthBadPrefix = arena.RentIntArray(pSize, clear: true);

            for (int y = 0; y < height; y++)
            {
                int rowBase = y * width;
                int pRow = (y + 1) * pWidth;
                int pPrev = y * pWidth;
                int runEnter = 0;
                int runOccE = 0;
                int runOccS = 0;
                int runHeightE = 0;
                int runHeightS = 0;
                for (int x = 0; x < width; x++)
                {
                    int idx = rowBase + x;
                    runEnter += cellEnterable[idx] == 0 ? 1 : 0;
                    runOccE += occOkEast[idx] == 0 ? 1 : 0;
                    runOccS += occOkSouth[idx] == 0 ? 1 : 0;
                    runHeightE += heightOkEast[idx] == 0 ? 1 : 0;
                    runHeightS += heightOkSouth[idx] == 0 ? 1 : 0;

                    int px = x + 1;
                    enterBadPrefix[pRow + px] = enterBadPrefix[pPrev + px] + runEnter;
                    occEastBadPrefix[pRow + px] = occEastBadPrefix[pPrev + px] + runOccE;
                    occSouthBadPrefix[pRow + px] = occSouthBadPrefix[pPrev + px] + runOccS;
                    heightEastBadPrefix[pRow + px] = heightEastBadPrefix[pPrev + px] + runHeightE;
                    heightSouthBadPrefix[pRow + px] = heightSouthBadPrefix[pPrev + px] + runHeightS;
                }
            }

            // StaticAnchorPassableMask: all fpX*fpY cells enterable, internal (fpX-1)*fpY East edges
            // and fpX*(fpY-1) South edges satisfy !BlocksOccupancy && dh <= 1.
            for (int y = 0; y <= maxAnchorY; y++)
            {
                int rowBase = y * width;
                for (int x = 0; x <= maxAnchorX; x++)
                {
                    if (RectSum(enterBadPrefix, pWidth, x, y, fpX, fpY) != 0)
                        continue;
                    if (fpX > 1 && RectSum(occEastBadPrefix, pWidth, x, y, fpX - 1, fpY) != 0)
                        continue;
                    if (fpY > 1 && RectSum(occSouthBadPrefix, pWidth, x, y, fpX, fpY - 1) != 0)
                        continue;
                    anchorMask.Set(rowBase + x);
                }
            }

            // Directed step masks matching BattleGridService.CanUnitStepBetweenAnchors:
            // East: from (x, y) -> (x+1, y), x+1 <= maxAnchorX, y <= maxAnchorY
            //   leading East edges at x + fpX - 1, dy in 0..fpY-1 satisfy stepCrossOkEast
            //   all fpX*fpY height pairs (x+dx, y+dy) -> (x+dx+1, y+dy) satisfy heightOkEast
            for (int y = 0; y <= maxAnchorY; y++)
            {
                int rowBase = y * width;
                for (int x = 0; x < maxAnchorX; x++)
                {
                    if (RectSum(heightEastBadPrefix, pWidth, x, y, fpX, fpY) != 0)
                        continue;

                    // East step from (x, y) to (x+1, y): leading edge x + fpX - 1
                    bool eastLeadingOk = true;
                    int eastLeadX = x + fpX - 1;
                    for (int dy = 0; dy < fpY; dy++)
                    {
                        if (stepCrossOkEast[(y + dy) * width + eastLeadX] == 0)
                        {
                            eastLeadingOk = false;
                            break;
                        }
                    }
                    if (eastLeadingOk)
                        stepEastMask.Set(rowBase + x);

                    // West step from (x+1, y) to (x, y): leading edge is (x+1, y+dy) -> (x, y+dy),
                    // which is normalized East edge at (x, y+dy).
                    bool westLeadingOk = true;
                    for (int dy = 0; dy < fpY; dy++)
                    {
                        if (stepCrossOkEast[(y + dy) * width + x] == 0)
                        {
                            westLeadingOk = false;
                            break;
                        }
                    }
                    if (westLeadingOk)
                        stepWestMask.Set(rowBase + x + 1);
                }
            }

            // South & North steps: (x, y) <-> (x, y+1)
            for (int y = 0; y < maxAnchorY; y++)
            {
                int rowBase = y * width;
                int southLeadRow = (y + fpY - 1) * width;
                for (int x = 0; x <= maxAnchorX; x++)
                {
                    if (RectSum(heightSouthBadPrefix, pWidth, x, y, fpX, fpY) != 0)
                        continue;

                    // South step from (x, y) to (x, y+1): leading South edge at (x+dx, y+fpY-1)
                    bool southLeadingOk = true;
                    for (int dx = 0; dx < fpX; dx++)
                    {
                        if (stepCrossOkSouth[southLeadRow + x + dx] == 0)
                        {
                            southLeadingOk = false;
                            break;
                        }
                    }
                    if (southLeadingOk)
                        stepSouthMask.Set(rowBase + x);

                    // North step from (x, y+1) to (x, y): leading North edge is (x+dx, y+1) -> (x+dx, y),
                    // which is normalized South edge at (x+dx, y).
                    bool northLeadingOk = true;
                    for (int dx = 0; dx < fpX; dx++)
                    {
                        if (stepCrossOkSouth[rowBase + x + dx] == 0)
                        {
                            northLeadingOk = false;
                            break;
                        }
                    }
                    if (northLeadingOk)
                        stepNorthMask.Set((y + 1) * width + x);
                }
            }
        }

        return new MacroTopologyEntry(
            key,
            width,
            height,
            staticBaseCost,
            anchorMask,
            stepEastMask,
            stepWestMask,
            stepSouthMask,
            stepNorthMask
        );
    }

    internal static void ComputeSlidingWindowMax2D(
        ushort[] input,
        ushort[] output,
        int width,
        int height,
        int windowX,
        int windowY,
        ushort minFloor,
        TransientEvalArena arena
    )
    {
        int cellCount = width * height;
        if (cellCount <= 0)
            return;

        if (windowX <= 1 && windowY <= 1)
        {
            if (minFloor == 0)
            {
                Array.Copy(input, 0, output, 0, cellCount);
            }
            else
            {
                for (int i = 0; i < cellCount; i++)
                {
                    ushort val = input[i];
                    output[i] = val < minFloor ? minFloor : val;
                }
            }
            return;
        }

        ushort[] rowMax = arena.RentUShortArray(cellCount, clear: false);
        int dequeCap = Math.Max(width, height);
        int[] deque = arena.RentIntArray(dequeCap, clear: false);

        // Pass 1: Horizontal sliding window MAX over [x .. min(x + windowX - 1, width - 1)]
        if (windowX <= 1)
        {
            Array.Copy(input, 0, rowMax, 0, cellCount);
        }
        else
        {
            for (int y = 0; y < height; y++)
            {
                int rowBase = y * width;
                int head = 0;
                int tail = 0;
                for (int x = width - 1; x >= 0; x--)
                {
                    ushort val = input[rowBase + x];
                    while (tail > head && input[rowBase + deque[tail - 1]] <= val)
                        tail--;
                    deque[tail++] = x;
                    int limit = x + windowX;
                    while (head < tail && deque[head] >= limit)
                        head++;
                    rowMax[rowBase + x] = input[rowBase + deque[head]];
                }
            }
        }

        // Pass 2: Vertical sliding window MAX over [y .. min(y + windowY - 1, height - 1)]
        if (windowY <= 1)
        {
            for (int i = 0; i < cellCount; i++)
            {
                ushort val = rowMax[i];
                output[i] = val < minFloor ? minFloor : val;
            }
        }
        else
        {
            for (int x = 0; x < width; x++)
            {
                int head = 0;
                int tail = 0;
                for (int y = height - 1; y >= 0; y--)
                {
                    ushort val = rowMax[y * width + x];
                    while (tail > head && rowMax[deque[tail - 1] * width + x] <= val)
                        tail--;
                    deque[tail++] = y;
                    int limit = y + windowY;
                    while (head < tail && deque[head] >= limit)
                        head++;
                    ushort maxVal = rowMax[deque[head] * width + x];
                    output[y * width + x] = maxVal < minFloor ? minFloor : maxVal;
                }
            }
        }
    }

    private static int RectSum(int[] prefix, int pWidth, int x, int y, int w, int h)
    {
        int x2 = x + w;
        int y2 = y + h;
        return prefix[y2 * pWidth + x2]
            - prefix[y * pWidth + x2]
            - prefix[y2 * pWidth + x]
            + prefix[y * pWidth + x];
    }
}
