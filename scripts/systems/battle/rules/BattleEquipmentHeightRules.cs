using System;

/// <summary>Conservative surface height queries shared by ranged equipment consumers.</summary>
internal static class BattleEquipmentHeightRules
{
    internal static bool HasMinimumHeightAdvantage(BattleState state, BattleUnitState source,
        BattleUnitState target, int minimum)
    {
        if (minimum <= 0) return true;
        if (state == null || source == null || target == null) return false;
        int sourceMinimum = int.MaxValue, targetMaximum = int.MinValue;
        foreach (var coord in source.GetOccupiedCoordsReadViewTyped())
        {
            var cell = state.GetCell(coord);
            if (cell == null) return false;
            sourceMinimum = Math.Min(sourceMinimum, cell.current_height);
        }
        foreach (var coord in target.GetOccupiedCoordsReadViewTyped())
        {
            var cell = state.GetCell(coord);
            if (cell == null) return false;
            targetMaximum = Math.Max(targetMaximum, cell.current_height);
        }
        return sourceMinimum != int.MaxValue && targetMaximum != int.MinValue
            && (long)sourceMinimum - targetMaximum >= minimum;
    }
}
