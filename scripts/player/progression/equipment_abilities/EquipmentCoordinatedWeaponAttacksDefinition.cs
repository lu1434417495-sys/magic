using Godot;

public sealed class CoordinatedWeaponAttacksActionPayloadDefinition : EquipmentAbilityActionPayloadDefinition
{
    public StringName ActorSelector { get; init; } = "";
    public StringName TargetSelector { get; init; } = "";
    public int ActorRadius { get; init; }
    public int MinActors { get; init; }
    public int MaxActors { get; init; }
    public bool RequireActorWeaponRange { get; init; }
    public bool RequireActorLineOfSight { get; init; }
    public StringName RequiredSourceStatusId { get; init; } = "";
}
