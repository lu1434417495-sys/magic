using System.Collections.Generic;
using System;
using Godot;

internal sealed partial class EquipmentAbilityBindingValidator
{
    // --- Defense ---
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
            && value.ally_armor_class_bonus >= 0 && value.ally_armor_class_bonus <= 100
            && (value.ally_armor_class_bonus > 0 || value.forced_move_immune || value.prone_immune
                || value.self_reduction_basis_points > 0 || value.ally_reduction_basis_points > 0
                || value.critical_downgrade_chance_basis_points > 0)
            && value.auto_guard_interval_tu > 0
            && value.auto_guard_interval_tu <= value.duration_tu
            && value.self_reduction_basis_points is >= 0 and <= 10000
            && value.ally_reduction_basis_points is >= 0 and <= 10000
            && value.max_allies >= 0 && value.max_allies <= 100
            && (value.ally_reduction_basis_points == 0 || value.max_allies > 0)
            && value.critical_downgrade_chance_basis_points is >= 0 and <= 10000;
        if (!valid)
            AddDefenseError(errors, "EQA_DEFENSE_FORTRESS_FORM_INVALID", path,
                "fortress form requires an aura replacement group, positive duration/aura/interval, at least one defensive effect, nonnegative AC, bounded guard values, allies, and critical downgrade chance");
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
        bool validStatusLists = ValidateStatusList(value.clear_status_ids, ".clear_status_ids")
            & ValidateStatusList(value.status_immunity_ids, ".status_immunity_ids");
        bool hasTimedEffect = value.armor_class_bonus > 0 || value.forced_move_immune || value.prone_immune
            || value.movement_capacity_bonus > 0 || value.opportunity_attack_immunity
            || value.status_immunity_ids?.Count > 0;
        bool hasEffect = hasTimedEffect || value.clear_status_ids?.Count > 0;
        bool validShove = !value.shove_only || (value.forced_move_immune && !value.prone_immune);
        if (value.radius < 0 || value.radius > 100 || (value.radius == 0 && !value.include_source)
            || (value.single_target && value.radius == 0)
            || (value.source_bound && !hasTimedEffect)
            || value.duration_tu < 0 || value.duration_tu > MaxDefenseDurationTu
            || (hasTimedEffect && value.duration_tu == 0)
            || (!hasTimedEffect && value.duration_tu != 0)
            || value.duration_tu % 5 != 0
            || value.armor_class_bonus < 0 || value.armor_class_bonus > 100
            || value.movement_capacity_bonus < 0 || value.movement_capacity_bonus > 20
            || !hasEffect || !validShove || !validStatusLists)
            AddDefenseError(errors, "EQA_DEFENSE_TEMPORARY_ALLY_INVALID", path,
                "temporary ally defense requires bounded radius/duration/AC and a coherent targeting, lifetime, and defense effect");

        bool ValidateStatusList(IReadOnlyList<string> statusIds, string field)
        {
            if (statusIds == null) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool valid = true;
            for (int index = 0; index < statusIds.Count; index++)
            {
                string statusId = statusIds[index];
                ValidateStatusReference(statusId, context, path + field + $"[{index}]", errors);
                valid &= !string.IsNullOrWhiteSpace(statusId) && seen.Add(statusId);
            }
            return valid;
        }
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

    // --- IncomingConversion ---
    private static void ValidateIncomingDamageConversions(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (EquipmentIncomingDamageConversionImportModel value in binding.incoming_damage_conversions ?? Array.Empty<EquipmentIncomingDamageConversionImportModel>())
        {
            bool valid = value != null && !string.IsNullOrWhiteSpace(value.conversion_id)
                && ids.Add(value.conversion_id)
                && DamageTagContentRules.ToDamageTagKind(value.from_damage_tag) != DamageTagKind.Unknown
                && DamageTagContentRules.ToDamageTagKind(value.to_damage_tag) != DamageTagKind.Unknown
                && value.from_damage_tag != value.to_damage_tag
                && value.converted_percent_basis_points > 0 && value.converted_percent_basis_points < 10000
                && value.chance_basis_points > 0 && value.chance_basis_points <= 10000
                && EquipmentAbilityUsagePeriodKinds.TryParse(value.usage_period_kind, out EquipmentAbilityUsagePeriodKind period)
                && ((period == EquipmentAbilityUsagePeriodKind.None && value.max_uses_per_period == 0 && value.usage_key == "")
                    || (period != EquipmentAbilityUsagePeriodKind.None && value.max_uses_per_period > 0 && !string.IsNullOrWhiteSpace(value.usage_key)));
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_INCOMING_CONVERSION_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".incoming_damage_conversions",
                    "conversion requires distinct damage tags, bounded chance/fraction, unique id and consistent usage fields");
        }
    }

    // --- PredeterminedRolls ---
    private static void ValidatePredeterminedRollProfiles(
        EquipmentAbilityBindingImportModel binding,
        List<string> errors
    )
    {
        string bindingPath = EquipmentAbilityContentRegistry.BindingPath(binding);
        var profileIds = new HashSet<StringName>();
        foreach (EquipmentPredeterminedRollProfileImportModel profile in
            binding.predetermined_roll_profiles ?? Array.Empty<EquipmentPredeterminedRollProfileImportModel>())
        {
            if (profile == null)
                continue;
            string path = $"{bindingPath}.predetermined_roll_profiles[{profile.profile_id}]";
            StringName profileId = ProgressionDataUtils.to_string_name(profile.profile_id);
            if (profileId == "")
                AddPredeterminedRollError(errors, "MISSING_PROFILE_ID", path, "profile_id is required");
            else if (!profileIds.Add(profileId))
                AddPredeterminedRollError(errors, "DUPLICATE_PROFILE_ID", path, $"profile_id {profileId} is duplicated");

            if (!EquipmentPredeterminedRollProfileKinds.TryParse(profile.kind, out var kind))
            {
                AddPredeterminedRollError(errors, "UNKNOWN_KIND", $"{path}.kind", "kind must be pool, fixed, or recovery");
                continue;
            }
            if (string.IsNullOrWhiteSpace(profile.pool_id))
                AddPredeterminedRollError(errors, "MISSING_POOL_ID", $"{path}.pool_id", "pool_id is required");
            if (profile.priority < 0)
                AddPredeterminedRollError(errors, "INVALID_PRIORITY", $"{path}.priority", "priority must be zero or positive");

            bool gearSetSource = HasOnlySourceKind(binding, "gear_set_threshold");
            bool equipmentSource = HasOnlySourceKind(binding, "equipment_fixed");
            if (kind is EquipmentPredeterminedRollProfileKind.Pool or EquipmentPredeterminedRollProfileKind.Recovery)
            {
                if (!gearSetSource)
                    AddPredeterminedRollError(errors, "SOURCE_KIND_UNSUPPORTED", path, "pool and recovery profiles require only gear_set_threshold source");
            }
            else if (!equipmentSource)
                AddPredeterminedRollError(errors, "SOURCE_KIND_UNSUPPORTED", path, "fixed profiles require only equipment_fixed source");

            switch (kind)
            {
                case EquipmentPredeterminedRollProfileKind.Pool:
                    ValidatePoolProfile(profile, path, errors);
                    break;
                case EquipmentPredeterminedRollProfileKind.Fixed:
                    ValidateFixedProfile(profile, path, errors);
                    break;
                case EquipmentPredeterminedRollProfileKind.Recovery:
                    ValidateRecoveryProfile(profile, path, errors);
                    break;
            }
        }
    }

    private static void ValidatePoolProfile(
        EquipmentPredeterminedRollProfileImportModel profile,
        string path,
        List<string> errors
    )
    {
        ValidatePreparationFields(profile, path, errors);
        if (profile.slots == null || profile.slots.Count == 0)
            AddPredeterminedRollError(errors, "POOL_SLOTS_REQUIRED", $"{path}.slots", "pool profiles require at least one slot");
        var slotIds = new HashSet<StringName>();
        foreach (EquipmentPredeterminedRollSlotImportModel slot in profile.slots ?? Array.Empty<EquipmentPredeterminedRollSlotImportModel>())
        {
            if (slot == null)
                continue;
            string slotPath = $"{path}.slots[{slot.slot_id}]";
            StringName slotId = ProgressionDataUtils.to_string_name(slot.slot_id);
            if (slotId == "")
                AddPredeterminedRollError(errors, "MISSING_SLOT_ID", slotPath, "slot_id is required");
            else if (!slotIds.Add(slotId))
                AddPredeterminedRollError(errors, "DUPLICATE_SLOT_ID", slotPath, $"slot_id {slotId} is duplicated");
            ValidateNaturalRoll(slot.natural_roll, $"{slotPath}.natural_roll", errors);
        }
        if (profile.natural_roll != 0 || profile.mp_recovery != 0)
            AddPredeterminedRollError(errors, "POOL_FIELDS_UNSUPPORTED", path, "pool profiles use slots and cannot declare natural_roll or mp_recovery");
        ValidateNoUsage(profile, path, errors);
    }

    private static void ValidateFixedProfile(
        EquipmentPredeterminedRollProfileImportModel profile,
        string path,
        List<string> errors
    )
    {
        ValidatePreparationFields(profile, path, errors);
        ValidateNaturalRoll(profile.natural_roll, $"{path}.natural_roll", errors);
        if ((profile.slots?.Count ?? 0) != 0 || profile.mp_recovery != 0)
            AddPredeterminedRollError(errors, "FIXED_FIELDS_UNSUPPORTED", path, "fixed profiles cannot declare slots or mp_recovery");
        if (!EquipmentAbilityUsagePeriodKinds.TryParse(profile.usage_period_kind, out var period)
            || !EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(period)
            || string.IsNullOrWhiteSpace(profile.usage_group_id)
            || profile.max_uses_per_period <= 0)
            AddPredeterminedRollError(errors, "FIXED_USAGE_INVALID", path, "fixed profiles require a persistent usage period, usage_group_id, and positive max_uses_per_period");
    }

    private static void ValidateRecoveryProfile(
        EquipmentPredeterminedRollProfileImportModel profile,
        string path,
        List<string> errors
    )
    {
        if (profile.mp_recovery <= 0)
            AddPredeterminedRollError(errors, "RECOVERY_AMOUNT_INVALID", $"{path}.mp_recovery", "recovery profiles require positive mp_recovery");
        if (!string.IsNullOrEmpty(profile.display_name)
            || profile.range != 0
            || profile.duration_tu != 0
            || (profile.slots?.Count ?? 0) != 0
            || profile.natural_roll != 0
            || profile.allow_enemy_save)
            AddPredeterminedRollError(errors, "RECOVERY_FIELDS_UNSUPPORTED", path, "recovery profiles only declare pool_id, priority, and mp_recovery");
        ValidateNoUsage(profile, path, errors);
    }

    private static void ValidatePreparationFields(
        EquipmentPredeterminedRollProfileImportModel profile,
        string path,
        List<string> errors
    )
    {
        if (string.IsNullOrWhiteSpace(profile.display_name))
            AddPredeterminedRollError(errors, "DISPLAY_NAME_REQUIRED", $"{path}.display_name", "preparation profiles require display_name");
        if (profile.range <= 0)
            AddPredeterminedRollError(errors, "RANGE_INVALID", $"{path}.range", "preparation range must be positive");
        if (profile.duration_tu <= 0)
            AddPredeterminedRollError(errors, "DURATION_INVALID", $"{path}.duration_tu", "preparation duration_tu must be positive");
    }

    private static void ValidateNoUsage(
        EquipmentPredeterminedRollProfileImportModel profile,
        string path,
        List<string> errors
    )
    {
        if (!EquipmentAbilityUsagePeriodKinds.TryParse(profile.usage_period_kind, out var period)
            || period != EquipmentAbilityUsagePeriodKind.None
            || !string.IsNullOrEmpty(profile.usage_group_id)
            || profile.max_uses_per_period != 0)
            AddPredeterminedRollError(errors, "USAGE_UNSUPPORTED", path, "this profile kind cannot declare persistent usage fields");
    }

    private static void ValidateNaturalRoll(int value, string path, List<string> errors)
    {
        if (value < 1 || value > 20)
            AddPredeterminedRollError(errors, "NATURAL_ROLL_INVALID", path, "natural_roll must be between 1 and 20");
    }

    private static bool HasOnlySourceKind(EquipmentAbilityBindingImportModel binding, string expected) =>
        binding.allowed_source_kinds != null
        && binding.allowed_source_kinds.Count == 1
        && string.Equals(binding.allowed_source_kinds[0], expected, StringComparison.Ordinal);

    private static void AddPredeterminedRollError(
        List<string> errors,
        string suffix,
        string path,
        string message
    ) => EquipmentAbilityContentRegistry.AddError(
        errors,
        $"EQA_PREDETERMINED_ROLL_{suffix}",
        path,
        message
    );

    // --- Rescue ---
    private static void ValidateFatalRescueExtensions(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        foreach (var value in binding.fatal_intercepts ?? Array.Empty<EquipmentFatalInterceptImportModel>())
        {
            if (value == null) continue;
            string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".fatal_intercepts[" + value.intercept_id + "]";
            bool hasUpgrade = !string.IsNullOrWhiteSpace(value.upgrade_trait_id);
            if (value.recovery_minimum_hp < 0 || value.upgraded_recovery_minimum_hp < 0
                || value.upgraded_safe_teleport_radius < 0 || value.upgraded_safe_teleport_radius > 20
                || (!hasUpgrade && (value.upgraded_recovery_minimum_hp != 0 || value.upgraded_safe_teleport_radius != 0))
                || (hasUpgrade && !EquipmentAbilityContentRegistry.ContainsValue(context.KnownTraitIds, value.upgrade_trait_id))
                || ((value.recovery_minimum_hp > 0 || hasUpgrade) && value.recovery_kind != "max_hp_percent"))
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_FATAL_RESCUE_INVALID", path,
                    "fatal rescue extensions require max_hp_percent recovery, nonnegative minima and a known upgrade trait");
            if (string.IsNullOrWhiteSpace(value.origin_burst_skill_id)) continue;
            bool valid = context.KnownSkillDefinitions.TryGetValue(value.origin_burst_skill_id, out var skill)
                && skill?.CombatProfile != null && skill.CombatProfile.Windup == null
                && skill.CombatProfile.GetEffectiveCastingTimeTu(1) == 0
                && skill.CombatProfile.TargetModeKind == BattleTargetMode.Ground
                && skill.CombatProfile.EffectDefinitions.Count > 0;
            if (valid)
                foreach (var effect in skill.CombatProfile.EffectDefinitions)
                    if (effect?.EffectKind != BattleEffectKind.Damage) { valid = false; break; }
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_FATAL_BURST_INVALID", path,
                    "origin burst requires a known immediate ground skill containing only damage effects");
        }
    }

    private static void ValidateRescueRelocations(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in binding.rescue_relocations ?? Array.Empty<EquipmentRescueRelocationImportModel>())
        {
            bool valid = value != null && !string.IsNullOrWhiteSpace(value.relocation_id)
                && ids.Add(value.relocation_id) && value.radius > 0 && value.radius <= 20
                && (value.damage_tag == "" || DamageTagContentRules.ToDamageTagKind(value.damage_tag) != DamageTagKind.Unknown)
                && EquipmentAbilityUsagePeriodKinds.TryParse(value.usage_period_kind, out var period)
                && period != EquipmentAbilityUsagePeriodKind.None
                && value.max_uses_per_period > 0 && !string.IsNullOrWhiteSpace(value.usage_key);
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_RESCUE_RELOCATION_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".rescue_relocations",
                    "rescue relocation requires a unique id, a known damage tag, bounded radius and persistent usage contract");
        }
    }
}
