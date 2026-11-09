using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateIlluminationAuras(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".illumination_auras";
        if (binding.illumination_auras == null)
        {
            EquipmentAbilityContentRegistry.AddError(errors, "EQA_ILLUMINATION_LIST_MISSING", path, "illumination_auras must be a non-null list");
            return;
        }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var aura in binding.illumination_auras)
        {
            if (aura == null || string.IsNullOrWhiteSpace(aura.aura_id) || !ids.Add(aura.aura_id)
                || aura.radius <= 0 || !aura.require_line_of_sight)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_ILLUMINATION_SHAPE_INVALID", path,
                    "illumination requires a unique non-empty aura_id, positive radius and require_line_of_sight=true");
        }
    }
}
