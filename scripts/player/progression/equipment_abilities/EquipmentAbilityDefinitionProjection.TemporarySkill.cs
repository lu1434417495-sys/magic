using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static partial class EquipmentAbilityDefinitionProjection
{
    internal static IReadOnlyList<EquipmentTemporarySkillProfileDefinition> ProjectTemporarySkillProfiles(IReadOnlyList<EquipmentTemporarySkillProfileImportModel> values) =>
        Array.AsReadOnly(values.Select(value => new EquipmentTemporarySkillProfileDefinition
        {
            ProfileId = value.profile_id, ObservationRadius = value.observation_radius, ObservationCapacity = value.observation_capacity,
            ModeGearSetId = value.mode_gear_set_id, ModeRequiredTraitId = value.mode_required_trait_id,
            ModeUsageId = value.mode_usage_id, ModeMaxPages = value.mode_max_pages,
            AllowedSkillIds = Array.AsReadOnly(value.allowed_skill_ids.Select(id => (StringName)id).ToArray()),
            Actions = Array.AsReadOnly(value.actions.Select(action => new EquipmentTemporarySkillActionDefinition
            {
                GrantedActionId = action.granted_action_id,
                Kind = Enum.Parse<EquipmentTemporarySkillActionKind>(action.kind, true),
                SkillId = action.skill_id,
                Level = action.level,
                MaxUses = action.max_uses,
                DurationTu = action.duration_tu,
                UpgradeRequiredTraitId = action.upgrade_required_trait_id,
                UpgradedLevel = action.upgraded_level,
                UpgradedMaxUses = action.upgraded_max_uses,
                UpgradedDurationTu = action.upgraded_duration_tu,
            }).ToArray()),
        }).ToArray());
}
