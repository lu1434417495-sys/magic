using System;
using System.Collections.Generic;
using Godot;

/// <summary>Read-only landing query shared by fatal execution and detached previews.</summary>
internal static class BattleSafeRescueRelocationRules
{
    internal static bool TryFind(BattleState state, BattleGridService grid, BattleUnitState unit,
        Vector2I origin, int radius, out Vector2I landing)
    {
        landing = origin;
        if (state == null || grid == null || unit?.IsAlive() != true || radius <= 0)
            return false;
        var candidates = new List<Vector2I>();
        for (int y = origin.Y - radius; y <= origin.Y + radius; y++)
            for (int x = origin.X - radius; x <= origin.X + radius; x++)
            {
                var coord = new Vector2I(x, y);
                int distance = grid.GetDistance(origin, coord);
                if (distance > 0 && distance <= radius)
                    candidates.Add(coord);
            }
        candidates.Sort((a, b) =>
        {
            int d = grid.GetDistance(origin, a).CompareTo(grid.GetDistance(origin, b));
            if (d != 0) return d;
            d = a.Y.CompareTo(b.Y);
            return d != 0 ? d : a.X.CompareTo(b.X);
        });
        foreach (var coord in candidates)
        {
            if (!grid.CanPlaceUnit(state, unit, coord, true)
                || BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(state, grid, unit, origin, coord))
                continue;
            bool unsafeLanding = false;
            foreach (var occupied in grid.GetUnitTargetCoords(unit, coord))
            {
                var cell = grid.GetCellState(state, occupied);
                if (cell == null || BattleTerrainRules.ToTerrainKind(cell.base_terrain) == BattleTerrainKind.Spike)
                {
                    unsafeLanding = true;
                    break;
                }
                foreach (var field in cell.timed_terrain_effects ?? new List<BattleTerrainEffectState>())
                {
                    if (field == null || !field.IsActiveAt(state.timeline?.current_tu ?? 0)) continue;
                    if ((field.effect_type == "damage" && field.power > 0)
                        || field.contact_damage_dice_count > 0 || field.contact_damage_flat_bonus > 0
                        || field.contact_timeline_damage_dice_count > 0
                        || field.contact_timeline_damage_flat_bonus > 0)
                    {
                        unsafeLanding = true;
                        break;
                    }
                }
                if (unsafeLanding) break;
                // The current battle state exposes no hidden-enemy layer: all live roster units
                // are public battle information. Do not substitute AI private knowledge here.
                foreach (var enemy in state.GetUnitsTyped())
                {
                    if (enemy?.IsAlive() != true || enemy == unit
                        || !BattleTargetTeamRules.IsUnitValidForFilter(unit, enemy, "enemy")
                        || !BattleRangeService.UnitHasMeleeWeapon(enemy)) continue;
                    if (grid.GetDistanceFromUnitToCoord(enemy, occupied) <= Math.Max(BattleRangeService.GetWeaponAttackRange(enemy), 1))
                    {
                        unsafeLanding = true;
                        break;
                    }
                }
                if (unsafeLanding) break;
            }
            if (!unsafeLanding)
            {
                landing = coord;
                return true;
            }
        }
        return false;
    }
}
