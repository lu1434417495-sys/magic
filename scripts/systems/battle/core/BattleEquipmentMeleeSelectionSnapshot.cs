using Godot;

internal sealed record BattleEquipmentMeleeSelectionSnapshot(
    StringName PoolId,
    int AvailableCharges,
    int PendingCharges,
    bool DischargeSelected,
    StringName BurstModifierId,
    int BurstRemaining,
    int BurstSegments
)
{
    internal static BattleEquipmentMeleeSelectionSnapshot Empty { get; } =
        new("", 0, 0, false, "", 0, 0);

    internal string ChargeStatusText { get; init; } = "";
    internal string ChargeTooltipText { get; init; } = "";
    internal string DischargeButtonText { get; init; } = "";
    internal string DischargeTooltipText { get; init; } = "";
    internal string BurstLabel { get; init; } = "";
    internal string BurstTooltipText { get; init; } = "";
    internal int MaxBurstSegments { get; init; } = 0;

    internal bool HasDischarge => PoolId != "";

    internal bool HasBurst => BurstModifierId != "";

    internal bool IsVisible => HasDischarge || HasBurst;
}
