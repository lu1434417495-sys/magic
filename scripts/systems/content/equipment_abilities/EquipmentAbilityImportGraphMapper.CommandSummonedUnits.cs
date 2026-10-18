internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static CommandSummonedUnitsActionPayloadImportModel FromCommandSummonedUnitsDto(
        CommandSummonedUnitsActionPayloadJsonDto value
    ) => new()
    {
        source_binding_id = value?.SourceBindingId ?? "",
        state_key = value?.StateKey ?? "",
        target_selector = value?.TargetSelector ?? "",
        maximum_target_range = value?.MaximumTargetRange ?? 0,
        requires_source_los = value?.RequiresSourceLos ?? false,
    };

    internal static CommandSummonedUnitsActionPayloadJsonDto ToCommandSummonedUnitsDto(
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
