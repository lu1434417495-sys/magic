using System;
using Godot;

internal static class BattleGridDistanceService
{
    public static int GetDistance(Vector2I first_coord, Vector2I second_coord)
    {
        return Math.Abs(first_coord.X - second_coord.X) + Math.Abs(first_coord.Y - second_coord.Y);
    }

    public static int GetDistanceFromUnitToCoord(
        BattleUnitState unit_state,
        Vector2I target_coord
    )
    {
        if (unit_state == null)
        {
            return 999999;
        }
        int bestDistance = 999999;
        foreach (
            Vector2I occupiedCoord in unit_state.GetOccupiedCoordsReadViewTyped()
        )
        {
            bestDistance = Math.Min(bestDistance, GetDistance(occupiedCoord, target_coord));
        }
        return bestDistance;
    }

    public static int GetDistanceBetweenUnits(
        BattleUnitState first_unit,
        BattleUnitState second_unit
    )
    {
        if (first_unit == null || second_unit == null)
        {
            return 999999;
        }
        int bestDistance = 999999;
        foreach (
            Vector2I firstCoord in first_unit.GetOccupiedCoordsReadViewTyped()
        )
        {
            foreach (
                Vector2I secondCoord in second_unit.GetOccupiedCoordsReadViewTyped()
            )
            {
                bestDistance = Math.Min(bestDistance, GetDistance(firstCoord, secondCoord));
            }
        }
        return bestDistance;
    }

    public static int GetDistanceFromUnitToFootprintAtAnchor(
        BattleUnitState unit_state,
        Vector2I target_anchor,
        Vector2I target_footprint_size
    )
    {
        if (unit_state == null)
        {
            return 999999;
        }
        int width = Math.Max(target_footprint_size.X, 1);
        int height = Math.Max(target_footprint_size.Y, 1);
        int bestDistance = 999999;
        foreach (
            Vector2I occupiedCoord in unit_state.GetOccupiedCoordsReadViewTyped()
        )
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bestDistance = Math.Min(
                        bestDistance,
                        GetDistance(
                            occupiedCoord,
                            target_anchor + new Vector2I(x, y)
                        )
                    );
                }
            }
        }
        return bestDistance;
    }

}
