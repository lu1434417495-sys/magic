using System;
using System.Collections.Generic;
using Godot;

internal static class BattleEquipmentEnvironmentalModifierResolver
{
    private static readonly StringName ConditionAllOccupiedCellsTerrain =
        "all_occupied_cells_terrain";
    private static readonly StringName ConditionAnyOccupiedCellMoonlit =
        "any_occupied_cell_moonlit";
    private static readonly StringName ConditionBattleEnvironmentTag =
        "battle_environment_tag";

    internal static int ResolveArmorClassBonus(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView unit,
        IEnumerable<EquipmentAbilityBindingDefinition> activeBindings
    )
    {
        if (state == null || grid == null || !unit.IsValid)
            return 0;

        long ungroupedTotal = 0;
        var groupedMaximums = new Dictionary<StringName, int>();
        foreach (
            EquipmentEnvironmentalModifierDefinition modifier in
            EnumeratePassingModifiers(state, grid, unit, activeBindings)
        )
        {
            int bonus = Math.Max(modifier.ArmorClassBonus, 0);
            if (bonus <= 0)
                continue;
            if (modifier.ReplacementGroupId == "")
            {
                ungroupedTotal += bonus;
                continue;
            }
            if (
                !groupedMaximums.TryGetValue(modifier.ReplacementGroupId, out int current)
                || bonus > current
            )
            {
                groupedMaximums[modifier.ReplacementGroupId] = bonus;
            }
        }
        foreach (int groupedMaximum in groupedMaximums.Values)
            ungroupedTotal += groupedMaximum;
        return ungroupedTotal >= int.MaxValue ? int.MaxValue : (int)ungroupedTotal;
    }

    internal static bool IgnoresDimLightRangedPenalty(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView unit,
        IEnumerable<EquipmentAbilityBindingDefinition> activeBindings
    )
    {
        foreach (
            EquipmentEnvironmentalModifierDefinition modifier in
            EnumeratePassingModifiers(state, grid, unit, activeBindings)
        )
        {
            if (modifier.IgnoreDimLightRangedPenalty)
                return true;
        }
        return false;
    }

    internal static int ResolveAttackRollBonus(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView unit,
        IEnumerable<EquipmentAbilityBindingDefinition> activeBindings
    )
    {
        int total = 0;
        var groups = new Dictionary<StringName, int>();
        foreach (var modifier in EnumeratePassingModifiers(state, grid, unit, activeBindings))
        {
            int bonus = Math.Max(modifier.AttackRollBonus, 0);
            if (modifier.ReplacementGroupId == "") total += bonus;
            else groups[modifier.ReplacementGroupId] = Math.Max(groups.GetValueOrDefault(modifier.ReplacementGroupId), bonus);
        }
        foreach (int bonus in groups.Values) total += bonus;
        return total;
    }

    private static IEnumerable<EquipmentEnvironmentalModifierDefinition>
        EnumeratePassingModifiers(
            BattleState state,
            BattleGridService grid,
            BattleUnitReadView unit,
            IEnumerable<EquipmentAbilityBindingDefinition> activeBindings
        )
    {
        if (state == null || grid == null || !unit.IsValid || activeBindings == null)
            yield break;
        foreach (EquipmentAbilityBindingDefinition binding in activeBindings)
        {
            foreach (
                EquipmentEnvironmentalModifierDefinition modifier in
                binding?.GetProfiles<EquipmentEnvironmentalModifierDefinition>()
                    ?? Array.Empty<EquipmentEnvironmentalModifierDefinition>()
            )
            {
                if (modifier != null && ConditionPasses(state, grid, unit, modifier))
                    yield return modifier;
            }
        }
    }

    private static bool ConditionPasses(
        BattleState state,
        BattleGridService grid,
        BattleUnitReadView unit,
        EquipmentEnvironmentalModifierDefinition modifier
    )
    {
        if (modifier.ConditionKind == "always")
            return true;
        if (modifier.ConditionKind == ConditionAnyOccupiedCellMoonlit)
            return BattleLocalIlluminationRules.IsUnitMoonlit(state, grid, unit);
        if (modifier.ConditionKind == ConditionBattleEnvironmentTag)
            return modifier.ConditionValue != ""
                && state.GetEnvironmentSnapshot().HasGlobalTag(modifier.ConditionValue);
        if (modifier.ConditionKind != ConditionAllOccupiedCellsTerrain)
            return false;

        IReadOnlyList<Vector2I> occupiedCoords = unit.GetOccupiedCoords();
        if (modifier.ConditionValue == "" || occupiedCoords.Count == 0)
            return false;
        StringName expectedTerrain = BattleTerrainRules.NormalizeTerrainId(
            modifier.ConditionValue
        );
        foreach (Vector2I coord in occupiedCoords)
        {
            BattleCellState cell = grid.GetCellState(state, coord);
            if (
                cell == null
                || BattleTerrainRules.NormalizeTerrainId(cell.base_terrain)
                    != expectedTerrain
            )
            {
                return false;
            }
        }
        return true;
    }
}
