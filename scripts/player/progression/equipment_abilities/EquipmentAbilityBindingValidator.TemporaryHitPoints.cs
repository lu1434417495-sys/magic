using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateTemporaryHitPoints(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in binding.temporary_hit_points ?? Array.Empty<EquipmentTemporaryHitPointImportModel>())
        {
            bool valid = p != null && !string.IsNullOrWhiteSpace(p.profile_id) && ids.Add(p.profile_id)
                && p.radius >= 0 && p.radius <= 100 && p.max_targets > 0 && p.max_targets <= 100
                && p.target_max_hp_percent >= 0 && p.target_max_hp_percent <= 100
                && p.attribute_multiplier >= 0 && p.attribute_multiplier <= 100
                && p.attribute_maximum >= 0 && p.attribute_maximum <= 100
                && (p.attribute_modifier_id == "" || AttributeContentRules.IsRecognizedAttributeId(p.attribute_modifier_id))
                && (p.attribute_modifier_id != "" || p.attribute_multiplier == 0)
                && p.minimum > 0 && p.maximum >= p.minimum && p.maximum <= 1000000
                && p.duration_tu > 0 && p.duration_tu <= 1000000 && p.priority >= 0
                && (!p.granted_selected_target || (p.trigger == "granted_action" && p.max_targets == 1))
                && (!p.include_source_first || (p.trigger == "granted_action" && !p.granted_selected_target))
                && !string.IsNullOrWhiteSpace(p.replacement_group_id);
            if (valid && p.trigger == "damage_threshold")
            {
                valid = p.threshold_percent > 0 && p.threshold_percent <= 100 && p.granted_action_id == ""
                    && p.fatal_intercept_id == ""
                    && p.usage_key != "" && p.max_uses > 0
                    && EquipmentAbilityUsagePeriodKinds.TryParse(p.usage_period, out var period)
                    && period != EquipmentAbilityUsagePeriodKind.None
                    && (p.per_battle_scope_id == "" || period == EquipmentAbilityUsagePeriodKind.PerBattle);
            }
            else if (valid && p.trigger == "granted_action")
            {
                bool hasAction = false;
                foreach (var action in binding.granted_actions)
                    if (action?.granted_action_id == p.granted_action_id) hasAction = true;
                valid = p.granted_action_id != "" && hasAction && p.threshold_percent == 0
                    && p.fatal_intercept_id == ""
                    && !p.trigger_self_only && p.usage_key == "" && p.usage_period == ""
                    && p.max_uses == 0 && p.per_battle_scope_id == "";
            }
            else if (valid && p.trigger == "fatal_intercept")
            {
                bool hasIntercept = false;
                foreach (var intercept in binding.fatal_intercepts)
                    if (intercept?.intercept_id == p.fatal_intercept_id) hasIntercept = true;
                valid = p.fatal_intercept_id != "" && hasIntercept
                    && p.granted_action_id == "" && p.threshold_percent == 0
                    && p.trigger_self_only && p.radius == 0 && p.max_targets == 1
                    && p.target_max_hp_percent == 0 && p.attribute_modifier_id == ""
                    && p.attribute_multiplier == 0 && p.attribute_maximum == 0
                    && p.usage_key == "" && p.usage_period == ""
                    && p.max_uses == 0 && p.per_battle_scope_id == "";
            }
            else valid = false;
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_TEMPORARY_HP_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".temporary_hit_points",
                    "temporary HP requires a supported trigger, bounded formula, selection, expiry and consistent usage contract");
        }
    }
}
