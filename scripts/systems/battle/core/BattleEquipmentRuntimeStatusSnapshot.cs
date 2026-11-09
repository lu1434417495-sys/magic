internal sealed record BattleEquipmentRuntimeStatusSnapshot(
    bool HasInsightCapability,
    int ObservableInsightCount,
    int NearestInsightExpiryRemainingTu,
    bool HasInsightRefund,
    int RefundRemainingUses,
    int RefundCooldownRemainingTu,
    int RitualRemainingTu,
    int ObservationRadius,
    bool ObservationOwnerOnlyAttackBenefit,
    bool ObservationSharesLocationWithFaction,
    int PreparationRemainingTu,
    int PreparationAuthorizationsRemaining,
    int PersistentHpMaxPenalty
)
{
    internal static BattleEquipmentRuntimeStatusSnapshot Empty { get; } =
        new(false, 0, 0, false, 0, 0, 0, 0, false, false, 0, 0, 0);

    internal bool HasAny =>
        HasInsightCapability
        || HasInsightRefund
        || RitualRemainingTu > 0
        || ObservationRadius > 0
        || PreparationRemainingTu > 0
        || PreparationAuthorizationsRemaining > 0
        || PersistentHpMaxPenalty > 0;
}
