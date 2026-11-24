using System;
using System.Collections.Generic;
using Godot;

public static class ItemUiStyleFactory
{
    public static readonly Color SummaryNormalColor = new(0.87f, 0.78f, 0.58f, 1f);
    public static readonly Color SummaryDangerColor = new(0.95f, 0.54f, 0.42f, 1f);
    public static readonly Color SelectedNameIvoryColor = new(0.92f, 0.89f, 0.81f, 1f);
    public static readonly Color SelectedNameMutedColor = new(0.69f, 0.68f, 0.62f, 1f);
    public static readonly Color DefaultIconBorderColor = new(0.65f, 0.54f, 0.35f, 0.78f);

    private static readonly Vector2 DefaultSafeMargin = new(40f, 28f);

    public static StyleBoxFlat CreateGridFrameStyle() =>
        new()
        {
            BgColor = new Color(0.031f, 0.047f, 0.067f, 0.88f),
            BorderColor = new Color(0.416f, 0.345f, 0.231f, 0.38f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };

    public static StyleBoxFlat CreateActionDockStyle() =>
        new()
        {
            BgColor = new Color(0.047f, 0.063f, 0.086f, 0.94f),
            BorderColor = new Color(0.56f, 0.46f, 0.31f, 0.45f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 14f,
            ContentMarginTop = 10f,
            ContentMarginRight = 14f,
            ContentMarginBottom = 10f,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };

    public static StyleBoxFlat CreateSelectedIconFrameStyle(StyleBox existing = null)
    {
        if (existing is StyleBoxFlat flat)
            return (StyleBoxFlat)flat.Duplicate();

        return new StyleBoxFlat
        {
            BgColor = new Color(0.067f, 0.086f, 0.114f, 0.95f),
            BorderColor = DefaultIconBorderColor,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 3f,
            ContentMarginTop = 3f,
            ContentMarginRight = 3f,
            ContentMarginBottom = 3f,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };
    }

    public static void ApplyCapacityBarStyles(
        ProgressBar bar,
        out StyleBoxFlat normalFill,
        out StyleBoxFlat overFill
    )
    {
        normalFill = MakeCapacityFillStyle(new Color(0.74f, 0.58f, 0.31f, 1f));
        overFill = MakeCapacityFillStyle(new Color(0.82f, 0.33f, 0.25f, 1f));
        if (bar == null)
            return;

        StyleBoxFlat capacityTrackStyle = new()
        {
            BgColor = new Color(0.06f, 0.075f, 0.095f, 0.95f),
            BorderColor = new Color(0.45f, 0.37f, 0.25f, 0.45f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };
        bar.AddThemeStyleboxOverride("background", capacityTrackStyle);
        bar.AddThemeStyleboxOverride("fill", normalFill);
    }

    public static void ApplyFilterPillButtonStyles(IEnumerable<Button> buttons)
    {
        if (buttons == null)
            return;

        StyleBoxFlat filterNormal = new()
        {
            BgColor = new Color(0.065f, 0.082f, 0.105f, 0.85f),
            BorderColor = new Color(0.44f, 0.36f, 0.25f, 0.38f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12f,
            ContentMarginTop = 5f,
            ContentMarginRight = 12f,
            ContentMarginBottom = 5f,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };
        StyleBoxFlat filterHover = new()
        {
            BgColor = new Color(0.18f, 0.145f, 0.095f, 0.88f),
            BorderColor = new Color(0.77f, 0.63f, 0.40f, 0.82f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12f,
            ContentMarginTop = 5f,
            ContentMarginRight = 12f,
            ContentMarginBottom = 5f,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };
        StyleBoxFlat filterPressed = new()
        {
            BgColor = new Color(0.25f, 0.185f, 0.09f, 0.94f),
            BorderColor = new Color(0.88f, 0.72f, 0.44f, 1f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            ContentMarginLeft = 12f,
            ContentMarginTop = 5f,
            ContentMarginRight = 12f,
            ContentMarginBottom = 5f,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };

        Color fontNormal = new(0.76f, 0.73f, 0.66f, 1f);
        Color fontHover = new(0.95f, 0.89f, 0.76f, 1f);
        Color fontPressed = new(0.96f, 0.84f, 0.56f, 1f);
        Color fontHoverPressed = new(0.98f, 0.88f, 0.62f, 1f);

        foreach (Button button in buttons)
        {
            if (button == null)
                continue;
            button.AddThemeStyleboxOverride("normal", filterNormal);
            button.AddThemeStyleboxOverride("hover", filterHover);
            button.AddThemeStyleboxOverride("pressed", filterPressed);
            button.AddThemeStyleboxOverride("hover_pressed", filterPressed);
            button.AddThemeColorOverride("font_color", fontNormal);
            button.AddThemeColorOverride("font_hover_color", fontHover);
            button.AddThemeColorOverride("font_pressed_color", fontPressed);
            button.AddThemeColorOverride("font_hover_pressed_color", fontHoverPressed);
        }
    }

    public static Texture2D LoadItemIconTexture(Node host, string iconAssetId)
    {
        if (
            host == null
            || string.IsNullOrEmpty(iconAssetId)
            || iconAssetId.Contains("/", StringComparison.Ordinal)
            || iconAssetId.Contains("\\", StringComparison.Ordinal)
            || iconAssetId.Contains("://", StringComparison.Ordinal)
        )
            return null;

        return EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
            host,
            new StringName(iconAssetId)
        );
    }

    public static Vector2 ComputeResponsivePanelSize(
        Vector2 viewportSize,
        Vector2 minPanelSize,
        Vector2 maxPanelSize,
        float viewportRatio = 0.86f,
        Vector2? safeMargin = null
    )
    {
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
            return minPanelSize;

        Vector2 margin = safeMargin ?? DefaultSafeMargin;
        Vector2 availableSize = new(
            Mathf.Max(viewportSize.X - margin.X * 2f, 320f),
            Mathf.Max(viewportSize.Y - margin.Y * 2f, 320f)
        );
        Vector2 preferredSize = new(
            Mathf.Min(viewportSize.X * viewportRatio, maxPanelSize.X),
            Mathf.Min(viewportSize.Y * viewportRatio, maxPanelSize.Y)
        );
        Vector2 panelSize = new(
            Mathf.Clamp(
                preferredSize.X,
                Mathf.Min(minPanelSize.X, availableSize.X),
                availableSize.X
            ),
            Mathf.Clamp(
                preferredSize.Y,
                Mathf.Min(minPanelSize.Y, availableSize.Y),
                availableSize.Y
            )
        );
        return new Vector2(Mathf.Round(panelSize.X), Mathf.Round(panelSize.Y));
    }

    public static int ComputeGridColumns(
        float scrollWidth,
        int tileSize = ItemSlotTile.TileSize,
        int cellSeparation = 10,
        int minColumns = 4,
        int defaultColumns = 11,
        int scrollbarReserveWidth = 14
    )
    {
        if (scrollWidth < tileSize)
            return defaultColumns;

        float usableWidth = Math.Max(tileSize, scrollWidth - scrollbarReserveWidth);
        int cellStride = Math.Max(1, tileSize + cellSeparation);
        int columns = (int)((usableWidth + cellSeparation) / cellStride);
        return Math.Max(minColumns, columns);
    }

    private static StyleBoxFlat MakeCapacityFillStyle(Color color) =>
        new()
        {
            BgColor = color,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };
}
