using System;
using System.Collections;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;

internal readonly record struct BattlePreviewCopyDiagnosticsSnapshot(
    long UnitClones,
    long CellClones,
    long CellColumnBuilds,
    long CellColumnClones,
    long SignatureUnitsSerialized,
    long RuntimeEdgeRootReuses,
    long RuntimeEdgePrivateRebuilds,
    long RuntimeEdgeProcessedCells,
    long RuntimeEdgeGeneratedFaces,
    long ReadViewResolves
);

internal static class BattlePreviewCopyDiagnostics
{
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
    private static long _unitClones;
    private static long _cellClones;
    private static long _cellColumnBuilds;
    private static long _cellColumnClones;
    private static long _signatureUnitsSerialized;
    private static long _runtimeEdgeRootReuses;
    private static long _runtimeEdgePrivateRebuilds;
    private static long _runtimeEdgeProcessedCells;
    private static long _runtimeEdgeGeneratedFaces;
    private static long _readViewResolves;
#endif

    internal static bool IsEnabled
    {
        get
        {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
            return true;
#else
            return false;
#endif
        }
    }

    internal static bool IsBorrowDiagnosticsEnabled
    {
        get
        {
#if MAGIC_PREVIEW_BORROW_DIAGNOSTICS
            return true;
#else
            return false;
#endif
        }
    }

    internal static void Reset()
    {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
        _unitClones = 0;
        _cellClones = 0;
        _cellColumnBuilds = 0;
        _cellColumnClones = 0;
        _signatureUnitsSerialized = 0;
        _runtimeEdgeRootReuses = 0;
        _runtimeEdgePrivateRebuilds = 0;
        _runtimeEdgeProcessedCells = 0;
        _runtimeEdgeGeneratedFaces = 0;
        _readViewResolves = 0;
#endif
    }

    internal static BattlePreviewCopyDiagnosticsSnapshot Capture()
    {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
        return new BattlePreviewCopyDiagnosticsSnapshot(
            _unitClones,
            _cellClones,
            _cellColumnBuilds,
            _cellColumnClones,
            _signatureUnitsSerialized,
            _runtimeEdgeRootReuses,
            _runtimeEdgePrivateRebuilds,
            _runtimeEdgeProcessedCells,
            _runtimeEdgeGeneratedFaces,
            _readViewResolves
        );
#else
        return default;
#endif
    }

    [Conditional("MAGIC_PREVIEW_COPY_DIAGNOSTICS")]
    internal static void RecordUnitClone()
    {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
        _unitClones++;
#endif
    }

    [Conditional("MAGIC_PREVIEW_COPY_DIAGNOSTICS")]
    internal static void RecordCellClone()
    {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
        _cellClones++;
#endif
    }

    [Conditional("MAGIC_PREVIEW_COPY_DIAGNOSTICS")]
    internal static void RecordCellColumnBuild()
    {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
        _cellColumnBuilds++;
#endif
    }

    [Conditional("MAGIC_PREVIEW_COPY_DIAGNOSTICS")]
    internal static void RecordCellColumnClone()
    {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
        _cellColumnClones++;
#endif
    }

    [Conditional("MAGIC_PREVIEW_COPY_DIAGNOSTICS")]
    internal static void RecordSignatureUnitSerialized()
    {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
        _signatureUnitsSerialized++;
#endif
    }

    [Conditional("MAGIC_PREVIEW_COPY_DIAGNOSTICS")]
    internal static void RecordRuntimeEdgeRootReuse()
    {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
        _runtimeEdgeRootReuses++;
#endif
    }

    [Conditional("MAGIC_PREVIEW_COPY_DIAGNOSTICS")]
    internal static void RecordRuntimeEdgeRebuild(
        bool isDetachedPreview,
        int processedCells,
        int generatedFaces
    )
    {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
        if (isDetachedPreview)
            _runtimeEdgePrivateRebuilds++;
        _runtimeEdgeProcessedCells += processedCells;
        _runtimeEdgeGeneratedFaces += generatedFaces;
#endif
    }

    [Conditional("MAGIC_PREVIEW_COPY_DIAGNOSTICS")]
    internal static void RecordReadViewResolve()
    {
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
        _readViewResolves++;
#endif
    }
}

public partial class BattleState
{
    private readonly record struct BorrowedTemporaryEdgeSourceWatch(
        StringName SourceUnitId,
        bool WasAliveAtBorrow
    );

    private sealed class PreviewBackingState
    {
        internal PreviewBackingState(
            BattleState rootState,
            uint expectedRootWriteEpoch,
            bool isFullCopy,
            bool borrowCellColumns
        )
        {
            if (rootState != null && rootState._previewBacking != null)
            {
                throw new InvalidOperationException(
                    "Only a live BattleState without preview backing may be borrowed as a preview root."
                );
            }
            RootState = rootState;
            ExpectedRootWriteEpoch = expectedRootWriteEpoch;
            IsFullCopy = isFullCopy;
            bool hasRoot = rootState != null;
            UnitsClearedFromRoot = !hasRoot;
            CellsClearedFromRoot = !hasRoot;
            CellColumnsClearedFromRoot = !hasRoot || !borrowCellColumns;
            BarriersPrivatized = !hasRoot;
            EquipmentTargetMarksPrivatized = !hasRoot;
            TemporaryEdgeFeaturesPrivatized = !hasRoot;
            PartyBackpackPrivatized = !hasRoot;
        }

        internal BattleState RootState { get; }
        internal uint ExpectedRootWriteEpoch { get; }
        internal bool IsFullCopy { get; }

        internal bool UnitsClearedFromRoot;
        internal bool CellsClearedFromRoot;
        internal bool CellColumnsClearedFromRoot;

        internal FrozenDictionary<StringName, FrozenDictionary<StringName, BattleObservationResult>>
            BorrowedObservationProjections;

        internal readonly HashSet<StringName> RemovedUnitIds = new();
        internal readonly HashSet<Vector2I> RemovedCellCoords = new();
        internal readonly HashSet<Vector2I> RemovedCellColumnCoords = new();

        internal bool BarriersPrivatized;
        internal bool EquipmentTargetMarksPrivatized;
        internal bool TemporaryEdgeFeaturesPrivatized;
        internal bool PartyBackpackPrivatized;

        internal List<BorrowedTemporaryEdgeSourceWatch> BorrowedTemporaryEdgeSources;
        internal int BorrowedTemporaryEdgeCheckTu;
        internal bool HasBorrowedTemporaryEdgeExpiryCheck;

        internal void VerifyBorrowEpoch()
        {
#if MAGIC_PREVIEW_BORROW_DIAGNOSTICS
            if (RootState != null && RootState.CaptureRootWriteEpoch() != ExpectedRootWriteEpoch)
            {
                throw new InvalidOperationException(
                    $"Detached preview read through to root BattleState after root was modified "
                        + $"(expected write epoch {ExpectedRootWriteEpoch}, current {RootState.CaptureRootWriteEpoch()})."
                );
            }
#endif
        }

        internal void ClearAllTopology()
        {
            UnitsClearedFromRoot = true;
            CellsClearedFromRoot = true;
            CellColumnsClearedFromRoot = true;
            TemporaryEdgeFeaturesPrivatized = true;
            RemovedUnitIds.Clear();
            RemovedCellCoords.Clear();
            RemovedCellColumnCoords.Clear();
            BorrowedTemporaryEdgeSources = null;
            HasBorrowedTemporaryEdgeExpiryCheck = false;
        }
    }

    private PreviewBackingState _previewBacking;
    private uint _rootWriteEpoch;

    internal bool HasPreviewBacking => _previewBacking != null;
    internal bool IsDetachedPreview => _previewBacking != null;
    internal bool IsFullCopyPreview => _previewBacking?.IsFullCopy == true;
    internal BattleState PreviewRootState => _previewBacking?.RootState;
    internal bool PreviewUnitsClearedFromRoot => _previewBacking?.UnitsClearedFromRoot == true;
    internal bool PreviewCellsClearedFromRoot => _previewBacking?.CellsClearedFromRoot == true;
    internal bool SharesBorrowedObservationProjectionsWith(BattleState other) =>
        ReferenceEquals(_previewBacking?.BorrowedObservationProjections,
            other?._previewBacking?.BorrowedObservationProjections);
    internal bool PreviewBarriersPrivatized => _previewBacking?.BarriersPrivatized == true;
    internal bool PreviewEquipmentTargetMarksPrivatized =>
        _previewBacking?.EquipmentTargetMarksPrivatized == true;
    internal bool PreviewTemporaryEdgeFeaturesPrivatized =>
        _previewBacking?.TemporaryEdgeFeaturesPrivatized == true;
    internal int OwnedUnitOverlayCount => _unitsById.Count;
    internal int OwnedCellOverlayCount => _cellsByCoord.Count;
    internal uint CaptureRootWriteEpoch() => _rootWriteEpoch;

    internal void VerifyPreviewBorrowEpoch()
    {
        _previewBacking?.VerifyBorrowEpoch();
    }

    private void OnRootStateWrite()
    {
#if MAGIC_PREVIEW_BORROW_DIAGNOSTICS
        if (_previewBacking == null)
        {
            unchecked
            {
                _rootWriteEpoch++;
            }
        }
#endif
    }

    internal void AttachEmptyPreviewBacking(bool isFullCopy)
    {
        _previewBacking = new PreviewBackingState(
            rootState: null,
            expectedRootWriteEpoch: 0,
            isFullCopy: isFullCopy,
            borrowCellColumns: false
        );
    }

    internal void AttachRootPreviewBacking(BattleState rootState, bool borrowCellColumns = false)
    {
        if (rootState == null)
        {
            AttachEmptyPreviewBacking(isFullCopy: false);
            return;
        }
        if (rootState._previewBacking != null)
        {
            throw new InvalidOperationException(
                "Cannot attach root preview backing to a BattleState that already has preview backing; use Fork instead."
            );
        }
        _previewBacking = new PreviewBackingState(
            rootState: rootState,
            expectedRootWriteEpoch: rootState.CaptureRootWriteEpoch(),
            isFullCopy: false,
            borrowCellColumns: borrowCellColumns
        );
        // Party backpack is privatized lazily on GetPartyBackpackView / SetPartyBackpackView.
        party_backpack_view = null;
    }

    internal void InitializeForkPreviewBackingFrom(
        BattleState parentPreview,
        HashSet<StringName> skippedUnitIds
    )
    {
        if (parentPreview == null || parentPreview._previewBacking == null)
        {
            throw new InvalidOperationException(
                "InitializeForkPreviewBackingFrom requires a source BattleState with preview backing."
            );
        }
        PreviewBackingState parentBacking = parentPreview._previewBacking;
        parentBacking.VerifyBorrowEpoch();

        bool hasRoot = parentBacking.RootState != null;
        var childBacking = new PreviewBackingState(
            rootState: parentBacking.RootState,
            expectedRootWriteEpoch: parentBacking.ExpectedRootWriteEpoch,
            isFullCopy: false,
            borrowCellColumns: hasRoot && !parentBacking.CellColumnsClearedFromRoot
        )
        {
            UnitsClearedFromRoot = parentBacking.UnitsClearedFromRoot,
            CellsClearedFromRoot = parentBacking.CellsClearedFromRoot,
            CellColumnsClearedFromRoot = parentBacking.CellColumnsClearedFromRoot,
            BorrowedObservationProjections = parentBacking.BorrowedObservationProjections,
            BarriersPrivatized = parentBacking.BarriersPrivatized,
            EquipmentTargetMarksPrivatized = parentBacking.EquipmentTargetMarksPrivatized,
            TemporaryEdgeFeaturesPrivatized = parentBacking.TemporaryEdgeFeaturesPrivatized,
            PartyBackpackPrivatized = parentBacking.PartyBackpackPrivatized,
        };
        foreach (StringName removedUnitId in parentBacking.RemovedUnitIds)
            childBacking.RemovedUnitIds.Add(removedUnitId);
        foreach (Vector2I removedCellCoord in parentBacking.RemovedCellCoords)
            childBacking.RemovedCellCoords.Add(removedCellCoord);
        foreach (Vector2I removedColumnCoord in parentBacking.RemovedCellColumnCoords)
            childBacking.RemovedCellColumnCoords.Add(removedColumnCoord);

        _previewBacking = childBacking;

        // Deep-copy only parent's owned overlay units (skipping required IDs that will be copied once).
        foreach ((StringName unitId, BattleUnitState unit) in parentPreview._unitsById)
        {
            if (unit == null || unitId == "")
                continue;
            if (skippedUnitIds != null && skippedUnitIds.Contains(unitId))
                continue;
            BattleUnitState clone = unit.DuplicateForPreview();
            if (clone != null)
            {
                BattlePreviewCopyDiagnostics.RecordUnitClone();
                clone.unit_id = unitId;
                _unitsById[unitId] = clone;
            }
        }

        // Deep-copy parent's owned overlay cells.
        foreach ((Vector2I coord, BattleCellState cell) in parentPreview._cellsByCoord)
        {
            if (cell == null)
                continue;
            BattleCellState clone = cell.DuplicateCell();
            if (clone != null)
            {
                BattlePreviewCopyDiagnostics.RecordCellClone();
                clone.SetCoord(coord);
                _cellsByCoord[coord] = clone;
            }
        }

        // Deep-copy parent's owned overlay cell columns.
        foreach ((Vector2I coord, List<BattleCellState> column) in parentPreview._cellColumns)
        {
            if (column == null)
                continue;
            _cellColumns[coord] = DuplicateCellColumn(column);
        }

        if (parentBacking.BarriersPrivatized)
        {
            _layeredBarrierStore.ReplaceWith(parentPreview._layeredBarrierStore.SnapshotEntries());
        }

        if (parentBacking.EquipmentTargetMarksPrivatized)
        {
            _equipmentTargetMarks.Clear();
            foreach (BattleEquipmentTargetMarkState mark in parentPreview._equipmentTargetMarks)
            {
                if (mark?.IsValid == true)
                    _equipmentTargetMarks.Add(mark.DuplicateState());
            }
        }

        if (parentBacking.TemporaryEdgeFeaturesPrivatized)
        {
            _temporaryEdgeFeatures.Clear();
            int maxSequence = 0;
            foreach (BattleTemporaryEdgeFeatureState feature in parentPreview._temporaryEdgeFeatures)
            {
                if (feature?.IsValid != true)
                    continue;
                BattleTemporaryEdgeFeatureState copy = feature.DuplicateState();
                _temporaryEdgeFeatures.Add(copy);
                if (copy.Sequence > maxSequence)
                    maxSequence = copy.Sequence;
            }
            _next_temporary_edge_feature_sequence = Math.Max(
                Math.Max(maxSequence + 1, parentPreview._next_temporary_edge_feature_sequence),
                1
            );
        }

        if (parentBacking.PartyBackpackPrivatized)
        {
            party_backpack_view = parentPreview.party_backpack_view?.DuplicateState();
        }
        else
        {
            party_backpack_view = null;
        }
    }

    internal bool TryResolveUnitReadOnly(StringName unitId, out BattleUnitState unitState)
    {
        unitState = null;
        if (unitId?.IsEmpty != false)
            return false;
        if (_previewBacking == null)
        {
            return _unitsById.TryGetValue(unitId, out unitState) && unitState != null;
        }
        if (_previewBacking.RemovedUnitIds.Contains(unitId))
            return false;
        if (_unitsById.TryGetValue(unitId, out unitState))
            return unitState != null;
        if (_previewBacking.UnitsClearedFromRoot || _previewBacking.RootState == null)
            return false;
        _previewBacking.VerifyBorrowEpoch();
        return _previewBacking.RootState._unitsById.TryGetValue(unitId, out unitState)
            && unitState != null;
    }

    internal void SetFrozenObservationProjections(
        Dictionary<StringName, FrozenDictionary<StringName, BattleObservationResult>> projections
    )
    {
        // These units already belong to this preview. Only the borrowed units need side data.
        foreach ((StringName unitId, BattleUnitState unit) in _unitsById)
        {
            if (projections.Remove(unitId, out var projection))
                unit.ConcealmentState.FrozenObservationProjection = projection;
        }
        _previewBacking.BorrowedObservationProjections = projections.ToFrozenDictionary();
    }

    internal FrozenDictionary<StringName, BattleObservationResult> GetFrozenObservationProjection(
        BattleUnitState unit
    )
    {
        StringName unitId = unit.unit_id;
        if (_previewBacking?.BorrowedObservationProjections?.TryGetValue(unitId, out var projection) == true
            && !_previewBacking.UnitsClearedFromRoot
            && !_unitsById.ContainsKey(unitId)
            && TryResolveUnitReadOnly(unitId, out BattleUnitState current)
            && ReferenceEquals(current, unit))
            return projection;
        return unit.ConcealmentState.FrozenObservationProjection;
    }

    internal BattleUnitState DuplicateUnitForPreview(BattleUnitState unit)
    {
        BattleUnitState clone = unit?.DuplicateForPreview();
        if (clone != null)
            clone.ConcealmentState.FrozenObservationProjection = GetFrozenObservationProjection(unit);
        return clone;
    }

    internal bool TryResolveCellReadOnly(Vector2I coord, out BattleCellState cellState)
    {
        cellState = null;
        if (_previewBacking == null)
        {
            return _cellsByCoord.TryGetValue(coord, out cellState) && cellState != null;
        }
        if (_previewBacking.RemovedCellCoords.Contains(coord))
            return false;
        if (_cellsByCoord.TryGetValue(coord, out cellState))
            return cellState != null;
        if (_previewBacking.CellsClearedFromRoot || _previewBacking.RootState == null)
            return false;
        _previewBacking.VerifyBorrowEpoch();
        return _previewBacking.RootState._cellsByCoord.TryGetValue(coord, out cellState)
            && cellState != null;
    }

    internal bool TryResolveCellColumnReadOnly(Vector2I coord, out List<BattleCellState> column)
    {
        column = null;
        if (_previewBacking == null)
        {
            return _cellColumns.TryGetValue(coord, out column) && column != null;
        }
        if (_previewBacking.RemovedCellColumnCoords.Contains(coord))
            return false;
        if (_cellColumns.TryGetValue(coord, out column))
            return column != null;
        if (_previewBacking.CellColumnsClearedFromRoot || _previewBacking.RootState == null)
            return false;
        _previewBacking.VerifyBorrowEpoch();
        return _previewBacking.RootState._cellColumns.TryGetValue(coord, out column)
            && column != null;
    }

    internal BattleUnitState GetUnitForWrite(StringName unitId)
    {
        StringName normalized = NormalizeUnitId(unitId);
        if (normalized == "")
            return null;
        if (_previewBacking == null)
        {
            return _unitsById.TryGetValue(normalized, out BattleUnitState liveUnit)
                ? liveUnit
                : null;
        }
        if (_previewBacking.RemovedUnitIds.Contains(normalized))
            return null;
        if (_unitsById.TryGetValue(normalized, out BattleUnitState localUnit))
            return localUnit;
        if (_previewBacking.UnitsClearedFromRoot || _previewBacking.RootState == null)
            return null;
        _previewBacking.VerifyBorrowEpoch();
        if (
            !_previewBacking.RootState._unitsById.TryGetValue(
                normalized,
                out BattleUnitState rootUnit
            )
            || rootUnit == null
        )
        {
            return null;
        }
        BattleUnitState clone = DuplicateUnitForPreview(rootUnit);
        if (clone == null)
            return null;
        BattlePreviewCopyDiagnostics.RecordUnitClone();
        clone.unit_id = normalized;
        _unitsById[normalized] = clone;
        return clone;
    }

    internal BattleCellState GetCellForWrite(Vector2I coord)
    {
        if (_previewBacking == null)
        {
            return _cellsByCoord.TryGetValue(coord, out BattleCellState liveCell)
                ? liveCell
                : null;
        }
        if (_previewBacking.RemovedCellCoords.Contains(coord))
            return null;
        if (_cellsByCoord.TryGetValue(coord, out BattleCellState localCell))
            return localCell;
        if (_previewBacking.CellsClearedFromRoot || _previewBacking.RootState == null)
            return null;
        _previewBacking.VerifyBorrowEpoch();
        if (
            !_previewBacking.RootState._cellsByCoord.TryGetValue(coord, out BattleCellState rootCell)
            || rootCell == null
        )
        {
            return null;
        }
        BattleCellState clone = rootCell.DuplicateCell();
        if (clone == null)
            return null;
        BattlePreviewCopyDiagnostics.RecordCellClone();
        clone.SetCoord(coord);
        _cellsByCoord[coord] = clone;
        return clone;
    }

    internal TComponent GetComponentForWrite<TComponent>()
        where TComponent : class, IBattleStateComponent
    {
        foreach (IBattleStateComponent component in EnumerateStateComponents())
        {
            if (component is TComponent matched)
                return matched;
        }
        return null;
    }

    internal BattleBarrierStore GetLayeredBarrierStoreForWrite()
    {
        EnsureLayeredBarriersPrivatized();
        return _layeredBarrierStore;
    }

    internal WarehouseState GetPartyBackpackForWrite() => GetPartyBackpackView();

    internal WarehouseState DuplicatePartyBackpackViewReadOnly()
    {
        if (_previewBacking != null && !_previewBacking.PartyBackpackPrivatized)
        {
            if (_previewBacking.RootState == null)
                return new WarehouseState();
            _previewBacking.VerifyBorrowEpoch();
            return _previewBacking.RootState.party_backpack_view?.DuplicateState()
                ?? new WarehouseState();
        }
        return party_backpack_view?.DuplicateState() ?? new WarehouseState();
    }

    internal bool TryGetUnitReadView(StringName unitId, out BattleUnitReadView unitView)
    {
        StringName normalized = NormalizeUnitId(unitId);
        if (normalized != "" && TryResolveUnitReadOnly(normalized, out _))
        {
            unitView = BattleUnitReadView.ForOwner(this, normalized);
            return true;
        }
        unitView = default;
        return false;
    }

    internal bool TryGetCellReadView(Vector2I coord, out BattleCellReadView cellView)
    {
        if (TryResolveCellReadOnly(coord, out _))
        {
            cellView = BattleCellReadView.ForOwner(this, coord);
            return true;
        }
        cellView = default;
        return false;
    }

    internal BattleUnitReadView GetAliveUnitView(StringName unitId)
    {
        StringName normalized = NormalizeUnitId(unitId);
        return normalized != ""
            ? BattleUnitReadView.ForOwner(this, normalized, requireAlive: true)
            : default;
    }

    internal List<Vector2I> GetCellCoordsTyped(bool sorted = false)
    {
        var results = new List<Vector2I>();
        if (_previewBacking == null || _previewBacking.CellsClearedFromRoot || _previewBacking.RootState == null)
        {
            foreach (Vector2I coord in _cellsByCoord.Keys)
                results.Add(coord);
        }
        else
        {
            _previewBacking.VerifyBorrowEpoch();
            Dictionary<Vector2I, BattleCellState> rootCells = _previewBacking.RootState._cellsByCoord;
            foreach (Vector2I coord in rootCells.Keys)
            {
                if (!_previewBacking.RemovedCellCoords.Contains(coord))
                    results.Add(coord);
            }
            foreach (Vector2I coord in _cellsByCoord.Keys)
            {
                if (!rootCells.ContainsKey(coord))
                    results.Add(coord);
            }
        }
        if (sorted)
        {
            results.Sort((left, right) =>
            {
                int yCompare = left.Y.CompareTo(right.Y);
                return yCompare != 0 ? yCompare : left.X.CompareTo(right.X);
            });
        }
        return results;
    }

    internal IEnumerable<BattleUnitState> EnumerateUnitsReadOnly(bool snapshotMembership = true)
    {
        if (_previewBacking == null)
        {
            foreach (BattleUnitState unit in _unitsById.Values)
                if (unit != null) yield return unit;
            yield break;
        }
        // Some preview consumers materialize or remove units while iterating.
        // Pure scans can avoid the temporary ID list.
        if (snapshotMembership)
        {
            foreach (StringName id in GetUnitIdsTyped())
                if (TryResolveUnitReadOnly(id, out BattleUnitState unit)) yield return unit;
            yield break;
        }
        if (_previewBacking.RootState == null || _previewBacking.UnitsClearedFromRoot)
        {
            foreach ((StringName id, BattleUnitState unit) in _unitsById)
            {
                if (id?.IsEmpty == false && unit != null
                    && !_previewBacking.RemovedUnitIds.Contains(id))
                    yield return unit;
            }
            yield break;
        }
        _previewBacking.VerifyBorrowEpoch();
        Dictionary<StringName, BattleUnitState> rootUnits = _previewBacking.RootState._unitsById;
        foreach ((StringName id, BattleUnitState rootUnit) in rootUnits)
        {
            if (id?.IsEmpty != false || _previewBacking.RemovedUnitIds.Contains(id))
                continue;
            BattleUnitState unit = _unitsById.GetValueOrDefault(id, rootUnit);
            if (unit != null)
                yield return unit;
        }
        foreach ((StringName id, BattleUnitState unit) in _unitsById)
        {
            if (id?.IsEmpty == false && unit != null && !rootUnits.ContainsKey(id)
                && !_previewBacking.RemovedUnitIds.Contains(id))
                yield return unit;
        }
    }

    internal IEnumerable<BattleUnitState> EnumerateAliveUnitsReadOnly()
    {
        foreach (BattleUnitState unit in EnumerateUnitsReadOnly())
        {
            if (unit.IsAlive())
                yield return unit;
        }
    }

    internal IEnumerable<BattleCellEntry> EnumerateCellEntriesReadOnly()
    {
        if (_previewBacking == null)
        {
            foreach ((Vector2I coord, BattleCellState cell) in _cellsByCoord)
            {
                if (cell != null)
                    yield return new BattleCellEntry(coord, cell);
            }
            yield break;
        }
        foreach (Vector2I coord in GetCellCoordsTyped())
        {
            if (TryResolveCellReadOnly(coord, out BattleCellState cell) && cell != null)
                yield return new BattleCellEntry(coord, cell);
        }
    }

    internal IEnumerable<BattleUnitReadView> EnumerateUnitViews()
    {
        foreach (StringName unitId in GetUnitIdsTyped())
            yield return BattleUnitReadView.ForOwner(this, unitId);
    }

    internal IEnumerable<BattleUnitReadView> EnumerateAliveUnitViews()
    {
        foreach (StringName unitId in GetUnitIdsTyped())
        {
            if (TryResolveUnitReadOnly(unitId, out BattleUnitState unit) && unit != null && unit.IsAlive())
                yield return BattleUnitReadView.ForOwner(this, unitId, requireAlive: true);
        }
    }

    internal IEnumerable<BattleCellReadView> EnumerateCellViews()
    {
        foreach (Vector2I coord in GetCellCoordsTyped())
            yield return BattleCellReadView.ForOwner(this, coord);
    }

    internal void AppendModifiedAndDeletedUnitIdsTo(HashSet<StringName> keys)
    {
        foreach (StringName unitId in _unitsById.Keys)
        {
            if (unitId?.IsEmpty == false)
                keys.Add(unitId);
        }
        if (_previewBacking != null)
        {
            foreach (StringName removedId in _previewBacking.RemovedUnitIds)
            {
                if (removedId?.IsEmpty == false)
                    keys.Add(removedId);
            }
        }
    }

    internal IReadOnlyList<Vector2I> CollectModifiedAndDeletedCellCoords()
    {
        var keys = new HashSet<Vector2I>();
        foreach (Vector2I coord in _cellsByCoord.Keys)
            keys.Add(coord);
        if (_previewBacking != null)
        {
            foreach (Vector2I removedCoord in _previewBacking.RemovedCellCoords)
                keys.Add(removedCoord);
        }
        var result = new List<Vector2I>(keys);
        result.Sort((left, right) =>
        {
            int yCompare = left.Y.CompareTo(right.Y);
            return yCompare != 0 ? yCompare : left.X.CompareTo(right.X);
        });
        return result;
    }

    private int ComputeLogicalUnitCount()
    {
        if (_previewBacking == null || _previewBacking.UnitsClearedFromRoot || _previewBacking.RootState == null)
            return _unitsById.Count;
        _previewBacking.VerifyBorrowEpoch();
        Dictionary<StringName, BattleUnitState> rootUnits = _previewBacking.RootState._unitsById;
        int count = rootUnits.Count;
        foreach (StringName removedId in _previewBacking.RemovedUnitIds)
        {
            if (rootUnits.ContainsKey(removedId))
                count--;
        }
        foreach (StringName localId in _unitsById.Keys)
        {
            if (!rootUnits.ContainsKey(localId))
                count++;
        }
        return count;
    }

    private int ComputeLogicalCellCount()
    {
        if (_previewBacking == null || _previewBacking.CellsClearedFromRoot || _previewBacking.RootState == null)
            return _cellsByCoord.Count;
        _previewBacking.VerifyBorrowEpoch();
        Dictionary<Vector2I, BattleCellState> rootCells = _previewBacking.RootState._cellsByCoord;
        int count = rootCells.Count;
        foreach (Vector2I removedCoord in _previewBacking.RemovedCellCoords)
        {
            if (rootCells.ContainsKey(removedCoord))
                count--;
        }
        foreach (Vector2I localCoord in _cellsByCoord.Keys)
        {
            if (!rootCells.ContainsKey(localCoord))
                count++;
        }
        return count;
    }

    private int ComputeLogicalCellColumnCount()
    {
        if (_previewBacking == null || _previewBacking.CellColumnsClearedFromRoot || _previewBacking.RootState == null)
            return _cellColumns.Count;
        _previewBacking.VerifyBorrowEpoch();
        Dictionary<Vector2I, List<BattleCellState>> rootColumns = _previewBacking.RootState._cellColumns;
        int count = rootColumns.Count;
        foreach (Vector2I removedCoord in _previewBacking.RemovedCellColumnCoords)
        {
            if (rootColumns.ContainsKey(removedCoord))
                count--;
        }
        foreach (Vector2I localCoord in _cellColumns.Keys)
        {
            if (!rootColumns.ContainsKey(localCoord))
                count++;
        }
        return count;
    }

    private BattleBarrierStore GetLayeredBarrierStoreReadSource()
    {
        if (_previewBacking != null && !_previewBacking.BarriersPrivatized && _previewBacking.RootState != null)
        {
            _previewBacking.VerifyBorrowEpoch();
            return _previewBacking.RootState._layeredBarrierStore;
        }
        return _layeredBarrierStore;
    }

    private void EnsureLayeredBarriersPrivatized()
    {
        if (_previewBacking == null || _previewBacking.BarriersPrivatized)
            return;
        _previewBacking.BarriersPrivatized = true;
        if (_previewBacking.RootState == null)
            return;
        _previewBacking.VerifyBorrowEpoch();
        _layeredBarrierStore.ReplaceWith(_previewBacking.RootState._layeredBarrierStore.SnapshotEntries());
    }

    internal IReadOnlyList<StringName> GetLayeredBarrierSortedKeysReadOnly() =>
        GetLayeredBarrierStoreReadSource().SortedKeys();

    internal IReadOnlyList<KeyValuePair<StringName, BattleBarrierInstanceState>>
        SnapshotLayeredBarrierEntriesReadOnly() =>
        GetLayeredBarrierStoreReadSource().SnapshotEntries();

    private List<BattleEquipmentTargetMarkState> GetEquipmentTargetMarksReadSource()
    {
        if (
            _previewBacking != null
            && !_previewBacking.EquipmentTargetMarksPrivatized
            && _previewBacking.RootState != null
        )
        {
            _previewBacking.VerifyBorrowEpoch();
            return _previewBacking.RootState._equipmentTargetMarks;
        }
        return _equipmentTargetMarks;
    }

    private void EnsureEquipmentTargetMarksPrivatized()
    {
        if (_previewBacking == null || _previewBacking.EquipmentTargetMarksPrivatized)
            return;
        _previewBacking.EquipmentTargetMarksPrivatized = true;
        if (_previewBacking.RootState == null)
            return;
        _previewBacking.VerifyBorrowEpoch();
        _equipmentTargetMarks.Clear();
        foreach (BattleEquipmentTargetMarkState mark in _previewBacking.RootState._equipmentTargetMarks)
        {
            if (mark?.IsValid == true)
                _equipmentTargetMarks.Add(mark.DuplicateState());
        }
    }

    private List<BattleTemporaryEdgeFeatureState> GetTemporaryEdgeFeaturesReadSource()
    {
        if (
            _previewBacking != null
            && !_previewBacking.TemporaryEdgeFeaturesPrivatized
            && _previewBacking.RootState != null
        )
        {
            _previewBacking.VerifyBorrowEpoch();
            return _previewBacking.RootState._temporaryEdgeFeatures;
        }
        return _temporaryEdgeFeatures;
    }

    private void EnsureTemporaryEdgeFeaturesPrivatized()
    {
        if (_previewBacking == null || _previewBacking.TemporaryEdgeFeaturesPrivatized)
            return;
        _previewBacking.TemporaryEdgeFeaturesPrivatized = true;
        if (_previewBacking.RootState == null)
            return;
        _previewBacking.VerifyBorrowEpoch();
        _temporaryEdgeFeatures.Clear();
        int maxSequence = 0;
        foreach (BattleTemporaryEdgeFeatureState feature in _previewBacking.RootState._temporaryEdgeFeatures)
        {
            if (feature?.IsValid != true)
                continue;
            BattleTemporaryEdgeFeatureState copy = feature.DuplicateState();
            _temporaryEdgeFeatures.Add(copy);
            if (copy.Sequence > maxSequence)
                maxSequence = copy.Sequence;
        }
        _next_temporary_edge_feature_sequence = Math.Max(maxSequence + 1, 1);
    }

    private void CaptureBorrowedTemporaryEdgeWatches()
    {
        if (_previewBacking == null)
            return;
        List<BattleTemporaryEdgeFeatureState> features = GetTemporaryEdgeFeaturesReadSource();
        if (features == null || features.Count == 0)
        {
            _previewBacking.BorrowedTemporaryEdgeSources = null;
            _previewBacking.HasBorrowedTemporaryEdgeExpiryCheck = false;
            return;
        }
        var seenSources = new HashSet<StringName>();
        List<BorrowedTemporaryEdgeSourceWatch> watches = null;
        bool hasExpiry = false;
        foreach (BattleTemporaryEdgeFeatureState feature in features)
        {
            if (feature?.IsValid != true)
                continue;
            if (feature.ExpiresAtTu > 0)
                hasExpiry = true;
            if (feature.SourceUnitId != "" && seenSources.Add(feature.SourceUnitId))
            {
                bool isAlive =
                    TryResolveUnitReadOnly(feature.SourceUnitId, out BattleUnitState unit)
                    && unit != null
                    && unit.IsAlive();
                watches ??= new List<BorrowedTemporaryEdgeSourceWatch>();
                watches.Add(new BorrowedTemporaryEdgeSourceWatch(feature.SourceUnitId, isAlive));
            }
        }
        _previewBacking.BorrowedTemporaryEdgeSources = watches;
        _previewBacking.BorrowedTemporaryEdgeCheckTu = Math.Max(timeline?.current_tu ?? 0, 0);
        _previewBacking.HasBorrowedTemporaryEdgeExpiryCheck = hasExpiry;
    }

    internal bool EnsureSharedRuntimeEdgeFacesValid()
    {
        if (_sharedRuntimeEdgeFaces == null)
            return false;
        if (_previewBacking == null)
            return true;

        _previewBacking.VerifyBorrowEpoch();

        List<BorrowedTemporaryEdgeSourceWatch> watches = _previewBacking.BorrowedTemporaryEdgeSources;
        if (watches != null)
        {
            for (int index = 0; index < watches.Count; index++)
            {
                BorrowedTemporaryEdgeSourceWatch watch = watches[index];
                bool isNowAlive =
                    TryResolveUnitReadOnly(watch.SourceUnitId, out BattleUnitState unit)
                    && unit != null
                    && unit.IsAlive();
                if (isNowAlive != watch.WasAliveAtBorrow)
                {
                    InvalidateSharedRuntimeEdgeFaces();
                    return false;
                }
            }
        }

        if (_previewBacking.HasBorrowedTemporaryEdgeExpiryCheck)
        {
            int currentTu = Math.Max(timeline?.current_tu ?? 0, 0);
            if (currentTu != _previewBacking.BorrowedTemporaryEdgeCheckTu)
            {
                List<BattleTemporaryEdgeFeatureState> features = GetTemporaryEdgeFeaturesReadSource();
                foreach (BattleTemporaryEdgeFeatureState feature in features)
                {
                    if (feature?.IsValid != true)
                        continue;
                    bool expiredBefore = feature.IsExpired(_previewBacking.BorrowedTemporaryEdgeCheckTu);
                    bool expiredNow = feature.IsExpired(currentTu);
                    if (expiredBefore != expiredNow)
                    {
                        InvalidateSharedRuntimeEdgeFaces();
                        return false;
                    }
                }
            }
        }
        return true;
    }

    private void ClearSourceBoundStatusesOnOtherUnitsAfterRemoval(StringName removedUnitId)
    {
        if (_previewBacking == null)
        {
            foreach (BattleUnitState target in _unitsById.Values)
                target.ClearSourceBoundStatusesFromUnitTyped(removedUnitId);
            return;
        }
        // Clear on locally owned overlay units first.
        foreach (BattleUnitState localTarget in _unitsById.Values)
            localTarget?.ClearSourceBoundStatusesFromUnitTyped(removedUnitId);

        // For unprivatized root units, scan read-only and only privatize units that actually hold a status from removedUnitId.
        if (_previewBacking.UnitsClearedFromRoot || _previewBacking.RootState == null)
            return;
        _previewBacking.VerifyBorrowEpoch();
        List<StringName> rootIdsToPrivatize = null;
        foreach ((StringName unitId, BattleUnitState rootUnit) in _previewBacking.RootState._unitsById)
        {
            if (
                rootUnit == null
                || unitId == removedUnitId
                || _unitsById.ContainsKey(unitId)
                || _previewBacking.RemovedUnitIds.Contains(unitId)
            )
            {
                continue;
            }
            if (UnitHasSourceBoundStatusFromReadOnly(rootUnit, removedUnitId))
            {
                rootIdsToPrivatize ??= new List<StringName>();
                rootIdsToPrivatize.Add(unitId);
            }
        }
        if (rootIdsToPrivatize == null)
            return;
        foreach (StringName unitId in rootIdsToPrivatize)
        {
            GetUnitForWrite(unitId)?.ClearSourceBoundStatusesFromUnitTyped(removedUnitId);
        }
    }

    private static bool UnitHasSourceBoundStatusFromReadOnly(
        BattleUnitState unit,
        StringName sourceUnitId
    )
    {
        if (unit == null || sourceUnitId == "")
            return false;
        foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
        {
            if (
                status != null
                && status.remove_on_source_deactivated
                && status.source_provenance_unit_id == sourceUnitId
                && status.source_provenance_binding_id != ""
                && BattleEquipmentAbilitySourceState.ToSourceKind(
                    status.source_provenance_source_kind
                ) != EquipmentAbilitySourceKind.Unknown
            )
            {
                return true;
            }
        }
        return false;
    }

    private sealed class PreviewMergedCellReadOnlyDictionary
        : IReadOnlyDictionary<Vector2I, BattleCellState>
    {
        private readonly BattleState _owner;

        internal PreviewMergedCellReadOnlyDictionary(BattleState owner) => _owner = owner;

        public BattleCellState this[Vector2I key] =>
            TryGetValue(key, out BattleCellState value)
                ? value
                : throw new KeyNotFoundException($"Cell coordinate {key} not found.");

        public IEnumerable<Vector2I> Keys => _owner.GetCellCoordsTyped();

        public IEnumerable<BattleCellState> Values
        {
            get
            {
                foreach (BattleCellEntry entry in _owner.EnumerateCellEntriesReadOnly())
                    yield return entry.Cell;
            }
        }

        public int Count => _owner.CellCount;

        public bool ContainsKey(Vector2I key) => _owner.ContainsCell(key);

        public bool TryGetValue(Vector2I key, out BattleCellState value) =>
            _owner.TryResolveCellReadOnly(key, out value);

        public IEnumerator<KeyValuePair<Vector2I, BattleCellState>> GetEnumerator()
        {
            foreach (BattleCellEntry entry in _owner.EnumerateCellEntriesReadOnly())
                yield return new KeyValuePair<Vector2I, BattleCellState>(entry.Coord, entry.Cell);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class PreviewMergedUnitReadOnlyDictionary
        : IReadOnlyDictionary<StringName, BattleUnitState>
    {
        private readonly BattleState _owner;

        internal PreviewMergedUnitReadOnlyDictionary(BattleState owner) => _owner = owner;

        public BattleUnitState this[StringName key] =>
            TryGetValue(key, out BattleUnitState value)
                ? value
                : throw new KeyNotFoundException($"Unit id '{key}' not found.");

        public IEnumerable<StringName> Keys => _owner.GetUnitIdsTyped();

        public IEnumerable<BattleUnitState> Values => _owner.EnumerateUnitsReadOnly();

        public int Count => _owner.UnitCount;

        public bool ContainsKey(StringName key) => _owner.ContainsUnit(key);

        public bool TryGetValue(StringName key, out BattleUnitState value) =>
            _owner.TryResolveUnitReadOnly(key, out value);

        public IEnumerator<KeyValuePair<StringName, BattleUnitState>> GetEnumerator()
        {
            foreach (StringName unitId in _owner.GetUnitIdsTyped())
            {
                if (_owner.TryResolveUnitReadOnly(unitId, out BattleUnitState unit) && unit != null)
                    yield return new KeyValuePair<StringName, BattleUnitState>(unitId, unit);
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class PreviewMergedCellColumnReadOnlyDictionary
        : IReadOnlyDictionary<Vector2I, List<BattleCellState>>
    {
        private readonly BattleState _owner;

        internal PreviewMergedCellColumnReadOnlyDictionary(BattleState owner) => _owner = owner;

        public List<BattleCellState> this[Vector2I key] =>
            TryGetValue(key, out List<BattleCellState> value)
                ? value
                : throw new KeyNotFoundException($"Cell column coordinate {key} not found.");

        public IEnumerable<Vector2I> Keys
        {
            get
            {
                PreviewBackingState backing = _owner._previewBacking;
                if (backing == null || backing.CellColumnsClearedFromRoot || backing.RootState == null)
                {
                    foreach (Vector2I coord in _owner._cellColumns.Keys)
                        yield return coord;
                    yield break;
                }
                backing.VerifyBorrowEpoch();
                Dictionary<Vector2I, List<BattleCellState>> rootColumns = backing.RootState._cellColumns;
                foreach (Vector2I coord in rootColumns.Keys)
                {
                    if (!backing.RemovedCellColumnCoords.Contains(coord))
                        yield return coord;
                }
                foreach (Vector2I coord in _owner._cellColumns.Keys)
                {
                    if (!rootColumns.ContainsKey(coord))
                        yield return coord;
                }
            }
        }

        public IEnumerable<List<BattleCellState>> Values
        {
            get
            {
                foreach (Vector2I coord in Keys)
                {
                    if (_owner.TryResolveCellColumnReadOnly(coord, out List<BattleCellState> column))
                        yield return column;
                }
            }
        }

        public int Count => _owner.CellColumnCount;

        public bool ContainsKey(Vector2I key) => _owner.TryResolveCellColumnReadOnly(key, out _);

        public bool TryGetValue(Vector2I key, out List<BattleCellState> value) =>
            _owner.TryResolveCellColumnReadOnly(key, out value);

        public IEnumerator<KeyValuePair<Vector2I, List<BattleCellState>>> GetEnumerator()
        {
            foreach (Vector2I coord in Keys)
            {
                if (_owner.TryResolveCellColumnReadOnly(coord, out List<BattleCellState> column))
                    yield return new KeyValuePair<Vector2I, List<BattleCellState>>(coord, column);
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
