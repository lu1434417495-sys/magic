using System;
using Godot;

internal static class BattleFacingRules
{
    internal static bool IsValid(BattleFacing facing) =>
        facing is >= BattleFacing.East and <= BattleFacing.North;

    internal static bool IsFacingLocked(BattleUnitReadView unit)
    {
        foreach (BattleStatusReadView status in unit.StatusEffects())
            if (status.LockFacing && status.Stacks > 0 && status.DurationTu != 0)
                return true;
        return false;
    }

    internal static bool IsFacingSelectionBlocked(BattleUnitReadView unit)
    {
        if (!unit.IsValid || !unit.IsAlive
            || unit.HasStatusEffect(BattleStatusSemanticTable.STATUS_PETRIFIED)
            || unit.HasStatusEffect(BattleStatusSemanticTable.STATUS_PARALYZED)
            || unit.HasStatusEffect(BattleStatusSemanticTable.STATUS_TIME_STASIS)
            || IsFacingLocked(unit))
            return true;
        foreach (BattleStatusReadView status in unit.StatusEffects())
            if (status.SkipTurn && status.Stacks > 0) return true;
        return false;
    }

    // Runtime requests respect control effects. The raw state setter remains
    // available to initialization and exact snapshot restoration.
    internal static BattleFacing ResolveRequestedFacing(BattleUnitReadView unit, BattleFacing requested) =>
        IsFacingLocked(unit) ? unit.Facing : requested;

    internal static Vector2I Direction(BattleFacing facing) => facing switch
    {
        BattleFacing.East => Vector2I.Right,
        BattleFacing.South => Vector2I.Down,
        BattleFacing.West => Vector2I.Left,
        BattleFacing.North => Vector2I.Up,
        _ => throw new ArgumentOutOfRangeException(nameof(facing)),
    };

    internal static string DisplayName(BattleFacing facing) => facing switch
    {
        BattleFacing.East => "右前",
        BattleFacing.South => "左前",
        BattleFacing.West => "左后",
        BattleFacing.North => "右后",
        _ => "",
    };

    internal static Vector2I CenterTwice(BattleUnitReadView unit) =>
        unit.Coord * 2 + unit.FootprintSize - Vector2I.One;

    internal static BattleFacing FaceVector(Vector2I vector, BattleFacing current)
    {
        if (vector == Vector2I.Zero) return current;
        int x = Math.Abs(vector.X), y = Math.Abs(vector.Y);
        Vector2I old = Direction(current);
        if (x == y && (long)old.X * vector.X + (long)old.Y * vector.Y > 0) return current;
        return x >= y
            ? (vector.X > 0 ? BattleFacing.East : BattleFacing.West)
            : (vector.Y > 0 ? BattleFacing.South : BattleFacing.North);
    }

    internal static BattleAttackSide GetAttackSide(
        BattleUnitReadView attacker, BattleUnitReadView defender) =>
        !attacker.IsValid || !defender.IsValid ? BattleAttackSide.Front
            : GetAttackSide(CenterTwice(attacker) - CenterTwice(defender), defender.Facing);

    internal static BattleAttackSide GetAttackSide(Vector2I toAttacker, BattleFacing facing)
    {
        if (toAttacker == Vector2I.Zero) return BattleAttackSide.Front;
        Vector2I forward = Direction(facing);
        long along = (long)forward.X * toAttacker.X + (long)forward.Y * toAttacker.Y;
        long across = Math.Abs((long)forward.X * toAttacker.Y - (long)forward.Y * toAttacker.X);
        // Exact diagonal boundaries count as sides; height never changes the sector.
        return along > across ? BattleAttackSide.Front
            : along < -across ? BattleAttackSide.Rear : BattleAttackSide.Side;
    }

    internal static int ArmorClassPenalty(BattleAttackSide side) => side switch
    {
        BattleAttackSide.Side => 1,
        BattleAttackSide.Rear => 2,
        _ => 0,
    };

    internal static BattleFacing ChooseDefensiveFacing(
        BattleState state,
        BattleUnitState unit,
        BattleGridService gridService = null
    )
    {
        if (IsFacingLocked(unit)) return unit.Facing;
        BattleFacing best = unit.Facing;
        double bestExposure = Exposure(best);
        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
        {
            double exposure = Exposure(facing);
            if (exposure < bestExposure - 0.000001) { best = facing; bestExposure = exposure; }
        }
        return best;

        double Exposure(BattleFacing facing)
        {
            double result = 0;
            foreach (BattleUnitState other in state.Units())
            {
                if (!other.IsAlive() || other.faction_id == unit.faction_id) continue;
                if (gridService != null && !BattleObservationRules.CanTarget(state, gridService, unit, other))
                    continue;
                Vector2I delta = CenterTwice(other) - CenterTwice(unit);
                result += ArmorClassPenalty(GetAttackSide(delta, facing))
                    / (1.0 + Math.Abs(delta.X) + Math.Abs(delta.Y));
            }
            return result;
        }
    }

    internal static BattleFacing ChooseDefensiveFacing(SanitizedBattleView view)
    {
        if (!view.IsValid) return BattleFacing.East;
        BattleUnitReadView unit = view.GetObserverUnit();
        if (!unit.IsValid) return BattleFacing.East;
        if (IsFacingLocked(unit)) return unit.Facing;
        BattleFacing best = unit.Facing;
        double bestExposure = Exposure(best);
        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
        {
            double exposure = Exposure(facing);
            if (exposure < bestExposure - 0.000001) { best = facing; bestExposure = exposure; }
        }
        return best;

        double Exposure(BattleFacing facing)
        {
            double result = 0;
            foreach (BattleUnitReadView other in view.AliveUnits())
            {
                if (!other.IsValid || other.FactionId == unit.FactionId) continue;
                Vector2I delta = CenterTwice(other) - CenterTwice(unit);
                result += ArmorClassPenalty(GetAttackSide(delta, facing))
                    / (1.0 + Math.Abs(delta.X) + Math.Abs(delta.Y));
            }
            return result;
        }
    }
}
