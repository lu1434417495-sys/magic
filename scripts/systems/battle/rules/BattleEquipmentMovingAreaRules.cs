using Godot;

internal static class BattleEquipmentMovingAreaRules
{
    internal static bool CoversTarget(
        BattleState state,
        BattleGridService grid,
        BattleUnitState source,
        BattleUnitState target,
        int radius
    ) =>
        radius >= 0
        && BattleEquipmentDefenseRules.InReach(state, grid, source, target, radius);

    // Presentation and legality share the same complete-footprint distance, terrain
    // line and layered projected-effect barrier owner as runtime target contacts.
    internal static bool CoversCell(
        BattleState state,
        BattleGridService grid,
        BattleUnitState source,
        Vector2I cell,
        int radius
    )
    {
        if (
            state == null
            || grid == null
            || source?.IsAlive() != true
            || radius < 0
            || BattleGridDistanceService.GetDistanceFromUnitToCoord(source, cell) > radius
        )
        {
            return false;
        }

        return BattleEquipmentDefenseRules.InReachToCell(
            state,
            grid,
            source,
            cell,
            radius
        );
    }
}
