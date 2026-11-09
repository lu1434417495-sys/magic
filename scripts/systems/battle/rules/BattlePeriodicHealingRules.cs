using System;
using Godot;

internal static class BattlePeriodicHealingRules
{
    internal static bool IsPeriodicOrigin(BattleHealingOriginKind origin) =>
        origin is BattleHealingOriginKind.RegenerationTick or BattleHealingOriginKind.HealOverTimeTick;

    internal static bool AdvanceFrozenTimer(BattleStatusEffectState status, int elapsedTu)
    {
        if (elapsedTu <= 0 || status?.PeriodicHealing is not BattlePeriodicHealingState healing) return false;
        // Personal time is stopped: preserve both the remaining duration and the
        // partial interval already earned before stasis. Infinite regeneration
        // keeps its sentinel expiry while its next scheduled tick moves forward.
        status.PeriodicHealing = healing with
        {
            ExpiresAtTu = healing.ExpiresAtTu < 0 ? -1 : checked(healing.ExpiresAtTu + elapsedTu),
        };
        status.next_tick_at_tu = checked(status.next_tick_at_tu + elapsedTu);
        return true;
    }

    internal static bool Apply(BattleUnitState target, StringName statusId, StringName sourceUnitId,
        BattleHealingOriginKind origin, int amount, int currentTu, int durationTu, int tickIntervalTu)
    {
        if (target?.IsAlive() != true) return false;
        if (!IsPeriodicOrigin(origin) || amount <= 0 || currentTu < 0 || (durationTu != -1 && durationTu <= 0) || tickIntervalTu <= 0
            || ProgressionDataUtils.to_string_name(statusId) == "") throw new ArgumentException("Invalid periodic healing.");
        target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = statusId, source_unit_id = sourceUnitId, stacks = 1,
            duration = durationTu, tick_interval_tu = tickIntervalTu,
            next_tick_at_tu = checked(currentTu + tickIntervalTu),
            PeriodicHealing = new(origin, amount, currentTu, durationTu < 0 ? -1 : checked(currentTu + durationTu)),
        });
        return true;
    }

    // The caller advances status duration separately, after all due ticks. Suppressed healing
    // consumes its normal tick immediately: nothing accumulates to repay after the wound ends.
    internal static int Tick(BattleUnitState target, BattleStatusEffectState status, int previousTu, int currentTu)
    {
        if (target?.IsAlive() != true || status?.PeriodicHealing is not BattlePeriodicHealingState healing
            || currentTu <= previousTu || status.tick_interval_tu <= 0) return 0;
        if (status.next_tick_at_tu <= previousTu)
            status.next_tick_at_tu = checked(previousTu + status.tick_interval_tu);
        int restored = 0;
        int limit = healing.ExpiresAtTu < 0 ? currentTu : Math.Min(currentTu, healing.ExpiresAtTu);
        while (target.IsAlive() && status.next_tick_at_tu <= limit)
        {
            int amount = BattleStatusModifierRules.ApplyHealMultiplier(target, healing.Amount,
                healing.OriginKind, status.next_tick_at_tu);
            restored += target.ApplyHealing(amount, target.attribute_snapshot?.GetValue("hp_max") ?? 0);
            status.next_tick_at_tu = checked(status.next_tick_at_tu + status.tick_interval_tu);
        }
        target.SetStatusEffect(status);
        return restored;
    }
}
