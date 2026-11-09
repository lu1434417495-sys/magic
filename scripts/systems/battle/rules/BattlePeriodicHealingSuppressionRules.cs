using System;
using Godot;

internal static class BattlePeriodicHealingSuppressionRules
{
    internal static bool Apply(BattleUnitState target, StringName statusId, StringName sourceUnitId,
        string abilitySourceKey, int multiplierPercent, int currentTu, int durationTu = 120, string displayLabel = "")
    {
        if (target?.IsAlive() != true) return false;
        if (ProgressionDataUtils.to_string_name(statusId) == "" || ProgressionDataUtils.to_string_name(sourceUnitId) == ""
            || string.IsNullOrWhiteSpace(abilitySourceKey) || multiplierPercent < 0 || multiplierPercent > 100
            || currentTu < 0 || durationTu <= 0) throw new ArgumentException("Invalid periodic-healing suppression.");
        var status = target.GetStatusEffect(statusId)?.DuplicateState() ?? new BattleStatusEffectState
        {
            status_id = statusId, stacks = 1, counts_as_debuff_override = true, counts_as_debuff = true,
        };
        if (status.PeriodicHealing.HasValue || status.heal_multiplier_percent.HasValue || status.HasSourceContributionsTyped())
            throw new InvalidOperationException("Periodic suppression requires its own status entry.");
        status.SetPeriodicHealingSuppression(new(sourceUnitId.ToString(), abilitySourceKey, multiplierPercent,
            currentTu, checked(currentTu + durationTu)));
        int expiresAt = currentTu;
        foreach (var contribution in status.PeriodicHealingSuppressions)
            expiresAt = Math.Max(expiresAt, contribution.ExpiresAtTu);
        status.duration = expiresAt - currentTu;
        status.remove_on_source_deactivated = false;
        // This wound is independent after application; no source-lifecycle cleanup provenance.
        status.source_provenance_unit_id = "";
        status.source_provenance_source_kind = "";
        status.source_provenance_effective_key = "";
        status.source_provenance_binding_id = "";
        status.source_provenance_action_id = "";
        if (!string.IsNullOrWhiteSpace(displayLabel)) status.display_label = displayLabel;
        target.SetStatusEffect(status);
        return true;
    }

    internal static int ResolveMultiplier(BattleUnitState target, BattleHealingOriginKind origin, int currentTu)
    {
        if (target == null || !BattlePeriodicHealingRules.IsPeriodicOrigin(origin)) return 100;
        int result = 100;
        foreach (var status in target.GetStatusEffectsTyped())
            foreach (var contribution in status.PeriodicHealingSuppressions)
                if (contribution.IsActive(currentTu)) result = Math.Min(result, contribution.MultiplierPercent);
        return result;
    }

    internal static bool AdvanceAbsoluteClock(BattleUnitState target, int currentTu)
    {
        if (target == null || currentTu < 0) return false;
        bool changed = false;
        foreach (var status in target.GetStatusEffectsTyped())
        {
            if (status.PeriodicHealingSuppressions.Count == 0) continue;
            bool removed = status.RemoveExpiredPeriodicHealingSuppressions(currentTu);
            if (status.PeriodicHealingSuppressions.Count == 0)
            {
                target.EraseStatusEffect(status.status_id);
                changed = true;
                continue;
            }
            int expiresAt = currentTu;
            foreach (var contribution in status.PeriodicHealingSuppressions)
                expiresAt = Math.Max(expiresAt, contribution.ExpiresAtTu);
            int remaining = expiresAt - currentTu;
            if (removed || status.duration != remaining)
            {
                status.duration = remaining;
                target.SetStatusEffect(status);
                changed = true;
            }
        }
        return changed;
    }
}
