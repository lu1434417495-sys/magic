using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleBoardController
{
    private void SetFearVisual(Node2D token, IReadOnlyList<BattleStatusVisualSnapshot> statuses)
    {
        var visual = token.GetNodeOrNull<BattleFearWispsVisual>("FearWisps");
        bool frightened = statuses?.Any(s => s.StatusId == "frightened" && s.Count > 0) == true;
        if (!frightened)
        { if (visual != null) { token.RemoveChild(visual); visual.QueueFree(); } return; }
        if (visual == null) { visual = new() { Name = "FearWisps", ZIndex = 1 }; token.AddChild(visual); }
        visual.Configure(PresentationBodyCenter(token), PresentationTileWidth);
    }
}
