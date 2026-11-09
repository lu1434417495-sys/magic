using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentRetaliationDefinition> ProjectRetaliations(
        IReadOnlyList<EquipmentRetaliationImportModel> values
    )
    {
        var result = new List<EquipmentRetaliationDefinition>();
        foreach (
            EquipmentRetaliationImportModel value in
            values ?? Array.Empty<EquipmentRetaliationImportModel>()
        )
        {
            if (value == null)
                continue;
            EquipmentAbilityUsagePeriodKinds.TryParse(
                value.usage_period_kind,
                out EquipmentAbilityUsagePeriodKind period
            );
            result.Add(
                new EquipmentRetaliationDefinition
                {
                    ReactionId = value.reaction_id,
                    ReplacementGroupId = value.replacement_group_id,
                    Priority = value.priority,
                    RequiresMeleeHit = value.requires_melee_hit,
                    RequireActualHpLoss = value.require_actual_hp_loss,
                    Radius = value.radius,
                    TargetTeamFilter = value.target_team_filter,
                    DamageDiceCount = value.damage_dice_count,
                    DamageDiceSides = value.damage_dice_sides,
                    DamageTag = value.damage_tag,
                    UsageKey = value.usage_key,
                    UsagePeriodKind = period,
                    MaxUsesPerPeriod = value.max_uses_per_period,
                    TargetCooldownTu = value.target_cooldown_tu,
                    MitigationBypassRequiredTraitId =
                        value.mitigation_bypass_required_trait_id,
                }
            );
        }
        return result.AsReadOnly();
    }
}
