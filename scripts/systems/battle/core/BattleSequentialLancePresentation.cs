using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum BattleSequentialLanceStop { TargetLimit, RangeEnd, Obstruction, NonHostile, Miss, SourceLost, TargetLost, Interrupted }
internal enum BattleSequentialLanceOutcome { Hit, Miss, Blocked, Fizzle }

internal sealed record BattleSequentialLanceContact(
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot TargetAtImpact,
    BattleSequentialLanceOutcome Outcome,
    int Damage, int ShieldAbsorbed, bool Critical, bool Immune,
    Vector2? BlockedCoord = null, int BlockedHeight = 0, BattleBarrierPresentation BarrierContact = null)
{
    internal BattleDamagePresentation DamagePresentation { get; init; } = BattleDamagePresentation.Empty;
}

// A single projectile visits only contacts actually resolved by the command. The
// committed terminal point prevents the renderer from inventing further targets.
internal sealed record BattleSequentialLancePresentation(
    BattleActionUnitSnapshot SourceBefore,
    IReadOnlyList<BattleSequentialLanceContact> Contacts,
    Vector2 TerminalCoord, int TerminalHeight, BattleSequentialLanceStop Stop,
    IReadOnlyList<BattleActionUnitSnapshot> UnitsAfter,
    string AnimationProfileId) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds => UnitsAfter.Select(unit => unit.UnitId);
}
