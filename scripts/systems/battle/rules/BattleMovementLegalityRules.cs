using Godot;

// Canonical movement control gate shared by ordinary, skill and prepared movement.
internal static class BattleMovementLegalityRules
{
    internal static bool IsMovementBlocked(BattleUnitState unit) => unit != null
        && (BattleCommandCategoryLockRules.MovementLocked(unit)
            || unit.HasStatusEffect("pinned") || unit.HasStatusEffect("rooted")
            || unit.HasStatusEffect("tendon_cut") || unit.HasStatusEffect("petrified")
            || unit.HasStatusEffect("paralyzed") || BattleTemporalStatusService.HasTimeStasis(unit));
}
