using Godot;

internal static class BattleConcealmentRules
{
    internal static bool IsInvisible(BattleUnitState actor) => actor?.IsAlive() == true
        && actor.ConcealmentState?.Invisible is { } source
        && source.ExpiresAtTu > actor.ConcealmentState.CurrentTu;

    internal static bool IsHidden(BattleUnitState actor) => actor?.IsAlive() == true
        && actor.ConcealmentState?.Hidden is { } source
        && source.ExpiresAtTu > actor.ConcealmentState.CurrentTu;

    internal static BattleConcealmentQualification CaptureQualification(BattleUnitState actor, StringName targetFaction)
    {
        bool discovered = actor?.ConcealmentState?.Observations.TryGetValue(targetFaction, out var memory) == true
            && memory.DiscoveredHidden;
        return new(IsHidden(actor) && !discovered, IsInvisible(actor));
    }

    internal static void Reveal(BattleUnitState actor)
    {
        if (actor?.ConcealmentState is not { } concealment) return;
        concealment.Hidden = null;
        concealment.Invisible = null;
        // Searches and sound clues are independent observations, never cleared by a refresh/reveal.
    }
}
