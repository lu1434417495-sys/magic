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
                Radius = value.radius, SelfOnly = value.self_only, ExcludeSourceUnit = value.exclude_source_unit,
                AttackBonus = value.attack_bonus, SaveBonus = value.save_bonus,
                ArmorClassBonus = value.armor_class_bonus, DamageReduction = value.damage_reduction,
                RequireLineOfSight = value.require_line_of_sight,
                RequireStationary = value.require_stationary,
                AttackTargetLowerCr = value.attack_target_lower_cr,
                HostileArmorClassPenalty = value.hostile_armor_class_penalty,
                HostileAttackPenalty = value.hostile_attack_penalty,
                HostileTargetLowerCr = value.hostile_target_lower_cr,
                EnvironmentTag = value.environment_tag, RequiredStatusId = value.required_status_id,
                AttackTargetCreatureTags = CopyStringNames(value.attack_target_creature_tags),
                HostileCreatureTags = CopyStringNames(value.hostile_creature_tags),
                DamageTags = CopyStringNames(value.damage_tags),
                SaveTags = CopyStringNames(value.save_tags),
            });
        }
        return result.AsReadOnly();
    }
}
