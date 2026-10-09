using System.Collections.Generic;
using Godot;

// A single committed projectile. No hit checks or trajectory rules run in the player.
internal sealed record BattleRangedShotPresentation(
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot SourceAfter,
    BattleActionUnitSnapshot TargetAfter,
    BattleActionUnitSnapshot TargetAtImpact,
    BattleFacing AttackFacing,
    bool Hit, bool CriticalHit, int Damage, int ShieldAbsorbed,
    bool Blocked, Vector2? BlockedCoord, string AnimationProfileId) : BattleActionPresentation
{
    internal bool UsesArrow { get; init; } = true;
    internal int BlockedHeight { get; init; }
    internal BattleRangedShotControl ControlAttempt { get; init; }
    internal BattleRangedShotControl ControlApplied { get; init; }
    internal int ControlDurationTu { get; init; }
    internal bool ArmorBreakAttempt { get; init; }
    internal BattleRangedShotArmorBreak ArmorBreakAtImpact { get; init; }
    internal override IEnumerable<StringName> PresentedUnitIds =>
        new[] { SourceBefore.UnitId, TargetBefore.UnitId };
}

internal sealed record BattleRangedShotArmorBreak(int ArmorClassPenalty, int DurationTu);
