using System;
using System.Buffers;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Per-activation O(WH + |U_aura|) pre-baked navigation grid for a single acting unit.
/// Maintains strictly separated DestTerrainCost[to] (with separate 2D monotonic-queue sliding
/// window MAX for base terrain and timed terrain) and OriginStatusAuraDelta[from], plus
/// anchor/directional-edge/barrier DynamicBitPlanes and pooled stamp/bucket search workspaces.
/// </summary>
internal sealed class ActorNavigationGrid : IDisposable
{
    internal const int UnreachableCost = MacroNavigationField.UnreachableCost;
    internal const int DefaultCrossTurnMaxNodes = 384;
    internal const int DefaultCrossTurnAllyCrowdPenalty = 2;

    private static readonly StringName EmptyStringName = "";
    private static readonly StringName TagFly = "fly";
    private static readonly Vector2I InvalidCoord = new(-1, -1);

    internal readonly struct ActiveEquipmentBindingIndex
    {
        private readonly IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> _allBindings;
        private readonly List<EquipmentAbilityBindingDefinition> _statusActivatedMovementBindings;

        internal ActiveEquipmentBindingIndex(
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
        )
        {
            _allBindings = bindings;
            _statusActivatedMovementBindings = null;
            if (bindings == null || bindings.Count == 0)
                return;

            foreach (EquipmentAbilityBindingDefinition binding in bindings.Values)
            {
                if (
                    binding == null
                    || binding.BindingId == ""
                    || binding.ActivationStatusId == ""
                )
                {
                    continue;
                }
                bool hasMovementExemption =
                    binding.IgnoredTerrainMoveCostSurcharges != null
                    && binding.IgnoredTerrainMoveCostSurcharges.Count > 0;
                bool hasMovementAura =
                    binding.GetProfiles<EquipmentMovementCostAuraDefinition>().Count > 0;
                if (!hasMovementExemption && !hasMovementAura)
                    continue;

                _statusActivatedMovementBindings ??= new List<EquipmentAbilityBindingDefinition>();
                _statusActivatedMovementBindings.Add(binding);
            }
        }

        internal bool HasBindings => _allBindings != null && _allBindings.Count > 0;

        internal void CollectActiveMovementBindings(
            BattleUnitState unit,
            List<EquipmentAbilityBindingDefinition> destination
        )
        {
            destination.Clear();
            if (unit == null || _allBindings == null || _allBindings.Count == 0)
                return;

            BattleEquipmentAbilitySourceListReadView sources =
                unit.GetEquipmentAbilitySourcesReadViewTyped();
            if (sources.IsPresent)
            {
                foreach (BattleEquipmentAbilitySourceReadView source in sources)
                {
                    if (source?.AbilityIds == null)
                        continue;
                    foreach (StringName abilityId in source.AbilityIds)
                    {
                        StringName normalized = ProgressionDataUtils.to_string_name(abilityId);
                        if (
                            normalized != ""
                            && _allBindings.TryGetValue(
                                normalized,
                                out EquipmentAbilityBindingDefinition binding
                            )
                            && binding != null
                            && binding.ActivationStatusId == ""
                        )
                        {
                            destination.Add(binding);
                        }
                    }
                }
            }

            if (_statusActivatedMovementBindings != null)
            {
                for (int i = 0; i < _statusActivatedMovementBindings.Count; i++)
                {
                    EquipmentAbilityBindingDefinition binding = _statusActivatedMovementBindings[i];
                    if (!unit.HasStatusEffect(binding.ActivationStatusId))
                        continue;

                    bool ok = true;
                    foreach (StringName requiredTrait in binding.RequiredEffectiveTraitIds)
                    {
                        if (!unit.HasEffectiveTrait(requiredTrait))
                        {
                            ok = false;
                            break;
                        }
                    }
                    if (ok)
                    {
                        foreach (StringName excludedTrait in binding.ExcludedEffectiveTraitIds)
                        {
                            if (unit.HasEffectiveTrait(excludedTrait))
                            {
                                ok = false;
                                break;
                            }
                        }
                    }
                    if (ok)
                        destination.Add(binding);
                }
            }
        }
    }

    internal readonly record struct CrossTurnApproachCandidate(
        Vector2I DestinationCoord,
        Vector2I CurrentTurnLandingCoord,
        int TotalPathCost,
        int TotalPathLength,
        int CurrentTurnSpentCost
    );

    internal sealed class CrossTurnApproachSearchResult
    {
        internal readonly List<CrossTurnApproachCandidate> Candidates = new();
        internal int VisitedCount;
        internal int ReachedGoalCount;
        internal int SkippedOriginCount;
        internal int RelaxCount;
        internal bool BudgetExhausted;
    }

    internal readonly record struct ShortestPathResult(
        bool Ok,
        StringName RejectReason,
        List<Vector2I> Path,
        int Cost,
        int VisitedCount
    );

    internal readonly record struct LocalApproachResult(
        int Cost,
        bool TouchedAnyMarkedCoord,
        int VisitedCount
    );

    internal readonly struct VirtualOccupancySpec
    {
        private readonly IReadOnlyList<Vector2I> _clearedCoords;
        private readonly IReadOnlyList<Vector2I> _blockedCoords;
        private readonly StringName _blockerUnitId;
        private readonly bool _hasBlocker;

        internal VirtualOccupancySpec(
            IReadOnlyList<Vector2I> clearedCoords,
            IReadOnlyList<Vector2I> blockedCoords,
            StringName blockerUnitId,
            bool useBlocker
        )
        {
            _clearedCoords = clearedCoords ?? Array.Empty<Vector2I>();
            _blockedCoords = blockedCoords ?? Array.Empty<Vector2I>();
            _blockerUnitId = blockerUnitId ?? EmptyStringName;
            _hasBlocker = useBlocker && _blockedCoords.Count > 0 && _blockerUnitId != EmptyStringName;
        }

        internal bool HasOverrides => _hasBlocker || _clearedCoords.Count > 0;

        internal StringName ResolveOccupant(Vector2I coord, StringName liveOccupant)
        {
            if (_hasBlocker && ContainsCoord(_blockedCoords, coord))
                return _blockerUnitId;
            if (ContainsCoord(_clearedCoords, coord))
                return EmptyStringName;
            return liveOccupant ?? EmptyStringName;
        }

        private static bool ContainsCoord(IReadOnlyList<Vector2I> coords, Vector2I target)
        {
            for (int i = 0; i < coords.Count; i++)
            {
                if (coords[i] == target)
                    return true;
            }
            return false;
        }
    }

    private readonly struct ActiveAuraScatterEntry
    {
        internal readonly BattleUnitState SourceUnit;
        internal readonly int Radius;
        internal readonly BattleEquipmentMovementCostAuraResult AuraResult;

        internal ActiveAuraScatterEntry(
            BattleUnitState sourceUnit,
            int radius,
            BattleEquipmentMovementCostAuraResult auraResult
        )
        {
            SourceUnit = sourceUnit;
            Radius = radius;
            AuraResult = auraResult;
        }
    }

    private MacroNavigationField _ownedStandaloneMacroField;
    private MacroNavigationField.MacroTopologyEntry _macroTopology;
    private ushort[] _destTerrainCost;
    private short[] _originStatusAuraDelta;
    private DynamicBitPlane _canStandAnchorMask;
    private DynamicBitPlane _canPassAnchorMask;
    private DynamicBitPlane _allyOccupiedAnchorMask;
    private DynamicBitPlane _barrierCrossEastMask;
    private DynamicBitPlane _barrierCrossWestMask;
    private DynamicBitPlane _barrierCrossSouthMask;
    private DynamicBitPlane _barrierCrossNorthMask;
    private bool _hasBarrierMasks;

    // Phase-walk pre-baked structures (only populated when IsPhaseActive)
    private DynamicBitPlane _explicitPhaseEastMask;
    private DynamicBitPlane _explicitPhaseSouthMask;
    private DynamicBitPlane _cellCrossEastMask;
    private DynamicBitPlane _cellCrossSouthMask;
    private DynamicBitPlane _cellOccOkEastMask;
    private DynamicBitPlane _cellOccOkSouthMask;
    private int[] _cellHeights;
    private DynamicBitPlane _cellEnterableMask;
    private bool _hasPhaseData;

    private StringName[] _observableCellOccupants;
    private Func<StringName, Vector2I, Vector2I, int> _customMoveCostProvider;

    // Reusable L3 search scratch (zero allocation across queries on this grid)
    private readonly ReusableStampArray _searchStamps = new();
    private readonly RadixBucketQueue _radixQueue = new(maxStepCost: 32, initialEntryCapacity: 128);
    private int[] _scratchCosts;
    private int[] _scratchParents;
    private int[] _scratchSteps;
    private int[] _scratchLanding;
    private int[] _scratchLandingSpent;
    private int _scratchCapacity;
    private bool _disposed;

    internal StringName ActorUnitId { get; private set; } = EmptyStringName;
    internal StringName ActorFactionId { get; private set; } = EmptyStringName;
    internal Vector2I ActorOriginCoord { get; private set; } = InvalidCoord;
    internal Vector2I FootprintSize { get; private set; } = Vector2I.One;
    internal int Width { get; private set; }
    internal int Height { get; private set; }
    internal int CellCount { get; private set; }
    internal long TerrainTopologyRevision { get; private set; }
    internal long OccupancyRevision { get; private set; }
    internal int CurrentTu { get; private set; }
    internal uint MovementTraitSignature { get; private set; }
    internal bool IgnoreUnitObstacles { get; private set; }
    internal bool IsPhaseActive { get; private set; }
    internal int PhaseWallBudget { get; private set; }
    internal bool UsesCustomMoveCostProvider => _customMoveCostProvider != null;
    internal MacroNavigationField.MacroTopologyEntry MacroTopology => _macroTopology;

    internal ReadOnlySpan<ushort> DestTerrainCostSpan =>
        _destTerrainCost != null && CellCount > 0
            ? _destTerrainCost.AsSpan(0, CellCount)
            : ReadOnlySpan<ushort>.Empty;

    internal ReadOnlySpan<short> OriginStatusAuraDeltaSpan =>
        _originStatusAuraDelta != null && CellCount > 0
            ? _originStatusAuraDelta.AsSpan(0, CellCount)
            : ReadOnlySpan<short>.Empty;

    internal ref readonly DynamicBitPlane StaticAnchorPassableMask =>
        ref _macroTopology.StaticAnchorPassableMask;
    internal ref readonly DynamicBitPlane CanStandAnchorMask => ref _canStandAnchorMask;
    internal ref readonly DynamicBitPlane CanPassAnchorMask => ref _canPassAnchorMask;
    internal ref readonly DynamicBitPlane AllyOccupiedAnchorMask => ref _allyOccupiedAnchorMask;
    internal ref readonly DynamicBitPlane CanStepEastMask => ref _macroTopology.StaticStepEastMask;
    internal ref readonly DynamicBitPlane CanStepWestMask => ref _macroTopology.StaticStepWestMask;
    internal ref readonly DynamicBitPlane CanStepSouthMask => ref _macroTopology.StaticStepSouthMask;
    internal ref readonly DynamicBitPlane CanStepNorthMask => ref _macroTopology.StaticStepNorthMask;
    internal bool HasBarrierMasks => _hasBarrierMasks;

    internal static ActorNavigationGrid Bake(
        BattleState state,
        BattleGridService gridService,
        BattleUnitState actor,
        MacroNavigationField macroField,
        ActiveEquipmentBindingIndex bindingIndex = default,
        IBattleEquipmentMovementQuery equipmentMovementQuery = null,
        Func<StringName, Vector2I, Vector2I, int> customMoveCostProvider = null
    )
    {
        var grid = new ActorNavigationGrid();
        grid.Rebuild(
            state,
            gridService,
            actor,
            macroField,
            bindingIndex,
            equipmentMovementQuery,
            customMoveCostProvider
        );
        return grid;
    }

    internal void Rebuild(
        BattleState state,
        BattleGridService gridService,
        BattleUnitState actor,
        MacroNavigationField macroField,
        ActiveEquipmentBindingIndex bindingIndex = default,
        IBattleEquipmentMovementQuery equipmentMovementQuery = null,
        Func<StringName, Vector2I, Vector2I, int> customMoveCostProvider = null
    )
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ReleaseBakedBuffers();

        if (state == null || gridService == null || actor == null)
        {
            Width = 0;
            Height = 0;
            CellCount = 0;
            return;
        }

        ActorUnitId = actor.unit_id;
        ActorFactionId = actor.faction_id;
        ActorOriginCoord = actor.GetAnchorCoord();
        Vector2I rawFp = actor.GetFootprintSize();
        FootprintSize = new Vector2I(Math.Max(rawFp.X, 1), Math.Max(rawFp.Y, 1));
        Width = Math.Max(state.map_size.X, 0);
        Height = Math.Max(state.map_size.Y, 0);
        CellCount = Width * Height;
        TerrainTopologyRevision = state.TerrainTopologyRevision;
        OccupancyRevision = state.OccupancyRevision;
        CurrentTu = BattleObservationRules.Now(state);
        IgnoreUnitObstacles = BattleEquipmentStealthRules.IgnoreUnitObstacles(actor);
        IsPhaseActive = BattleEquipmentSpatialRules.IsPhaseActive(actor, CurrentTu);
        PhaseWallBudget = IsPhaseActive
            ? Math.Max(BattleEquipmentSpatialRules.WallBudget(actor, CurrentTu), 0)
            : 0;
        _customMoveCostProvider = customMoveCostProvider;

        if (CellCount <= 0)
            return;

        // 1. Collect actor's ignored terrain surcharge IDs once.
        HashSet<StringName> ignoredTerrainSurchargeIds = CollectIgnoredTerrainSurchargeIds(
            state,
            actor,
            bindingIndex,
            equipmentMovementQuery
        );

        BattleMovementTagReadView movementTags = actor.GetMovementTagsReadViewTyped().Tags;
        MovementTraitSignature = MacroNavigationField.ComputeMovementTraitSignature(
            movementTags,
            ignoredTerrainSurchargeIds
        );

        // 2. Obtain L1 static topology (reused across OccupancyRevision bumps!).
        _macroTopology = macroField != null
            ? macroField.GetOrBuildTopology(state, gridService, MovementTraitSignature, FootprintSize)
            : BakeStandaloneTopology(state, gridService, MovementTraitSignature, FootprintSize);

        int fpX = FootprintSize.X;
        int fpY = FootprintSize.Y;

        // 3. Bake separated dual cost tables (unless custom override completely replaces step cost).
        // Even with custom provider, keep DestTerrainCost/OriginStatusAuraDelta allocated cleanly.
        _destTerrainCost = ArrayPool<ushort>.Shared.Rent(CellCount);
        _originStatusAuraDelta = ArrayPool<short>.Shared.Rent(CellCount);

        if (_customMoveCostProvider == null)
        {
            BakeDestTerrainCostTable(
                state,
                actor,
                movementTags.Contains(TagFly),
                ignoredTerrainSurchargeIds
            );
            BakeOriginStatusAuraDeltaTable(
                state,
                actor,
                bindingIndex,
                equipmentMovementQuery
            );
        }
        else
        {
            Array.Fill(_destTerrainCost, (ushort)1, 0, CellCount);
            Array.Clear(_originStatusAuraDelta, 0, CellCount);
        }

        // 4. Bake occupancy anchor bitplanes (CanStandAnchorMask, CanPassAnchorMask, AllyOccupiedAnchorMask).
        BakeOccupancyMasks(state, gridService, actor, fpX, fpY);

        // 5. Optional barrier-crossing masks (only when layered barriers exist on the board).
        if (state.LayeredBarrierFieldCount > 0)
            BakeBarrierCrossMasks(state, gridService, actor, fpX, fpY);

        // 6. Optional phase-walk data (only when IsPhaseActive is true).
        if (IsPhaseActive)
            BakePhaseData(state, gridService, actor);
    }

    internal bool IsInside(Vector2I coord) =>
        (uint)coord.X < (uint)Width && (uint)coord.Y < (uint)Height;

    internal int ToIndex(Vector2I coord) => coord.Y * Width + coord.X;

    internal Vector2I FromIndex(int index) => new(index % Width, index / Width);

    internal bool CanStandAt(Vector2I anchor) =>
        IsInside(anchor) && _canStandAnchorMask.Test(ToIndex(anchor));

    internal bool CanPassAt(Vector2I anchor) =>
        IsInside(anchor) && _canPassAnchorMask.Test(ToIndex(anchor));

    internal bool CanStepBetweenAnchors(Vector2I fromAnchor, Vector2I toAnchor)
    {
        if (!IsInside(fromAnchor) || !IsInside(toAnchor))
            return false;
        Vector2I delta = toAnchor - fromAnchor;
        if (Math.Abs(delta.X) + Math.Abs(delta.Y) != 1)
            return false;

        int fromIdx = ToIndex(fromAnchor);
        int toIdx = ToIndex(toAnchor);
        if (IsPhaseActive)
            return CanPhaseStepInternal(fromIdx, toIdx, PhaseWallBudget, out _);

        if (!_canPassAnchorMask.Test(toIdx))
            return false;
        return CanStepEdge(fromIdx, delta);
    }

    internal bool CanStepEdge(int fromIdx, Vector2I delta)
    {
        if (_macroTopology == null)
            return false;
        if (delta.X == 1) return _macroTopology.StaticStepEastMask.Test(fromIdx);
        if (delta.X == -1) return _macroTopology.StaticStepWestMask.Test(fromIdx);
        if (delta.Y == 1) return _macroTopology.StaticStepSouthMask.Test(fromIdx);
        if (delta.Y == -1) return _macroTopology.StaticStepNorthMask.Test(fromIdx);
        return false;
    }

    internal bool CrossesBarrierOnStep(Vector2I fromAnchor, Vector2I toAnchor)
    {
        if (!_hasBarrierMasks || !IsInside(fromAnchor) || !IsInside(toAnchor))
            return false;
        Vector2I delta = toAnchor - fromAnchor;
        int fromIdx = ToIndex(fromAnchor);
        if (delta.X == 1) return _barrierCrossEastMask.Test(fromIdx);
        if (delta.X == -1) return _barrierCrossWestMask.Test(fromIdx);
        if (delta.Y == 1) return _barrierCrossSouthMask.Test(fromIdx);
        if (delta.Y == -1) return _barrierCrossNorthMask.Test(fromIdx);
        return false;
    }

    internal int GetStepCost(Vector2I fromAnchor, Vector2I toAnchor)
    {
        if (_customMoveCostProvider != null)
        {
            return _customMoveCostProvider.Invoke(ActorUnitId, fromAnchor, toAnchor);
        }
        if (!IsInside(fromAnchor) || !IsInside(toAnchor))
            return 1;
        return GetBakedStepCost(ToIndex(fromAnchor), ToIndex(toAnchor));
    }

    internal int GetBakedStepCost(int fromIdx, int toIdx)
    {
        int sum = _destTerrainCost[toIdx] + _originStatusAuraDelta[fromIdx];
        return sum > 1 ? sum : 1;
    }

    internal int GetDestTerrainCost(Vector2I anchor) =>
        IsInside(anchor) && _destTerrainCost != null ? _destTerrainCost[ToIndex(anchor)] : 1;

    internal int GetOriginStatusAuraDelta(Vector2I anchor) =>
        IsInside(anchor) && _originStatusAuraDelta != null ? _originStatusAuraDelta[ToIndex(anchor)] : 0;

    internal bool CanPlaceWithOverlay(
        Vector2I anchor,
        BattleVirtualBoardOverlay overlay,
        bool allowUnitTransit = false
    )
    {
        if (!IsInside(anchor) || _macroTopology == null)
            return false;
        int idx = ToIndex(anchor);
        if (overlay == null)
            return allowUnitTransit ? _macroTopology.StaticAnchorPassableMask.Test(idx) : _canStandAnchorMask.Test(idx);

        if (!_macroTopology.StaticAnchorPassableMask.Test(idx))
            return false;
        if (allowUnitTransit)
            return true;

        int fpX = FootprintSize.X;
        int fpY = FootprintSize.Y;
        for (int dy = 0; dy < fpY; dy++)
        {
            int rowBase = (anchor.Y + dy) * Width;
            for (int dx = 0; dx < fpX; dx++)
            {
                int cx = anchor.X + dx;
                int cy = anchor.Y + dy;
                StringName baseOcc = _observableCellOccupants[rowBase + cx];
                StringName occ = overlay.GetOccupant(new Vector2I(cx, cy), baseOcc);
                if (occ != EmptyStringName && occ != ActorUnitId)
                    return false;
            }
        }
        return true;
    }

    internal bool CanPlaceWithVirtualOccupancy(
        Vector2I anchor,
        in VirtualOccupancySpec occupancy,
        bool allowUnitTransit = false
    )
    {
        if (!IsInside(anchor) || _macroTopology == null)
            return false;
        int idx = ToIndex(anchor);
        if (!occupancy.HasOverrides)
            return allowUnitTransit ? _macroTopology.StaticAnchorPassableMask.Test(idx) : _canStandAnchorMask.Test(idx);

        if (!_macroTopology.StaticAnchorPassableMask.Test(idx))
            return false;
        if (allowUnitTransit)
            return true;

        int fpX = FootprintSize.X;
        int fpY = FootprintSize.Y;
        for (int dy = 0; dy < fpY; dy++)
        {
            int rowBase = (anchor.Y + dy) * Width;
            for (int dx = 0; dx < fpX; dx++)
            {
                int cx = anchor.X + dx;
                int cy = anchor.Y + dy;
                StringName baseOcc = _observableCellOccupants[rowBase + cx];
                StringName occ = occupancy.ResolveOccupant(new Vector2I(cx, cy), baseOcc);
                if (occ != EmptyStringName && occ != ActorUnitId)
                    return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Fast current-turn bounded Dijkstra using ReusableStampArray + RadixBucketQueue.
    /// Strictly ZERO Delta_crowd. Landing strictly gated by CanStandAnchorMask.
    /// </summary>
    internal bool CollectReachableAnchorCosts(
        Vector2I origin,
        int maxCost,
        Dictionary<Vector2I, int> outCosts,
        out int visitedCount,
        bool includeOrigin = false,
        BattleVirtualBoardOverlay overlay = null
    )
    {
        visitedCount = 0;
        outCosts.Clear();
        if (CellCount <= 0 || !IsInside(origin) || _macroTopology == null)
            return true;

        int costLimit = Math.Max(maxCost, 0);
        if (IsPhaseActive)
        {
            return CollectPhaseReachableAnchorCosts(
                origin,
                costLimit,
                outCosts,
                out visitedCount,
                includeOrigin,
                overlay
            );
        }

        EnsureScratchCapacity(CellCount);
        _searchStamps.NextStamp();
        _radixQueue.Clear();

        int originIdx = ToIndex(origin);
        _searchStamps.Mark(originIdx);
        _scratchCosts[originIdx] = 0;
        _radixQueue.Push(originIdx, 0);

        if (includeOrigin)
            outCosts[origin] = 0;

        int width = Width;
        int height = Height;
        bool hasOverlay = overlay != null;
        bool hasCustomCost = _customMoveCostProvider != null;

        while (_radixQueue.TryPop(out int curIdx, out int curCost))
        {
            if (curCost != _scratchCosts[curIdx])
                continue;
            visitedCount++;

            int curX = curIdx % width;
            int curY = curIdx / width;

            // Expand 4 orthogonal neighbors (Left, Right, Up, Down)
            for (int dir = 0; dir < 4; dir++)
            {
                int nextX = curX;
                int nextY = curY;
                bool edgeOk;
                switch (dir)
                {
                    case 0:
                        if (curX <= 0) continue;
                        nextX = curX - 1;
                        edgeOk = _macroTopology.StaticStepWestMask.Test(curIdx);
                        break;
                    case 1:
                        if (curX + 1 >= width) continue;
                        nextX = curX + 1;
                        edgeOk = _macroTopology.StaticStepEastMask.Test(curIdx);
                        break;
                    case 2:
                        if (curY <= 0) continue;
                        nextY = curY - 1;
                        edgeOk = _macroTopology.StaticStepNorthMask.Test(curIdx);
                        break;
                    default:
                        if (curY + 1 >= height) continue;
                        nextY = curY + 1;
                        edgeOk = _macroTopology.StaticStepSouthMask.Test(curIdx);
                        break;
                }
                if (!edgeOk)
                    continue;

                int nextIdx = nextY * width + nextX;
                Vector2I nextCoord = new(nextX, nextY);
                if (hasOverlay)
                {
                    if (!CanPlaceWithOverlay(nextCoord, overlay, allowUnitTransit: IgnoreUnitObstacles))
                        continue;
                }
                else
                {
                    if (!_canPassAnchorMask.Test(nextIdx))
                        continue;
                }

                int stepCost = hasCustomCost
                    ? _customMoveCostProvider.Invoke(ActorUnitId, new Vector2I(curX, curY), nextCoord)
                    : GetBakedStepCost(curIdx, nextIdx);
                if (stepCost <= 0)
                    return false;

                int nextCost = curCost + stepCost;
                if (nextCost > costLimit)
                    continue;
                if (_searchStamps.IsMarked(nextIdx) && nextCost >= _scratchCosts[nextIdx])
                    continue;

                _searchStamps.Mark(nextIdx);
                _scratchCosts[nextIdx] = nextCost;
                _radixQueue.Push(nextIdx, nextCost);

                // Current-turn landing strictly gated by CanStandAnchorMask (or overlay stand check)
                bool canStand = hasOverlay
                    ? CanPlaceWithOverlay(nextCoord, overlay, allowUnitTransit: false)
                    : _canStandAnchorMask.Test(nextIdx);
                if (canStand && nextIdx != originIdx)
                    outCosts[nextCoord] = nextCost;
            }
        }

        return true;
    }

    /// <summary>
    /// Exact shortest path with canonical (Cost, Steps, Y, X) optimality.
    /// Uses MacroDistanceField admissible heuristic when available (and canonical costs, no overlay).
    /// </summary>
    internal ShortestPathResult FindShortestPath(
        Vector2I origin,
        Vector2I destination,
        int maxNodes = 0,
        BattleVirtualBoardOverlay overlay = null,
        MacroNavigationField.MacroDistanceField macroHeuristic = null
    )
    {
        if (CellCount <= 0 || _macroTopology == null || !IsInside(origin) || !IsInside(destination))
            return new ShortestPathResult(false, "unreachable", new List<Vector2I>(), 0, 0);

        if (!CanPlaceWithOverlay(destination, overlay, allowUnitTransit: false))
            return new ShortestPathResult(false, "destination_blocked", new List<Vector2I>(), 0, 0);

        if (origin == destination)
            return new ShortestPathResult(true, EmptyStringName, new List<Vector2I> { origin }, 0, 1);

        if (IsPhaseActive)
            return FindPhaseShortestPath(origin, destination, UnreachableCost, maxNodes, overlay);

        EnsureScratchCapacity(CellCount);
        _searchStamps.NextStamp();

        int originIdx = ToIndex(origin);
        int destIdx = ToIndex(destination);
        _searchStamps.Mark(originIdx);
        _scratchCosts[originIdx] = 0;
        _scratchSteps[originIdx] = 0;
        _scratchParents[originIdx] = -1;

        bool useHeuristic = macroHeuristic != null && _customMoveCostProvider == null && overlay == null;
        int startH = useHeuristic ? macroHeuristic.GetAdmissibleHeuristic(originIdx) : 0;
        if (useHeuristic && startH >= UnreachableCost)
            return new ShortestPathResult(false, "unreachable", new List<Vector2I>(), 0, 1);

        var frontier = new PriorityQueue<(int Idx, int Cost, int Steps), (int F, int Steps, int Y, int X)>();
        frontier.Enqueue((originIdx, 0, 0), (startH, 0, origin.Y, origin.X));

        int width = Width;
        int height = Height;
        bool hasOverlay = overlay != null;
        bool hasCustomCost = _customMoveCostProvider != null;
        int visitedCount = 0;

        while (frontier.TryDequeue(out var item, out _))
        {
            int curIdx = item.Idx;
            if (
                !_searchStamps.IsMarked(curIdx)
                || item.Cost != _scratchCosts[curIdx]
                || item.Steps != _scratchSteps[curIdx]
            )
            {
                continue;
            }

            visitedCount++;
            if (maxNodes > 0 && visitedCount > maxNodes)
                return new ShortestPathResult(false, "budget_exhausted", new List<Vector2I>(), 0, visitedCount);

            if (curIdx == destIdx)
            {
                List<Vector2I> path = ReconstructPathFromScratch(originIdx, destIdx);
                return new ShortestPathResult(true, EmptyStringName, path, item.Cost, visitedCount);
            }

            int curX = curIdx % width;
            int curY = curIdx / width;

            for (int dir = 0; dir < 4; dir++)
            {
                int nextX = curX;
                int nextY = curY;
                bool edgeOk;
                switch (dir)
                {
                    case 0:
                        if (curX <= 0) continue;
                        nextX = curX - 1;
                        edgeOk = _macroTopology.StaticStepWestMask.Test(curIdx);
                        break;
                    case 1:
                        if (curX + 1 >= width) continue;
                        nextX = curX + 1;
                        edgeOk = _macroTopology.StaticStepEastMask.Test(curIdx);
                        break;
                    case 2:
                        if (curY <= 0) continue;
                        nextY = curY - 1;
                        edgeOk = _macroTopology.StaticStepNorthMask.Test(curIdx);
                        break;
                    default:
                        if (curY + 1 >= height) continue;
                        nextY = curY + 1;
                        edgeOk = _macroTopology.StaticStepSouthMask.Test(curIdx);
                        break;
                }
                if (!edgeOk)
                    continue;

                int nextIdx = nextY * width + nextX;
                Vector2I nextCoord = new(nextX, nextY);
                if (hasOverlay)
                {
                    if (!CanPlaceWithOverlay(nextCoord, overlay, allowUnitTransit: IgnoreUnitObstacles))
                        continue;
                }
                else
                {
                    if (!_canPassAnchorMask.Test(nextIdx))
                        continue;
                }

                int stepCost = hasCustomCost
                    ? _customMoveCostProvider.Invoke(ActorUnitId, new Vector2I(curX, curY), nextCoord)
                    : GetBakedStepCost(curIdx, nextIdx);
                if (stepCost <= 0)
                    return new ShortestPathResult(false, "invalid_move_cost", new List<Vector2I>(), 0, visitedCount);

                int nextCost = item.Cost + stepCost;
                int nextSteps = item.Steps + 1;
                if (_searchStamps.IsMarked(nextIdx))
                {
                    int existingCost = _scratchCosts[nextIdx];
                    if (
                        nextCost > existingCost
                        || (nextCost == existingCost && nextSteps >= _scratchSteps[nextIdx])
                    )
                    {
                        continue;
                    }
                }

                int h = 0;
                if (useHeuristic)
                {
                    h = macroHeuristic.GetAdmissibleHeuristic(nextIdx);
                    if (h >= UnreachableCost)
                        continue;
                }

                _searchStamps.Mark(nextIdx);
                _scratchCosts[nextIdx] = nextCost;
                _scratchSteps[nextIdx] = nextSteps;
                _scratchParents[nextIdx] = curIdx;
                frontier.Enqueue((nextIdx, nextCost, nextSteps), (nextCost + h, nextSteps, nextY, nextX));
            }
        }

        return new ShortestPathResult(false, "unreachable", new List<Vector2I>(), 0, visitedCount);
    }

    /// <summary>
    /// Fast cross-turn bounded A* using MacroDistanceField admissible heuristic h(c) = D_macro(c).
    /// Applies finite ally crowd penalty ONLY on distant ally-occupied cells (g > currentTurnBudget)
    /// during multi-turn planning while strictly gating current-turn landings by CanStandAnchorMask.
    /// </summary>
    internal CrossTurnApproachSearchResult FindCrossTurnApproachTargets(
        Vector2I origin,
        IReadOnlyCollection<Vector2I> goalAnchors,
        int currentTurnMoveBudget,
        MacroNavigationField.MacroDistanceField macroHeuristic = null,
        int maxNodes = DefaultCrossTurnMaxNodes,
        int allyCrowdPenalty = DefaultCrossTurnAllyCrowdPenalty,
        bool includeOrigin = false
    )
    {
        var result = new CrossTurnApproachSearchResult();
        if (
            CellCount <= 0
            || _macroTopology == null
            || !IsInside(origin)
            || goalAnchors == null
            || goalAnchors.Count == 0
        )
        {
            return result;
        }

        EnsureScratchCapacity(CellCount);
        _searchStamps.NextStamp();

        using DynamicBitPlane goalMask = DynamicBitPlane.Rent(CellCount);
        int validGoalCount = 0;
        foreach (Vector2I g in goalAnchors)
        {
            if (IsInside(g))
            {
                int gIdx = ToIndex(g);
                if (!goalMask.Test(gIdx))
                {
                    goalMask.Set(gIdx);
                    validGoalCount++;
                }
            }
        }
        if (validGoalCount == 0)
            return result;

        int originIdx = ToIndex(origin);
        int turnBudget = Math.Max(currentTurnMoveBudget, 0);
        int crowdDelta = Math.Max(allyCrowdPenalty, 0);
        bool useMacro = macroHeuristic != null && _customMoveCostProvider == null;
        bool hasCustomCost = _customMoveCostProvider != null;

        _searchStamps.Mark(originIdx);
        _scratchCosts[originIdx] = 0;
        _scratchSteps[originIdx] = 1;
        _scratchParents[originIdx] = -1;
        _scratchLanding[originIdx] = originIdx;
        _scratchLandingSpent[originIdx] = 0;

        int startH = useMacro ? macroHeuristic.GetAdmissibleHeuristic(originIdx) : 0;
        if (useMacro && startH >= UnreachableCost)
            return result;

        // Prefer the node closer to a goal when estimated total costs tie.
        var frontier = new PriorityQueue<(int Idx, int G), (int F, int H, int Idx)>();
        frontier.Enqueue((originIdx, 0), (startH, startH, originIdx));

        int width = Width;
        int height = Height;
        int nodeLimit = maxNodes > 0 ? maxNodes : DefaultCrossTurnMaxNodes;

        while (frontier.TryDequeue(out var node, out _))
        {
            int curIdx = node.Idx;
            if (!_searchStamps.IsMarked(curIdx) || node.G != _scratchCosts[curIdx])
                continue;

            if (result.VisitedCount >= nodeLimit)
            {
                result.BudgetExhausted = true;
                break;
            }
            result.VisitedCount++;

            if (goalMask.Test(curIdx))
            {
                goalMask.ClearBit(curIdx);
                result.ReachedGoalCount++;
                int landingIdx = _scratchLanding[curIdx];
                if (includeOrigin || landingIdx != originIdx)
                {
                    result.Candidates.Add(
                        new CrossTurnApproachCandidate(
                            FromIndex(curIdx),
                            FromIndex(landingIdx),
                            node.G,
                            _scratchSteps[curIdx],
                            _scratchLandingSpent[curIdx]
                        )
                    );
                }
                else
                {
                    result.SkippedOriginCount++;
                }
                if (result.ReachedGoalCount >= validGoalCount)
                    break;
            }

            int curX = curIdx % width;
            int curY = curIdx / width;
            int curSteps = _scratchSteps[curIdx];
            int curLanding = _scratchLanding[curIdx];
            int curLandingSpent = _scratchLandingSpent[curIdx];

            for (int dir = 0; dir < 4; dir++)
            {
                int nextX = curX;
                int nextY = curY;
                bool edgeOk;
                switch (dir)
                {
                    case 0:
                        if (curX <= 0) continue;
                        nextX = curX - 1;
                        edgeOk = _macroTopology.StaticStepWestMask.Test(curIdx);
                        break;
                    case 1:
                        if (curX + 1 >= width) continue;
                        nextX = curX + 1;
                        edgeOk = _macroTopology.StaticStepEastMask.Test(curIdx);
                        break;
                    case 2:
                        if (curY <= 0) continue;
                        nextY = curY - 1;
                        edgeOk = _macroTopology.StaticStepNorthMask.Test(curIdx);
                        break;
                    default:
                        if (curY + 1 >= height) continue;
                        nextY = curY + 1;
                        edgeOk = _macroTopology.StaticStepSouthMask.Test(curIdx);
                        break;
                }
                if (!edgeOk)
                    continue;

                int nextIdx = nextY * width + nextX;
                int extraCrowdCost = 0;
                bool normallyPassable = _canPassAnchorMask.Test(nextIdx);
                if (!normallyPassable)
                {
                    // Distant ally crowd relaxation ONLY beyond current-turn movement budget!
                    if (
                        crowdDelta > 0
                        && node.G >= turnBudget
                        && _allyOccupiedAnchorMask.Test(nextIdx)
                        && _macroTopology.StaticAnchorPassableMask.Test(nextIdx)
                    )
                    {
                        extraCrowdCost = crowdDelta;
                    }
                    else
                    {
                        continue;
                    }
                }

                int stepCost = hasCustomCost
                    ? _customMoveCostProvider.Invoke(ActorUnitId, new Vector2I(curX, curY), new Vector2I(nextX, nextY))
                    : GetBakedStepCost(curIdx, nextIdx);
                if (stepCost <= 0)
                    continue;

                int nextG = node.G + stepCost + extraCrowdCost;
                if (_searchStamps.IsMarked(nextIdx) && nextG >= _scratchCosts[nextIdx])
                    continue;

                int h = 0;
                if (useMacro)
                {
                    h = macroHeuristic.GetAdmissibleHeuristic(nextIdx);
                    if (h >= UnreachableCost)
                        continue;
                }

                int nextLanding = curLanding;
                int nextLandingSpent = curLandingSpent;
                // Current-turn truncated landing strictly gated by CanStandAnchorMask & zero crowd!
                if (extraCrowdCost == 0 && nextG <= turnBudget && _canStandAnchorMask.Test(nextIdx))
                {
                    nextLanding = nextIdx;
                    nextLandingSpent = nextG;
                }

                _searchStamps.Mark(nextIdx);
                _scratchCosts[nextIdx] = nextG;
                _scratchSteps[nextIdx] = curSteps + 1;
                _scratchParents[nextIdx] = curIdx;
                _scratchLanding[nextIdx] = nextLanding;
                _scratchLandingSpent[nextIdx] = nextLandingSpent;
                result.RelaxCount++;
                frontier.Enqueue((nextIdx, nextG), (nextG + h, h, nextIdx));
            }
        }

        return result;
    }

    /// <summary>
    /// Fast screening shortest-path cost with virtual occupancy overrides (zero BattleState mutation).
    /// </summary>
    internal int ResolveScreeningPathCost(
        Vector2I origin,
        IReadOnlyList<Vector2I> destinations,
        int maxCost,
        in VirtualOccupancySpec virtualOccupancy
    )
    {
        if (
            CellCount <= 0
            || _macroTopology == null
            || !IsInside(origin)
            || destinations == null
            || destinations.Count == 0
        )
        {
            return int.MaxValue;
        }

        int costLimit = Math.Max(maxCost, 0);
        int originIdx = ToIndex(origin);

        using DynamicBitPlane goalMask = DynamicBitPlane.Rent(CellCount);
        int minGoalX = int.MaxValue;
        int maxGoalX = int.MinValue;
        int minGoalY = int.MaxValue;
        int maxGoalY = int.MinValue;
        for (int i = 0; i < destinations.Count; i++)
        {
            Vector2I d = destinations[i];
            if (!IsInside(d))
                continue;
            int dIdx = ToIndex(d);
            if (dIdx == originIdx)
                return 0;
            goalMask.Set(dIdx);
            if (d.X < minGoalX) minGoalX = d.X;
            if (d.X > maxGoalX) maxGoalX = d.X;
            if (d.Y < minGoalY) minGoalY = d.Y;
            if (d.Y > maxGoalY) maxGoalY = d.Y;
        }
        if (minGoalX == int.MaxValue)
            return int.MaxValue;

        if (IsPhaseActive)
            return ResolvePhaseScreeningPathCost(origin, goalMask, costLimit);

        EnsureScratchCapacity(CellCount);
        _searchStamps.NextStamp();
        _searchStamps.Mark(originIdx);
        _scratchCosts[originIdx] = 0;

        int startH = ManhattanToBox(origin.X, origin.Y, minGoalX, maxGoalX, minGoalY, maxGoalY);
        var frontier = new PriorityQueue<(int Idx, int G), int>();
        frontier.Enqueue((originIdx, 0), startH);

        int width = Width;
        int height = Height;
        bool hasOverrides = virtualOccupancy.HasOverrides;
        bool hasCustomCost = _customMoveCostProvider != null;

        while (frontier.TryDequeue(out var node, out int f))
        {
            if (f > costLimit)
                break;
            int curIdx = node.Idx;
            if (!_searchStamps.IsMarked(curIdx) || node.G != _scratchCosts[curIdx])
                continue;
            if (goalMask.Test(curIdx))
                return node.G;

            int curX = curIdx % width;
            int curY = curIdx / width;

            for (int dir = 0; dir < 4; dir++)
            {
                int nextX = curX;
                int nextY = curY;
                bool edgeOk;
                switch (dir)
                {
                    case 0:
                        if (curX <= 0) continue;
                        nextX = curX - 1;
                        edgeOk = _macroTopology.StaticStepWestMask.Test(curIdx);
                        break;
                    case 1:
                        if (curX + 1 >= width) continue;
                        nextX = curX + 1;
                        edgeOk = _macroTopology.StaticStepEastMask.Test(curIdx);
                        break;
                    case 2:
                        if (curY <= 0) continue;
                        nextY = curY - 1;
                        edgeOk = _macroTopology.StaticStepNorthMask.Test(curIdx);
                        break;
                    default:
                        if (curY + 1 >= height) continue;
                        nextY = curY + 1;
                        edgeOk = _macroTopology.StaticStepSouthMask.Test(curIdx);
                        break;
                }
                if (!edgeOk)
                    continue;

                int nextIdx = nextY * width + nextX;
                Vector2I nextCoord = new(nextX, nextY);
                if (hasOverrides)
                {
                    if (!CanPlaceWithVirtualOccupancy(nextCoord, in virtualOccupancy, allowUnitTransit: IgnoreUnitObstacles))
                        continue;
                }
                else
                {
                    if (!_canPassAnchorMask.Test(nextIdx))
                        continue;
                }

                int stepCost = hasCustomCost
                    ? _customMoveCostProvider.Invoke(ActorUnitId, new Vector2I(curX, curY), nextCoord)
                    : GetBakedStepCost(curIdx, nextIdx);
                int nextG = node.G + Math.Max(stepCost, 1);
                if (nextG > costLimit)
                    continue;
                if (_searchStamps.IsMarked(nextIdx) && nextG >= _scratchCosts[nextIdx])
                    continue;

                int h = ManhattanToBox(nextX, nextY, minGoalX, maxGoalX, minGoalY, maxGoalY);
                if (nextG + h > costLimit)
                    continue;

                _searchStamps.Mark(nextIdx);
                _scratchCosts[nextIdx] = nextG;
                frontier.Enqueue((nextIdx, nextG), nextG + h);
            }
        }

        return int.MaxValue;
    }

    /// <summary>
    /// Bounded A* local-window approach cost query used by TerrainFields counterfactual scoring.
    /// Abolishes full-map int.MaxValue/4 double Dijkstra while preserving exact detour cost deltas.
    /// </summary>
    internal LocalApproachResult ComputeBoundedApproachCost(
        Vector2I origin,
        IReadOnlyCollection<Vector2I> goals,
        IReadOnlyDictionary<int, int> destTerrainCostOverrides = null,
        HashSet<int> markedAnchorIndices = null,
        int maxNodes = DefaultCrossTurnMaxNodes,
        bool restrictToLocalWindow = false,
        int windowMinX = 0,
        int windowMaxX = int.MaxValue,
        int windowMinY = 0,
        int windowMaxY = int.MaxValue,
        List<int> outPathAnchorIndices = null
    )
    {
        outPathAnchorIndices?.Clear();
        if (
            CellCount <= 0
            || _macroTopology == null
            || !IsInside(origin)
            || goals == null
            || goals.Count == 0
        )
        {
            return new LocalApproachResult(int.MaxValue, false, 0);
        }

        if (IsPhaseActive && _hasPhaseData)
        {
            return ComputePhaseBoundedApproachCost(
                origin,
                goals,
                destTerrainCostOverrides,
                markedAnchorIndices,
                maxNodes,
                restrictToLocalWindow,
                windowMinX,
                windowMaxX,
                windowMinY,
                windowMaxY,
                outPathAnchorIndices
            );
        }

        int originIdx = ToIndex(origin);
        using DynamicBitPlane goalMask = DynamicBitPlane.Rent(CellCount);
        int minGoalX = int.MaxValue;
        int maxGoalX = int.MinValue;
        int minGoalY = int.MaxValue;
        int maxGoalY = int.MinValue;
        foreach (Vector2I g in goals)
        {
            if (!IsInside(g))
                continue;
            int gIdx = ToIndex(g);
            if (gIdx == originIdx)
            {
                outPathAnchorIndices?.Add(originIdx);
                bool touchedOrigin = markedAnchorIndices != null && markedAnchorIndices.Contains(originIdx);
                return new LocalApproachResult(0, touchedOrigin, 1);
            }
            goalMask.Set(gIdx);
            if (g.X < minGoalX) minGoalX = g.X;
            if (g.X > maxGoalX) maxGoalX = g.X;
            if (g.Y < minGoalY) minGoalY = g.Y;
            if (g.Y > maxGoalY) maxGoalY = g.Y;
        }
        if (minGoalX == int.MaxValue)
            return new LocalApproachResult(int.MaxValue, false, 0);

        EnsureScratchCapacity(CellCount);
        _searchStamps.NextStamp();
        _searchStamps.Mark(originIdx);
        _scratchCosts[originIdx] = 0;
        _scratchParents[originIdx] = -1;

        int startH = ManhattanToBox(origin.X, origin.Y, minGoalX, maxGoalX, minGoalY, maxGoalY);
        var frontier = new PriorityQueue<(int Idx, int G), (int F, int G)>();
        frontier.Enqueue((originIdx, 0), (startH, 0));

        int width = Width;
        int height = Height;
        int visited = 0;
        int nodeLimit = maxNodes > 0 ? maxNodes : DefaultCrossTurnMaxNodes;
        bool hasOverrides = destTerrainCostOverrides != null && destTerrainCostOverrides.Count > 0;

        while (frontier.TryDequeue(out var node, out _))
        {
            int curIdx = node.Idx;
            if (!_searchStamps.IsMarked(curIdx) || node.G != _scratchCosts[curIdx])
                continue;

            visited++;
            if (visited > nodeLimit)
                break;

            if (goalMask.Test(curIdx))
            {
                bool touched = false;
                if (outPathAnchorIndices != null || (markedAnchorIndices != null && markedAnchorIndices.Count > 0))
                {
                    int cursor = curIdx;
                    while (cursor != -1)
                    {
                        outPathAnchorIndices?.Add(cursor);
                        if (markedAnchorIndices != null && markedAnchorIndices.Contains(cursor))
                        {
                            touched = true;
                            if (outPathAnchorIndices == null)
                                break;
                        }
                        cursor = _scratchParents[cursor];
                    }
                }
                return new LocalApproachResult(node.G, touched, visited);
            }

            int curX = curIdx % width;
            int curY = curIdx / width;

            for (int dir = 0; dir < 4; dir++)
            {
                int nextX = curX;
                int nextY = curY;
                bool edgeOk;
                switch (dir)
                {
                    case 0:
                        if (curX <= 0) continue;
                        nextX = curX - 1;
                        edgeOk = _macroTopology.StaticStepWestMask.Test(curIdx);
                        break;
                    case 1:
                        if (curX + 1 >= width) continue;
                        nextX = curX + 1;
                        edgeOk = _macroTopology.StaticStepEastMask.Test(curIdx);
                        break;
                    case 2:
                        if (curY <= 0) continue;
                        nextY = curY - 1;
                        edgeOk = _macroTopology.StaticStepNorthMask.Test(curIdx);
                        break;
                    default:
                        if (curY + 1 >= height) continue;
                        nextY = curY + 1;
                        edgeOk = _macroTopology.StaticStepSouthMask.Test(curIdx);
                        break;
                }
                if (!edgeOk)
                    continue;
                if (
                    restrictToLocalWindow
                    && (
                        nextX < windowMinX
                        || nextX > windowMaxX
                        || nextY < windowMinY
                        || nextY > windowMaxY
                    )
                )
                {
                    continue;
                }

                int nextIdx = nextY * width + nextX;
                if (!_canPassAnchorMask.Test(nextIdx))
                    continue;

                int destCost =
                    hasOverrides && destTerrainCostOverrides.TryGetValue(nextIdx, out int overridden)
                        ? overridden
                        : _destTerrainCost[nextIdx];
                int stepCost = Math.Max(1, destCost + _originStatusAuraDelta[curIdx]);
                int nextG = node.G + stepCost;
                if (_searchStamps.IsMarked(nextIdx) && nextG >= _scratchCosts[nextIdx])
                    continue;

                int h = ManhattanToBox(nextX, nextY, minGoalX, maxGoalX, minGoalY, maxGoalY);
                _searchStamps.Mark(nextIdx);
                _scratchCosts[nextIdx] = nextG;
                _scratchParents[nextIdx] = curIdx;
                frontier.Enqueue((nextIdx, nextG), (nextG + h, nextG));
            }
        }

        return new LocalApproachResult(int.MaxValue, false, visited);
    }

    private LocalApproachResult ComputePhaseBoundedApproachCost(
        Vector2I origin,
        IReadOnlyCollection<Vector2I> goals,
        IReadOnlyDictionary<int, int> destTerrainCostOverrides,
        HashSet<int> markedAnchorIndices,
        int maxNodes,
        bool restrictToLocalWindow,
        int windowMinX,
        int windowMaxX,
        int windowMinY,
        int windowMaxY,
        List<int> outPathAnchorIndices
    )
    {
        int originIdx = ToIndex(origin);
        using DynamicBitPlane goalMask = DynamicBitPlane.Rent(CellCount);
        int minGoalX = int.MaxValue;
        int maxGoalX = int.MinValue;
        int minGoalY = int.MaxValue;
        int maxGoalY = int.MinValue;
        foreach (Vector2I g in goals)
        {
            if (!IsInside(g))
                continue;
            int gIdx = ToIndex(g);
            if (gIdx == originIdx)
            {
                if (!_canStandAnchorMask.Test(originIdx))
                    continue;
                outPathAnchorIndices?.Add(originIdx);
                bool touchedOrigin =
                    markedAnchorIndices != null && markedAnchorIndices.Contains(originIdx);
                return new LocalApproachResult(0, touchedOrigin, 1);
            }
            // Match BattleGridService.ResolvePhaseMovePath: goal endpoint must be standable.
            if (!_canStandAnchorMask.Test(gIdx))
                continue;
            goalMask.Set(gIdx);
            if (g.X < minGoalX) minGoalX = g.X;
            if (g.X > maxGoalX) maxGoalX = g.X;
            if (g.Y < minGoalY) minGoalY = g.Y;
            if (g.Y > maxGoalY) maxGoalY = g.Y;
        }
        if (minGoalX == int.MaxValue)
            return new LocalApproachResult(int.MaxValue, false, 0);

        int maxWalls = Math.Max(PhaseWallBudget, 0);
        int stride = maxWalls + 1;
        int stateCount = CellCount * stride;
        int[] bestCosts = ArrayPool<int>.Shared.Rent(stateCount);
        int[] parents = ArrayPool<int>.Shared.Rent(stateCount);
        Array.Fill(bestCosts, UnreachableCost, 0, stateCount);
        Array.Fill(parents, -1, 0, stateCount);

        try
        {
            int startState = originIdx * stride + maxWalls;
            bestCosts[startState] = 0;

            int startH = ManhattanToBox(origin.X, origin.Y, minGoalX, maxGoalX, minGoalY, maxGoalY);
            var frontier = new PriorityQueue<(int CellIdx, int Walls, int G), (int F, int G, int NegWalls)>();
            frontier.Enqueue((originIdx, maxWalls, 0), (startH, 0, -maxWalls));

            int width = Width;
            int height = Height;
            int visited = 0;
            int baseLimit = maxNodes > 0 ? maxNodes : DefaultCrossTurnMaxNodes;
            int nodeLimit = Math.Min(stateCount, Math.Max(baseLimit, baseLimit * Math.Min(stride, 4)));
            bool hasOverrides =
                destTerrainCostOverrides != null && destTerrainCostOverrides.Count > 0;

            while (frontier.TryDequeue(out var node, out _))
            {
                int curIdx = node.CellIdx;
                int curWalls = node.Walls;
                int stateIdx = curIdx * stride + curWalls;
                if (node.G != bestCosts[stateIdx])
                    continue;

                visited++;
                if (visited > nodeLimit)
                    break;

                if (goalMask.Test(curIdx))
                {
                    bool touched = false;
                    if (
                        outPathAnchorIndices != null
                        || (markedAnchorIndices != null && markedAnchorIndices.Count > 0)
                    )
                    {
                        int cursor = stateIdx;
                        while (cursor != -1)
                        {
                            int cellIdx = cursor / stride;
                            outPathAnchorIndices?.Add(cellIdx);
                            if (markedAnchorIndices != null && markedAnchorIndices.Contains(cellIdx))
                            {
                                touched = true;
                                if (outPathAnchorIndices == null)
                                    break;
                            }
                            cursor = parents[cursor];
                        }
                    }
                    return new LocalApproachResult(node.G, touched, visited);
                }

                int curX = curIdx % width;
                int curY = curIdx / width;

                for (int dir = 0; dir < 4; dir++)
                {
                    int nextX = curX + (dir == 0 ? -1 : dir == 1 ? 1 : 0);
                    int nextY = curY + (dir == 2 ? -1 : dir == 3 ? 1 : 0);
                    if ((uint)nextX >= (uint)width || (uint)nextY >= (uint)height)
                        continue;
                    if (
                        restrictToLocalWindow
                        && (
                            nextX < windowMinX
                            || nextX > windowMaxX
                            || nextY < windowMinY
                            || nextY > windowMaxY
                        )
                    )
                    {
                        continue;
                    }

                    int nextIdx = nextY * width + nextX;
                    if (!CanPhaseStepInternal(curIdx, nextIdx, curWalls, out int wallsUsed))
                        continue;

                    int destCost =
                        hasOverrides
                        && destTerrainCostOverrides.TryGetValue(nextIdx, out int overridden)
                            ? overridden
                            : _destTerrainCost[nextIdx];
                    int stepCost = Math.Max(1, destCost + _originStatusAuraDelta[curIdx]);
                    int nextG = node.G + stepCost;
                    int nextWalls = curWalls - wallsUsed;
                    int nextState = nextIdx * stride + nextWalls;
                    if (nextG >= bestCosts[nextState])
                        continue;

                    int h = ManhattanToBox(nextX, nextY, minGoalX, maxGoalX, minGoalY, maxGoalY);
                    bestCosts[nextState] = nextG;
                    parents[nextState] = stateIdx;
                    frontier.Enqueue((nextIdx, nextWalls, nextG), (nextG + h, nextG, -nextWalls));
                }
            }

            return new LocalApproachResult(int.MaxValue, false, visited);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(bestCosts, clearArray: false);
            ArrayPool<int>.Shared.Return(parents, clearArray: false);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ReleaseBakedBuffers();
        _searchStamps.Dispose();
        _radixQueue.Dispose();
        ReturnArray(ref _scratchCosts);
        ReturnArray(ref _scratchParents);
        ReturnArray(ref _scratchSteps);
        ReturnArray(ref _scratchLanding);
        ReturnArray(ref _scratchLandingSpent);
        _scratchCapacity = 0;
    }

    private void ReleaseBakedBuffers()
    {
        ReturnArray(ref _destTerrainCost);
        ReturnArray(ref _originStatusAuraDelta);
        _canStandAnchorMask.Dispose();
        _canStandAnchorMask = default;
        _canPassAnchorMask.Dispose();
        _canPassAnchorMask = default;
        _allyOccupiedAnchorMask.Dispose();
        _allyOccupiedAnchorMask = default;
        if (_hasBarrierMasks)
        {
            _barrierCrossEastMask.Dispose();
            _barrierCrossWestMask.Dispose();
            _barrierCrossSouthMask.Dispose();
            _barrierCrossNorthMask.Dispose();
            _barrierCrossEastMask = default;
            _barrierCrossWestMask = default;
            _barrierCrossSouthMask = default;
            _barrierCrossNorthMask = default;
            _hasBarrierMasks = false;
        }
        if (_hasPhaseData)
        {
            _explicitPhaseEastMask.Dispose();
            _explicitPhaseSouthMask.Dispose();
            _cellCrossEastMask.Dispose();
            _cellCrossSouthMask.Dispose();
            _cellOccOkEastMask.Dispose();
            _cellOccOkSouthMask.Dispose();
            _cellEnterableMask.Dispose();
            ReturnArray(ref _cellHeights);
            _hasPhaseData = false;
        }
        if (_observableCellOccupants != null)
        {
            ArrayPool<StringName>.Shared.Return(_observableCellOccupants, clearArray: true);
            _observableCellOccupants = null;
        }
        _macroTopology = null;
        if (_ownedStandaloneMacroField != null)
        {
            _ownedStandaloneMacroField.Dispose();
            _ownedStandaloneMacroField = null;
        }
        _customMoveCostProvider = null;
    }

    private void BakeDestTerrainCostTable(
        BattleState state,
        BattleUnitState actor,
        bool actorHasFly,
        HashSet<StringName> ignoredTerrainSurchargeIds
    )
    {
        ushort[] staticBase = _macroTopology.StaticBaseTerrainCost;
        int cellCount = CellCount;

        // Fast check: scan cells for timed_terrain_effects.
        bool hasAnyTimedDelta = false;
        using var arena = new TransientEvalArena();
        ushort[] cellTimedDelta = null;

        foreach (BattleState.BattleCellEntry entry in state.EnumerateCellEntriesReadOnly())
        {
            BattleCellState cell = entry.Cell;
            if (cell?.timed_terrain_effects == null || cell.timed_terrain_effects.Count == 0)
                continue;
            Vector2I coord = entry.Coord;
            if ((uint)coord.X >= (uint)Width || (uint)coord.Y >= (uint)Height)
                continue;

            int maxDelta = 0;
            for (int i = 0; i < cell.timed_terrain_effects.Count; i++)
            {
                BattleTerrainEffectState effect = cell.timed_terrain_effects[i];
                if (effect == null)
                    continue;
                if (
                    effect.remaining_tu <= 0
                    && CombatEffectContentRules.ToLifetimePolicy(effect.lifetime_policy)
                        != CombatEffectLifetimePolicy.Battle
                )
                {
                    continue;
                }
                int delta = effect.move_cost_delta;
                if (delta <= 0 || delta <= maxDelta)
                    continue;
                if (IsIgnoredTerrainMoveCostEffect(effect, ignoredTerrainSurchargeIds))
                    continue;
                if (!effect.IsActiveAt(CurrentTu))
                    continue;
                if (effect.terrain_requires_ground_contact && actorHasFly)
                    continue;

                BattleUnitState sourceUnit = null;
                if (effect.source_unit_id != EmptyStringName)
                    state.TryResolveUnitReadOnly(effect.source_unit_id, out sourceUnit);
                if (
                    !BattleTargetTeamRules.IsUnitValidForFilter(
                        sourceUnit,
                        actor,
                        effect.target_team_filter
                    )
                )
                {
                    continue;
                }
                if (IsBlockedByNonstackingStatus(actor, effect))
                    continue;

                maxDelta = delta;
            }

            if (maxDelta > 0)
            {
                if (!hasAnyTimedDelta)
                {
                    cellTimedDelta = arena.RentUShortArray(cellCount, clear: true);
                    hasAnyTimedDelta = true;
                }
                cellTimedDelta[coord.Y * Width + coord.X] = (ushort)Math.Min(maxDelta, ushort.MaxValue);
            }
        }

        if (!hasAnyTimedDelta)
        {
            Array.Copy(staticBase, 0, _destTerrainCost, 0, cellCount);
            return;
        }

        // CRITICAL RULE PARITY:
        // Run 2D separable sliding-window MAX SEPARATELY on TimedTerrainDelta,
        // THEN sum with already-windowed StaticBaseTerrainCost (NEVER sum before windowing!).
        ushort[] windowedTimed = arena.RentUShortArray(cellCount, clear: false);
        MacroNavigationField.ComputeSlidingWindowMax2D(
            cellTimedDelta,
            windowedTimed,
            Width,
            Height,
            FootprintSize.X,
            FootprintSize.Y,
            minFloor: 0,
            arena
        );

        for (int i = 0; i < cellCount; i++)
        {
            int sum = staticBase[i] + windowedTimed[i];
            _destTerrainCost[i] = (ushort)(sum > ushort.MaxValue ? ushort.MaxValue : sum);
        }
    }

    private void BakeOriginStatusAuraDeltaTable(
        BattleState state,
        BattleUnitState actor,
        ActiveEquipmentBindingIndex bindingIndex,
        IBattleEquipmentMovementQuery equipmentMovementQuery
    )
    {
        int baseStatusDelta = BattleEquipmentMovementCostRules.ResolveStatusAndAuraDelta(
            actor,
            Array.Empty<BattleEquipmentMovementCostAuraResult>()
        );
        short clampedBase = (short)Math.Clamp(baseStatusDelta, short.MinValue, short.MaxValue);
        Array.Fill(_originStatusAuraDelta, clampedBase, 0, CellCount);

        if (!actor.IsAlive())
            return;

        // If a test injected a custom IBattleEquipmentMovementQuery (mock), honor it per cell.
        if (equipmentMovementQuery != null)
        {
            for (int y = 0; y < Height; y++)
            {
                int rowBase = y * Width;
                for (int x = 0; x < Width; x++)
                {
                    IReadOnlyList<BattleEquipmentMovementCostAuraResult> auras =
                        equipmentMovementQuery.CollectMovementCostAuras(
                            new BattleEquipmentMovementCostAuraContext
                            {
                                BattleState = state,
                                TargetUnit = actor,
                                TargetCell = new Vector2I(x, y),
                                DestinationCell = new Vector2I(x, y),
                            }
                        );
                    if (auras != null && auras.Count > 0)
                    {
                        int merged = BattleEquipmentMovementCostRules.ResolveStatusAndAuraDelta(
                            actor,
                            auras
                        );
                        _originStatusAuraDelta[rowBase + x] = (short)Math.Clamp(
                            merged,
                            short.MinValue,
                            short.MaxValue
                        );
                    }
                }
            }
            return;
        }

        if (!bindingIndex.HasBindings)
            return;

        // O(|U_aura|) single scan of alive units for active EquipmentMovementCostAuraDefinition.
        var activeAuras = new List<ActiveAuraScatterEntry>();
        var scratchBindings = new List<EquipmentAbilityBindingDefinition>();
        var dedupKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (StringName sourceUnitId in state.GetUnitIdsTyped(sorted: true))
        {
            if (!state.TryResolveUnitReadOnly(sourceUnitId, out BattleUnitState sourceUnit) || sourceUnit == null || !sourceUnit.IsAlive())
                continue;

            bindingIndex.CollectActiveMovementBindings(sourceUnit, scratchBindings);
            if (scratchBindings.Count == 0)
                continue;

            for (int b = 0; b < scratchBindings.Count; b++)
            {
                EquipmentAbilityBindingDefinition binding = scratchBindings[b];
                IReadOnlyList<EquipmentMovementCostAuraDefinition> auras =
                    binding.GetProfiles<EquipmentMovementCostAuraDefinition>();
                if (auras == null || auras.Count == 0)
                    continue;

                for (int a = 0; a < auras.Count; a++)
                {
                    EquipmentMovementCostAuraDefinition aura = auras[a];
                    if (
                        aura == null
                        || aura.AuraId == EmptyStringName
                        || aura.MoveCostDelta <= 0
                        || aura.Radius < 0
                        || !BattleTargetTeamRules.IsUnitValidForFilter(
                            sourceUnit,
                            actor,
                            aura.TargetTeamFilter
                        )
                    )
                    {
                        continue;
                    }

                    string key = $"{sourceUnitId}\u001f{binding.BindingId}\u001f{aura.AuraId}";
                    if (!dedupKeys.Add(key))
                        continue;

                    activeAuras.Add(
                        new ActiveAuraScatterEntry(
                            sourceUnit,
                            aura.Radius,
                            new BattleEquipmentMovementCostAuraResult
                            {
                                BindingId = binding.BindingId,
                                AuraId = aura.AuraId,
                                SourceUnitId = sourceUnitId,
                                MoveCostDelta = aura.MoveCostDelta,
                                DoesNotStackWithStatusIds = aura.DoesNotStackWithStatusIds,
                                Label = aura.Label,
                            }
                        )
                    );
                }
            }
        }

        if (activeAuras.Count == 0)
            return;

        // Scatter each aura onto cells within BattleGridDistanceService.GetDistanceFromUnitToCoord(source, fromCoord) <= Radius.
        var cellAuraMap = new Dictionary<int, List<BattleEquipmentMovementCostAuraResult>>();
        for (int i = 0; i < activeAuras.Count; i++)
        {
            ActiveAuraScatterEntry entry = activeAuras[i];
            BattleUnitState sourceUnit = entry.SourceUnit;
            int radius = entry.Radius;

            int minX = Width;
            int maxX = -1;
            int minY = Height;
            int maxY = -1;
            foreach (Vector2I occ in sourceUnit.GetOccupiedCoordsReadViewTyped())
            {
                if (occ.X < minX) minX = occ.X;
                if (occ.X > maxX) maxX = occ.X;
                if (occ.Y < minY) minY = occ.Y;
                if (occ.Y > maxY) maxY = occ.Y;
            }
            if (maxX < minX)
            {
                Vector2I anchor = sourceUnit.GetAnchorCoord();
                Vector2I fp = sourceUnit.GetFootprintSize();
                minX = anchor.X;
                minY = anchor.Y;
                maxX = anchor.X + Math.Max(fp.X, 1) - 1;
                maxY = anchor.Y + Math.Max(fp.Y, 1) - 1;
            }

            int boxMinX = Math.Max(0, minX - radius);
            int boxMaxX = Math.Min(Width - 1, maxX + radius);
            int boxMinY = Math.Max(0, minY - radius);
            int boxMaxY = Math.Min(Height - 1, maxY + radius);

            for (int y = boxMinY; y <= boxMaxY; y++)
            {
                int rowBase = y * Width;
                for (int x = boxMinX; x <= boxMaxX; x++)
                {
                    if (
                        BattleGridDistanceService.GetDistanceFromUnitToCoord(
                            sourceUnit,
                            new Vector2I(x, y)
                        ) > radius
                    )
                    {
                        continue;
                    }
                    int cellIdx = rowBase + x;
                    if (!cellAuraMap.TryGetValue(cellIdx, out List<BattleEquipmentMovementCostAuraResult> list))
                    {
                        list = new List<BattleEquipmentMovementCostAuraResult>(2);
                        cellAuraMap[cellIdx] = list;
                    }
                    list.Add(entry.AuraResult);
                }
            }
        }

        // Merge touched cells with non-additive DoesNotStackWithStatusIds semantics.
        foreach ((int cellIdx, List<BattleEquipmentMovementCostAuraResult> auras) in cellAuraMap)
        {
            int merged = BattleEquipmentMovementCostRules.ResolveStatusAndAuraDelta(actor, auras);
            _originStatusAuraDelta[cellIdx] = (short)Math.Clamp(
                merged,
                short.MinValue,
                short.MaxValue
            );
        }
    }

    private void BakeOccupancyMasks(
        BattleState state,
        BattleGridService gridService,
        BattleUnitState actor,
        int fpX,
        int fpY
    )
    {
        _canStandAnchorMask = DynamicBitPlane.Rent(CellCount);
        _canStandAnchorMask.CopyFrom(in _macroTopology.StaticAnchorPassableMask);

        _allyOccupiedAnchorMask = DynamicBitPlane.Rent(CellCount);
        using DynamicBitPlane enemyBlockedMask = DynamicBitPlane.Rent(CellCount);

        _observableCellOccupants = ArrayPool<StringName>.Shared.Rent(CellCount);
        Array.Fill(_observableCellOccupants, EmptyStringName, 0, CellCount);

        foreach (BattleState.BattleCellEntry entry in state.EnumerateCellEntriesReadOnly())
        {
            BattleCellState cell = entry.Cell;
            if (cell == null)
                continue;
            Vector2I coord = entry.Coord;
            if ((uint)coord.X >= (uint)Width || (uint)coord.Y >= (uint)Height)
                continue;

            StringName occupant = cell.occupant_unit_id ?? EmptyStringName;
            if (occupant == EmptyStringName || occupant == ActorUnitId)
                continue;

            state.TryResolveUnitReadOnly(occupant, out BattleUnitState occupantUnit);
            // Never leak concealed enemies into occupancy masks!
            if (
                occupantUnit != null
                && !BattleObservationRules.CanTarget(state, gridService, actor, occupantUnit)
            )
            {
                continue;
            }

            _observableCellOccupants[coord.Y * Width + coord.X] = occupant;
            bool isAlly = occupantUnit != null && occupantUnit.faction_id == ActorFactionId;

            int minAx = Math.Max(0, coord.X - fpX + 1);
            int maxAx = Math.Min(Width - fpX, coord.X);
            int minAy = Math.Max(0, coord.Y - fpY + 1);
            int maxAy = Math.Min(Height - fpY, coord.Y);
            for (int ay = minAy; ay <= maxAy; ay++)
            {
                int rowBase = ay * Width;
                for (int ax = minAx; ax <= maxAx; ax++)
                {
                    int anchorIdx = rowBase + ax;
                    _canStandAnchorMask.ClearBit(anchorIdx);
                    if (isAlly)
                        _allyOccupiedAnchorMask.Set(anchorIdx);
                    else
                        enemyBlockedMask.Set(anchorIdx);
                }
            }
        }

        // An anchor is ally-only occupied if occupied by at least one ally and NO enemies.
        _allyOccupiedAnchorMask.AndNotWith(in enemyBlockedMask);

        _canPassAnchorMask = DynamicBitPlane.Rent(CellCount);
        if (IgnoreUnitObstacles)
            _canPassAnchorMask.CopyFrom(in _macroTopology.StaticAnchorPassableMask);
        else
            _canPassAnchorMask.CopyFrom(in _canStandAnchorMask);
    }

    private void BakeBarrierCrossMasks(
        BattleState state,
        BattleGridService gridService,
        BattleUnitState actor,
        int fpX,
        int fpY
    )
    {
        var nonCreatorBarriers = new List<HashSet<Vector2I>>();
        foreach (StringName barrierKey in state.GetLayeredBarrierSortedKeysReadOnly())
        {
            if (
                barrierKey == EmptyStringName
                || !state.TryGetLayeredBarrierField(barrierKey, out BattleBarrierInstanceState barrier)
                || barrier == null
                || BattleBarrierBoundaryRules.IsBarrierCreator(actor, barrier)
            )
            {
                continue;
            }
            List<Vector2I> coords = BattleBarrierBoundaryRules.GetBarrierCoords(state, gridService, barrier);
            if (coords.Count > 0)
                nonCreatorBarriers.Add(new HashSet<Vector2I>(coords));
        }

        if (nonCreatorBarriers.Count == 0)
            return;

        _hasBarrierMasks = true;
        _barrierCrossEastMask = DynamicBitPlane.Rent(CellCount);
        _barrierCrossWestMask = DynamicBitPlane.Rent(CellCount);
        _barrierCrossSouthMask = DynamicBitPlane.Rent(CellCount);
        _barrierCrossNorthMask = DynamicBitPlane.Rent(CellCount);

        int maxAnchorX = Width - fpX;
        int maxAnchorY = Height - fpY;

        for (int b = 0; b < nonCreatorBarriers.Count; b++)
        {
            HashSet<Vector2I> area = nonCreatorBarriers[b];
            for (int y = 0; y <= maxAnchorY; y++)
            {
                int rowBase = y * Width;
                for (int x = 0; x <= maxAnchorX; x++)
                {
                    int idx = rowBase + x;
                    bool fromInside = AnyFootprintCellInSet(x, y, fpX, fpY, area);
                    if (x < maxAnchorX)
                    {
                        bool eastInside = AnyFootprintCellInSet(x + 1, y, fpX, fpY, area);
                        if (fromInside != eastInside)
                        {
                            _barrierCrossEastMask.Set(idx);
                            _barrierCrossWestMask.Set(idx + 1);
                        }
                    }
                    if (y < maxAnchorY)
                    {
                        bool southInside = AnyFootprintCellInSet(x, y + 1, fpX, fpY, area);
                        if (fromInside != southInside)
                        {
                            _barrierCrossSouthMask.Set(idx);
                            _barrierCrossNorthMask.Set(idx + Width);
                        }
                    }
                }
            }
        }
    }

    private static bool AnyFootprintCellInSet(int ax, int ay, int fpX, int fpY, HashSet<Vector2I> area)
    {
        for (int dy = 0; dy < fpY; dy++)
        {
            for (int dx = 0; dx < fpX; dx++)
            {
                if (area.Contains(new Vector2I(ax + dx, ay + dy)))
                    return true;
            }
        }
        return false;
    }

    private void BakePhaseData(
        BattleState state,
        BattleGridService gridService,
        BattleUnitState actor
    )
    {
        _hasPhaseData = true;
        _explicitPhaseEastMask = DynamicBitPlane.Rent(CellCount);
        _explicitPhaseSouthMask = DynamicBitPlane.Rent(CellCount);
        _cellCrossEastMask = DynamicBitPlane.Rent(CellCount);
        _cellCrossSouthMask = DynamicBitPlane.Rent(CellCount);
        _cellOccOkEastMask = DynamicBitPlane.Rent(CellCount);
        _cellOccOkSouthMask = DynamicBitPlane.Rent(CellCount);
        _cellEnterableMask = DynamicBitPlane.Rent(CellCount);
        _cellHeights = ArrayPool<int>.Shared.Rent(CellCount);
        Array.Clear(_cellHeights, 0, CellCount);

        foreach (BattleState.BattleCellEntry entry in state.EnumerateCellEntriesReadOnly())
        {
            if (entry.Cell == null)
                continue;
            Vector2I c = entry.Coord;
            if ((uint)c.X >= (uint)Width || (uint)c.Y >= (uint)Height)
                continue;
            int idx = c.Y * Width + c.X;
            _cellHeights[idx] = entry.Cell.current_height;
            if (MacroNavigationField.CanEnterTerrainForSignature(entry.Cell.base_terrain, MovementTraitSignature))
                _cellEnterableMask.Set(idx);
        }

        if (state.runtime_edges_dirty)
        {
            if (Width > 1)
                gridService.GetEdgeFace(state, Vector2I.Zero, Vector2I.Right);
            else if (Height > 1)
                gridService.GetEdgeFace(state, Vector2I.Zero, Vector2I.Down);
        }

        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces = state.ProjectRuntimeEdgeFaces();
        IReadOnlyList<BattleTemporaryEdgeFeatureState> tempFeatures = state.GetTemporaryEdgeFeaturesForProjection();

        // Pre-index temporary edge overlays by normalized (x, y, dirIndex).
        Dictionary<Vector3I, bool> phaseOverlayEligible = null;
        if (tempFeatures != null && tempFeatures.Count > 0)
        {
            phaseOverlayEligible = new Dictionary<Vector3I, bool>();
            for (int i = 0; i < tempFeatures.Count; i++)
            {
                BattleTemporaryEdgeFeatureState tf = tempFeatures[i];
                if (tf?.IsValid != true || tf.Feature == null)
                    continue;
                int dirIdx = tf.Direction == Vector2I.Down ? 1 : 0;
                Vector3I key = new(tf.OriginCoord.X, tf.OriginCoord.Y, dirIdx);
                bool blocks = tf.Feature.blocks_move || tf.Feature.blocks_occupancy;
                bool passableWall = tf.Feature.phase_passable && tf.Feature.FeatureKind == BattleEdgeFeatureKind.Wall;
                if (!phaseOverlayEligible.TryGetValue(key, out bool current))
                    phaseOverlayEligible[key] = !blocks || passableWall;
                else if (blocks && !passableWall)
                    phaseOverlayEligible[key] = false;
            }
        }

        for (int y = 0; y < Height; y++)
        {
            int rowBase = y * Width;
            for (int x = 0; x < Width; x++)
            {
                int idx = rowBase + x;
                Vector2I from = new(x, y);
                if (x + 1 < Width)
                {
                    Vector2I to = new(x + 1, y);
                    Vector3I eKey = new(x, y, 0);
                    if (edgeFaces != null && edgeFaces.TryGetValue(eKey, out BattleEdgeFaceState face) && face != null)
                    {
                        if (!face.BlocksMove() && face.height_difference <= 1)
                            _cellCrossEastMask.Set(idx);
                        if (!face.BlocksOccupancy() && face.height_difference <= 1)
                            _cellOccOkEastMask.Set(idx);
                        if (
                            face.height_difference <= 1
                            && face.feature_blocks_move
                            && phaseOverlayEligible != null
                            && phaseOverlayEligible.TryGetValue(eKey, out bool eligible)
                            && eligible
                            && !BattleBarrierBoundaryRules.HasActiveBarrierBoundaryBetween(state, gridService, from, to)
                        )
                        {
                            _explicitPhaseEastMask.Set(idx);
                        }
                    }
                }
                if (y + 1 < Height)
                {
                    Vector2I to = new(x, y + 1);
                    Vector3I sKey = new(x, y, 1);
                    if (edgeFaces != null && edgeFaces.TryGetValue(sKey, out BattleEdgeFaceState face) && face != null)
                    {
                        if (!face.BlocksMove() && face.height_difference <= 1)
                            _cellCrossSouthMask.Set(idx);
                        if (!face.BlocksOccupancy() && face.height_difference <= 1)
                            _cellOccOkSouthMask.Set(idx);
                        if (
                            face.height_difference <= 1
                            && face.feature_blocks_move
                            && phaseOverlayEligible != null
                            && phaseOverlayEligible.TryGetValue(sKey, out bool eligible)
                            && eligible
                            && !BattleBarrierBoundaryRules.HasActiveBarrierBoundaryBetween(state, gridService, from, to)
                        )
                        {
                            _explicitPhaseSouthMask.Set(idx);
                        }
                    }
                }
            }
        }
    }

    private bool CanPhaseStepInternal(int fromIdx, int toIdx, int wallBudget, out int wallsUsed)
    {
        wallsUsed = 0;
        if (!_hasPhaseData)
            return false;

        int fromX = fromIdx % Width;
        int fromY = fromIdx / Width;
        int toX = toIdx % Width;
        int toY = toIdx / Width;
        int dx = toX - fromX;
        int dy = toY - fromY;
        if (Math.Abs(dx) + Math.Abs(dy) != 1)
            return false;

        int fpX = FootprintSize.X;
        int fpY = FootprintSize.Y;
        if (toX < 0 || toY < 0 || toX + fpX > Width || toY + fpY > Height)
            return false;
        if (fromX < 0 || fromY < 0 || fromX + fpX > Width || fromY + fpY > Height)
            return false;

        for (int fy = 0; fy < fpY; fy++)
        {
            int cy = toY + fy;
            int py = cy - dy;
            for (int fx = 0; fx < fpX; fx++)
            {
                int cx = toX + fx;
                int px = cx - dx;
                int cIdx = cy * Width + cx;
                int pIdx = py * Width + px;

                if (!_cellEnterableMask.Test(cIdx))
                    return false;
                if (Math.Abs(_cellHeights[cIdx] - _cellHeights[pIdx]) > 1)
                    return false;

                // Internal occupancy edges of new footprint
                if (fx + 1 < fpX && !_cellOccOkEastMask.Test(cIdx) && !_explicitPhaseEastMask.Test(cIdx))
                    return false;
                if (fy + 1 < fpY && !_cellOccOkSouthMask.Test(cIdx) && !_explicitPhaseSouthMask.Test(cIdx))
                    return false;

                // Check if (cx, cy) is a leading (newly entered) cell
                bool inOld = cx >= fromX && cx < fromX + fpX && cy >= fromY && cy < fromY + fpY;
                if (inOld)
                    continue;

                bool crossable;
                bool explicitPhase;
                if (dx == 1)
                {
                    crossable = _cellCrossEastMask.Test(pIdx);
                    explicitPhase = _explicitPhaseEastMask.Test(pIdx);
                }
                else if (dx == -1)
                {
                    crossable = _cellCrossEastMask.Test(cIdx);
                    explicitPhase = _explicitPhaseEastMask.Test(cIdx);
                }
                else if (dy == 1)
                {
                    crossable = _cellCrossSouthMask.Test(pIdx);
                    explicitPhase = _explicitPhaseSouthMask.Test(pIdx);
                }
                else
                {
                    crossable = _cellCrossSouthMask.Test(cIdx);
                    explicitPhase = _explicitPhaseSouthMask.Test(cIdx);
                }

                if (crossable)
                    continue;
                if (!explicitPhase)
                    return false;
                wallsUsed++;
            }
        }

        return wallsUsed <= wallBudget;
    }

    private bool CollectPhaseReachableAnchorCosts(
        Vector2I origin,
        int costLimit,
        Dictionary<Vector2I, int> outCosts,
        out int visitedCount,
        bool includeOrigin,
        BattleVirtualBoardOverlay overlay
    )
    {
        visitedCount = 0;
        int maxWalls = PhaseWallBudget;
        int stride = maxWalls + 1;
        int stateCount = CellCount * stride;

        int[] bestCosts = ArrayPool<int>.Shared.Rent(stateCount);
        Array.Fill(bestCosts, UnreachableCost, 0, stateCount);

        try
        {
            int originIdx = ToIndex(origin);
            int startState = originIdx * stride + maxWalls;
            bestCosts[startState] = 0;

            var queue = new PriorityQueue<(int CellIdx, int Walls), (int Cost, int Y, int X, int NegWalls)>();
            queue.Enqueue((originIdx, maxWalls), (0, origin.Y, origin.X, -maxWalls));

            if (includeOrigin && CanPlaceWithOverlay(origin, overlay, allowUnitTransit: false))
                outCosts[origin] = 0;

            bool hasCustomCost = _customMoveCostProvider != null;
            int width = Width;
            int height = Height;

            while (queue.TryDequeue(out var node, out var prio))
            {
                int stateIdx = node.CellIdx * stride + node.Walls;
                if (prio.Cost != bestCosts[stateIdx])
                    continue;
                visitedCount++;

                int curX = node.CellIdx % width;
                int curY = node.CellIdx / width;

                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = curX + (dir == 0 ? -1 : dir == 1 ? 1 : 0);
                    int ny = curY + (dir == 2 ? -1 : dir == 3 ? 1 : 0);
                    if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                        continue;
                    int nextIdx = ny * width + nx;
                    if (!CanPhaseStepInternal(node.CellIdx, nextIdx, node.Walls, out int wallsUsed))
                        continue;

                    int stepCost = hasCustomCost
                        ? _customMoveCostProvider.Invoke(ActorUnitId, new Vector2I(curX, curY), new Vector2I(nx, ny))
                        : GetBakedStepCost(node.CellIdx, nextIdx);
                    if (stepCost <= 0)
                        return false;

                    int nextCost = prio.Cost + stepCost;
                    if (nextCost > costLimit)
                        continue;

                    int nextWalls = node.Walls - wallsUsed;
                    int nextState = nextIdx * stride + nextWalls;
                    if (nextCost >= bestCosts[nextState])
                        continue;

                    bestCosts[nextState] = nextCost;
                    queue.Enqueue((nextIdx, nextWalls), (nextCost, ny, nx, -nextWalls));

                    Vector2I nextCoord = new(nx, ny);
                    if (nextIdx != originIdx && CanPlaceWithOverlay(nextCoord, overlay, allowUnitTransit: false))
                    {
                        if (!outCosts.TryGetValue(nextCoord, out int prevBest) || nextCost < prevBest)
                            outCosts[nextCoord] = nextCost;
                    }
                }
            }

            return true;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(bestCosts, clearArray: false);
        }
    }

    private ShortestPathResult FindPhaseShortestPath(
        Vector2I origin,
        Vector2I destination,
        int maxCost,
        int maxNodes,
        BattleVirtualBoardOverlay overlay
    )
    {
        if (!CanPlaceWithOverlay(destination, overlay, allowUnitTransit: false))
            return new ShortestPathResult(false, "destination_blocked", new List<Vector2I>(), 0, 0);

        int maxWalls = PhaseWallBudget;
        int stride = maxWalls + 1;
        int stateCount = CellCount * stride;
        int[] bestCosts = ArrayPool<int>.Shared.Rent(stateCount);
        int[] parents = ArrayPool<int>.Shared.Rent(stateCount);
        Array.Fill(bestCosts, UnreachableCost, 0, stateCount);
        Array.Fill(parents, -1, 0, stateCount);

        try
        {
            int originIdx = ToIndex(origin);
            int destIdx = ToIndex(destination);
            int startState = originIdx * stride + maxWalls;
            bestCosts[startState] = 0;

            var queue = new PriorityQueue<(int CellIdx, int Walls), (int Cost, int Y, int X, int NegWalls)>();
            queue.Enqueue((originIdx, maxWalls), (0, origin.Y, origin.X, -maxWalls));

            bool hasCustomCost = _customMoveCostProvider != null;
            int width = Width;
            int height = Height;
            int visited = 0;

            while (queue.TryDequeue(out var node, out var prio))
            {
                int stateIdx = node.CellIdx * stride + node.Walls;
                if (prio.Cost != bestCosts[stateIdx])
                    continue;
                visited++;
                if (maxNodes > 0 && visited > maxNodes)
                    return new ShortestPathResult(false, "budget_exhausted", new List<Vector2I>(), 0, visited);

                if (node.CellIdx == destIdx)
                {
                    var path = new List<Vector2I>();
                    int cursor = stateIdx;
                    while (cursor != -1)
                    {
                        path.Add(FromIndex(cursor / stride));
                        cursor = parents[cursor];
                    }
                    path.Reverse();
                    return new ShortestPathResult(true, EmptyStringName, path, prio.Cost, visited);
                }

                int curX = node.CellIdx % width;
                int curY = node.CellIdx / width;

                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = curX + (dir == 0 ? -1 : dir == 1 ? 1 : 0);
                    int ny = curY + (dir == 2 ? -1 : dir == 3 ? 1 : 0);
                    if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                        continue;
                    int nextIdx = ny * width + nx;
                    if (!CanPhaseStepInternal(node.CellIdx, nextIdx, node.Walls, out int wallsUsed))
                        continue;

                    int stepCost = hasCustomCost
                        ? _customMoveCostProvider.Invoke(ActorUnitId, new Vector2I(curX, curY), new Vector2I(nx, ny))
                        : GetBakedStepCost(node.CellIdx, nextIdx);
                    if (stepCost <= 0)
                        return new ShortestPathResult(false, "invalid_move_cost", new List<Vector2I>(), 0, visited);

                    int nextCost = prio.Cost + stepCost;
                    if (nextCost > maxCost)
                        continue;

                    int nextWalls = node.Walls - wallsUsed;
                    int nextState = nextIdx * stride + nextWalls;
                    if (nextCost >= bestCosts[nextState])
                        continue;

                    bestCosts[nextState] = nextCost;
                    parents[nextState] = stateIdx;
                    queue.Enqueue((nextIdx, nextWalls), (nextCost, ny, nx, -nextWalls));
                }
            }

            return new ShortestPathResult(false, "unreachable", new List<Vector2I>(), 0, visited);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(bestCosts, clearArray: false);
            ArrayPool<int>.Shared.Return(parents, clearArray: false);
        }
    }

    private int ResolvePhaseScreeningPathCost(
        Vector2I origin,
        in DynamicBitPlane goalMask,
        int costLimit
    )
    {
        int maxWalls = PhaseWallBudget;
        int stride = maxWalls + 1;
        int stateCount = CellCount * stride;
        int[] bestCosts = ArrayPool<int>.Shared.Rent(stateCount);
        Array.Fill(bestCosts, UnreachableCost, 0, stateCount);

        try
        {
            int originIdx = ToIndex(origin);
            int startState = originIdx * stride + maxWalls;
            bestCosts[startState] = 0;

            var queue = new PriorityQueue<(int CellIdx, int Walls), (int Cost, int Y, int X, int NegWalls)>();
            queue.Enqueue((originIdx, maxWalls), (0, origin.Y, origin.X, -maxWalls));

            bool hasCustomCost = _customMoveCostProvider != null;
            int width = Width;
            int height = Height;

            while (queue.TryDequeue(out var node, out var prio))
            {
                if (prio.Cost > costLimit)
                    break;
                int stateIdx = node.CellIdx * stride + node.Walls;
                if (prio.Cost != bestCosts[stateIdx])
                    continue;
                if (goalMask.Test(node.CellIdx))
                    return prio.Cost;

                int curX = node.CellIdx % width;
                int curY = node.CellIdx / width;

                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = curX + (dir == 0 ? -1 : dir == 1 ? 1 : 0);
                    int ny = curY + (dir == 2 ? -1 : dir == 3 ? 1 : 0);
                    if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                        continue;
                    int nextIdx = ny * width + nx;
                    if (!CanPhaseStepInternal(node.CellIdx, nextIdx, node.Walls, out int wallsUsed))
                        continue;

                    int stepCost = hasCustomCost
                        ? _customMoveCostProvider.Invoke(ActorUnitId, new Vector2I(curX, curY), new Vector2I(nx, ny))
                        : GetBakedStepCost(node.CellIdx, nextIdx);
                    int nextCost = prio.Cost + Math.Max(stepCost, 1);
                    if (nextCost > costLimit)
                        continue;

                    int nextWalls = node.Walls - wallsUsed;
                    int nextState = nextIdx * stride + nextWalls;
                    if (nextCost >= bestCosts[nextState])
                        continue;

                    bestCosts[nextState] = nextCost;
                    queue.Enqueue((nextIdx, nextWalls), (nextCost, ny, nx, -nextWalls));
                }
            }

            return int.MaxValue;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(bestCosts, clearArray: false);
        }
    }

    private static HashSet<StringName> CollectIgnoredTerrainSurchargeIds(
        BattleState state,
        BattleUnitState actor,
        ActiveEquipmentBindingIndex bindingIndex,
        IBattleEquipmentMovementQuery equipmentMovementQuery
    )
    {
        if (equipmentMovementQuery != null)
        {
            return BattleEquipmentMovementCostRules.CollectIgnoredTerrainSurchargeIds(
                equipmentMovementQuery,
                new BattleEquipmentTerrainMoveCostSurchargeContext
                {
                    BattleState = state,
                    TargetUnit = actor,
                    TargetCell = actor.GetAnchorCoord(),
                    DestinationCell = actor.GetAnchorCoord(),
                }
            );
        }

        var result = new HashSet<StringName>();
        if (!actor.IsAlive() || !bindingIndex.HasBindings)
            return result;

        var bindings = new List<EquipmentAbilityBindingDefinition>();
        bindingIndex.CollectActiveMovementBindings(actor, bindings);
        for (int i = 0; i < bindings.Count; i++)
        {
            IReadOnlySet<StringName> terrainIds = bindings[i]?.IgnoredTerrainMoveCostSurcharges;
            if (terrainIds == null || terrainIds.Count == 0)
                continue;
            foreach (StringName terrainId in terrainIds)
            {
                StringName normalized = BattleTerrainRules.NormalizeTerrainId(terrainId);
                if (BattleTerrainRules.IsMoveCostSurchargeExemptible(normalized))
                    result.Add(normalized);
            }
        }
        return result;
    }

    private MacroNavigationField.MacroTopologyEntry BakeStandaloneTopology(
        BattleState state,
        BattleGridService gridService,
        uint traitSig,
        Vector2I footprintSize
    )
    {
        _ownedStandaloneMacroField?.Dispose();
        _ownedStandaloneMacroField = new MacroNavigationField();
        return _ownedStandaloneMacroField.GetOrBuildTopology(state, gridService, traitSig, footprintSize);
    }

    private static bool IsIgnoredTerrainMoveCostEffect(
        BattleTerrainEffectState effectState,
        HashSet<StringName> ignoredTerrainSurchargeIds
    )
    {
        if (effectState == null || ignoredTerrainSurchargeIds == null || ignoredTerrainSurchargeIds.Count == 0)
            return false;
        StringName terrainId = BattleTerrainRules.NormalizeTerrainId(effectState.effect_id);
        return BattleTerrainRules.IsMoveCostSurchargeExemptible(terrainId)
            && ignoredTerrainSurchargeIds.Contains(terrainId);
    }

    private static bool IsBlockedByNonstackingStatus(
        BattleUnitState actor,
        BattleTerrainEffectState effectState
    )
    {
        if (actor == null || effectState == null)
            return false;
        if (
            effectState.does_not_stack_with_status_id != EmptyStringName
            && actor.HasStatusEffect(effectState.does_not_stack_with_status_id)
        )
        {
            return true;
        }
        if (effectState.does_not_stack_with_status_ids != null)
        {
            for (int i = 0; i < effectState.does_not_stack_with_status_ids.Count; i++)
            {
                StringName statusId = effectState.does_not_stack_with_status_ids[i];
                if (statusId != EmptyStringName && actor.HasStatusEffect(statusId))
                    return true;
            }
        }
        return false;
    }

    private List<Vector2I> ReconstructPathFromScratch(int originIdx, int destIdx)
    {
        var path = new List<Vector2I>();
        int cursor = destIdx;
        int guard = CellCount + 1;
        while (cursor != -1 && guard-- > 0)
        {
            path.Add(FromIndex(cursor));
            if (cursor == originIdx)
                break;
            cursor = _scratchParents[cursor];
        }
        path.Reverse();
        return path;
    }

    private void EnsureScratchCapacity(int cellCount)
    {
        _searchStamps.EnsureCapacity(cellCount);
        if (_scratchCapacity >= cellCount)
            return;

        ReturnArray(ref _scratchCosts);
        ReturnArray(ref _scratchParents);
        ReturnArray(ref _scratchSteps);
        ReturnArray(ref _scratchLanding);
        ReturnArray(ref _scratchLandingSpent);

        _scratchCosts = ArrayPool<int>.Shared.Rent(cellCount);
        _scratchParents = ArrayPool<int>.Shared.Rent(cellCount);
        _scratchSteps = ArrayPool<int>.Shared.Rent(cellCount);
        _scratchLanding = ArrayPool<int>.Shared.Rent(cellCount);
        _scratchLandingSpent = ArrayPool<int>.Shared.Rent(cellCount);
        _scratchCapacity = cellCount;
    }

    private static int ManhattanToBox(int x, int y, int minX, int maxX, int minY, int maxY)
    {
        int dx = x < minX ? minX - x : (x > maxX ? x - maxX : 0);
        int dy = y < minY ? minY - y : (y > maxY ? y - maxY : 0);
        return dx + dy;
    }

    private static void ReturnArray<T>(ref T[] array)
    {
        T[] local = array;
        array = null;
        if (local != null)
            ArrayPool<T>.Shared.Return(local, clearArray: false);
    }
}
