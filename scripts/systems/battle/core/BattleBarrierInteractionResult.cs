using Godot;

// Pure barrier outcome shared by runtime services and presentation captures.
internal readonly record struct BattleBarrierInteractionResult(
    bool Blocked,
    bool Applied,
    string PreviewText = "",
    bool WouldBreakLayer = false,
    Vector2? BlockedCoord = null,
    BattleBarrierPresentation Contact = null,
    System.Collections.Generic.IReadOnlyList<BattleBarrierPresentation> Passages = null
);
