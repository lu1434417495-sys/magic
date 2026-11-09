using System;
using System.Collections.Generic;
using System.Linq;

internal static partial class EquipmentAbilityDefinitionProjection
{
    internal static IReadOnlyList<EquipmentSpatialProfileDefinition> ProjectSpatialProfiles(IReadOnlyList<EquipmentSpatialProfileImportModel> values) =>
        (values ?? Array.Empty<EquipmentSpatialProfileImportModel>()).Select(x => new EquipmentSpatialProfileDefinition
        {
            ProfileId = x.profile_id,
            GroupId = x.group_id,
            Kind = EquipmentSpatialProfileRules.Parse(x.kind),
            ActivationSkillId = x.activation_skill_id,
            EndSkillId = x.end_skill_id,
            StatusId = x.status_id,
            DurationTu = x.duration_tu,
            CooldownTu = x.cooldown_tu,
            Radius = x.radius,
            UsesPerBattle = x.uses_per_battle,
            CheckIntervalTu = x.check_interval_tu,
            SaveDc = x.save_dc,
            CheckStatusDurationTu = x.check_status_duration_tu,
            DamagePercent = x.damage_percent,
        }).ToArray();
}
