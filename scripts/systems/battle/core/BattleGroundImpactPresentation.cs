using Godot;
using System.Collections.Generic;

internal enum BattleGroundImpactOutcome { Interrupted, ProtectedFumble, Released }

internal sealed record BattleGroundImpactCell(Vector2I Coord, int Height);

// The contact belongs to the barrier selected by the authoritative per-cell clip.
// ContactCoord uses board coordinates, including half-cell boundary positions.
internal sealed record BattleGroundBarrierContact(
    StringName BarrierId, StringName LayerId, Vector2I TargetCoord, Vector2 ContactCoord, int Height,
    BattleBarrierPresentation Presentation = null);

internal sealed record BattleGroundImpactSave(
    bool HasSave, bool Success, bool Immune, int NaturalRoll, int Total, int Dc,
    StringName Ability, StringName SaveTag);

internal sealed record BattleGroundImpactTarget(
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot TargetAtImpact,
    int Damage,
    int ShieldAbsorbed,
    bool DamageSaveSucceeded,
    bool BurningApplied,
    bool Immune,
    IReadOnlyList<BattleGroundImpactSave> SaveResults,
    BattleActionUnitSnapshot TargetAfterResolution = null)
{
    internal BattleDamagePresentation DamagePresentation { get; init; } = BattleDamagePresentation.Empty;
    internal IReadOnlyList<StringName> AppliedStatusIds { get; init; } = System.Array.Empty<StringName>();
    internal bool HasAttackRoll { get; init; }
    internal bool Hit { get; init; }
    internal bool Critical { get; init; }
    internal bool BonusConditionMet { get; init; }
}

internal sealed record BattleGroundImpactPresentation(
    BattleGroundPresentationStyle Style,
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot SourceAfter,
    Vector2I OriginalTargetCoord,
    Vector2I TargetCoord,
    int TargetHeight,
    BattleGroundImpactOutcome Outcome,
    IReadOnlyList<BattleGroundImpactCell> RawCells,
    IReadOnlyList<BattleGroundImpactCell> AllowedCells,
    IReadOnlyList<BattleGroundImpactCell> BlockedCells,
    IReadOnlyList<BattleGroundBarrierContact> BarrierContacts,
    IReadOnlyList<BattleActionUnitSnapshot> UnitsBefore,
    IReadOnlyList<BattleActionUnitSnapshot> UnitsAfter,
    IReadOnlyList<BattleGroundImpactTarget> Targets,
    int MpRefund,
    int ExtraMpDrained,
    bool BacklashTriggered,
    IReadOnlyList<BattleActionUnitSnapshot> UnitsAtImpact = null) : BattleActionPresentation
{
    // Even a released empty-ground cast needs to reach the presentation gateway.
    internal string AnimationProfileId { get; init; } = "";
    internal int SkillLevel { get; init; }
    internal IReadOnlyList<BattleTerrainFieldVisualSnapshot> TerrainFieldsAfter { get; init; }
        = System.Array.Empty<BattleTerrainFieldVisualSnapshot>();

    internal override IEnumerable<StringName> PresentedUnitIds => new[] { SourceBefore.UnitId };

    internal bool Released => Outcome == BattleGroundImpactOutcome.Released;
    internal bool ProtectedFumble => Outcome == BattleGroundImpactOutcome.ProtectedFumble;
}
