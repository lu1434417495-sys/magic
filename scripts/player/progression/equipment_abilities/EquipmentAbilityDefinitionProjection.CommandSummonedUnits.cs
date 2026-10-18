internal static partial class EquipmentAbilityDefinitionProjection
{
    internal static CommandSummonedUnitsActionPayloadDefinition ProjectCommandSummonedUnitsPayload(
        CommandSummonedUnitsActionPayloadImportModel value
    ) => new()
    {
        SourceBindingId = value?.source_binding_id ?? "",
        StateKey = value?.state_key ?? "",
        TargetSelector = value?.target_selector ?? "",
        MaximumTargetRange = value?.maximum_target_range ?? 0,
        RequiresSourceLos = value?.requires_source_los ?? false,
    };
}
