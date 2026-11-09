using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class EquipmentAbilityBindingValidator
{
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
