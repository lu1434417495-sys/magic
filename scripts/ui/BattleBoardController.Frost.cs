using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleBoardController
{
    private void SetFrostVisual(Node2D token, IReadOnlyList<BattleStatusVisualSnapshot> statuses)
    {
        var visual = token.GetNodeOrNull<BattleFrostShellVisual>("FrostShell");
        bool frozen = statuses?.Any(s => s.StatusId == "frozen" && s.Count > 0) == true;
        if (!frozen)
        { if (visual != null) { token.RemoveChild(visual); visual.QueueFree(); } return; }
        if (visual == null) { visual = new() { Name = "FrostShell", ZIndex = 1 }; token.AddChild(visual); }
        visual.Configure(PresentationGroundBias, PresentationBodyCenter(token), PresentationTileWidth);
    }
}
