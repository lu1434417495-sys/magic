using Godot;

// Ornamental horizontal rule: gold line fading toward the ends with an optional centre lozenge.
public partial class WorldMapChronicleDivider : Control
{
    internal bool ShowCenterLozenge { get; set; } = true;
    internal bool FadeLeft { get; set; } = true;
    internal bool FadeRight { get; set; } = true;
    internal float LineAlpha { get; set; } = 0.78f;

    public WorldMapChronicleDivider()
    {
        Name = "ChronicleDivider";
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(0.0f, 7.0f);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        if (size.X <= 8.0f)
            return;
        float y = Mathf.Round(size.Y * 0.5f) + 0.5f;
        Color gold = WorldMapChronicleSkin.AntiqueGoldColor;
        Color solid = new(gold.R, gold.G, gold.B, LineAlpha);
        Color clear = new(gold.R, gold.G, gold.B, 0.0f);
        float cx = size.X * 0.5f;
        float gap = ShowCenterLozenge ? 7.0f : 0.0f;

        DrawLineGradient(new Vector2(0.0f, y), new Vector2(cx - gap, y), FadeLeft ? clear : solid, solid);
        DrawLineGradient(new Vector2(cx + gap, y), new Vector2(size.X, y), solid, FadeRight ? clear : solid);

        if (ShowCenterLozenge)
        {
            Color accent = WorldMapChronicleSkin.GoldAccentColor;
            DrawColoredPolygon(
                new[]
                {
                    new Vector2(cx, y - 3.5f),
                    new Vector2(cx + 3.5f, y),
                    new Vector2(cx, y + 3.5f),
                    new Vector2(cx - 3.5f, y),
                },
                new Color(accent.R, accent.G, accent.B, 0.92f)
            );
            DrawCircle(new Vector2(cx - 5.5f, y), 0.9f, solid);
            DrawCircle(new Vector2(cx + 5.5f, y), 0.9f, solid);
        }
    }

    private void DrawLineGradient(Vector2 from, Vector2 to, Color fromColor, Color toColor)
    {
        if (to.X - from.X <= 0.5f)
            return;
        DrawPolygon(
            new[]
            {
                new Vector2(from.X, from.Y - 0.5f),
                new Vector2(to.X, to.Y - 0.5f),
                new Vector2(to.X, to.Y + 0.5f),
                new Vector2(from.X, from.Y + 0.5f),
            },
            new[] { fromColor, toColor, toColor, fromColor }
        );
    }
}
