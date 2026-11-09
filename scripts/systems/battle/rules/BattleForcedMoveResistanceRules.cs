using System;
using Godot;

internal static class BattleForcedMoveResistanceRules
{
    internal static readonly StringName TraitDerivedStatusId =
        "trait_forced_move_distance_reduction";

    internal static int ResolveDistance(
        BattleUnitState targetUnit,
        BattleForcedMoveMode mode,
        int requestedDistance
    ) => ResolveDistanceCore(mode, requestedDistance, GetReduction(targetUnit));

    internal static int ResolveDistance(
        BattleUnitReadView targetUnit,
        BattleForcedMoveMode mode,
        int requestedDistance
    ) => ResolveDistanceCore(mode, requestedDistance, GetReduction(targetUnit));

    internal static int GetReduction(BattleUnitState targetUnit)
    {
        BattleStatusEffectState status = targetUnit?.GetStatusEffect(TraitDerivedStatusId);
        return status != null && status.stacks > 0 ? Math.Max(status.power, 0) : 0;
    }

    internal static int GetReduction(BattleUnitReadView targetUnit)
    {
        if (!targetUnit.IsValid)
            return 0;
        BattleStatusReadView status = targetUnit.GetStatus(TraitDerivedStatusId);
        return status.IsValid && status.Stacks > 0 ? Math.Max(status.Power, 0) : 0;
    }

    private static int ResolveDistanceCore(
        BattleForcedMoveMode mode,
        int requestedDistance,
        int reduction
    )
    {
        int normalizedDistance = Math.Max(requestedDistance, 0);
        if (
            mode is not (
                BattleForcedMoveMode.Knockback
                or BattleForcedMoveMode.WindPush
                or BattleForcedMoveMode.AirbornePull
                or BattleForcedMoveMode.PullTowardSource
            )
        )
        {
            return normalizedDistance;
        }
        return Math.Max(normalizedDistance - Math.Max(reduction, 0), 0);
    }
}
