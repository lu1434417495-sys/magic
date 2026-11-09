internal static partial class EquipmentAbilityDefinitionProjection
{
    internal static EquipmentCommandSupportKind ProjectCommandSupportKind(
        string value
    ) => EquipmentCommandSupportKinds.Parse(value);

    internal static PrepareCommandSupportActionPayloadDefinition
        ProjectPrepareCommandSupportPayload(
            PrepareCommandSupportActionPayloadImportModel value
        ) => new()
        {
            PreparationKind = ProjectCommandSupportKind(
                value?.preparation_kind ?? ""
            ),
            DurationTu = value?.duration_tu ?? 0,
            AttackRollBonus = value?.attack_roll_bonus ?? 0,
            ReplacementGroupId = value?.replacement_group_id ?? "",
        };
}
