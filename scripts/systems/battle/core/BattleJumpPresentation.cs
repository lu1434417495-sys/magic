using System.Collections.Generic;

// The committed ground jump and the same clearance height used by jump legality.
internal sealed record BattleJumpPresentation(
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot SourceAfter,
    int ArcHeight,
    bool Relocated) : BattleActionPresentation
{
    internal override IEnumerable<Godot.StringName> PresentedUnitIds => new[] { SourceBefore.UnitId };
}
