using Godot;

public enum EquipmentCommandSupportKind
{
    Unknown = 0,
    Guard,
    Pursuit,
    Precision,
}

internal static class EquipmentCommandSupportKinds
{
    internal static EquipmentCommandSupportKind Parse(StringName value) =>
        ProgressionDataUtils.to_string_name(value).ToString() switch
        {
            "guard" => EquipmentCommandSupportKind.Guard,
            "pursuit" => EquipmentCommandSupportKind.Pursuit,
            "precision" => EquipmentCommandSupportKind.Precision,
            _ => EquipmentCommandSupportKind.Unknown,
        };

    internal static StringName ToWireId(EquipmentCommandSupportKind kind) =>
        kind switch
        {
            EquipmentCommandSupportKind.Guard => new StringName("guard"),
            EquipmentCommandSupportKind.Pursuit => new StringName("pursuit"),
            EquipmentCommandSupportKind.Precision => new StringName("precision"),
            _ => new StringName(""),
        };
}

public sealed class PrepareCommandSupportActionPayloadDefinition
    : EquipmentAbilityActionPayloadDefinition
{
    public EquipmentCommandSupportKind PreparationKind { get; init; }
    public int DurationTu { get; init; }
    public int AttackRollBonus { get; init; }
    public StringName ReplacementGroupId { get; init; } = "";
}
