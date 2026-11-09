using System.Collections.Generic;

internal static class EquipmentCommandSupportValidator
{
    private const int TuGranularity = 5;

    internal static void Validate(
        PrepareCommandSupportActionPayloadImportModel payload,
        string path,
        List<string> errors
    )
    {
        if (
            payload == null
            || EquipmentCommandSupportKinds.Parse(payload.preparation_kind)
                == EquipmentCommandSupportKind.Unknown
            || (EquipmentCommandSupportKinds.Parse(payload.preparation_kind) == EquipmentCommandSupportKind.Precision
                ? payload.attack_roll_bonus <= 0 || payload.attack_roll_bonus > 20
                : payload.attack_roll_bonus != 0)
            || payload.duration_tu <= 0
            || payload.duration_tu % TuGranularity != 0
            || string.IsNullOrWhiteSpace(payload.replacement_group_id)
        )
        {
            EquipmentAbilityContentRegistry.AddError(
                errors,
                "EQA_COMMAND_SUPPORT_INVALID",
                path,
                "prepare_command_support requires guard/pursuit or precision with a positive bounded attack bonus, a positive 5-TU duration, and replacement_group_id"
            );
        }
    }
}
