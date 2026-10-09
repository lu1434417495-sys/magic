using Godot;
using System.Collections.Generic;

internal enum BattleMeleeStrikePresentationStyle { WeaponAttack, ShadowStitch }

// Actual results. AttackFacing is visual only; snapshots retain defensive facing.
internal sealed record BattleMeleeStrikePresentation(
    BattleMeleeStrikePresentationStyle Style,
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot SourceAfter,
    BattleActionUnitSnapshot TargetAfter,
    BattleActionUnitSnapshot TargetAtImpact,
    BattleFacing AttackFacing,
    bool Hit,
    bool CriticalHit,
    bool FacingLockApplied,
    int Damage,
    int ShieldAbsorbed) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds =>
        new[] { SourceBefore.UnitId, TargetBefore.UnitId };
}
