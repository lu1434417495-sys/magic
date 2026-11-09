using Godot;

public enum EquipmentSpatialProfileKind { Unknown, ReactionBlink, Phase, Form, TeleportAura, SpellEmpowerment, ForcedTeleportImmunity }

public sealed record EquipmentSpatialProfileDefinition
{
    public StringName ProfileId { get; init; } = "";
    public StringName GroupId { get; init; } = "";
    public EquipmentSpatialProfileKind Kind { get; init; }
    public StringName ActivationSkillId { get; init; } = "";
    public StringName EndSkillId { get; init; } = "";
    public StringName StatusId { get; init; } = "";
    public int DurationTu { get; init; }
    public int CooldownTu { get; init; }
    public int Radius { get; init; }
    public int UsesPerBattle { get; init; }
    public int CheckIntervalTu { get; init; }
    public int SaveDc { get; init; }
    public int CheckStatusDurationTu { get; init; }
    public int DamagePercent { get; init; }
}
