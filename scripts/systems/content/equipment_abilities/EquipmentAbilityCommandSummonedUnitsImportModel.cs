internal sealed class CommandSummonedUnitsActionPayloadImportModel
    : IEquipmentAbilityActionPayloadImportModel
{
    internal string source_binding_id { get; init; } = "";
    internal string state_key { get; init; } = "";
    internal string target_selector { get; init; } = "";
    internal int maximum_target_range { get; init; }
    internal bool requires_source_los { get; init; }
}
