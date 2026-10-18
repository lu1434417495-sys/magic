using Godot;

public sealed class CommandSummonedUnitsActionPayloadDefinition
    : EquipmentAbilityActionPayloadDefinition
{
    public StringName SourceBindingId { get; init; } = "";
    public StringName StateKey { get; init; } = "";
    public StringName TargetSelector { get; init; } = "skill_target";
    public int MaximumTargetRange { get; init; }
    public bool RequiresSourceLos { get; init; }
}
