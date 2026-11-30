using System;
using System.Collections.Generic;
using Godot;

internal sealed record BattleSkillLineOfSightRay(
    Vector2I SourceCell,
    Vector2I TargetCell,
    IReadOnlyList<Vector2I> SupercoverCells
);

// Existing terrain/edge sight rule shared by blink approaches and facing-lock attacks.
// Layered effect barriers retain their separate canonical Bresenham/contact owner.
internal static class BattleSkillLineOfSightRules
{
    internal sealed class TargetLineCache
    {
        private readonly record struct CacheEntry(
            BattleOccupiedCoordReadView SourceCoords,
            BattleOccupiedCoordReadView TargetCoords,
            BattleGridService.SingleCellEntryCapability EntryCapability,
            bool Result
        );

        private readonly Dictionary<(BattleUnitState Source, BattleUnitState Target), CacheEntry> _entries = new();
        private BattleState _state;
        private BattleGridService _grid;
        private IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> _edgeFaces;
        private long _terrainRevision = long.MinValue;
        private Vector2I _mapSize;

        internal bool HasClearTargetLine(
            BattleState state,
            BattleGridService grid,
            BattleUnitState source,
            BattleUnitState target
        )
        {
            if (state == null || grid == null || source == null || target == null)
                return false;

            BattleOccupiedCoordReadView sourceCoords =
                source.GetOccupiedCoordsReadViewTyped();
            BattleOccupiedCoordReadView targetCoords =
                target.GetOccupiedCoordsReadViewTyped();
            if (sourceCoords.Count == 0 || targetCoords.Count == 0)
                return false;

            bool edgeGeometryWasDirty = state.runtime_edges_dirty;
            IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces = grid.GetRuntimeEdgeFacesReadOnly(state);
            EnsureCurrentGeometry(state, grid, edgeFaces, edgeGeometryWasDirty);
            BattleGridService.SingleCellEntryCapability entryCapability =
                BattleGridService.ResolveSingleCellEntryCapability(source);
            var key = (source, target);
            if (_entries.TryGetValue(key, out CacheEntry cached)
                && cached.EntryCapability == entryCapability
                && cached.SourceCoords.HasSameStorage(sourceCoords)
                && cached.TargetCoords.HasSameStorage(targetCoords))
            {
                return cached.Result;
            }

            bool result = BattleSkillLineOfSightRules.HasClearTargetLine(
                state,
                grid,
                edgeFaces,
                sourceCoords,
                targetCoords,
                entryCapability
            );
            // Bound retained pairs when units are repeatedly summoned and removed on the same terrain.
            long unitCount = state.UnitCount;
            if (_entries.Count >= unitCount * unitCount)
                _entries.Clear();
            _entries[key] = new CacheEntry(sourceCoords, targetCoords, entryCapability, result);
            return result;
        }

        private void EnsureCurrentGeometry(
            BattleState state,
            BattleGridService grid,
            IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
            bool edgeGeometryWasDirty
        )
        {
            if (!edgeGeometryWasDirty
                && ReferenceEquals(_state, state)
                && ReferenceEquals(_grid, grid)
                && ReferenceEquals(_edgeFaces, edgeFaces)
                && _terrainRevision == state.TerrainTopologyRevision
                && _mapSize == state.map_size)
                return;

            _entries.Clear();
            _state = state;
            _grid = grid;
            _edgeFaces = edgeFaces;
            _terrainRevision = state.TerrainTopologyRevision;
            _mapSize = state.map_size;
        }
    }

    internal static bool HasClearTargetLine(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView source,
        BattleUnitReadView target
    )
    {
        if (state == null || grid == null || !source.IsValid || !target.IsValid)
            return false;

        BattleOccupiedCoordReadView sourceCoords = source.GetOccupiedCoordsView();
        if (sourceCoords.Count == 0)
            return false;
        BattleOccupiedCoordReadView targetCoords = target.GetOccupiedCoordsView();
        if (targetCoords.Count == 0)
            return false;
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces =
            grid.GetRuntimeEdgeFacesReadOnly(state);
        BattleGridService.SingleCellEntryCapability entryCapability =
            BattleGridService.ResolveSingleCellEntryCapability(source);
        return HasClearTargetLine(
            state,
            grid,
            edgeFaces,
            sourceCoords,
            targetCoords,
            entryCapability
        );
    }

    private static bool HasClearTargetLine(
        BattleState state,
        BattleGridService grid,
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
        BattleOccupiedCoordReadView sourceCoords,
        BattleOccupiedCoordReadView targetCoords,
        BattleGridService.SingleCellEntryCapability entryCapability
    )
    {
        int sourceCount = sourceCoords.Count;
        int targetCount = targetCoords.Count;

        Vector2I mapSize = state.map_size;

        for (int i = 0; i < sourceCount; i++)
        {
            Vector2I from = sourceCoords[i];
            for (int j = 0; j < targetCount; j++)
            {
                if (
                    TraverseClearSegment(
                        state,
                        grid,
                        edgeFaces,
                        mapSize.X,
                        mapSize.Y,
                        entryCapability,
                        from,
                        targetCoords[j]
                    )
                )
                {
                    return true;
                }
            }
        }
        return false;
    }

    internal static IReadOnlyList<BattleSkillLineOfSightRay> EnumerateClearTargetLines(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView source,
        BattleUnitReadView target
    )
    {
        var result = new List<BattleSkillLineOfSightRay>();
        if (state == null || grid == null || !source.IsValid || !target.IsValid)
            return result;

        BattleOccupiedCoordReadView sourceCoords = source.GetOccupiedCoordsView();
        int sourceCount = sourceCoords.Count;
        if (sourceCount == 0)
            return result;

        BattleOccupiedCoordReadView targetCoords = target.GetOccupiedCoordsView();
        int targetCount = targetCoords.Count;
        if (targetCount == 0)
            return result;

        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces =
            grid.GetRuntimeEdgeFacesReadOnly(state);
        BattleGridService.SingleCellEntryCapability entryCapability =
            BattleGridService.ResolveSingleCellEntryCapability(source);
        Vector2I mapSize = state.map_size;

        if (sourceCount == 1 && targetCount == 1)
        {
            Vector2I from = sourceCoords[0];
            Vector2I to = targetCoords[0];
            if (
                TryBuildClearSegment(
                    state,
                    grid,
                    edgeFaces,
                    mapSize.X,
                    mapSize.Y,
                    entryCapability,
                    from,
                    to,
                    out List<Vector2I> cells
                )
            )
            {
                result.Add(new BattleSkillLineOfSightRay(from, to, cells));
            }
            return result;
        }

        List<Vector2I> sortedSource = sourceCount > 1 ? SortCoords(sourceCoords) : null;
        List<Vector2I> sortedTarget = targetCount > 1 ? SortCoords(targetCoords) : null;

        for (int i = 0; i < sourceCount; i++)
        {
            Vector2I from = sortedSource != null ? sortedSource[i] : sourceCoords[0];
            for (int j = 0; j < targetCount; j++)
            {
                Vector2I to = sortedTarget != null ? sortedTarget[j] : targetCoords[0];
                if (
                    TryBuildClearSegment(
                        state,
                        grid,
                        edgeFaces,
                        mapSize.X,
                        mapSize.Y,
                        entryCapability,
                        from,
                        to,
                        out List<Vector2I> cells
                    )
                )
                {
                    result.Add(new BattleSkillLineOfSightRay(from, to, cells));
                }
            }
        }
        return result;
    }

    internal static IReadOnlyList<BattleSkillLineOfSightRay> EnumerateClearTargetLines(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView source,
        Vector2I targetCell
    )
    {
        var result = new List<BattleSkillLineOfSightRay>();
        if (state == null || grid == null || !source.IsValid)
            return result;

        BattleOccupiedCoordReadView sourceCoords = source.GetOccupiedCoordsView();
        int sourceCount = sourceCoords.Count;
        if (sourceCount == 0)
            return result;

        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces =
            grid.GetRuntimeEdgeFacesReadOnly(state);
        BattleGridService.SingleCellEntryCapability entryCapability =
            BattleGridService.ResolveSingleCellEntryCapability(source);
        Vector2I mapSize = state.map_size;

        if (sourceCount == 1)
        {
            Vector2I from = sourceCoords[0];
            if (
                TryBuildClearSegment(
                    state,
                    grid,
                    edgeFaces,
                    mapSize.X,
                    mapSize.Y,
                    entryCapability,
                    from,
                    targetCell,
                    out List<Vector2I> cells
                )
            )
            {
                result.Add(new BattleSkillLineOfSightRay(from, targetCell, cells));
            }
            return result;
        }

        List<Vector2I> sortedSource = SortCoords(sourceCoords);
        for (int i = 0; i < sortedSource.Count; i++)
        {
            Vector2I from = sortedSource[i];
            if (
                TryBuildClearSegment(
                    state,
                    grid,
                    edgeFaces,
                    mapSize.X,
                    mapSize.Y,
                    entryCapability,
                    from,
                    targetCell,
                    out List<Vector2I> cells
                )
            )
            {
                result.Add(new BattleSkillLineOfSightRay(from, targetCell, cells));
            }
        }
        return result;
    }

    internal static bool HasClearLineFromCellToUnit(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView source,
        Vector2I from,
        BattleUnitReadView target
    )
    {
        if (state == null || grid == null || !source.IsValid || !target.IsValid)
            return false;

        BattleOccupiedCoordReadView targetCoords = target.GetOccupiedCoordsView();
        int targetCount = targetCoords.Count;
        if (targetCount == 0)
            return false;

        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces =
            grid.GetRuntimeEdgeFacesReadOnly(state);
        BattleGridService.SingleCellEntryCapability entryCapability =
            BattleGridService.ResolveSingleCellEntryCapability(source);
        Vector2I mapSize = state.map_size;

        for (int i = 0; i < targetCount; i++)
        {
            if (
                TraverseClearSegment(
                    state,
                    grid,
                    edgeFaces,
                    mapSize.X,
                    mapSize.Y,
                    entryCapability,
                    from,
                    targetCoords[i]
                )
            )
            {
                return true;
            }
        }
        return false;
    }

    private static bool TryBuildClearSegment(
        BattleState state,
        BattleGridService grid,
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
        int mapWidth,
        int mapHeight,
        BattleGridService.SingleCellEntryCapability entryCapability,
        Vector2I from,
        Vector2I to,
        out List<Vector2I> cells
    )
    {
        cells = new List<Vector2I> { from };
        if (
            TraverseClearSegment(
                state,
                grid,
                edgeFaces,
                mapWidth,
                mapHeight,
                entryCapability,
                from,
                to,
                cells
            )
        )
        {
            return true;
        }
        cells.Clear();
        return false;
    }

    private static bool TraverseClearSegment(
        BattleState state,
        BattleGridService grid,
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
        int mapWidth,
        int mapHeight,
        BattleGridService.SingleCellEntryCapability entryCapability,
        Vector2I from,
        Vector2I to,
        List<Vector2I> cells = null
    )
    {
        int cx = from.X;
        int cy = from.Y;
        int dx = Math.Abs(to.X - cx);
        int dy = Math.Abs(to.Y - cy);
        int sx = Math.Sign(to.X - cx);
        int sy = Math.Sign(to.Y - cy);
        int ix = 0;
        int iy = 0;
        while (ix < dx || iy < dy)
        {
            long decision = (1L + 2L * ix) * dy - (1L + 2L * iy) * dx;
            if (decision == 0)
            {
                int nx = cx + sx;
                int ny = cy + sy;
                if (
                    !ClearEdge(state, grid, edgeFaces, mapWidth, mapHeight, entryCapability, cx, cy, nx, cy)
                    || !ClearEdge(state, grid, edgeFaces, mapWidth, mapHeight, entryCapability, cx, cy, cx, ny)
                    || !ClearEdge(state, grid, edgeFaces, mapWidth, mapHeight, entryCapability, nx, cy, nx, ny)
                    || !ClearEdge(state, grid, edgeFaces, mapWidth, mapHeight, entryCapability, cx, ny, nx, ny)
                )
                    return false;
                if (cells != null)
                {
                    AppendUnique(cells, new Vector2I(nx, cy));
                    AppendUnique(cells, new Vector2I(cx, ny));
                    AppendUnique(cells, new Vector2I(nx, ny));
                }
                cx = nx;
                cy = ny;
                ix++;
                iy++;
            }
            else if (decision < 0)
            {
                int nx = cx + sx;
                if (!ClearEdge(state, grid, edgeFaces, mapWidth, mapHeight, entryCapability, cx, cy, nx, cy))
                    return false;
                if (cells != null)
                    AppendUnique(cells, new Vector2I(nx, cy));
                cx = nx;
                ix++;
            }
            else
            {
                int ny = cy + sy;
                if (!ClearEdge(state, grid, edgeFaces, mapWidth, mapHeight, entryCapability, cx, cy, cx, ny))
                    return false;
                if (cells != null)
                    AppendUnique(cells, new Vector2I(cx, ny));
                cy = ny;
                iy++;
            }
        }
        return true;
    }

    private static bool ClearEdge(
        BattleState state,
        BattleGridService grid,
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
        int mapWidth,
        int mapHeight,
        BattleGridService.SingleCellEntryCapability entryCapability,
        int fromX,
        int fromY,
        int toX,
        int toY
    ) =>
        grid.CanCrossEdgeBetweenInCache(state, edgeFaces, fromX, fromY, toX, toY)
        && BattleGridService.CanFitSingleCellIgnoringOccupantsFast(
            state,
            mapWidth,
            mapHeight,
            toX,
            toY,
            entryCapability
        );

    private static List<Vector2I> SortCoords(BattleOccupiedCoordReadView coords)
    {
        int count = coords.Count;
        var result = new List<Vector2I>(count);
        for (int i = 0; i < count; i++)
            result.Add(coords[i]);
        result.Sort(CompareCoords);
        return result;
    }

    private static int CompareCoords(Vector2I left, Vector2I right)
    {
        int y = left.Y.CompareTo(right.Y);
        return y != 0 ? y : left.X.CompareTo(right.X);
    }

    private static void AppendUnique(List<Vector2I> cells, Vector2I coord)
    {
        if (!cells.Contains(coord))
            cells.Add(coord);
    }
}
