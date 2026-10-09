using Godot;
using System.Collections.Generic;

// Detached contact-stage facts shared by action animations; no live unit references.
internal sealed record BattleActionUnitSnapshot(
    StringName UnitId,
    string DisplayName,
    StringName FactionId,
    StringName SpriteAssetId,
    Vector2I Anchor,
    Vector2I Footprint,
    BattleFacing Facing,
    int Height,
    int Hp,
    int MaxHp,
    int Shield,
    int ShieldMax,
    bool IsAlive,
    IReadOnlyList<int> FootprintHeights = null,
    bool FacingLocked = false,
    IReadOnlyList<BattleStatusVisualSnapshot> StatusVisuals = null);
