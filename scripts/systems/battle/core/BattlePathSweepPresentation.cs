using System.Collections.Generic;
using Godot;

internal enum BattlePathSweepPresentationStyle { None, MeleeWhirl }

internal sealed record BattlePathSweepCell(Vector2I Coord, int Height, bool Allowed);
internal sealed record BattlePathSweepContact(BattleActionUnitSnapshot TargetBefore,
    bool Hit, bool Critical, int HpDamage, int ShieldAbsorbed, bool Immune)
{
    internal BattleDamagePresentation DamagePresentation { get; init; } = BattleDamagePresentation.Empty;
}
internal sealed record BattlePathSweepStatus(StringName UnitId, StringName StatusId);

// Entry and sweep are distinct: terrain can stop a unit after a successful move.
internal sealed record BattlePathSweepStep(int Index, bool Moved, bool AttackExecuted,
    BattleActionUnitSnapshot SourceBefore, BattleActionUnitSnapshot SourceAtEntry,
    IReadOnlyList<BattleActionUnitSnapshot> Before,
    IReadOnlyList<BattleActionUnitSnapshot> BeforeMove,
    IReadOnlyList<BattleActionUnitSnapshot> BeforeSweep,
    IReadOnlyList<BattleActionUnitSnapshot> AfterSweep,
    IReadOnlyList<BattleActionUnitSnapshot> After,
    IReadOnlyList<BattlePathSweepCell> Cells,
    IReadOnlyList<BattlePathSweepContact> Contacts)
{
    internal IReadOnlyList<BattleBarrierPresentation> BarrierPassages { get; init; } = System.Array.Empty<BattleBarrierPresentation>();
}

internal sealed record BattlePathSweepPresentation(BattlePathSweepPresentationStyle Style,
    BattleActionUnitSnapshot SourceBefore, Vector2I Direction,
    IReadOnlyList<BattleActionUnitSnapshot> UnitsBefore,
    IReadOnlyList<BattlePathSweepStep> Steps,
    IReadOnlyList<BattleActionUnitSnapshot> UnitsAfter,
    IReadOnlyList<BattlePathSweepStatus> AppliedStatuses, string StopReason) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds => new[] { SourceBefore.UnitId };
}
