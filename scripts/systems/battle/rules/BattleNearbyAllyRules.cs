using System;
using Godot;

internal static class BattleNearbyAllyRules
{
    internal static bool HasEligibleMeleeSupport(
        BattleState state,
        BattleUnitState sourceUnit,
        int radius = 1
    ) => HasEligibleMeleeSupport(
        new BattleStateReadView(state),
        sourceUnit,
        radius
    );

    internal static bool HasEligibleMeleeSupport(
        BattleStateReadView state,
        BattleUnitReadView sourceUnit,
        int radius = 1
    )
    {
        if (!state.IsValid || !sourceUnit.IsValid || radius < 0)
            return false;
        foreach (BattleUnitReadView candidate in state.AliveUnits())
        {
            if (
                !candidate.IsValid
                || candidate.UnitId == sourceUnit.UnitId
                || candidate.FactionId != sourceUnit.FactionId
                || BattleStatusSemanticTable.IsHardControlled(candidate)
            )
            {
                continue;
            }
            if (GetDistanceBetweenUnits(sourceUnit, candidate) <= radius)
                return true;
        }
        return false;
    }

    private static int GetDistanceBetweenUnits(
        BattleUnitReadView first,
        BattleUnitReadView second
    )
    {
        int bestDistance = int.MaxValue;
        foreach (Vector2I firstCoord in first.GetOccupiedCoords())
        {
            foreach (Vector2I secondCoord in second.GetOccupiedCoords())
            {
                bestDistance = Math.Min(
                    bestDistance,
                    BattleGridDistanceService.GetDistance(firstCoord, secondCoord)
                );
            }
        }
        return bestDistance;
    }
}
