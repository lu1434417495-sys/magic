using System;
using Godot;

/// <summary>
/// Whitelist grid/movement forwarding helpers taking SanitizedBattleView.
/// </summary>
internal static class BattleAiSanitizedGridBridge
{
    internal static BattleUnitState GetUnitAtCoord(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I coord
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null ? grid.GetUnitAtCoord(state, coord) : null;
    }

    internal static BattleUnitReadView GetUnitViewAtCoord(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I coord
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null ? grid.GetUnitViewAtCoord(state, coord) : default;
    }

    internal static bool CanPlaceUnit(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState unitState,
        Vector2I targetCoord,
        bool ignoreHeight = false
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && grid.CanPlaceUnit(state, unitState, targetCoord, ignoreHeight);
    }

    internal static bool CanPlaceUnit(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitReadView unitView,
        Vector2I targetCoord,
        bool ignoreHeight = false
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && grid.CanPlaceUnit(state, unitView, targetCoord, ignoreHeight);
    }

    internal static int GetUnitMoveCost(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState unitState,
        Vector2I targetCoord
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null
            ? grid.GetUnitMoveCost(state, unitState, targetCoord)
            : 1;
    }

    internal static int GetUnitMoveCost(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitReadView unitView,
        Vector2I targetCoord
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null
            ? grid.GetUnitMoveCost(state, unitView, targetCoord)
            : 1;
    }

    internal static BattleEdgeFaceState GetEdgeFace(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I fromCoord,
        Vector2I toCoord
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null
            ? grid.GetEdgeFace(state, fromCoord, toCoord)
            : null;
    }

    internal static bool CanCrossEdgeBetween(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I fromCoord,
        Vector2I toCoord
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && grid.CanCrossEdgeBetween(state, fromCoord, toCoord);
    }

    internal static bool CanUnitStepBetweenAnchors(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState unitState,
        Vector2I fromAnchor,
        Vector2I toAnchor,
        bool? ignoreUnitOccupants = null
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && grid.CanUnitStepBetweenAnchors(
                state,
                unitState,
                fromAnchor,
                toAnchor,
                ignoreUnitOccupants
            );
    }

    internal static long GetMovementGeometryRevision(SanitizedBattleView view) =>
        view.IsValid ? view.MovementGeometryRevision : 0;

    internal static void SetupMovementQuery(
        BattleMovementQueryService movementQuery,
        long battleEpoch,
        SanitizedBattleView view,
        BattleGridService grid,
        Func<StringName, Vector2I, Vector2I, int> moveCostProvider
    )
    {
        if (movementQuery == null)
            return;
        movementQuery.Setup(
            battleEpoch,
            BattleAiSanitizedBridge.UnwrapState(view),
            grid,
            moveCostProvider
        );
    }
}
