using System;
using Godot;

// Grid directions, independent of the isometric camera and artwork names.
public enum BattleFacing { East, South, West, North }
public enum BattleAttackSide { Front, Side, Rear }
internal enum BattleMovementFacingPolicy { FollowPath, Preserve }

public partial class BattleUnitState
{
    private BattleFacing _facing = BattleFacing.East;
    internal BattleFacing Facing => _facing;

    internal void SetFacing(BattleFacing facing)
    {
        if (!BattleFacingRules.IsValid(facing))
            throw new ArgumentOutOfRangeException(nameof(facing));
        _facing = facing;
    }
}
