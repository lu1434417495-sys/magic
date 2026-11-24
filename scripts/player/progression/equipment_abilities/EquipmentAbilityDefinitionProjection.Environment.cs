using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentEnvironmentalModifierDefinition>
        ProjectEnvironmentalModifiers(
            IReadOnlyList<EquipmentEnvironmentalModifierImportModel> values
        )
    {
        var result = new List<EquipmentEnvironmentalModifierDefinition>();
        foreach (
            EquipmentEnvironmentalModifierImportModel value in
            values ?? Array.Empty<EquipmentEnvironmentalModifierImportModel>()
        )
        {
            result.Add(
                new EquipmentEnvironmentalModifierDefinition
                {
                    ModifierId = value.modifier_id,
                    ReplacementGroupId = value.replacement_group_id,
                    ConditionKind = value.condition_kind,
                    ConditionValue = value.condition_value,
                    ArmorClassBonus = value.armor_class_bonus,
                    AttackRollBonus = value.attack_roll_bonus,
                    IgnoreDimLightRangedPenalty = value.ignore_dim_light_ranged_penalty,
                }
            );
        }
        return result.AsReadOnly();
    }
}
