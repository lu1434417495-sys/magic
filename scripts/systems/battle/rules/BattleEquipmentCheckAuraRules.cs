using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentCheckAuraBonus
{
    internal StringName SourceUnitId { get; init; } = "";
    internal StringName BindingId { get; init; } = "";
    internal StringName AuraId { get; init; } = "";
    internal StringName ReplacementGroupId { get; init; } = "";
    internal int Bonus { get; init; }
}

internal interface IBattleEquipmentCheckAuraQuery
{
    IReadOnlyList<BattleEquipmentCheckAuraBonus> CollectSaveAuras(BattleEquipmentSaveModifierContext context);
}

internal static class BattleEquipmentCheckAuraRules
{
    internal static int CollectSaveBonus(BattleEquipmentSaveModifierContext context,
        IBattleEquipmentSaveModifierQuery query)
    {
        if (query is not IBattleEquipmentCheckAuraQuery auraQuery) return 0;
        int total = 0;
        foreach (var bonus in SelectHighestPerGroup(auraQuery.CollectSaveAuras(context)))
            total += bonus.Bonus;
        return total;
    }

    internal static IReadOnlyList<BattleEquipmentCheckAuraBonus> SelectHighestPerGroup(
        IEnumerable<BattleEquipmentCheckAuraBonus> values)
    {
        var selected = new SortedDictionary<string, BattleEquipmentCheckAuraBonus>(StringComparer.Ordinal);
        foreach (var value in values ?? Array.Empty<BattleEquipmentCheckAuraBonus>())
        {
            if (value == null || value.Bonus <= 0 || value.ReplacementGroupId == "") continue;
            string key = value.ReplacementGroupId.ToString();
            if (!selected.TryGetValue(key, out var previous) || value.Bonus > previous.Bonus
                || (value.Bonus == previous.Bonus && CompareSource(value, previous) < 0))
                selected[key] = value;
        }
        return new List<BattleEquipmentCheckAuraBonus>(selected.Values).AsReadOnly();
    }

    private static int CompareSource(BattleEquipmentCheckAuraBonus a, BattleEquipmentCheckAuraBonus b)
    {
        int c = string.CompareOrdinal(a.SourceUnitId.ToString(), b.SourceUnitId.ToString());
        if (c != 0) return c;
        c = string.CompareOrdinal(a.BindingId.ToString(), b.BindingId.ToString());
        return c != 0 ? c : string.CompareOrdinal(a.AuraId.ToString(), b.AuraId.ToString());
    }
}
