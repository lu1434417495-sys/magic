using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentCheckAuraDefinition> ProjectCheckAuras(
        IReadOnlyList<EquipmentCheckAuraImportModel> values)
    {
        var result = new List<EquipmentCheckAuraDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentCheckAuraImportModel>())
        {
            if (value == null) continue;
            result.Add(new EquipmentCheckAuraDefinition
            {
                AuraId = value.aura_id, ReplacementGroupId = value.replacement_group_id,
                Radius = value.radius, SelfOnly = value.self_only,
                AttackBonus = value.attack_bonus, SaveBonus = value.save_bonus,
                EnvironmentTag = value.environment_tag, RequiredStatusId = value.required_status_id,
                AttackTargetCreatureTags = CopyStringNames(value.attack_target_creature_tags),
                SaveTags = CopyStringNames(value.save_tags),
            });
        }
        return result.AsReadOnly();
    }
}
