using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateRetaliations(
        EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context,
        List<string> errors
    )
    {
        if (binding?.retaliations == null)
        {
            AddRetaliationError(
                errors,
                "EQA_RETALIATION_LIST_MISSING",
                $"{EquipmentAbilityContentRegistry.BindingPath(binding)}.retaliations",
                "retaliations must be a non-null list"
            );
            return;
        }
        string bindingPath = EquipmentAbilityContentRegistry.BindingPath(binding);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (EquipmentRetaliationImportModel value in binding.retaliations)
        {
            string reactionId = value?.reaction_id ?? "";
            string path = $"{bindingPath}.retaliations[{reactionId}]";
            if (value == null)
            {
                AddRetaliationError(errors, "EQA_RETALIATION_NULL", path,
                    "retaliation entries must not be null");
                continue;
            }
            bool periodParsed = EquipmentAbilityUsagePeriodKinds.TryParse(
                value.usage_period_kind,
                out EquipmentAbilityUsagePeriodKind period
            );
            bool limited = periodParsed && EquipmentAbilityUsagePeriodKinds.IsLimited(period);
            bool valid =
                !string.IsNullOrWhiteSpace(value.reaction_id)
                && ids.Add(value.reaction_id)
                && !string.IsNullOrWhiteSpace(value.replacement_group_id)
                && value.priority >= 0
                && value.requires_melee_hit
                && value.radius > 0
                && BattleTypedNames.ToTargetFilter(value.target_team_filter)
                    == BattleTargetFilter.Enemy
                && value.damage_dice_count > 0
                && value.damage_dice_count <= 64
                && value.damage_dice_sides > 1
                && (long)value.damage_dice_count * value.damage_dice_sides <= 10_000
                && DamageTagContentRules.ToDamageTagKind(value.damage_tag)
                    != DamageTagKind.Unknown
                && periodParsed
                && (
                    (!limited && value.usage_key == "" && value.max_uses_per_period == 0)
                    || (limited && !string.IsNullOrWhiteSpace(value.usage_key)
                        && value.max_uses_per_period > 0)
                )
                && value.target_cooldown_tu >= 0
                && (limited || value.target_cooldown_tu > 0);
            if (!valid)
            {
                AddRetaliationError(
                    errors,
                    "EQA_RETALIATION_INVALID",
                    path,
                    "retaliation requires a unique id, replacement group, melee enemy hit, positive radius/dice, known damage tag, and either a limited usage ledger or positive target cooldown; require_actual_hp_loss optionally gates the completed incoming attack's actual HP damage"
                );
            }
            if (
                value.mitigation_bypass_required_trait_id != ""
                && !EquipmentAbilityContentRegistry.ContainsValue(
                    context.KnownTraitIds,
                    value.mitigation_bypass_required_trait_id
                )
            )
            {
                AddRetaliationError(
                    errors,
                    "EQA_REFERENCE_UNKNOWN_RETALIATION_BYPASS_TRAIT",
                    path + ".mitigation_bypass_required_trait_id",
                    $"trait_id {value.mitigation_bypass_required_trait_id} is not known"
                );
            }
        }
    }

    private static void AddRetaliationError(
        List<string> errors,
        string code,
        string path,
        string message
    ) => EquipmentAbilityContentRegistry.AddError(errors, code, path, message);
}
