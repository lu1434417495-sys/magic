using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentHealingAreaDefinition> ProjectHealingAreas(IReadOnlyList<EquipmentHealingAreaImportModel> values)
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentHealingAreaDefinition>();
        var result = new List<EquipmentHealingAreaDefinition>();
        foreach (var v in values)
        {
            if (v == null)
                continue;
            result.Add(new EquipmentHealingAreaDefinition
            {
                ProfileId = v.profile_id ?? "",
                ActivationSkillId = v.activation_skill_id ?? "",
                RequiredSummonStateKey = v.required_summon_state_key ?? "",
                Radius = v.radius,
                DurationTu = v.duration_tu,
                TickIntervalTu = v.tick_interval_tu,
                HealMaxHpPercent = v.heal_max_hp_percent,
                MaxTargets = v.max_targets,
            });
        }
        return result.Count == 0
            ? Array.Empty<EquipmentHealingAreaDefinition>()
            : result.AsReadOnly();
    }
    private static IReadOnlyList<EquipmentStationaryHealingDefinition> ProjectStationaryHealing(IReadOnlyList<EquipmentStationaryHealingImportModel> values)
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentStationaryHealingDefinition>();
        var result = new List<EquipmentStationaryHealingDefinition>();
        foreach (var v in values)
        {
            if (v == null)
                continue;
            result.Add(new EquipmentStationaryHealingDefinition
            {
                ProfileId = v.profile_id ?? "",
                TickIntervalTu = v.tick_interval_tu,
                HealAmount = v.heal_amount,
            });
        }
        return result.Count == 0
            ? Array.Empty<EquipmentStationaryHealingDefinition>()
            : result.AsReadOnly();
    }
}
