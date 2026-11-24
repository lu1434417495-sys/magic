using System;
using System.Collections.Generic;
using System.Linq;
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
    internal static bool HasRequiredOwnedStatus(BattleState state, BattleUnitState source,
        BattleEquipmentAbilitySourceReadView equipmentSource, EquipmentAbilityBindingDefinition binding,
        StringName requiredStatusId) => requiredStatusId == ""
            || RequiredOwnedStatusRemainingTu(state, source, equipmentSource, binding, requiredStatusId) > 0;

    internal static int RequiredOwnedStatusRemainingTu(BattleState state, BattleUnitState source,
        BattleEquipmentAbilitySourceReadView equipmentSource, EquipmentAbilityBindingDefinition binding,
        StringName requiredStatusId)
    {
        if (source == null || equipmentSource == null || binding == null || requiredStatusId == "") return 0;
        BattleStatusEffectState status = source.GetStatusEffect(requiredStatusId);
        if (status == null || status.stacks <= 0
            || status.source_provenance_unit_id != source.unit_id
            || status.source_provenance_binding_id != binding.BindingId
            || status.source_provenance_effective_key != equipmentSource.EffectiveInstanceKey
            || BattleEquipmentAbilitySourceState.ToSourceKind(status.source_provenance_source_kind)
                != equipmentSource.SourceKind) return 0;
        int now = state?.timeline?.current_tu ?? 0;
        foreach (EquipmentBoundStatus bound in source.EquipmentTemporalState.BoundStatuses.Values)
            if (bound.StatusId == requiredStatusId && bound.BindingId == binding.BindingId
                && bound.EffectiveKey == equipmentSource.EffectiveInstanceKey && bound.SourceKind == equipmentSource.SourceKind)
                return Math.Max(bound.ExpiresAtTu - now, 0);
        return 0;
    }

    internal static bool CoversTarget(BattleState state, BattleGridService grid, BattleUnitState source,
        BattleUnitState target, EquipmentCheckAuraDefinition aura)
    {
        if (source == null || target == null || aura == null
            || (aura.RequireStationary && !source.EquipmentDefenseState.Stationary)
            || BattleGridDistanceService.GetDistanceBetweenUnits(source, target) > aura.Radius) return false;
        if (!aura.RequireLineOfSight || source.unit_id == target.unit_id) return true;
        return BattleEquipmentDefenseRules.InReach(state, grid, source, target, aura.Radius);
    }

    internal static bool CoversCell(BattleState state, BattleGridService grid, BattleUnitState source,
        Vector2I cell, EquipmentCheckAuraDefinition aura)
    {
        if (state == null || grid == null || source?.IsAlive() != true || aura == null
            || (aura.RequireStationary && !source.EquipmentDefenseState.Stationary)
            || BattleGridDistanceService.GetDistanceFromUnitToCoord(source, cell) > aura.Radius) return false;
        bool sourceCell = source.GetOccupiedCoordsReadViewTyped().Contains(cell);
        if (aura.SelfOnly && !sourceCell || aura.ExcludeSourceUnit && sourceCell) return false;
        return !aura.RequireLineOfSight || sourceCell
            || BattleEquipmentDefenseRules.InReachToCell(state, grid, source, cell, aura.Radius);
    }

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

    internal static IReadOnlyList<BattleEquipmentCheckAuraBonus> SelectHighestPerSourceAndGroup(
        IEnumerable<BattleEquipmentCheckAuraBonus> values,
        int maximumSourcesPerGroup
    )
    {
        if (maximumSourcesPerGroup <= 0)
            return Array.Empty<BattleEquipmentCheckAuraBonus>();

        var perSource = new SortedDictionary<string, BattleEquipmentCheckAuraBonus>(StringComparer.Ordinal);
        foreach (BattleEquipmentCheckAuraBonus value in values ?? Array.Empty<BattleEquipmentCheckAuraBonus>())
        {
            if (value == null || value.Bonus <= 0 || value.ReplacementGroupId == ""
                || value.SourceUnitId == "")
            {
                continue;
            }
            string key = $"{value.ReplacementGroupId}\u001f{value.SourceUnitId}";
            if (!perSource.TryGetValue(key, out BattleEquipmentCheckAuraBonus previous)
                || value.Bonus > previous.Bonus
                || (value.Bonus == previous.Bonus && CompareSource(value, previous) < 0))
            {
                perSource[key] = value;
            }
        }

        var grouped = new SortedDictionary<string, List<BattleEquipmentCheckAuraBonus>>(
            StringComparer.Ordinal
        );
        foreach (BattleEquipmentCheckAuraBonus value in perSource.Values)
        {
            string group = value.ReplacementGroupId.ToString();
            if (!grouped.TryGetValue(group, out List<BattleEquipmentCheckAuraBonus> candidates))
            {
                candidates = new List<BattleEquipmentCheckAuraBonus>();
                grouped[group] = candidates;
            }
            candidates.Add(value);
        }

        var result = new List<BattleEquipmentCheckAuraBonus>();
        foreach (List<BattleEquipmentCheckAuraBonus> candidates in grouped.Values)
        {
            candidates.Sort((left, right) =>
            {
                int comparison = right.Bonus.CompareTo(left.Bonus);
                return comparison != 0 ? comparison : CompareSource(left, right);
            });
            for (int index = 0; index < candidates.Count && index < maximumSourcesPerGroup; index++)
                result.Add(candidates[index]);
        }
        return result.AsReadOnly();
    }

    private static int CompareSource(BattleEquipmentCheckAuraBonus a, BattleEquipmentCheckAuraBonus b)
    {
        int c = string.CompareOrdinal(a.SourceUnitId.ToString(), b.SourceUnitId.ToString());
        if (c != 0) return c;
        c = string.CompareOrdinal(a.BindingId.ToString(), b.BindingId.ToString());
        return c != 0 ? c : string.CompareOrdinal(a.AuraId.ToString(), b.AuraId.ToString());
    }
}
