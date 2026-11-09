using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class EquipmentAbilityBindingValidator
{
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
}
