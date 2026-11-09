using System.Collections.Generic;

internal static class EquipmentCoordinatedWeaponAttacksValidator
{
    internal static void Validate(CoordinatedWeaponAttacksActionPayloadImportModel payload,
        EquipmentAbilityContentValidationContext context, string path, List<string> errors)
    {
        if (payload.actor_selector != "other_allies_near_source"
            || payload.target_selector != "selected_target"
            || payload.actor_radius < 0 || payload.actor_radius > 100
            || payload.min_actors < 0 || payload.min_actors > 1
            || payload.max_actors < 1 || payload.max_actors > 3
            || payload.min_actors > payload.max_actors
            || !payload.require_actor_weapon_range || !payload.require_actor_line_of_sight)
            EquipmentAbilityContentRegistry.AddError(errors, "EQA_COORDINATED_ATTACK_INVALID",
                path, "coordinated attacks require other allies, the selected target, valid radius, 0/1 minimum, at most 3 actors and canonical range/LOS");
        if (payload.required_source_status_id != "")
            EquipmentAbilityBindingValidator.ValidateStatusReference(payload.required_source_status_id,
                context, $"{path}.payload.required_source_status_id", errors);
    }
}
