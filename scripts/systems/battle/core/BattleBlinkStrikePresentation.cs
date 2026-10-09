using Godot;
using System.Collections.Generic;

internal sealed record BattleBlinkStrikePresentation(
    BattleBlinkStrikePresentationStyle Style,
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot SourceAfter,
    BattleActionUnitSnapshot TargetAfter,
    BattleActionUnitSnapshot TargetAtImpact,
    Vector2I Origin,
    Vector2I Destination,
    BattleFacing OriginFacing,
    BattleFacing AttackFacing,
    bool LandingCompleted,
    bool AttackCompleted,
    bool Hit,
    bool CriticalHit,
    bool RearBonusApplied,
    BattleAttackSide AttackSide,
    int Damage,
    int ShieldAbsorbed,
    bool TargetDied,
    int DestinationHeight = 0,
    IReadOnlyList<int> DestinationFootprintHeights = null) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds => new[] { SourceBefore.UnitId };
}
