using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentTemporaryHitPointDefinition> ProjectTemporaryHitPoints(IReadOnlyList<EquipmentTemporaryHitPointImportModel> values)
    {
        var result = new List<EquipmentTemporaryHitPointDefinition>();
        foreach (var v in values ?? Array.Empty<EquipmentTemporaryHitPointImportModel>())
        {
            if (v == null) continue;
            EquipmentAbilityUsagePeriodKinds.TryParse(v.usage_period, out var period);
            result.Add(new EquipmentTemporaryHitPointDefinition
            {
                ProfileId = v.profile_id,
                Trigger = v.trigger == "damage_threshold" ? EquipmentTemporaryHitPointTriggerKind.DamageThreshold : EquipmentTemporaryHitPointTriggerKind.GrantedAction,
                Radius = v.radius,
                MaxTargets = v.max_targets,
                ThresholdPercent = v.threshold_percent,
                TriggerSelfOnly = v.trigger_self_only,
                TargetMaxHpPercent = v.target_max_hp_percent,
                AttributeModifierId = v.attribute_modifier_id,
                AttributeMultiplier = v.attribute_multiplier,
                AttributeMaximum = v.attribute_maximum,
                Minimum = v.minimum,
                Maximum = v.maximum,
                DurationTu = v.duration_tu,
                ReplacementGroupId = v.replacement_group_id,
                Priority = v.priority,
                GrantedActionId = v.granted_action_id,
                UsageKey = v.usage_key,
                UsagePeriod = period,
                MaxUses = v.max_uses,
                PerBattleScopeId = v.per_battle_scope_id,
            });
        }
        return result.AsReadOnly();
    }
}
