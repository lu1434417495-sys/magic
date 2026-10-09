using System.Collections.Generic;
using Godot;

internal sealed record BattleOrbitFormationPresentation(BattleActionUnitSnapshot Before,
    BattleActionUnitSnapshot After, string AnimationProfileId) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds => new[] { Before.UnitId };
}

internal sealed record BattleOrbitReactionPresentation(BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore, BattleActionUnitSnapshot SourceAfter,
    BattleActionUnitSnapshot TargetAfter, bool Hit, int Damage, int ShieldAbsorbed,
    bool Immune, string AnimationProfileId) : BattleActionPresentation
{
    internal override bool IsDeferredReaction => true;
    internal override IReadOnlyList<BattleActionUnitSnapshot> ReactionBaseline => new[] { SourceBefore, TargetBefore };
    internal override IEnumerable<StringName> PresentedUnitIds => new[] { SourceBefore.UnitId, TargetBefore.UnitId };
}
