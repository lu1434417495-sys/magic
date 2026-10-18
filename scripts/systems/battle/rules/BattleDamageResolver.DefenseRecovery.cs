using System;

public partial class BattleDamageResolver
{
    internal int ResolveDefenseLowHpRecovery(
        BattleUnitState sourceUnit, BattleUnitState targetUnit, DamageResolutionContext context,
        int hpBeforeDamage, int actualHpDamage)
    {
        if (targetUnit?.IsAlive() != true || actualHpDamage <= 0
            || sourceUnit?.unit_id == targetUnit.unit_id)
            return 0;
        int maxHp = Math.Max(GetAttributeValue(targetUnit, AttributeService.ToStringName(AttributeIdKind.HpMax)), 0);
        if (maxHp <= 0)
            return 0;
        foreach (var source in BattleEquipmentDefenseRules.ActiveSources(targetUnit))
        {
            if (source.Profile is not EquipmentLowHpRecoveryDefenseDefinition recovery
                || (long)hpBeforeDamage * 100 < (long)maxHp * recovery.ThresholdPercent
                || (long)targetUnit.GetCurrentHp() * 100 >= (long)maxHp * recovery.ThresholdPercent
                || !EquipmentAbilityUsagePeriodKinds.TryParse(recovery.UsagePeriodKind, out var period))
                continue;
            int worldStep = context?.BattleState?.GetEnvironmentSnapshot().WorldStep ?? -1;
            if (!EquipmentAbilityUsageRuntime.TryCommitPeriodUse(targetUnit,
                source.SourceEquipmentInstanceId, recovery.UsageKey, period,
                recovery.MaxUsesPerPeriod, worldStep, context?.BattleState))
                continue;
            int beforeHealing = targetUnit.GetCurrentHp();
            int rolledHealing = context?.IsPreview == true
                ? PreviewDefenseRecovery(recovery.RecoveryDice, context.DamageRollMode)
                : RollDefenseRecovery(recovery.RecoveryDice);
            ApplyStatusCompletionHealing(targetUnit, rolledHealing);
            return Math.Max(targetUnit.GetCurrentHp() - beforeHealing, 0);
        }
        return 0;
    }

    protected virtual int RollDefenseRecovery(DiceExpressionDefinition dice)
    {
        if (dice == null) return 0;
        int total = dice.FlatBonus;
        foreach (var term in dice.Terms)
            for (int i = 0; i < term.DiceCount; i++)
                total += _roll_damage_die(term.DiceSides);
        return Math.Max(total, 0);
    }

    private static int PreviewDefenseRecovery(DiceExpressionDefinition dice, Godot.StringName rollMode)
    {
        if (dice == null) return 0;
        double total = dice.FlatBonus;
        foreach (var term in dice.Terms)
            // Healing is an independent roll opposing damage: the low-damage scenario
            // needs maximum healing, and the high-damage scenario minimum healing.
            total += Math.Max(term.DiceCount, 0) * (rollMode == "minimum" ? Math.Max(term.DiceSides, 1)
                : rollMode == "maximum" ? 1
                : (Math.Max(term.DiceSides, 1) + 1) / 2.0);
        return (int)Math.Round(total, MidpointRounding.AwayFromZero);
    }
}
