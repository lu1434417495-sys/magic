using Godot;

/// <summary>Ordinary equipment light; never qualifies as moonlight.</summary>
public sealed record EquipmentIlluminationAuraDefinition
{
    public StringName AuraId { get; init; } = "";
    public int Radius { get; init; }
    public bool RequireLineOfSight { get; init; } = true;
    public bool SuppressMagicalDarkness { get; init; }
}
