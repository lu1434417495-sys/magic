using Godot;

internal static class BattleConcealmentRules
{
    internal static bool IsInvisible(BattleUnitState actor, bool includeDefeated = false) => actor != null && (includeDefeated || actor.IsAlive())
        && actor.ConcealmentState?.Invisible is { } source
        && source.ExpiresAtTu > actor.ConcealmentState.CurrentTu;

    internal static bool IsHidden(BattleUnitState actor, bool includeDefeated = false) => actor != null && (includeDefeated || actor.IsAlive())
        && actor.ConcealmentState?.Hidden is { } source
        && source.ExpiresAtTu > actor.ConcealmentState.CurrentTu;

    internal static BattleConcealmentQualification CaptureQualification(BattleUnitState actor, StringName targetFaction,
        bool includeDefeated = false)
    {
        bool discovered = actor?.ConcealmentState?.Observations.TryGetValue(targetFaction, out var memory) == true
            && memory.DiscoveredHidden;
        return new(IsHidden(actor, includeDefeated) && !discovered, IsInvisible(actor, includeDefeated));
    }

    internal static BattleConcealmentQualification CaptureQualification(BattleState state, BattleGridService grid,
        BattleUnitState actor, BattleUnitState actualTarget)
    {
        if (actualTarget == null) return default;
        var factionQualification = CaptureQualification(actor, actualTarget.faction_id);
        bool invisible = factionQualification.Invisible
            && !BattleObservationRules.CanSeeInvisibleWithObservationSense(state, grid, actualTarget, actor);
        return new(factionQualification.HiddenUndetected, invisible);
    }

    internal static void Reveal(BattleUnitState actor)
    {
        if (actor?.ConcealmentState is not { } concealment) return;
        concealment.Hidden = null;
        concealment.Invisible = null;
        // Searches and sound clues are independent observations, never cleared by a refresh/reveal.
    }
}
