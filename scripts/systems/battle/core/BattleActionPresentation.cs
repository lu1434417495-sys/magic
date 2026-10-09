using System.Collections.Generic;
using Godot;

// One committed action in the ordered presentation queue. Concrete facts are detached
// records; the player is chosen by fact type, so a queue entry can never be ambiguous.
internal abstract record BattleActionPresentation
{
    internal BattleDamagePresentation DamagePresentation { get; init; } = BattleDamagePresentation.Empty;
    internal BattlePresentationParticipantTimeline Participants { get; init; }
    internal IReadOnlyList<BattleActionPresentation> FollowUps { get; init; } = System.Array.Empty<BattleActionPresentation>();
    internal IReadOnlyList<BattleBarrierPresentation> BarrierInteractions { get; init; } = System.Array.Empty<BattleBarrierPresentation>();
    internal virtual bool IsDeferredReaction => false;
    internal virtual IReadOnlyList<BattleActionUnitSnapshot> ReactionBaseline => System.Array.Empty<BattleActionUnitSnapshot>();

    // Units whose visuals this fact changes. The batch marks them changed so the
    // presentation gateway runs even when the action altered no other state.
    internal abstract IEnumerable<StringName> PresentedUnitIds { get; }
}
