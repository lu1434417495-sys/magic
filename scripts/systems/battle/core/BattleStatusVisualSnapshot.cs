using Godot;

// Raw detached state. Only the view maps a status to persistent artwork.
internal sealed record BattleStatusVisualSnapshot(StringName StatusId, int Count);
