using Godot;

public sealed record EquipmentSpellAbsorptionProfileDefinition
{
    public StringName PassiveDamageTag { get; init; } = "";
    public bool PassiveEnergyUntilBattleEnd { get; init; }
    public StringName ProfileId { get; init; } = "";
    public StringName PrepareSkillId { get; init; } = "";
    public StringName ReleaseSkillId { get; init; } = "";
    public int Capacity { get; init; }
    public int PrepareDurationTu { get; init; }
    public int EnergyDurationTu { get; init; }
    public StringName ReleaseDamageTag { get; init; } = "";
    public int ReleaseRange { get; init; }
    public StringName ReleaseSaveAbility { get; init; } = "";
    public int ReleaseSaveDc { get; init; }
    public StringName UsageKey { get; init; } = "";
    public StringName UsagePeriod { get; init; } = "";
    public int MaxUses { get; init; }
}
