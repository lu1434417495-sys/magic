using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentMovingAreaDefinition> ProjectMovingAreas(IReadOnlyList<EquipmentMovingAreaImportModel> values)
    {
        var result = new List<EquipmentMovingAreaDefinition>();
        foreach (var v in values ?? Array.Empty<EquipmentMovingAreaImportModel>())
        {
            result.Add(new EquipmentMovingAreaDefinition
            {
                AreaId = v.area_id,
                ActivationSkillId = v.activation_skill_id,
                RequiredTraitId = v.required_trait_id,
                RequiredStatusId = v.required_status_id,
                ActivatedSourceStatusId = v.activated_source_status_id,
                ReplacementGroupId = v.replacement_group_id,
                Priority = v.priority,
                Radius = v.radius,
                DurationTu = v.duration_tu,
                ContactIntervalTu = v.contact_interval_tu,
                TargetTeamFilter = v.target_team_filter,
                DamageDiceCount = v.damage_dice_count,
                DamageDiceSides = v.damage_dice_sides,
                DamageTag = v.damage_tag,
                RequiresSave = v.requires_save,
                SaveAbility = v.save_ability,
                SaveTag = v.save_tag,
                SaveDcMode = v.save_dc_mode,
                SaveDcSourceAbility = v.save_dc_source_ability,
                SaveDcBonus = v.save_dc_bonus,
                HalfDamageOnSaveSuccess = v.half_damage_on_save_success,
                IgnoreHalfResistance = v.ignore_half_resistance,
                SaveFailureStatusId = v.save_failure_status_id,
                SaveFailureStatusDurationTu = v.save_failure_status_duration_tu,
                MovementCapacityDelta = v.movement_capacity_delta,
                SourceArmorClassBonus = v.source_armor_class_bonus,
            });
        }
        return result.AsReadOnly();
    }
}
