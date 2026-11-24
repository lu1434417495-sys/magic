using Godot;

internal sealed class EquipmentHealingAreaDefinition
{
    internal StringName ProfileId { get; init; } = "";
    internal StringName ActivationSkillId { get; init; } = "";
    internal StringName RequiredSummonStateKey { get; init; } = "";
    internal int Radius { get; init; }
    internal int DurationTu { get; init; }
    internal int TickIntervalTu { get; init; }
    internal int HealMaxHpPercent { get; init; }
    internal int MaxTargets { get; init; }
}
internal sealed class EquipmentStationaryHealingDefinition
{
    internal StringName ProfileId { get; init; } = "";
    internal int TickIntervalTu { get; init; }
    internal int HealAmount { get; init; }
}
