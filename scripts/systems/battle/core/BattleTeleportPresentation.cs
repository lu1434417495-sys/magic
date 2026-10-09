using System.Collections.Generic;
using Godot;

// A committed spatial relocation, never a path through intermediate cells.
internal sealed record BattleTeleportPresentation(
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot SourceAfter,
    bool Relocated) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds => new[] { SourceBefore.UnitId };
}
