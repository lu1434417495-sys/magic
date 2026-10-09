using Godot;

internal static class BattleStatusApplicationRules
{
    internal static bool IgnoresReapplication(
        CombatEffectDefinition effect,
        BattleStatusEffectState existing
    ) => effect?.StatusReapplicationPolicy == CombatStatusReapplicationPolicy.IgnoreWhileActive
        && existing != null
        && existing.stacks > 0
        && existing.duration != 0;

    // A zero save DC means no saving throw, not immunity bypass.
    internal static bool IsImmune(BattleUnitState target, CombatEffectDefinition effect) =>
        target != null && effect != null && effect.SaveTag != ""
        && BattleSaveResolver.IsImmune(target, effect.SaveTag);

    internal static bool CanApply(
        BattleUnitState target,
        CombatEffectDefinition effect,
        StringName statusIdOverride = default
    )
    {
        if (target == null || effect == null || ((effect.LockFacing || effect.SkipTurn || effect.LockCounterattack) && !target.IsAlive()))
            return false;
        StringName statusId = statusIdOverride == default || statusIdOverride == ""
            ? effect.StatusId : statusIdOverride;
        return statusId != "" && !IsImmune(target, effect)
            && !IgnoresReapplication(effect, target.GetStatusEffect(statusId));
    }
}
