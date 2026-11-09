using Godot;

public sealed class EquipmentMindReadProfileDefinition
{
    public StringName ActivationSkillId { get; init; } = "";
    public StringName SaveDcSourceAbility { get; init; } = "";
    public int SaveDcBonus { get; init; }
    public int Range { get; init; }
}
