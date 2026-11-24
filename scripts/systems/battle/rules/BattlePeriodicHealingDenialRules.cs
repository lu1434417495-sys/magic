using System;

internal static class BattlePeriodicHealingDenialRules
{
    // A conservative, observable benefit: only the next already scheduled tick
    // of each currently active periodic recovery, never hypothetical healing skills.
    internal static int Estimate(
        BattleState state,
        BattleUnitState actor,
        BattleUnitState before,
        BattleUnitState after
    )
    {
        if (state == null || actor == null || before?.IsAlive() != true || after?.IsAlive() != true)
        {
            return 0;
        }
        using var grid = new BattleGridService();
        if (!BattleObservationRules.CanTarget(state, grid, actor, before))
        {
            return 0;
        }
        int now = BattleObservationRules.Now(state);
        int capacity = Math.Max(
            (after.attribute_snapshot?.GetValue("hp_max") ?? 0) - after.GetCurrentHp(),
            0
        );
        int denied = 0;
        foreach (BattleStatusEffectState status in before.GetStatusEffectsTyped())
        {
            if (
                status.PeriodicHealing is not BattlePeriodicHealingState healing
                || status.tick_interval_tu <= 0
                || status.next_tick_at_tu <= now
                || (healing.ExpiresAtTu >= 0 && status.next_tick_at_tu > healing.ExpiresAtTu)
            )
            {
                continue;
            }
            int tick = status.next_tick_at_tu;
            int common = Math.Min(
                GeneralMultiplierAt(before, tick - now),
                GeneralMultiplierAt(after, tick - now)
            );
            int previous = Math.Min(
                common,
                BattlePeriodicHealingSuppressionRules.ResolveMultiplier(
                    before,
                    healing.OriginKind,
                    tick
                )
            );
            int next = Math.Min(
                common,
                BattlePeriodicHealingSuppressionRules.ResolveMultiplier(
                    after,
                    healing.OriginKind,
                    tick
                )
            );
            denied += Math.Max(
                BattleStatusModifierRules.ApplyMultiplier(healing.Amount, previous)
                    - BattleStatusModifierRules.ApplyMultiplier(healing.Amount, next),
                0
            );
        }
        return Math.Min(denied, capacity);
    }

    private static int GeneralMultiplierAt(BattleUnitState unit, int elapsed)
    {
        int result = 100;
        foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
        {
            if (
                status.stacks > 0
                && (status.duration < 0 || status.duration > elapsed)
                && status.TryGetHealMultiplierPercentTyped(out int multiplier)
            )
            {
                result = Math.Min(result, multiplier);
            }
        }
        return result;
    }
}
