using System;

internal static class BattleKnockbackDistanceRules
{
    internal static int ResolveEffectiveDistance(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleForcedMoveMode mode,
        int authoredDistance
    ) => BattleTargetTeamRules.IsUnitValidForFilter(sourceUnit, targetUnit, "enemy")
        && BattleEquipmentDefenseRules.ForcedMoveImmune(targetUnit, mode == BattleForcedMoveMode.Knockback)
        ? 0 : BattleForcedMoveResistanceRules.ResolveDistance(
        targetUnit,
        mode,
        ResolveRequestedDistance(sourceUnit, mode, authoredDistance)
    );

    internal static int ResolveEffectiveDistance(
        BattleUnitReadView sourceUnit,
        BattleUnitReadView targetUnit,
        BattleForcedMoveMode mode,
        int authoredDistance
    ) => BattleTargetTeamRules.IsUnitValidForFilter(sourceUnit.UnsafeUnitForReadOnlyRules, targetUnit.UnsafeUnitForReadOnlyRules, "enemy")
        && BattleEquipmentDefenseRules.ForcedMoveImmune(targetUnit.UnsafeUnitForReadOnlyRules, mode == BattleForcedMoveMode.Knockback)
        ? 0 : BattleForcedMoveResistanceRules.ResolveDistance(
        targetUnit,
        mode,
        ResolveRequestedDistance(sourceUnit, mode, authoredDistance)
    );

    internal static int ResolveRequestedDistance(
        BattleUnitState sourceUnit,
        BattleForcedMoveMode mode,
        int authoredDistance
    ) => ResolveRequestedDistanceCore(
        mode,
        authoredDistance,
        BattleInnateTraitRules.GetKnockbackDistanceBonus(sourceUnit)
    );

    internal static int ResolveRequestedDistance(
        BattleUnitReadView sourceUnit,
        BattleForcedMoveMode mode,
        int authoredDistance
    ) => ResolveRequestedDistanceCore(
        mode,
        authoredDistance,
        BattleInnateTraitRules.GetKnockbackDistanceBonus(sourceUnit)
    );

    private static int ResolveRequestedDistanceCore(
        BattleForcedMoveMode mode,
        int authoredDistance,
        int sourceBonus
    )
    {
        int normalizedDistance = Math.Max(authoredDistance, 0);
        if (mode != BattleForcedMoveMode.Knockback || normalizedDistance == 0)
            return normalizedDistance;
        return (int)Math.Min(
            (long)normalizedDistance + Math.Max(sourceBonus, 0),
            int.MaxValue
        );
    }
}
