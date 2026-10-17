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

    internal bool HasDischarge => PoolId != "";

    internal bool HasBurst => BurstModifierId != "";

    internal bool IsVisible => HasDischarge || HasBurst;
}
