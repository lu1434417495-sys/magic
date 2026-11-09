using Godot;

public sealed class EquipmentRetaliationDefinition
{
    public StringName ReactionId { get; init; } = "";
    public StringName ReplacementGroupId { get; init; } = "";
    public int Priority { get; init; }
    public bool RequiresMeleeHit { get; init; }
    public bool RequireActualHpLoss { get; init; }
    public int Radius { get; init; }
    public StringName TargetTeamFilter { get; init; } = "";
    public int DamageDiceCount { get; init; }
    public int DamageDiceSides { get; init; }
    public StringName DamageTag { get; init; } = "";
    public StringName UsageKey { get; init; } = "";
    public EquipmentAbilityUsagePeriodKind UsagePeriodKind { get; init; }
    public int MaxUsesPerPeriod { get; init; }
    public int TargetCooldownTu { get; init; }
    public StringName MitigationBypassRequiredTraitId { get; init; } = "";
}
