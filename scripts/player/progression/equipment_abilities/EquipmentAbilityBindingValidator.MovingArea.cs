using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateMovingAreas(
        EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context,
        List<string> errors
    )
    {
        if (binding?.moving_areas == null)
        {
            AddMovingAreaError(
                errors,
                "EQA_MOVING_AREA_LIST_MISSING",
                $"{EquipmentAbilityContentRegistry.BindingPath(binding)}.moving_areas",
                "moving_areas must be a non-null list"
            );
            return;
        }

        string bindingPath = EquipmentAbilityContentRegistry.BindingPath(binding);
        var areaIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (EquipmentMovingAreaImportModel area in binding.moving_areas)
        {
            string areaId = area?.area_id ?? "";
            string path = $"{bindingPath}.moving_areas[{areaId}]";
            if (area == null)
            {
                AddMovingAreaError(
                    errors,
                    "EQA_MOVING_AREA_NULL",
                    path,
                    "moving area entries must not be null"
                );
                continue;
            }

            if (string.IsNullOrWhiteSpace(area.area_id) || !areaIds.Add(area.area_id))
            {
                AddMovingAreaError(
                    errors,
                    "EQA_MOVING_AREA_ID_INVALID",
                    path + ".area_id",
                    "area_id must be non-empty and unique within the binding"
                );
            }

            ValidateMovingAreaActivationSkill(binding, area, context, path, errors);
            ValidateOptionalMovingAreaTrait(
                area.required_trait_id,
                context,
                path + ".required_trait_id",
                errors
            );
            ValidateOptionalMovingAreaStatus(
                area.required_status_id,
                context,
                path + ".required_status_id",
                errors
            );
            ValidateOptionalMovingAreaStatus(
                area.activated_source_status_id,
                context,
                path + ".activated_source_status_id",
                errors
            );

            bool basicShapeValid =
                !string.IsNullOrWhiteSpace(area.replacement_group_id)
                && area.priority >= 0
                && area.radius > 0
                && area.duration_tu > 0
                && area.contact_interval_tu > 0
                && area.damage_dice_count > 0
                && area.damage_dice_count <= 64
                && area.damage_dice_sides > 1
                && (long)area.damage_dice_count * area.damage_dice_sides <= 10_000
                && DamageTagContentRules.ToDamageTagKind(area.damage_tag)
                    != DamageTagKind.Unknown
                && BattleTypedNames.ToTargetFilter(area.target_team_filter)
                    is BattleTargetFilter.Ally
                        or BattleTargetFilter.Enemy
                        or BattleTargetFilter.Any
                && area.movement_capacity_delta is 0 or -1
                && area.source_armor_class_bonus >= 0;
            if (!basicShapeValid)
            {
                AddMovingAreaError(
                    errors,
                    "EQA_MOVING_AREA_SHAPE_INVALID",
                    path,
                    "moving area requires a replacement group, non-negative priority, positive radius/timing/dice, a known damage tag/team filter, movement_capacity_delta 0 or -1, and a non-negative source AC bonus"
                );
            }

            ValidateMovingAreaSave(area, context, path, errors);
        }
    }

    private static void ValidateMovingAreaActivationSkill(
        EquipmentAbilityBindingImportModel binding,
        EquipmentMovingAreaImportModel area,
        EquipmentAbilityContentValidationContext context,
        string path,
        List<string> errors
    )
    {
        ValidateSkillReference(area.activation_skill_id, context, path + ".activation_skill_id", errors);
        bool granted = false;
        foreach (
            EquipmentGrantedActionImportModel action in
            binding.granted_actions ?? Array.Empty<EquipmentGrantedActionImportModel>()
        )
        {
            if (action?.skill_id == area.activation_skill_id)
            {
                granted = true;
                break;
            }
        }
        if (!granted)
        {
            AddMovingAreaError(
                errors,
                "EQA_MOVING_AREA_ACTIVATION_SKILL_NOT_GRANTED",
                path + ".activation_skill_id",
                $"activation skill {area.activation_skill_id} must be granted by the same binding"
            );
        }
    }

    private static void ValidateOptionalMovingAreaTrait(
        string traitId,
        EquipmentAbilityContentValidationContext context,
        string path,
        List<string> errors
    )
    {
        if (string.IsNullOrEmpty(traitId))
            return;
        if (
            string.IsNullOrWhiteSpace(traitId)
            || !EquipmentAbilityContentRegistry.ContainsValue(context.KnownTraitIds, traitId)
        )
        {
            AddMovingAreaError(
                errors,
                "EQA_REFERENCE_UNKNOWN_MOVING_AREA_TRAIT",
                path,
                $"trait_id {traitId} is not known"
            );
        }
    }

    private static void ValidateOptionalMovingAreaStatus(
        string statusId,
        EquipmentAbilityContentValidationContext context,
        string path,
        List<string> errors
    )
    {
        if (string.IsNullOrEmpty(statusId))
            return;
        ValidateStatusReference(statusId, context, path, errors);
    }

    private static void ValidateMovingAreaSave(
        EquipmentMovingAreaImportModel area,
        EquipmentAbilityContentValidationContext context,
        string path,
        List<string> errors
    )
    {
        if (!area.requires_save)
        {
            if (
                area.save_ability != ""
                || area.save_tag != ""
                || area.save_dc_mode != ""
                || area.save_dc_source_ability != ""
                || area.save_dc_bonus != 0
                || area.half_damage_on_save_success
                || area.save_failure_status_id != ""
                || area.save_failure_status_duration_tu != 0
            )
            {
                AddMovingAreaError(
                    errors,
                    "EQA_MOVING_AREA_SAVE_FIELDS_UNEXPECTED",
                    path,
                    "moving areas without a save must not declare save or save-failure fields"
                );
            }
            return;
        }

        BattleSaveDcMode saveMode = BattleSaveContentRules.ToSaveDcMode(area.save_dc_mode);
        bool valid =
            BattleSaveContentRules.IsValidSaveAbility(area.save_ability)
            && BattleSaveContentRules.IsValidSaveTag(area.save_tag)
            && saveMode == BattleSaveDcMode.CasterSpell
            && BattleSaveContentRules.IsValidSaveAbility(area.save_dc_source_ability)
            && area.save_dc_bonus >= 0
            && area.half_damage_on_save_success
            && area.save_failure_status_duration_tu >= 0
            && (
                (area.save_failure_status_id == ""
                    && area.save_failure_status_duration_tu == 0)
                || (area.save_failure_status_id != ""
                    && area.save_failure_status_duration_tu > 0)
            );
        if (!valid)
        {
            AddMovingAreaError(
                errors,
                "EQA_MOVING_AREA_SAVE_INVALID",
                path,
                "saved moving areas require valid save ability/tag, caster_spell DC mode with a valid source ability, a non-negative bonus, half damage on success, and a consistent failure-status duration"
            );
        }
        if (area.save_failure_status_id != "")
        {
            ValidateStatusReference(
                area.save_failure_status_id,
                context,
                path + ".save_failure_status_id",
                errors
            );
        }
    }

    private static void AddMovingAreaError(
        List<string> errors,
        string code,
        string path,
        string message
    ) => EquipmentAbilityContentRegistry.AddError(errors, code, path, message);
}
