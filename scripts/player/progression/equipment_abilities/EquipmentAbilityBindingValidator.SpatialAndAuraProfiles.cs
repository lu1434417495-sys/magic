using System.Collections.Generic;
using System.Linq;
using System;
using Godot;

internal sealed partial class EquipmentAbilityBindingValidator
{
    // --- CheckAura ---
    private static void ValidateCheckAuras(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var aura in binding.check_auras ?? Array.Empty<EquipmentCheckAuraImportModel>())
        {
            string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".check_auras";
            if (aura == null || string.IsNullOrWhiteSpace(aura.aura_id)
                || !ids.Add(aura.aura_id) || string.IsNullOrWhiteSpace(aura.replacement_group_id)
                || aura.radius < 0 || aura.radius > 100
                || aura.attack_bonus < 0 || aura.attack_bonus > 100
                || aura.save_bonus < 0 || aura.save_bonus > 100
                || aura.armor_class_bonus < 0 || aura.armor_class_bonus > 100
                || aura.damage_reduction < 0 || aura.damage_reduction > 10000
                || aura.hostile_armor_class_penalty < 0 || aura.hostile_armor_class_penalty > 100
                || aura.hostile_attack_penalty < 0 || aura.hostile_attack_penalty > 100
                || aura.attack_bonus + aura.save_bonus + aura.hostile_armor_class_penalty
                    + aura.hostile_attack_penalty + aura.armor_class_bonus + aura.damage_reduction == 0
                || (aura.self_only && (aura.radius != 0 || aura.exclude_source_unit))
                || (aura.self_only
                    && (aura.hostile_armor_class_penalty != 0 || aura.hostile_attack_penalty != 0))
                || (aura.attack_target_lower_cr && aura.attack_bonus == 0)
                || (aura.hostile_target_lower_cr && aura.hostile_armor_class_penalty == 0)
                || HasInvalidTags(aura.attack_target_creature_tags)
                || HasInvalidTags(aura.hostile_creature_tags)
                || HasInvalidAuraDamageTags(aura.damage_tags)
                || HasInvalidTags(aura.save_tags)
                || (aura.attack_bonus == 0 && aura.attack_target_creature_tags.Count != 0)
                || (aura.damage_reduction == 0 && aura.damage_tags.Count != 0)
                || (aura.hostile_armor_class_penalty == 0 && aura.hostile_attack_penalty == 0
                    && aura.hostile_creature_tags.Count != 0)
                || (aura.save_bonus == 0 && aura.save_tags.Count != 0))
            {
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_CHECK_AURA_INVALID", path,
                    "check aura requires a unique id, replacement group, bounded radius/bonuses/hostile penalties, coherent CR gates, and nonempty distinct condition tags");
                continue;
            }
            if (aura.required_status_id != "")
                ValidateStatusReference(aura.required_status_id, context, path + ".required_status_id", errors);
        }
    }

    private static bool HasInvalidTags(IReadOnlyList<string> values)
    {
        if (values == null) return true;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string value in values)
            if (string.IsNullOrWhiteSpace(value) || !seen.Add(value)) return true;
        return false;
    }

    private static bool HasInvalidAuraDamageTags(IReadOnlyList<string> values)
    {
        if (HasInvalidTags(values)) return true;
        foreach (string value in values)
            if (DamageTagContentRules.ToDamageTagKind(value) == DamageTagKind.Unknown) return true;
        return false;
    }

    // --- Environment ---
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
                    modifier.condition_kind == "always"
                    || modifier.condition_kind == EnvironmentalConditionAllOccupiedCellsTerrain
                    || modifier.condition_kind == EnvironmentalConditionAnyOccupiedCellMoonlit
                    || modifier.condition_kind == EnvironmentalConditionBattleEnvironmentTag
                );
            bool conditionValueValid = modifier != null
                && (
                    modifier.condition_kind is "always" or EnvironmentalConditionAnyOccupiedCellMoonlit
                        ? modifier.condition_value == ""
                        : !string.IsNullOrWhiteSpace(modifier.condition_value)
                );
            bool hasOutcome = modifier != null
                && (
                    modifier.armor_class_bonus > 0
                    || modifier.attack_roll_bonus > 0
                    || modifier.ignore_dim_light_ranged_penalty
                );
            bool valid = modifier != null
                && !string.IsNullOrWhiteSpace(modifier.modifier_id)
                && ids.Add(modifier.modifier_id)
                && knownCondition
                && conditionValueValid
                && modifier.armor_class_bonus >= 0
                && modifier.armor_class_bonus <= 100
                && modifier.attack_roll_bonus >= 0
                && modifier.attack_roll_bonus <= 20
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

    // --- Illumination ---
    private static void ValidateIlluminationAuras(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".illumination_auras";
        if (binding.illumination_auras == null)
        {
            EquipmentAbilityContentRegistry.AddError(errors, "EQA_ILLUMINATION_LIST_MISSING", path, "illumination_auras must be a non-null list");
            return;
        }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var aura in binding.illumination_auras)
        {
            if (aura == null || string.IsNullOrWhiteSpace(aura.aura_id) || !ids.Add(aura.aura_id)
                || aura.radius <= 0 || !aura.require_line_of_sight)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_ILLUMINATION_SHAPE_INVALID", path,
                    "illumination requires a unique non-empty aura_id, positive radius and require_line_of_sight=true");
        }
    }

    // --- MovingArea ---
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

    // --- Spatial ---
    internal static void ValidateSpatialProfiles(
        EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context,
        List<string> errors)
    {
        string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".spatial_profiles";
        EquipmentSpatialProfileRules.ValidateSpatialProfiles(binding.spatial_profiles, path, errors);
        int index = 0;
        foreach (var profile in binding.spatial_profiles ?? Array.Empty<EquipmentSpatialProfileImportModel>())
        {
            string profilePath = $"{path}[{index++}]";
            if (profile == null) continue;
            var kind = EquipmentSpatialProfileRules.Parse(profile.kind);
            if (kind is EquipmentSpatialProfileKind.Form or EquipmentSpatialProfileKind.ReactionBlink)
            {
                ValidateSpatialGrantedSkill(binding, profile.activation_skill_id, context, profilePath + ".activation_skill_id", errors);
                if (kind == EquipmentSpatialProfileKind.Form || !string.IsNullOrEmpty(profile.end_skill_id))
                    ValidateSpatialGrantedSkill(binding, profile.end_skill_id, context, profilePath + ".end_skill_id", errors);
            }
            // TeleportAura status_id is a presentation identity, not an applied StatusDefinition.
            if (kind == EquipmentSpatialProfileKind.Form && !string.IsNullOrWhiteSpace(profile.status_id))
                ValidateStatusReference(profile.status_id, context, profilePath + ".status_id", errors);
        }
    }

    private static void ValidateSpatialGrantedSkill(EquipmentAbilityBindingImportModel binding, string skillId,
        EquipmentAbilityContentValidationContext context, string path, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(skillId)) return; // The structural validator reports the missing identifier.
        ValidateSkillReference(skillId, context, path, errors);
        if (!(binding.granted_actions ?? Array.Empty<EquipmentGrantedActionImportModel>())
            .Any(grant => grant != null && grant.granted_kind == "skill" && grant.skill_id == skillId))
            EquipmentAbilityContentRegistry.AddError(errors, "EQA_SPATIAL_SKILL_NOT_GRANTED", path,
                $"Spatial skill {skillId} must be granted by the same binding.");
    }
}
