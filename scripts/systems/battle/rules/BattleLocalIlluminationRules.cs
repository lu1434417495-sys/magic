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
    private static readonly StringName EmptyStringName = new("");
    internal static readonly StringName MoonlightEffectTag = "moonlight";

    internal static BattleLocalIlluminationResult ResolveCellLight(BattleState state,
        BattleGridService grid, Vector2I coord)
    {
        if (BattleObservationRules.GetIllumination(state, grid, coord) != BattleIlluminationKind.Bright)
            return BattleLocalIlluminationResult.None;
        var equipment = BattleEquipmentIlluminationRules.ResolveCell(state, grid, coord);
        if (equipment.IsBright)
            return new(BattleLocalIlluminationKind.EquipmentLight, new(-1, -1), EmptyStringName, EmptyStringName, 0, 0);
        return ResolveCellMoonlight(state, grid, coord);
    }

    internal static bool IsUnitMoonlit(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView unit
    )
    {
        if (state == null || grid == null || !unit.IsValid)
            return false;
        BattleOccupiedCoordReadView coords = unit.GetOccupiedCoordsView();
        for (int i = 0; i < coords.Count; i++)
            if (ResolveCellMoonlight(state, grid, coords[i]).IsMoonlit)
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
        if (state == null || grid == null || grid.GetCellStateReadOnly(state, coord) == null)
            return BattleLocalIlluminationResult.None;

        int currentTu = Math.Max(state.timeline?.current_tu ?? 0, 0);
        BattleLocalIlluminationResult winner = BattleLocalIlluminationResult.None;
        int winnerDistance = int.MaxValue;
        long winnerSequence = long.MaxValue;
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces = null;
        foreach (BattleState.BattleCellEntry entry in state.EnumerateCellEntriesReadOnly())
        {
            List<BattleTerrainEffectState> effects = entry.Cell?.timed_terrain_effects;
            if (effects == null || effects.Count == 0)
            {
                continue;
            }
            for (int i = 0; i < effects.Count; i++)
            {
                BattleTerrainEffectState effect = effects[i];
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
                    || distance > winnerDistance
                    || (
                        distance == winnerDistance
                        && effect.field_creation_sequence >= winnerSequence
                    )
                )
                {
                    continue;
                }
                edgeFaces ??= grid.GetRuntimeEdgeFacesReadOnly(state);
                if (!HasClearLightLineCore(state, grid, edgeFaces, entry.Coord, coord, requireSameLayer: false))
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
        List<StringName> tags = effect?.effect_tags;
        if (tags == null || tags.Count == 0)
            return false;
        for (int i = 0; i < tags.Count; i++)
            if (tags[i] == requiredTag)
                return true;
        return false;
    }

    internal static bool HasClearLightLine(
        BattleState state,
        BattleGridService grid,
        Vector2I from,
        Vector2I to,
        bool requireSameLayer = false
    ) => HasClearLightLineCore(state, grid, null, from, to, requireSameLayer);

    private static bool HasClearLightLineCore(
        BattleState state,
        BattleGridService grid,
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
        Vector2I from,
        Vector2I to,
        bool requireSameLayer
    )
    {
        int cx = from.X;
        int cy = from.Y;
        int finalX = to.X;
        int finalY = to.Y;
        int dx = Math.Abs(finalX - cx);
        int dy = Math.Abs(finalY - cy);
        if (dx == 0 && dy == 0)
            return true;

        int? requiredLayer = requireSameLayer
            ? grid.GetCellStateReadOnly(state, from)?.stack_layer
            : null;
        edgeFaces ??= grid.GetRuntimeEdgeFacesReadOnly(state);
        int sx = Math.Sign(finalX - cx);
        int sy = Math.Sign(finalY - cy);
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
                    !ClearLightStep(state, grid, edgeFaces, cx, cy, nx, cy, finalX, finalY, requiredLayer)
                    || !ClearLightStep(state, grid, edgeFaces, cx, cy, cx, ny, finalX, finalY, requiredLayer)
                    || !ClearLightStep(state, grid, edgeFaces, nx, cy, nx, ny, finalX, finalY, requiredLayer)
                    || !ClearLightStep(state, grid, edgeFaces, cx, ny, nx, ny, finalX, finalY, requiredLayer)
                )
                {
                    return false;
                }
                cx = nx;
                cy = ny;
                ix++;
                iy++;
            }
            else if (decision < 0)
            {
                int nx = cx + sx;
                if (!ClearLightStep(state, grid, edgeFaces, cx, cy, nx, cy, finalX, finalY, requiredLayer))
                    return false;
                cx = nx;
                ix++;
            }
            else
            {
                int ny = cy + sy;
                if (!ClearLightStep(state, grid, edgeFaces, cx, cy, cx, ny, finalX, finalY, requiredLayer))
                    return false;
                cy = ny;
                iy++;
            }
        }
        return true;
    }

    private static bool ClearLightStep(
        BattleState state,
        BattleGridService grid,
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
        int fromX,
        int fromY,
        int toX,
        int toY,
        int finalX,
        int finalY,
        int? requiredLayer
    )
    {
        BattleCellState cell = grid.GetCellStateReadOnly(state, new Vector2I(toX, toY));
        if (cell == null || ((toX != finalX || toY != finalY) && !cell.passable)
            || (requiredLayer.HasValue && cell.stack_layer != requiredLayer.Value))
            return false;
        BattleEdgeFaceState edge = grid.GetEdgeFaceInCache(edgeFaces, fromX, fromY, toX, toY);
        return edge?.feature_blocks_los != true;
    }
}
