using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private const string EnvironmentalConditionAllOccupiedCellsTerrain =
        "all_occupied_cells_terrain";
    private const string EnvironmentalConditionAnyOccupiedCellMoonlit =
        "any_occupied_cell_moonlit";
    private const string EnvironmentalConditionBattleEnvironmentTag =
        "battle_environment_tag";

    private static void ValidateEnvironmentalModifiers(
        EquipmentAbilityBindingImportModel binding,
        List<string> errors
    )
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (
            EquipmentEnvironmentalModifierImportModel modifier in
            binding.environmental_modifiers
                ?? Array.Empty<EquipmentEnvironmentalModifierImportModel>()
        )
        {
            bool knownCondition = modifier != null
                && (
                    modifier.condition_kind == EnvironmentalConditionAllOccupiedCellsTerrain
                    || modifier.condition_kind == EnvironmentalConditionAnyOccupiedCellMoonlit
                    || modifier.condition_kind == EnvironmentalConditionBattleEnvironmentTag
                );
            bool conditionValueValid = modifier != null
                && (
                    modifier.condition_kind == EnvironmentalConditionAnyOccupiedCellMoonlit
                        ? modifier.condition_value == ""
                        : !string.IsNullOrWhiteSpace(modifier.condition_value)
                );
            bool hasOutcome = modifier != null
                && (
                    modifier.armor_class_bonus > 0
                    || modifier.ignore_dim_light_ranged_penalty
                );
            bool valid = modifier != null
                && !string.IsNullOrWhiteSpace(modifier.modifier_id)
                && ids.Add(modifier.modifier_id)
                && knownCondition
                && conditionValueValid
                && modifier.armor_class_bonus >= 0
                && modifier.armor_class_bonus <= 100
                && hasOutcome;
            if (!valid)
            {
                EquipmentAbilityContentRegistry.AddError(
                    errors,
                    "EQA_ENVIRONMENTAL_MODIFIER_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding)
                        + ".environmental_modifiers",
                    $"modifier {modifier?.modifier_id} requires a unique identity, a supported condition, and at least one bounded outcome"
                );
            }
        }
    }
}
