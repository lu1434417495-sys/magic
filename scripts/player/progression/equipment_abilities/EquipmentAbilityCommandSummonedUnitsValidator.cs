using System.Collections.Generic;

internal static class EquipmentAbilityCommandSummonedUnitsValidator
{
    internal static void Validate(
        CommandSummonedUnitsActionPayloadImportModel payload,
        string path,
        List<string> errors
    )
    {
        if (
            payload == null
            || string.IsNullOrWhiteSpace(payload.source_binding_id)
            || string.IsNullOrWhiteSpace(payload.state_key)
            || payload.target_selector != "skill_target"
            || payload.maximum_target_range <= 0
            || payload.maximum_target_range > 100
        )
        {
            EquipmentAbilityContentRegistry.AddError(
                errors,
                "EQA_COMMAND_SUMMONED_UNITS_INVALID",
                path,
                "command_summoned_units requires source_binding_id, state_key, skill_target and a target range from 1 to 100"
            );
        }
    }
}
