using Godot;

// Shared presentation palette, textures and style factories for the world-map Chronicle widgets
// (hover tooltip, minimap/overview, legend overlay). Holds no gameplay state; resources are loaded
// per owner through ResourceLoader's cache, never stored in static fields.
internal static class WorldMapChronicleSkin
{
    internal const string ChronicleThemePath = "res://scenes/ui/styles/chronicle_theme.tres";
    internal const string ParchmentTexturePath = "res://assets/ui/world_map/chronicle_parchment.png";
    internal const string CompassTexturePath = "res://assets/ui/world_map/chronicle_compass_rose.png";
    internal const string CornerTexturePath = "res://assets/ui/world_map/chronicle_corner_filigree.png";
    internal const string GrainTexturePath = "res://assets/ui/world_map/chronicle_panel_grain.png";

    internal static readonly Color ObsidianBgColor = new(0.030f, 0.034f, 0.042f, 0.96f);
    internal static readonly Color AntiqueGoldColor = new(0.76f, 0.62f, 0.36f, 1.0f);
    internal static readonly Color AntiqueGoldBorderColor = new(0.76f, 0.62f, 0.36f, 0.82f);
    internal static readonly Color MutedGoldLineColor = new(0.76f, 0.62f, 0.36f, 0.30f);
    internal static readonly Color WarmIvoryTextColor = new(0.95f, 0.91f, 0.82f, 1.0f);
    internal static readonly Color MutedParchmentTextColor = new(0.75f, 0.70f, 0.60f, 0.92f);
    internal static readonly Color GoldAccentColor = new(0.96f, 0.82f, 0.44f, 1.0f);
    internal static readonly Color InkColor = new(0.055f, 0.040f, 0.028f, 1.0f);

    internal static Texture2D TryLoadTexture(string path) =>
        ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;

    internal static Theme TryLoadChronicleTheme() =>
        ResourceLoader.Exists(ChronicleThemePath) ? GD.Load<Theme>(ChronicleThemePath) : null;

    internal static Font TryGetHeadingFont(Theme theme)
    {
        if (theme == null || !theme.HasFont("font", "ChronicleTitle"))
            return null;
        return theme.GetFont("font", "ChronicleTitle");
    }

    internal static StyleBoxFlat BuildPanelStyle(float shadowSize, float shadowOffsetY, float shadowAlpha)
    {
        return new StyleBoxFlat
        {
            BgColor = ObsidianBgColor,
            BorderColor = AntiqueGoldBorderColor,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
            ShadowColor = new Color(0.0f, 0.0f, 0.0f, shadowAlpha),
            ShadowSize = Mathf.RoundToInt(shadowSize),
            ShadowOffset = new Vector2(0.0f, shadowOffsetY),
            AntiAliasing = true,
        };
    }

    internal static StyleBoxFlat BuildButtonStyle(
        Color bgColor,
        Color borderColor,
        float marginX,
        float marginY,
        int bottomBorder = 1
    )
    {
        return new StyleBoxFlat
        {
            BgColor = bgColor,
            BorderColor = borderColor,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = bottomBorder,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
            ContentMarginLeft = marginX,
            ContentMarginRight = marginX,
            ContentMarginTop = marginY,
            ContentMarginBottom = marginY,
            ShadowColor = new Color(0.0f, 0.0f, 0.0f, 0.35f),
            ShadowSize = 2,
            ShadowOffset = new Vector2(0.0f, 1.0f),
            AntiAliasing = true,
        };
    }

    internal static StyleBoxFlat BuildButtonNormalStyle(float marginX, float marginY) =>
        BuildButtonStyle(
            new Color(0.075f, 0.068f, 0.060f, 0.94f),
            new Color(0.66f, 0.53f, 0.31f, 0.62f),
            marginX,
            marginY,
            bottomBorder: 2
        );

    internal static StyleBoxFlat BuildButtonHoverStyle(float marginX, float marginY) =>
        BuildButtonStyle(
            new Color(0.22f, 0.165f, 0.085f, 0.96f),
            new Color(0.92f, 0.77f, 0.46f, 0.98f),
            marginX,
            marginY,
            bottomBorder: 2
        );

    internal static StyleBoxFlat BuildButtonPressedStyle(float marginX, float marginY) =>
        BuildButtonStyle(
            new Color(0.15f, 0.11f, 0.055f, 0.98f),
            new Color(0.96f, 0.82f, 0.44f, 1.0f),
            marginX,
            marginY,
            bottomBorder: 1
        );

    internal static void ApplyButtonStyles(
        Button button,
        StyleBoxFlat normal,
        StyleBoxFlat hover,
        StyleBoxFlat pressed
    )
    {
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", pressed);
        button.AddThemeStyleboxOverride("hover_pressed", pressed);
        button.AddThemeStyleboxOverride("focus", hover);
        button.AddThemeColorOverride("font_color", WarmIvoryTextColor);
        button.AddThemeColorOverride("font_hover_color", GoldAccentColor);
        button.AddThemeColorOverride("font_pressed_color", GoldAccentColor);
    }

    internal static void ApplyTextShadow(Label label, float alpha = 0.75f, int offset = 1)
    {
        label.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, alpha));
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", offset);
    }

    // Thin serif heading glyphs gain a hairline same-hue outline so they hold up at 1280x720.
    internal static void ApplyHeadingWeight(Label label, Color textColor)
    {
        label.AddThemeConstantOverride("outline_size", 1);
        label.AddThemeColorOverride("font_outline_color", new Color(textColor.R, textColor.G, textColor.B, 0.45f));
    }
}
