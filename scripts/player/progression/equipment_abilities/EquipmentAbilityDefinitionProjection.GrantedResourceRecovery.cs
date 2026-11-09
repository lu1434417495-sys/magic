using System;
using System.Collections.Generic;
using System.Linq;

internal static partial class EquipmentAbilityDefinitionProjection
{
    internal static IReadOnlyList<EquipmentGrantedResourceRecoveryDefinition> ProjectGrantedResourceRecoveries(IReadOnlyList<EquipmentGrantedResourceRecoveryImportModel> values) =>
        Array.AsReadOnly(values.Select(v => new EquipmentGrantedResourceRecoveryDefinition
        { GrantedActionId = v.granted_action_id, MpAmount = v.mp_amount, HpMaxPercent = v.hp_max_percent, MpMaxPercent = v.mp_max_percent }).ToArray());
}
