using System.Collections.Generic;
using Godot;

internal sealed record BattleDirectionalBeamContact(
    BattleActionUnitSnapshot Before, BattleActionUnitSnapshot After,
    int Damage, int ShieldAbsorbed, bool Immune, int PathIndex)
{
    internal BattleDamagePresentation DamagePresentation { get; init; } = BattleDamagePresentation.Empty;
}

// Only committed geometry and outcomes cross the asynchronous rendering boundary.
internal sealed record BattleDirectionalBeamPresentation(
    BattleActionUnitSnapshot SourceBefore, BattleActionUnitSnapshot SourceAfter,
    BattleFacing AttackFacing, Vector2I TargetCoord, int TargetHeight,
    IReadOnlyList<BattleGroundImpactCell> Path, IReadOnlyList<BattleGroundImpactCell> AllowedCells,
    IReadOnlyList<BattleGroundBarrierContact> BarrierContacts,
    IReadOnlyList<BattleDirectionalBeamContact> Contacts,
    int SkillLevel, bool Released, string AnimationProfileId) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds => new[] { SourceBefore.UnitId };
}
