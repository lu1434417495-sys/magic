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
        float spanScale = GetTokenFootprintSpanScale(token);
        Vector2 groundCenter = GetTokenFootprintGroundCenter(token);
        Vector2 bodyCenter = PresentationBodyCenter(token);
        if (spanScale > 1.01f)
            bodyCenter = new Vector2(groundCenter.X, Mathf.Min(bodyCenter.Y, groundCenter.Y - PresentationTileWidth * 0.26f * spanScale));
        visual.Configure(groundCenter, bodyCenter, PresentationTileWidth * spanScale);
    }
}
