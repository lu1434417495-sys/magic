using System;

internal static class BattleRevivalRules
{
    internal static bool CanRevive(BattleState state, BattleUnitState target)
    {
        if (state == null || target == null || target.IsAlive()
            || !ReferenceEquals(state.GetUnit(target.unit_id), target)
            || (target.attribute_snapshot?.GetValue("hp_max") ?? 0) <= 0) return false;
        return new BattleGridService().CanPlaceUnit(state, target, target.GetAnchorCoord(), true);
    }

    internal static void CompleteRevival(BattleState state, BattleUnitState target, BattleRootDamageCommandState root = null)
    {
        if (state == null || target?.IsAlive() != true) return;
        BattleEquipmentRetargetRules.OnUnitRevived(state, target);
        root?.RemovePreyDeathsForTarget(target.unit_id);
        new BattleGridService().PlaceUnit(state, target, target.GetAnchorCoord(), true);
        target.SetCurrentAp(0);
        target.SetCurrentMovePoints(0);
        target.SetActionProgressTyped(0);
        while (state.timeline.ready_unit_ids.Contains(target.unit_id))
            state.timeline.ready_unit_ids.Remove(target.unit_id);
        // The normal timeline clock schedules the restored roster member once its
        // normal action threshold is reached. No battle-start hooks or charges reset.
    }
}
