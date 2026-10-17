using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Canonical local-light query. A timed terrain effect tagged "moonlight" is an emitter;
/// its power is the Manhattan illumination radius. Light is clipped by solid cells and
/// edge features that explicitly block line of sight.
/// </summary>
internal static class BattleLocalIlluminationRules
{
    internal static readonly StringName MoonlightEffectTag = "moonlight";

    internal static bool IsUnitMoonlit(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView unit
    )
    {
        if (state == null || grid == null || !unit.IsValid)
            return false;
        foreach (Vector2I coord in unit.GetOccupiedCoords())
            if (ResolveCellMoonlight(state, grid, coord).IsMoonlit)
                return true;
        return false;
    }

    internal static bool IsCellMoonlit(
        BattleState state,
        BattleGridService grid,
        Vector2I coord
    ) => ResolveCellMoonlight(state, grid, coord).IsMoonlit;

    internal static BattleLocalIlluminationResult ResolveCellMoonlight(
        BattleState state,
        BattleGridService grid,
        Vector2I coord
    )
    {
        if (state == null || grid == null || grid.GetCellState(state, coord) == null)
            return BattleLocalIlluminationResult.None;

        int currentTu = Math.Max(state.timeline?.current_tu ?? 0, 0);
        BattleLocalIlluminationResult winner = BattleLocalIlluminationResult.None;
        int winnerDistance = int.MaxValue;
        long winnerSequence = long.MaxValue;
        foreach (BattleState.BattleCellEntry entry in state.CellEntries())
        {
            BattleCellState sourceCell = entry.Cell;
            foreach (
                BattleTerrainEffectState effect in sourceCell?.timed_terrain_effects
                    ?? new List<BattleTerrainEffectState>()
            )
            {
                if (
                    effect == null
                    || !effect.IsActiveAt(currentTu)
                    || effect.power < 0
                    || !HasEffectTag(effect, MoonlightEffectTag)
                )
                {
                    continue;
                }

                int distance = BattleGridDistanceService.GetDistance(entry.Coord, coord);
                if (
                    distance > effect.power
                    || !HasClearLightLine(state, grid, entry.Coord, coord)
                )
                {
                    continue;
                }
                if (
                    distance > winnerDistance
                    || (
                        distance == winnerDistance
                        && effect.field_creation_sequence >= winnerSequence
                    )
                )
                {
                    continue;
                }
                winnerDistance = distance;
                winnerSequence = effect.field_creation_sequence;
                winner = new BattleLocalIlluminationResult(
                    BattleLocalIlluminationKind.Moonlight,
                    entry.Coord,
                    effect.field_instance_id,
                    effect.effect_id,
                    effect.power,
                    effect.GetRemainingTuAt(currentTu)
                );
            }
        }
        return winner;
    }

    private static bool HasEffectTag(
        BattleTerrainEffectState effect,
        StringName requiredTag
    )
    {
        foreach (StringName tag in effect?.effect_tags ?? new List<StringName>())
            if (tag == requiredTag)
                return true;
        return false;
    }

    private static bool HasClearLightLine(
        BattleState state,
        BattleGridService grid,
        Vector2I from,
        Vector2I to
    )
    {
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
                    !ClearLightStep(state, grid, current, x, to)
                    || !ClearLightStep(state, grid, current, y, to)
                    || !ClearLightStep(state, grid, x, diagonal, to)
                    || !ClearLightStep(state, grid, y, diagonal, to)
                )
                {
                    return false;
                }
                current = diagonal;
                ix++;
                iy++;
            }
            else
            {
                Vector2I next = current + (decision < 0 ? xStep : yStep);
                if (!ClearLightStep(state, grid, current, next, to))
                    return false;
                current = next;
                if (decision < 0)
                    ix++;
                else
                    iy++;
            }
        }
        return true;
    }

    private static bool ClearLightStep(
        BattleState state,
        BattleGridService grid,
        Vector2I from,
        Vector2I to,
        Vector2I finalCoord
    )
    {
        BattleCellState cell = grid.GetCellState(state, to);
        if (cell == null || (to != finalCoord && !cell.passable))
            return false;
        BattleEdgeFaceState edge = grid.GetEdgeFace(state, from, to);
        return edge?.feature_blocks_los != true;
    }
}
