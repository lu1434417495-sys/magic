using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentImmunityRecoveryDefinition> ProjectImmunityRecoveries(IReadOnlyList<EquipmentImmunityRecoveryImportModel> values)
    {
        var result = new List<EquipmentImmunityRecoveryDefinition>();
        foreach (var v in values ?? Array.Empty<EquipmentImmunityRecoveryImportModel>())
        {
            result.Add(new EquipmentImmunityRecoveryDefinition
            {
                RecoveryId = v.recovery_id,
                DamageTag = v.damage_tag,
                RequiredStatusId = v.required_status_id,
                ImmunityBindingIds = CopyStringNames(v.immunity_binding_ids),
                MultiplierPercent = v.multiplier_percent,
                CapKind = EquipmentHealingCapContentRules.TryParse(v.cap_kind, out var kind) ? kind : throw new InvalidOperationException("Invalid heal cap"),
                MaxAmount = v.max_amount,
                MaxHpPercentBasisPoints = v.max_hp_percent_basis_points,
                MinimumCap = v.minimum_cap,
            });
        }
        return result.AsReadOnly();
    }
}
