using System.Linq;
using Godot;

// Framing for controlled native evidence, including HUD/caption space. Production
// camera defaults and player camera behavior are not changed by this test helper.
internal static class BattlePresentationTestFraming
{
    internal static void Fit(BattleBoard2D board, params (Node2D Token, Vector2 Offset)[] participants)
    {
        Rect2 bounds = default;
        bool hasBounds = false;
        foreach (var participant in participants)
        {
            Sprite2D body = participant.Token?.TokenBody();
            if (body == null) continue;
            Rect2 rect = body.GetRect();
            Transform2D transform = participant.Token.Transform * body.Transform;
            foreach (Vector2 corner in new[] { rect.Position, rect.End,
                new Vector2(rect.Position.X, rect.End.Y), new Vector2(rect.End.X, rect.Position.Y) })
            {
                Vector2 point = transform * corner + participant.Offset;
                bounds = hasBounds ? bounds.Expand(point) : new Rect2(point, Vector2.Zero);
                hasBounds = true;
            }
        }
        if (!hasBounds) return;
        board.MinimumCameraZoom = 0.65f;
        board.FrameViewportBounds(bounds.GrowIndividual(70, 300, 70, 180));
    }

    internal static void CheckCaptions(TestHarness test, BattleBoard2D board)
    {
        foreach (var caption in board.FindChildren("*", "Label", true, false).OfType<BattleDamageCaption>())
            test.True(caption.GetGlobalRect().Position.Y >= board._viewport_size.Y * 0.08f,
                "Controlled framing keeps combat captions below the top HUD and inside the viewport.");
    }

    internal static void FitGround(BattleBoard2D board, BattleGroundImpactPresentation fact, float overhead)
    {
        Rect2 bounds = default;
        bool hasBounds = false;
        void Include(Vector2 point)
        {
            bounds = hasBounds ? bounds.Expand(point) : new Rect2(point, Vector2.Zero);
            hasBounds = true;
        }
        foreach (var snapshot in fact.UnitsBefore.Append(fact.SourceBefore))
        {
            var token = board.unit_layer.GetNodeOrNull<Node2D>(snapshot.UnitId.ToString());
            if (token?.TokenBody() is not { } body) continue;
            Rect2 rect = body.GetRect();
            Transform2D transform = token.Transform * body.Transform;
            foreach (Vector2 corner in new[] { rect.Position, rect.End,
                new Vector2(rect.Position.X, rect.End.Y), new Vector2(rect.End.X, rect.Position.Y) })
                Include(transform * corner);
        }
        foreach (var cell in fact.RawCells)
        {
            Vector2 center = board._controller.PresentationGroundPosition(cell.Coord, cell.Height);
            Include(center - board._controller.PresentationTileSize * .5f);
            Include(center + board._controller.PresentationTileSize * .5f);
        }
        if (!hasBounds) return;
        board.MinimumCameraZoom = .35f;
        board.FrameViewportBounds(bounds.GrowIndividual(70, overhead, 70, 180));
    }
}
