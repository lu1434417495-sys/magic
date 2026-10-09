using System.Collections.Generic;
using Godot;

internal sealed record BattleEnergySlashPresentation(
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot SourceAfter,
    BattleActionUnitSnapshot TargetAfter,
    BattleActionUnitSnapshot TargetAtImpact,
    BattleFacing AttackFacing,
    bool Hit, bool CriticalHit, int Damage, int ShieldAbsorbed,
    bool Blocked, Vector2? BlockedCoord, int BlockedHeight,
    string AnimationProfileId) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds =>
        new[] { SourceBefore.UnitId, TargetBefore.UnitId };
}
