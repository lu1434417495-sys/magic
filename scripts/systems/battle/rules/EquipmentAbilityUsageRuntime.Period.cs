using System;
using Godot;

internal static partial class EquipmentAbilityUsageRuntime
{
    internal static int GetRemainingPeriodUses(BattleUnitState unit, StringName instanceId,
        StringName usageKey, EquipmentAbilityUsagePeriodKind period, int maximum, int worldStep,
        BattleState battleState = null)
    {
        if (period == EquipmentAbilityUsagePeriodKind.None)
            return 0;
        if (unit == null || usageKey == "" || maximum <= 0)
            return 0;
        if (period == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            if (battleState != null)
            {
                if (instanceId == "")
                    return 0;
                return Math.Max(maximum - battleState.GetEquipmentPeriodUses(instanceId, usageKey), 0);
            }
            return Math.Max(unit.GetPerBattleChargeTyped(BuildPeriodChargeKey(instanceId, usageKey), maximum), 0);
        }
        int index = ResolvePeriodIndex(period, worldStep);
        EquipmentInstanceState instance = FindEquipmentInstance(unit, instanceId);
        if (index < 0 || instance == null)
            return 0;
        return Math.Max(maximum - GetUsedCount(instance, usageKey, period, index), 0);
    }

    internal static bool IsPeriodUseAvailable(BattleUnitState unit, StringName instanceId,
        StringName usageKey, EquipmentAbilityUsagePeriodKind period, int maximum, int worldStep,
        BattleState battleState = null)
    {
        if (period == EquipmentAbilityUsagePeriodKind.None)
            return maximum == 0;
        if (unit == null || usageKey == "" || maximum <= 0)
            return false;
        if (period == EquipmentAbilityUsagePeriodKind.PerBattle)
            return battleState != null
                ? instanceId != "" && battleState.GetEquipmentPeriodUses(instanceId, usageKey) < maximum
                : unit.GetPerBattleChargeTyped(BuildPeriodChargeKey(instanceId, usageKey), maximum) > 0;
        int index = ResolvePeriodIndex(period, worldStep);
        EquipmentInstanceState instance = FindEquipmentInstance(unit, instanceId);
        return index >= 0 && instance != null && GetUsedCount(instance, usageKey, period, index) < maximum;
    }

    internal static bool TryCommitPeriodUse(BattleUnitState unit, StringName instanceId,
        StringName usageKey, EquipmentAbilityUsagePeriodKind period, int maximum, int worldStep,
        BattleState battleState = null)
    {
        if (!IsPeriodUseAvailable(unit, instanceId, usageKey, period, maximum, worldStep, battleState))
            return false;
        if (period == EquipmentAbilityUsagePeriodKind.None)
            return true;
        if (period == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            if (battleState != null && !battleState.TryCommitEquipmentPeriodUse(instanceId, usageKey, maximum))
                return false;
            StringName key = BuildPeriodChargeKey(instanceId, usageKey);
            unit.SetPerBattleChargeTyped(key, battleState != null
                ? maximum - battleState.GetEquipmentPeriodUses(instanceId, usageKey)
                : unit.GetPerBattleChargeTyped(key, maximum) - 1);
            return true;
        }
        EquipmentInstanceState instance = FindEquipmentInstance(unit, instanceId);
        int index = ResolvePeriodIndex(period, worldStep);
        EquipmentAbilityUsagePeriodState usage = FindUsagePeriod(instance, usageKey, period, index);
        if (usage == null)
        {
            instance.ability_usage_periods.Add(new EquipmentAbilityUsagePeriodState
            {
                AbilityId = usageKey.ToString(), PeriodKind = ToPeriodKindText(period),
                PeriodIndex = index, UsedCount = 1,
            });
        }
        else
            usage.UsedCount = Math.Min(usage.UsedCount + 1, maximum);
        return true;
    }

    private static StringName BuildPeriodChargeKey(StringName instanceId, StringName usageKey) =>
        $"equipment_period::{instanceId}::{usageKey}";
}
