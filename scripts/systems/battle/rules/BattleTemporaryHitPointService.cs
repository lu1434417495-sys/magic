internal static class BattleTemporaryHitPointService
{
    internal static bool CanImprove(
        BattleUnitState target,
        int amount,
        int expiresTu,
        BattleTemporaryHitPointSourceIdentity sourceIdentity,
        int currentTu = 0
    ) => target?.CanImproveTemporaryHitPointsTyped(
        amount,
        expiresTu,
        sourceIdentity,
        currentTu
    ) == true;

    internal static bool Grant(
        BattleUnitState target,
        int amount,
        int expiresTu,
        BattleTemporaryHitPointSourceIdentity sourceIdentity,
        int currentTu = 0
    ) => target?.GrantTemporaryHitPointsTyped(
        amount,
        expiresTu,
        sourceIdentity,
        currentTu
    ) == true;

    internal static BattleTemporaryHitPointDrainResult Absorb(
        BattleUnitState target,
        int damage,
        int currentTu
    ) => target?.DrainTemporaryHitPointsTyped(damage, currentTu)
        ?? new BattleTemporaryHitPointDrainResult(0, false);

    internal static BattleUnitTemporaryHitPointSnapshot Read(
        BattleUnitState target,
        int currentTu
    ) => target?.GetTemporaryHitPointStateTyped(currentTu)
        ?? BattleUnitTemporaryHitPointSnapshot.Empty;

    internal static void Clear(BattleUnitState target) =>
        target?.ClearTemporaryHitPointsTyped();
}
