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
    internal static bool HasClearTargetLine(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView source,
        BattleUnitReadView target
    ) => EnumerateClearTargetLines(state, grid, source, target).Count > 0;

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

        List<Vector2I> sourceCells = SortCoords(source.GetOccupiedCoords());
        List<Vector2I> targetCells = SortCoords(target.GetOccupiedCoords());
        foreach (Vector2I from in sourceCells)
        foreach (Vector2I to in targetCells)
        {
            if (TryBuildClearSegment(state, grid, source, from, to, out List<Vector2I> cells))
                result.Add(new BattleSkillLineOfSightRay(from, to, cells));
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
        foreach (Vector2I from in SortCoords(source.GetOccupiedCoords()))
        {
            if (TryBuildClearSegment(state, grid, source, from, targetCell, out List<Vector2I> cells))
                result.Add(new BattleSkillLineOfSightRay(from, targetCell, cells));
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
        foreach (Vector2I to in SortCoords(target.GetOccupiedCoords()))
            if (TryBuildClearSegment(state, grid, source, from, to, out _))
                return true;
        return false;
    }

    private static bool TryBuildClearSegment(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView source,
        Vector2I from,
        Vector2I to,
        out List<Vector2I> cells
    )
    {
        cells = new List<Vector2I> { from };
        Vector2I current = from;
        int dx = Math.Abs(to.X - from.X);
        int dy = Math.Abs(to.Y - from.Y);
        Vector2I xStep = new(Math.Sign(to.X - from.X), 0);
        Vector2I yStep = new(0, Math.Sign(to.Y - from.Y));
        int ix = 0;
        int iy = 0;
        while (ix < dx || iy < dy)
        {
            long decision = (1L + 2L * ix) * dy - (1L + 2L * iy) * dx;
            if (decision == 0)
            {
                Vector2I x = current + xStep;
                Vector2I y = current + yStep;
                Vector2I diagonal = x + yStep;
                if (
                    !ClearEdge(state, grid, source, current, x)
                    || !ClearEdge(state, grid, source, current, y)
                    || !ClearEdge(state, grid, source, x, diagonal)
                    || !ClearEdge(state, grid, source, y, diagonal)
                )
                {
                    cells.Clear();
                    return false;
                }
                AppendUnique(cells, x);
                AppendUnique(cells, y);
                AppendUnique(cells, diagonal);
                current = diagonal;
                ix++;
                iy++;
            }
            else
            {
                Vector2I next = current + (decision < 0 ? xStep : yStep);
                if (!ClearEdge(state, grid, source, current, next))
                {
                    cells.Clear();
                    return false;
                }
                AppendUnique(cells, next);
                current = next;
                if (decision < 0)
                    ix++;
                else
                    iy++;
            }
        }
        return true;
    }

    private static bool ClearEdge(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView source,
        Vector2I from,
        Vector2I to
    ) =>
        grid.CanCrossEdgeBetween(state, from, to)
        && grid.CanFitFootprintIgnoringOccupants(
            state,
            to,
            Vector2I.One,
            source.UnsafeUnitForReadOnlyRules
        );

    private static List<Vector2I> SortCoords(IReadOnlyList<Vector2I> coords)
    {
        var result = coords == null ? new List<Vector2I>() : new List<Vector2I>(coords);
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
