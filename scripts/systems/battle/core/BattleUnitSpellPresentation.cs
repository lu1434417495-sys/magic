using System;
using System.Collections.Generic;
using Godot;

internal sealed record BattleUnitSpellStatusPresentation(StringName StatusId, int DurationTu);

internal sealed record BattleUnitSpellPresentation(
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot SourceAfter,
    BattleActionUnitSnapshot TargetAfter,
    BattleActionUnitSnapshot TargetAtImpact,
    BattleFacing AttackFacing,
    bool Released, bool Hit, bool CriticalHit, int Damage, int ShieldAbsorbed,
    bool Blocked, Vector2? BlockedCoord, int BlockedHeight,
    string AnimationProfileId) : BattleActionPresentation
{
    internal IReadOnlyList<BattleUnitSpellStatusPresentation> AppliedStatuses { get; init; } =
        Array.Empty<BattleUnitSpellStatusPresentation>();

    internal override IEnumerable<StringName> PresentedUnitIds =>
        new[] { SourceBefore.UnitId, TargetBefore.UnitId };
}
