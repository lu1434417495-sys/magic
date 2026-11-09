using System;
using System.Collections.Generic;

internal static class EquipmentTargetedMovementValidator
{
    internal static void Validate(PrepareTargetedMovementActionPayloadImportModel payload,
        EquipmentAbilityContentValidationContext context, string path, List<string> errors)
    {
        if (payload == null || string.IsNullOrWhiteSpace(payload.replacement_group_id)
            || payload.duration_tu <= 0 || payload.duration_tu % 5 != 0
            || payload.actor_radius is < 1 or > 16 || payload.max_other_allies is < 0 or > 8
            || (!payload.include_source && payload.max_other_allies == 0)
            || payload.max_distance is < 1 or > 8
            || payload.enhanced_max_distance < payload.max_distance || payload.enhanced_max_distance > 8
            || !EquipmentAbilityContentRegistry.ContainsValue(context.KnownTraitIds, payload.required_source_trait_id)
            || !EquipmentAbilityContentRegistry.ContainsValue(context.KnownStatusIds, payload.enhancement_status_id))
            EquipmentAbilityContentRegistry.AddError(errors, "EQA_TARGETED_MOVEMENT_INVALID", path,
                "targeted movement requires bounded distances/recipient counts, a positive 5-TU duration, a group, and known source trait/enhancement status");
    }
}

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateTargetedMovementSources(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        foreach (var reaction in binding.reactions ?? Array.Empty<EquipmentAbilityReactionImportModel>())
            foreach (var action in reaction.actions ?? Array.Empty<EquipmentAbilityActionImportModel>())
                if (action.payload is PrepareTargetedMovementActionPayloadImportModel
                    && (binding.allowed_source_kinds == null || binding.allowed_source_kinds.Count == 0
                        || System.Linq.Enumerable.Any(binding.allowed_source_kinds, k => k != "gear_set_threshold")))
                    EquipmentAbilityContentRegistry.AddError(errors, "EQA_TARGETED_MOVEMENT_SOURCE_INVALID",
                        EquipmentAbilityContentRegistry.BindingPath(binding), "targeted movement requires an explicit gear_set_threshold source");
    }
}
