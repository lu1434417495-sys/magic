using Godot;

// Presentation-only frame drawn as the first child of a Chronicle PanelContainer: panel grain,
// warm header glow, inset rule, optional left accent stripe and mirrored gold filigree corners.
// Ignores the mouse and owns no gameplay state.
public partial class WorldMapChronicleFrame : Control
{
    internal float CornerSize { get; set; } = 28.0f;
    internal float GrainAlpha { get; set; } = 0.55f;
    internal float HeaderGlowHeight { get; set; } = 36.0f;
    internal float InsetRuleMargin { get; set; } = 4.0f;

    private Texture2D _grainTexture;
    private Texture2D _cornerTexture;
    private Color _accentColor = new(0.0f, 0.0f, 0.0f, 0.0f);

    public WorldMapChronicleFrame()
    {
        Name = "ChronicleFrame";
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    internal Color AccentColor
    {
        get => _accentColor;
        set
        {
            if (_accentColor == value)
                return;
            _accentColor = value;
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        base._Ready();
        _grainTexture = WorldMapChronicleSkin.TryLoadTexture(WorldMapChronicleSkin.GrainTexturePath);
        _cornerTexture = WorldMapChronicleSkin.TryLoadTexture(WorldMapChronicleSkin.CornerTexturePath);
        QueueRedraw();
    }

    public override void _ExitTree()
    {
        _grainTexture = null;
        _cornerTexture = null;
        base._ExitTree();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        if (size.X <= 4.0f || size.Y <= 4.0f)
            return;

        var fullRect = new Rect2(Vector2.Zero, size);
        if (_grainTexture != null && GrainAlpha > 0.0f)
            DrawTextureRect(_grainTexture, fullRect, false, new Color(1.0f, 1.0f, 1.0f, GrainAlpha));

        DrawHeaderGlow(size);
        DrawBottomShade(size);

        if (InsetRuleMargin > 0.0f)
        {
            Rect2 inset = fullRect.Grow(-InsetRuleMargin);
            if (inset.Size.X > 8.0f && inset.Size.Y > 8.0f)
                DrawRect(inset, WorldMapChronicleSkin.MutedGoldLineColor, false, 1.0f);
        }

        if (_accentColor.A > 0.01f)
            DrawAccentStripe(size);

        DrawCorners(size);
    }

    private void DrawHeaderGlow(Vector2 size)
    {
        float height = Mathf.Min(HeaderGlowHeight, size.Y * 0.5f);
        if (height <= 1.0f)
            return;
        Color top = new(0.96f, 0.78f, 0.42f, 0.085f);
        Color bottom = new(0.96f, 0.78f, 0.42f, 0.0f);
        DrawPolygon(
            new[]
            {
                new Vector2(0.0f, 0.0f),
                new Vector2(size.X, 0.0f),
                new Vector2(size.X, height),
                new Vector2(0.0f, height),
            },
            new[] { top, top, bottom, bottom }
        );
    }

    private void DrawBottomShade(Vector2 size)
    {
        float height = Mathf.Min(28.0f, size.Y * 0.3f);
        Color clear = new(0.0f, 0.0f, 0.0f, 0.0f);
        Color dark = new(0.0f, 0.0f, 0.0f, 0.22f);
        DrawPolygon(
            new[]
            {
                new Vector2(0.0f, size.Y - height),
                new Vector2(size.X, size.Y - height),
                new Vector2(size.X, size.Y),
                new Vector2(0.0f, size.Y),
            },
            new[] { clear, clear, dark, dark }
        );
    }

    private void DrawAccentStripe(Vector2 size)
    {
        float top = Mathf.Min(6.0f, size.Y * 0.2f);
        float bottom = size.Y - top;
        float mid = size.Y * 0.38f;
        Color solid = _accentColor;
        Color faded = new(_accentColor.R, _accentColor.G, _accentColor.B, 0.0f);
        const float width = 2.0f;
        DrawPolygon(
            new[] { new Vector2(0.0f, top), new Vector2(width, top), new Vector2(width, mid), new Vector2(0.0f, mid) },
            new[] { solid, solid, solid, solid }
        );
        DrawPolygon(
            new[] { new Vector2(0.0f, mid), new Vector2(width, mid), new Vector2(width, bottom), new Vector2(0.0f, bottom) },
            new[] { solid, solid, faded, faded }
        );
    }

    private void DrawCorners(Vector2 size)
    {
        float corner = Mathf.Min(CornerSize, Mathf.Min(size.X, size.Y) * 0.45f);
        if (corner < 6.0f)
            return;

        if (_cornerTexture == null)
        {
            DrawFallbackCorners(size, corner);
            return;
        }

        var rect = new Rect2(0.0f, 0.0f, corner, corner);
        Color tint = new(1.0f, 1.0f, 1.0f, 1.0f);
        DrawSetTransform(Vector2.Zero, 0.0f, Vector2.One);
        DrawTextureRect(_cornerTexture, rect, false, tint);
        DrawSetTransform(new Vector2(size.X, 0.0f), 0.0f, new Vector2(-1.0f, 1.0f));
        DrawTextureRect(_cornerTexture, rect, false, tint);
        DrawSetTransform(new Vector2(0.0f, size.Y), 0.0f, new Vector2(1.0f, -1.0f));
        DrawTextureRect(_cornerTexture, rect, false, tint);
        DrawSetTransform(size, 0.0f, new Vector2(-1.0f, -1.0f));
        DrawTextureRect(_cornerTexture, rect, false, tint);
        DrawSetTransform(Vector2.Zero, 0.0f, Vector2.One);
    }

    private void DrawFallbackCorners(Vector2 size, float corner)
    {
        Color gold = WorldMapChronicleSkin.AntiqueGoldBorderColor;
        float arm = corner * 0.8f;
        foreach (Vector2 origin in new[] { new Vector2(2, 2), new Vector2(size.X - 2, 2), new Vector2(2, size.Y - 2), size - new Vector2(2, 2) })
        {
            float dx = origin.X < size.X * 0.5f ? 1.0f : -1.0f;
            float dy = origin.Y < size.Y * 0.5f ? 1.0f : -1.0f;
            DrawLine(origin, origin + new Vector2(dx * arm, 0.0f), gold, 1.0f, true);
            DrawLine(origin, origin + new Vector2(0.0f, dy * arm), gold, 1.0f, true);
        }
    }

    internal static WorldMapChronicleFrame Attach(PanelContainer panel, float cornerSize, float headerGlowHeight)
    {
        var frame = new WorldMapChronicleFrame
        {
            CornerSize = cornerSize,
            HeaderGlowHeight = headerGlowHeight,
        };
        panel.AddChild(frame);
        panel.MoveChild(frame, 0);
        return frame;
    }
}
