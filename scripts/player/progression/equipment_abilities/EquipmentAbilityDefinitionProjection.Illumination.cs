using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentIlluminationAuraDefinition> ProjectIlluminationAuras(
        IReadOnlyList<EquipmentIlluminationAuraImportModel> values)
    {
        var result = new List<EquipmentIlluminationAuraDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentIlluminationAuraImportModel>())
            if (value != null) result.Add(new()
            {
                AuraId = value.aura_id, Radius = value.radius,
                RequireLineOfSight = value.require_line_of_sight,
                SuppressMagicalDarkness = value.suppress_magical_darkness,
            });
        return result.AsReadOnly();
    }
}
