using System;
using System.Collections.Generic;
using Godot;

internal static class BattleHealingRules
{
    internal static int CaptureWillpowerModifier(BattleUnitState source) =>
        Math.Clamp(source?.attribute_snapshot?.GetValue("willpower_modifier") ?? 0, 0, 8);

    internal static int ResolveScaledHealing(BattleUnitState source, BattleUnitState target, CombatEffectDefinition effect, int? frozenWillpower = null)
    {
        if (target == null || effect == null) return 0;
        int willpower = frozenWillpower ?? source?.EquipmentSpellCast?.FrozenWillpowerModifier ?? CaptureWillpowerModifier(source);
        long amount = BattleCombatEffectTargetRules.ResolveHealMaxHpPercentAmount(target, effect.HealMaxHpPercent)
            + (long)willpower * effect.HealWillpowerModifierCoefficient;
        return (int)Math.Clamp(amount, 1, int.MaxValue);
    }

    internal static int ResolveEffectiveDirectHealing(BattleUnitState source, BattleUnitState target, int amount, int? bonusOverride = null)
    {
        if (target?.IsAlive() != true) return 0;
        int bonus = bonusOverride ?? source?.EquipmentSpellCast?.DirectHealBonus() ?? 0;
        int amplified = (int)Math.Clamp((long)Math.Max(amount, 0) * (100 + bonus) / 100, 0, int.MaxValue);
        int adjusted = BattleStatusModifierRules.ApplyHealMultiplier(target, amplified, BattleHealingOriginKind.Direct);
        int maxHp = target.attribute_snapshot?.GetValue("hp_max") ?? 0;
        return Math.Min(adjusted, Math.Max(maxHp - target.GetCurrentHp(), 0));
    }

    // Selection is shared by execution and preview. Removing a selected status removes all
    // its source contributions atomically; protected aggregate entries remain untouched.
    internal static IReadOnlyList<StringName> SelectCleanseStatuses(BattleUnitState target, CombatEffectDefinition effect)
        => effect == null ? Array.Empty<StringName>() : SelectCleanseStatuses(target,
            effect.CleanseAllowedStatusIds, effect.CleanseExactStatusIds, effect.CleanseMaxStatusKinds);

    internal static IReadOnlyList<StringName> SelectCleanseStatuses(BattleUnitState target,
        IReadOnlyList<StringName> allowedStatusIds, bool exactStatusIds = false, int maxStatusKinds = 0)
    {
        var result = new List<StringName>();
        if (target == null) return result;
        IEnumerable<StringName> candidates = allowedStatusIds?.Count > 0
            ? allowedStatusIds : target.GetSortedStatusEffectIdsTyped();
        foreach (StringName id in candidates)
        {
            if (result.Contains(id) || (exactStatusIds
                ? !target.HasStatusEffect(id)
                : !BattleStatusSemanticTable.IsCleansableHarmfulStatusEntry(target.GetStatusEffect(id)))) continue;
            result.Add(id);
            if (maxStatusKinds > 0 && result.Count >= maxStatusKinds) break;
        }
        return result.AsReadOnly();
    }
}
