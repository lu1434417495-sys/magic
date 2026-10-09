using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum BattleOrderedProjectileOutcome { Hit, Blocked, Fizzle }

internal sealed record BattleOrderedProjectileSlot(
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot TargetAtImpact,
    BattleOrderedProjectileOutcome Outcome,
    int Damage, int ShieldAbsorbed, bool Immune,
    Vector2? BlockedCoord = null, int BlockedHeight = 0, BattleBarrierPresentation BarrierContact = null)
{
    internal BattleDamagePresentation DamagePresentation { get; init; } = BattleDamagePresentation.Empty;
}

// Slot order and repeated targets are preserved, including unlaunched/fizzled slots.
internal sealed record BattleOrderedProjectilePresentation(
    BattleActionUnitSnapshot SourceBefore,
    IReadOnlyList<BattleOrderedProjectileSlot> Slots,
    IReadOnlyList<BattleActionUnitSnapshot> UnitsAfter,
    string AnimationProfileId) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds => UnitsAfter.Select(unit => unit.UnitId);
}
