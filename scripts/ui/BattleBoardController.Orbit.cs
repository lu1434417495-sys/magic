using Godot;
using System.Collections.Generic;

public sealed partial class BattleBoardController
{
    private void SetOrbitVisual(Node2D token, IReadOnlyList<BattleStatusVisualSnapshot> statuses)
    {
        if (!GodotObject.IsInstanceValid(token)) return;
        var profiles = AnimationProfiles ?? BattleAnimationProfiles.Production;
        var snapshot = BattleOrbitVisualProjection.Capture(statuses, profiles);
        var visual = token.GetNodeOrNull<BattleOrbitVisual>("OrbitVisual");
        if (visual?.IsQueuedForDeletion() == true)
        {
            token.RemoveChild(visual); visual.Free(); visual = null;
        }
        if (visual == null && snapshot == null) return;
        if (visual == null) { visual = new() { Name = "OrbitVisual" }; token.AddChild(visual); }
        var profile = snapshot == null ? null : profiles
            .Resolve(snapshot.ProfileId, BattleAnimationTemplateKind.Orbit);
        visual.Configure(snapshot, PresentationBodyCenter(token) + new Vector2(0, PresentationTileWidth * 0.055f),
            PresentationTileWidth, profile, PlaybackOptions.ManualVisualClock);
    }

    internal bool AdvanceOrbitVisuals(double delta)
    {
        if (!GodotObject.IsInstanceValid(_unit_layer)) return false;
        bool active = false;
        foreach (Node token in _unit_layer.GetChildren())
            if (token.GetNodeOrNull<BattleOrbitVisual>("OrbitVisual") is { } visual && !visual.IsQueuedForDeletion())
            {
                active = true;
                visual.Advance(delta);
            }
        return active;
    }
}
