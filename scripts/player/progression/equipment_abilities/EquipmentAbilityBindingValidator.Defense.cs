using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private const int MaxDefenseDurationTu = 1_000_000;

    private static void ValidateDefenseProfiles(
        EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context,
        List<string> errors
    )
    {
        string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".defense_profiles";
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var usageKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (EquipmentDefenseProfileImportModel profile in
            binding.defense_profiles ?? Array.Empty<EquipmentDefenseProfileImportModel>())
        {
            if (profile == null)
            {
                AddDefenseError(errors, "EQA_DEFENSE_PROFILE_NULL", path, "defense profile must not be null");
                continue;
            }

            string profilePath = $"{path}[{profile.profile_id}]";
            if (string.IsNullOrWhiteSpace(profile.profile_id))
                AddDefenseError(errors, "EQA_DEFENSE_PROFILE_ID_MISSING", profilePath, "profile_id is required");
            else if (!ids.Add(profile.profile_id))
                AddDefenseError(errors, "EQA_DEFENSE_PROFILE_ID_DUPLICATE", profilePath,
                    $"defense profile id {profile.profile_id} must be unique within the binding");
            if (string.IsNullOrWhiteSpace(profile.replacement_group_id))
                AddDefenseError(errors, "EQA_DEFENSE_REPLACEMENT_GROUP_MISSING",
                    profilePath + ".replacement_group_id", "replacement_group_id is required");
            if (profile.replacement_priority < 0)
                AddDefenseError(errors, "EQA_DEFENSE_REPLACEMENT_PRIORITY_INVALID",
                    profilePath + ".replacement_priority", "replacement_priority must be non-negative");
            else if (profile.replacement_priority != 0
                && profile is not EquipmentPreparedGuardDefenseImportModel
                && profile is not EquipmentFortressFormDefenseImportModel)
                AddDefenseError(errors, "EQA_DEFENSE_REPLACEMENT_PRIORITY_UNUSED",
                    profilePath + ".replacement_priority",
                    "replacement_priority is only meaningful for prepared_guard and fortress_form");

            switch (profile)
            {
                case EquipmentAdjacentArmorClassDefenseImportModel adjacent:
                    ValidateAdjacentArmorClass(adjacent, profilePath, errors);
                    break;
                case EquipmentRangedWeaponArmorClassDefenseImportModel rangedWeapon:
                    if (rangedWeapon.armor_class_bonus <= 0 || rangedWeapon.armor_class_bonus > 100)
                        AddDefenseError(errors, "EQA_DEFENSE_RANGED_WEAPON_AC_INVALID", profilePath,
                            "ranged weapon armor class requires armor_class_bonus 1..100");
                    break;
                case EquipmentStationaryDefenseImportModel stationary:
                    ValidateStationaryDefense(stationary, profilePath, errors);
                    break;
                case EquipmentControlImmunityDefenseImportModel immunity:
                    ValidateControlImmunity(immunity, profilePath, errors);
                    break;
                case EquipmentControlSaveBonusDefenseImportModel save:
                    ValidateControlSaveBonus(save, profilePath, errors);
                    break;
                case EquipmentCriticalDowngradeDefenseImportModel critical:
                    ValidateBasisPoints(critical.chance_basis_points, profilePath + ".chance_basis_points",
                        "critical downgrade chance", errors);
                    break;
                case EquipmentPreparedGuardDefenseImportModel guard:
                    ValidatePreparedGuard(binding, guard, context, profilePath, errors);
                    break;
                case EquipmentFortressFormDefenseImportModel fortress:
                    ValidateFortressForm(binding, fortress, context, profilePath, errors);
                    break;
                case EquipmentCoverInterceptionDefenseImportModel cover:
                    ValidateActivationSkill(binding, cover.activation_skill_id, context, profilePath, errors);
                    if (cover.target_radius <= 0 || cover.target_radius > 100 || !cover.cancel_direct_hit)
                        AddDefenseError(errors, "EQA_DEFENSE_COVER_INVALID", profilePath,
                            "cover interception requires target_radius 1..100 and cancel_direct_hit=true");
                    break;
                case EquipmentDamageRedirectDefenseImportModel redirect:
                    ValidateActivationSkill(binding, redirect.activation_skill_id, context, profilePath, errors);
                    if (redirect.target_radius <= 0 || redirect.target_radius > 100
                        || redirect.attack_bonus_on_hp_loss < 0 || redirect.attack_bonus_on_hp_loss > 100)
                        AddDefenseError(errors, "EQA_DEFENSE_REDIRECT_INVALID", profilePath,
                            "damage redirect requires target_radius 1..100 and attack bonus 0..100");
                    break;
                case EquipmentTemporaryAllyDefenseImportModel temporaryDefense:
                    ValidateTemporaryAllyDefense(binding, temporaryDefense, context, profilePath, errors);
                    break;
                case EquipmentTemporaryAllyRallyImportModel rally:
                    ValidateTemporaryAllyRally(binding, rally, context, profilePath, errors);
                    break;
                case EquipmentLowHpRecoveryDefenseImportModel recovery:
                    ValidateLowHpRecovery(recovery, usageKeys, profilePath, errors);
                    break;
                default:
                    AddDefenseError(errors, "EQA_DEFENSE_PROFILE_KIND_UNSUPPORTED", profilePath,
                        $"defense profile import type {profile.GetType().Name} is not supported");
                    break;
            }
        }
    }

    private static void ValidateAdjacentArmorClass(
        EquipmentAdjacentArmorClassDefenseImportModel value,
        string path,
        List<string> errors
    )
    {
        bool validTeam = EquipmentDefenseProfileRules.TryParseTeamFilter(value.team_filter, out _);
        bool validCounts = value.min_unit_count > 0
            && value.max_unit_count >= value.min_unit_count
            && value.max_unit_count <= 100;
        bool validBonus = value.bonus_per_unit > 0
            && value.bonus_per_unit <= 100
            && value.maximum_bonus >= value.bonus_per_unit * value.min_unit_count
            && value.maximum_bonus <= value.bonus_per_unit * value.max_unit_count;
        if (!validTeam || value.radius <= 0 || value.radius > 100 || !validCounts || !validBonus)
        {
            AddDefenseError(errors, "EQA_DEFENSE_ADJACENT_AC_INVALID", path,
                "adjacent armor class requires ally/enemy team, radius 1..100, ordered positive counts, and a reachable positive bonus cap");
        }
    }

    private static void ValidateStationaryDefense(
        EquipmentStationaryDefenseImportModel value,
        string path,
        List<string> errors
    )
    {
        if (value.armor_class_bonus < 0 || value.armor_class_bonus > 100
            || (value.armor_class_bonus == 0 && !value.forced_move_immune && !value.prone_immune))
        {
            AddDefenseError(errors, "EQA_DEFENSE_STATIONARY_INVALID", path,
                "stationary defense requires a bounded armor class bonus or at least one immunity");
        }
    }

    private static void ValidateControlImmunity(
        EquipmentControlImmunityDefenseImportModel value,
        string path,
        List<string> errors
    )
    {
        if ((!value.forced_move_immune && !value.prone_immune)
            || (value.shove_only && (!value.forced_move_immune || value.prone_immune)))
        {
            AddDefenseError(errors, "EQA_DEFENSE_CONTROL_IMMUNITY_INVALID", path,
                "control immunity requires at least one immunity; shove_only requires forced move immunity without prone immunity");
        }
    }

    private static void ValidateControlSaveBonus(
        EquipmentControlSaveBonusDefenseImportModel value,
        string path,
        List<string> errors
    )
    {
        if (value.bonus <= 0 || value.bonus > 100 || (!value.forced_move && !value.prone))
        {
            AddDefenseError(errors, "EQA_DEFENSE_CONTROL_SAVE_INVALID", path,
                "control save bonus requires bonus 1..100 and at least one forced_move/prone category");
        }
    }

    private static void ValidatePreparedGuard(
        EquipmentAbilityBindingImportModel binding,
        EquipmentPreparedGuardDefenseImportModel value,
        EquipmentAbilityContentValidationContext context,
        string path,
        List<string> errors
    )
    {
        ValidateActivationSkill(binding, value.activation_skill_id, context, path, errors);
        ValidateBasisPoints(value.self_reduction_basis_points,
            path + ".self_reduction_basis_points", "self reduction", errors);
        bool hasNoAllyProtection = value.ally_reduction_basis_points == 0
            && value.ally_radius == 0
            && value.max_allies == 0;
        bool hasValidAllyProtection = IsBasisPoints(value.ally_reduction_basis_points)
            && value.ally_radius > 0 && value.ally_radius <= 100
            && value.max_allies > 0 && value.max_allies <= 100;
        if (!hasNoAllyProtection && !hasValidAllyProtection)
            AddDefenseError(errors, "EQA_DEFENSE_GUARD_ALLY_SHAPE_INVALID", path,
                "ally guard fields must all be zero or declare positive bounded reduction, radius, and max_allies");
        if (string.IsNullOrWhiteSpace(value.opportunity_group_id)
            || value.cooldown_tu < 0
            || value.cooldown_tu > MaxDefenseDurationTu)
            AddDefenseError(errors, "EQA_DEFENSE_GUARD_STATE_INVALID", path,
                $"prepared guard requires opportunity_group_id and cooldown_tu 0..{MaxDefenseDurationTu}");
    }

    private static void ValidateFortressForm(
        EquipmentAbilityBindingImportModel binding,
        EquipmentFortressFormDefenseImportModel value,
        EquipmentAbilityContentValidationContext context,
        string path,
        List<string> errors
    )
    {
        ValidateActivationSkill(binding, value.activation_skill_id, context, path, errors);
        bool valid = !string.IsNullOrWhiteSpace(value.aura_replacement_group_id)
            && value.duration_tu > 0 && value.duration_tu <= MaxDefenseDurationTu
            && value.aura_radius > 0 && value.aura_radius <= 100
            && value.ally_armor_class_bonus > 0 && value.ally_armor_class_bonus <= 100
            && (value.forced_move_immune || value.prone_immune)
            && value.auto_guard_interval_tu > 0
            && value.auto_guard_interval_tu <= value.duration_tu
            && IsBasisPoints(value.self_reduction_basis_points)
            && IsBasisPoints(value.ally_reduction_basis_points)
            && value.max_allies > 0 && value.max_allies <= 100
            && IsBasisPoints(value.critical_downgrade_chance_basis_points);
        if (!valid)
            AddDefenseError(errors, "EQA_DEFENSE_FORTRESS_FORM_INVALID", path,
                "fortress form requires an aura replacement group, positive duration/aura/AC/interval, control immunity, bounded guard values, allies, and critical downgrade chance");
    }

    private static void ValidateTemporaryAllyDefense(
        EquipmentAbilityBindingImportModel binding,
        EquipmentTemporaryAllyDefenseImportModel value,
        EquipmentAbilityContentValidationContext context,
        string path,
        List<string> errors
    )
    {
        ValidateActivationSkill(binding, value.activation_skill_id, context, path, errors);
        ValidateDefenseStatusReference(value.status_id, context, path + ".status_id", errors);
        bool hasEffect = value.armor_class_bonus > 0 || value.forced_move_immune || value.prone_immune;
        bool validShove = !value.shove_only || (value.forced_move_immune && !value.prone_immune);
        if (value.radius <= 0 || value.radius > 100
            || value.duration_tu <= 0 || value.duration_tu > MaxDefenseDurationTu
            || value.armor_class_bonus < 0 || value.armor_class_bonus > 100
            || !hasEffect || !validShove)
            AddDefenseError(errors, "EQA_DEFENSE_TEMPORARY_ALLY_INVALID", path,
                "temporary ally defense requires bounded radius/duration/AC and a coherent immunity effect");
    }

    private static void ValidateTemporaryAllyRally(
        EquipmentAbilityBindingImportModel binding,
        EquipmentTemporaryAllyRallyImportModel value,
        EquipmentAbilityContentValidationContext context,
        string path,
        List<string> errors
    )
    {
        ValidateActivationSkill(binding, value.activation_skill_id, context, path, errors);
        ValidateDefenseStatusReference(value.status_id, context, path + ".status_id", errors);
        if (value.radius <= 0 || value.radius > 100
            || value.duration_tu <= 0 || value.duration_tu > MaxDefenseDurationTu
            || value.attack_bonus < 0 || value.attack_bonus > 100
            || value.save_bonus < 0 || value.save_bonus > 100
            || value.attack_bonus + value.save_bonus == 0)
            AddDefenseError(errors, "EQA_DEFENSE_TEMPORARY_RALLY_INVALID", path,
                "temporary ally rally requires bounded radius/duration and at least one positive bounded bonus");
    }

    private static void ValidateLowHpRecovery(
        EquipmentLowHpRecoveryDefenseImportModel value,
        HashSet<string> usageKeys,
        string path,
        List<string> errors
    )
    {
        if (value.threshold_percent <= 0 || value.threshold_percent >= 100
            || value.recovery_dice == null
            || !HasPositiveDefenseDice(value.recovery_dice)
            || ProgressionDataUtils.to_string_name(value.usage_period_kind)
                != EquipmentAbilityUsagePeriodKinds.PerWorldDay
            || value.max_uses_per_period <= 0 || value.max_uses_per_period > 1_000_000
            || string.IsNullOrWhiteSpace(value.usage_key)
            || !value.external_positive_damage_only
            || !value.require_surviving)
        {
            AddDefenseError(errors, "EQA_DEFENSE_LOW_HP_RECOVERY_INVALID", path,
                "low HP recovery requires threshold 1..99, positive recovery dice, per_world_day usage, a usage key, external positive damage, and survival");
        }
        else if (!usageKeys.Add(value.usage_key))
        {
            AddDefenseError(errors, "EQA_DEFENSE_USAGE_KEY_DUPLICATE", path + ".usage_key",
                $"defense usage key {value.usage_key} must be unique within the binding");
        }
    }

    private static void ValidateActivationSkill(
        EquipmentAbilityBindingImportModel binding,
        string skillId,
        EquipmentAbilityContentValidationContext context,
        string path,
        List<string> errors
    )
    {
        ValidateSkillReference(skillId, context, path + ".activation_skill_id", errors);
        bool granted = false;
        foreach (EquipmentGrantedActionImportModel action in
            binding.granted_actions ?? Array.Empty<EquipmentGrantedActionImportModel>())
        {
            if (action != null && action.skill_id == skillId)
            {
                granted = true;
                break;
            }
        }
        if (!granted)
            AddDefenseError(errors, "EQA_DEFENSE_ACTIVATION_SKILL_NOT_GRANTED",
                path + ".activation_skill_id",
                $"activation skill {skillId} must be granted by the same binding");
    }

    private static void ValidateDefenseStatusReference(
        string statusId,
        EquipmentAbilityContentValidationContext context,
        string path,
        List<string> errors
    )
    {
        if (string.IsNullOrWhiteSpace(statusId))
        {
            AddDefenseError(errors, "EQA_DEFENSE_STATUS_ID_MISSING", path,
                "temporary defense status_id is required");
            return;
        }
        ValidateStatusReference(statusId, context, path, errors);
    }

    private static bool IsBasisPoints(int value) => value > 0 && value <= 10000;

    private static bool HasPositiveDefenseDice(DiceExpressionImportModel dice)
    {
        if (dice == null
            || dice.terms == null
            || dice.terms.Count == 0
            || dice.flat_bonus < 0
            || !string.IsNullOrEmpty(dice.preview_policy))
            return false;
        foreach (DiceExpressionTermImportModel term in dice.terms)
        {
            if (term == null
                || term.dice_count <= 0
                || term.dice_sides <= 0
                || term.count_bonus_fact != null
                || term.count_bonus_multiplier != 0
                || term.max_dice_count != 0)
                return false;
        }
        return true;
    }

    private static void ValidateBasisPoints(int value, string path, string label, List<string> errors)
    {
        if (!IsBasisPoints(value))
            AddDefenseError(errors, "EQA_DEFENSE_BASIS_POINTS_INVALID", path,
                $"{label} must be between 1 and 10000 basis points");
    }

    private static void AddDefenseError(List<string> errors, string code, string path, string message) =>
        EquipmentAbilityContentRegistry.AddError(errors, code, path, message);
}
