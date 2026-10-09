using Godot;
using System.Collections.Generic;

internal enum BattleChainPresentationStyle { None, Lightning }

internal sealed record BattleChainPresentationHop(
    BattleActionUnitSnapshot Origin,
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot TargetAtImpact,
    Vector2I OriginCoord,
    Vector2I TargetCoord,
    bool OriginWasConductive,
    bool Blocked,
    Vector2? BlockedCoord,
    int Damage,
    int ShieldAbsorbed,
    bool SaveSucceeded,
    bool ShockApplied,
    BattleBarrierPresentation BarrierContact = null)
{
    internal BattleDamagePresentation DamagePresentation { get; init; } = BattleDamagePresentation.Empty;
}

internal sealed record BattleChainPresentation(
    BattleChainPresentationStyle Style,
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot SourceAfter,
    IReadOnlyList<BattleChainPresentationHop> Hops,
    IReadOnlyList<BattleActionUnitSnapshot> UnitsAfter,
    bool ProtectedFumble,
    bool BacklashTriggered) : BattleActionPresentation
{
    internal string AnimationProfileId { get; init; } = "";

    internal override IEnumerable<StringName> PresentedUnitIds => new[] { SourceBefore.UnitId };
}
