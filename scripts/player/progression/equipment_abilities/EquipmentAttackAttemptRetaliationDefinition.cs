using Godot;

public sealed class EquipmentAttackAttemptRetaliationDefinition
{
    public StringName ReactionId { get; init; } = "";
    public int Priority { get; init; }
    public int Radius { get; init; }
    public StringName TargetTeamFilter { get; init; } = "";
    public int ChanceBasisPoints { get; init; }
    public int TargetCooldownTu { get; init; }
    public int SaveDc { get; init; }
    public StringName SaveDcMode { get; init; } = "";
    public StringName SaveDcSourceAbility { get; init; } = "";
    public int SaveDcBonus { get; init; }
    public StringName SaveAbility { get; init; } = "";
    public StringName SaveTag { get; init; } = "";
    public int DamageDiceCount { get; init; }
    public int DamageDiceSides { get; init; }
    public StringName DamageTag { get; init; } = "";
    public bool HalfDamageOnSaveSuccess { get; init; }
}
