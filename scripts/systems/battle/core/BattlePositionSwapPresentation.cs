using System.Collections.Generic;
using Godot;

internal enum BattlePositionSwapOutcome { Swapped, Resisted, Immune, Failed }

// One committed exchange. Both participants cross the same presentation boundary;
// neither endpoint is inferred from the other participant's final location.
internal sealed record BattlePositionSwapPresentation(
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot SourceAfter,
    BattleActionUnitSnapshot TargetAfter,
    BattlePositionSwapOutcome Outcome) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds =>
        new[] { SourceBefore.UnitId, TargetBefore.UnitId };
}
