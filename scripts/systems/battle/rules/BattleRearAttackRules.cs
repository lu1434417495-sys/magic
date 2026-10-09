using System;
using System.Collections.Generic;
using Godot;

internal sealed record BattleRearAttackPlan(bool Allowed, Vector2I Origin, Vector2I Destination, string Message)
{
    internal static BattleRearAttackPlan Denied(string message) =>
        new(false, new(-1, -1), new(-1, -1), message);
}

// A bounded blink corridor ignores intervening occupants, but never terrain, walls or barriers.
// The same read-only plan owns targeting, preview, AI and execution legality.
internal static class BattleRearAttackRules
{
    private static readonly Vector2I[] Directions =
        { Vector2I.Up, Vector2I.Left, Vector2I.Right, Vector2I.Down };

    internal static BattleRearAttackPlan BuildPlan(
        BattleState state, BattleGridService grid, BattleUnitReadView source,
        BattleUnitReadView target, SkillDefinition skill, bool movementBlocked,
        Vector2I? requiredDestination = null)
    {
        CombatRearAttackDefinition profile = skill?.CombatProfile?.RearAttack;
        if (profile == null || state == null || grid == null
            || !source.IsValid || !target.IsValid || !source.IsAlive || !target.IsAlive)
            return BattleRearAttackPlan.Denied("切入攻击的目标无效。");
        if (!BattleSkillTargetPlanRules._is_unit_valid_for_effect(source, target, BattleTypedNames.TargetFilterEnemy)
            || target.HasStatusEffect(BattleStatusSemanticTable.STATUS_TIME_STASIS))
            return BattleRearAttackPlan.Denied("切入攻击需要可攻击的敌方目标。");
        if (!BattleRangeService.UnitMatchesRequiredWeaponTypeIds(source, skill)
            || !BattleRangeService.UnitMatchesRequiredWeaponFamilies(source, skill))
            return BattleRearAttackPlan.Denied("当前武器不满足切入攻击要求。");

        int range = skill.CombatProfile.GetEffectiveRangeValue(source.GetKnownSkillLevel(skill.SkillId));
        if (range <= 0 || grid.GetDistanceBetweenUnits(source, target) > range)
            return BattleRearAttackPlan.Denied("目标超出切入攻击范围。");
        if (skill.CombatProfile.RequiresLos
            && !BattleSkillLineOfSightRules.HasClearTargetLine(state, grid, source, target))
            return BattleRearAttackPlan.Denied("墙体或不可通行地形遮挡了目标。");
        Vector2I origin = source.Coord;
        int originHeight = state.GetCell(origin).current_height;
        var queue = new Queue<(Vector2I Coord, int Steps)>();
        var visited = new HashSet<Vector2I> { origin };
        queue.Enqueue((origin, 0));
        Vector2I? best = null;
        int bestPriority = int.MaxValue;
        int bestDistance = int.MaxValue;
        while (queue.Count > 0)
        {
            (Vector2I coord, int steps) = queue.Dequeue();
            int distance = Math.Abs(coord.X - origin.X) + Math.Abs(coord.Y - origin.Y);
            int priority = LandingPriority(GetAttackSide(source, target, coord));
            if ((!requiredDestination.HasValue || coord == requiredDestination.Value)
                && IsLegalLanding(state, grid, source, target, coord, originHeight, profile)
                && (priority < bestPriority || priority == bestPriority
                    && (distance < bestDistance || distance == bestDistance
                        && (coord.Y < best.Value.Y || coord.Y == best.Value.Y && coord.X < best.Value.X))))
            {
                best = coord;
                bestPriority = priority;
                bestDistance = distance;
            }
            if (movementBlocked || steps >= range) continue;
            foreach (Vector2I direction in Directions)
            {
                Vector2I next = coord + direction;
                if (visited.Contains(next) || !CanTraverse(state, grid, source, coord, next, originHeight, profile))
                    continue;
                visited.Add(next);
                queue.Enqueue((next, steps + 1));
            }
        }
        return best.HasValue
            ? new(true, origin, best.Value, "")
            : BattleRearAttackPlan.Denied(movementBlocked
                ? "当前无法位移，且未处于可攻击的相邻位置。"
                : "范围内没有可攻击的相邻落点（受地形、墙体、屏障或占位限制）。");
    }

    internal static BattleAttackSide GetAttackSide(
        BattleUnitReadView source, BattleUnitReadView target, Vector2I destination) =>
        BattleFacingRules.GetAttackSide(destination * 2 + source.FootprintSize - Vector2I.One
            - BattleFacingRules.CenterTwice(target), target.Facing);

    internal static string SideLabel(BattleAttackSide side) => side switch
    {
        BattleAttackSide.Rear => "背面",
        BattleAttackSide.Side => "侧面",
        _ => "正面",
    };

    private static int LandingPriority(BattleAttackSide side) => side switch
    {
        BattleAttackSide.Rear => 0,
        BattleAttackSide.Side => 1,
        _ => 2,
    };

    private static bool IsLegalLanding(
        BattleState state, BattleGridService grid, BattleUnitReadView source,
        BattleUnitReadView target, Vector2I destination, int originHeight, CombatRearAttackDefinition profile)
    {
        if (!grid.CanPlaceFootprint(state, destination, source.FootprintSize,
                source.UnitId, source.UnsafeUnitForReadOnlyRules)) return false;
        if (BattleRangeService.GetWeaponAttackRange(source) < 1) return false;
        bool adjacent = false;
        foreach (Vector2I cell in grid.GetFootprintCoords(destination, source.FootprintSize))
        {
            if (Math.Abs(state.GetCell(cell).current_height - originHeight) > profile.MaximumHeightDelta)
                return false;
            foreach (Vector2I targetCell in target.GetOccupiedCoords())
            {
                if (Math.Abs(cell.X - targetCell.X) + Math.Abs(cell.Y - targetCell.Y) != 1) continue;
                // An adjacent target across a wall is not a reachable weapon target.
                if (grid.CanCrossEdgeBetween(state, cell, targetCell)
                    && !BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(state, grid,
                        source.UnsafeUnitForReadOnlyRules, destination, destination + targetCell - cell))
                    adjacent = true;
            }
        }
        return adjacent;
    }

    private static bool CanTraverse(
        BattleState state, BattleGridService grid, BattleUnitReadView source,
        Vector2I from, Vector2I to, int originHeight, CombatRearAttackDefinition profile)
    {
        if (!grid.CanFitFootprintIgnoringOccupants(state, to, source.FootprintSize, source.UnsafeUnitForReadOnlyRules)
            || BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(state, grid, source.UnsafeUnitForReadOnlyRules, from, to))
            return false;
        foreach (Vector2I cell in grid.GetFootprintCoords(from, source.FootprintSize))
        {
            Vector2I next = cell + to - from;
            BattleCellState nextCell = state.GetCell(next);
            if (nextCell == null || Math.Abs(nextCell.current_height - originHeight) > profile.MaximumHeightDelta
                || !grid.CanCrossEdgeBetween(state, cell, next)) return false;
        }
        return true;
    }

    internal static BattleUnitState ProjectSource(BattleUnitReadView source, Vector2I destination)
    {
        BattleUnitState projected = source.UnsafeUnitForReadOnlyRules.DuplicateForPreview();
        projected.SetAnchorCoord(destination);
        return projected;
    }
}
