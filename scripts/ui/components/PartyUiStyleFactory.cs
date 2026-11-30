using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Shared Chronicle dark-fantasy UI palette, StyleBox builders, reusable card/gauge/pill
/// widgets, and safe borrowed-texture lifecycle helpers for PartyManagementWindow.
/// </summary>
public static class PartyUiStyleFactory
{
    // --- Surfaces ---
    public static readonly Color CardBg = new(0.055f, 0.068f, 0.086f, 0.92f);
    public static readonly Color CardHighlightBg = new(0.115f, 0.095f, 0.064f, 0.94f);
    public static readonly Color CardMutedBg = new(0.043f, 0.051f, 0.064f, 0.80f);
    public static readonly Color RecessBg = new(0.029f, 0.039f, 0.053f, 0.92f);
    public static readonly Color HeroBannerBg = new(0.068f, 0.063f, 0.056f, 0.96f);
    public static readonly Color DockBg = new(0.045f, 0.059f, 0.079f, 0.95f);
    public static readonly Color DividerColor = new(0.58f, 0.47f, 0.31f, 0.30f);

    // --- Borders ---
    public static readonly Color BorderSubtle = new(0.46f, 0.38f, 0.26f, 0.38f);
    public static readonly Color BorderGold = new(0.77f, 0.63f, 0.40f, 0.88f);
    public static readonly Color BorderActive = new(0.89f, 0.75f, 0.48f, 1.0f);
    public static readonly Color BorderMuted = new(0.36f, 0.34f, 0.30f, 0.34f);

    // --- Text ---
    public static readonly Color TextIvory = new(0.92f, 0.89f, 0.82f, 1.0f);
    public static readonly Color TextGold = new(0.82f, 0.69f, 0.45f, 1.0f);
    public static readonly Color TextMuted = new(0.70f, 0.68f, 0.62f, 1.0f);
    public static readonly Color TextSubtle = new(0.54f, 0.53f, 0.49f, 1.0f);
    public static readonly Color TextBrightGold = new(0.95f, 0.84f, 0.56f, 1.0f);

    // --- Semantic Accents ---
    public static readonly Color AccentHp = new(0.74f, 0.22f, 0.22f, 1.0f);
    public static readonly Color AccentMp = new(0.24f, 0.50f, 0.82f, 1.0f);
    public static readonly Color AccentAura = new(0.60f, 0.72f, 0.34f, 1.0f);
    public static readonly Color AccentEmerald = new(0.34f, 0.72f, 0.46f, 1.0f);
    public static readonly Color AccentAmber = new(0.86f, 0.64f, 0.28f, 1.0f);
    public static readonly Color AccentCrimson = new(0.84f, 0.34f, 0.30f, 1.0f);
    public static readonly Color AccentAzure = new(0.38f, 0.64f, 0.88f, 1.0f);
    public static readonly Color AccentSlate = new(0.56f, 0.60f, 0.65f, 1.0f);

    private static readonly Color TextOutlineDark = new(0.02f, 0.025f, 0.04f, 0.96f);

    // =========================================================================
    // StyleBoxFlat Builders
    // =========================================================================

    public static StyleBoxFlat CreateCardStyle(
        Color? bg = null,
        Color? border = null,
        int leftAccentWidth = 0,
        Color? leftAccentColor = null,
        int padH = 14,
        int padV = 11,
        int cornerRadius = 3
    )
    {
        bool hasLeftAccent = leftAccentWidth > 0;
        Color resolvedBorder;
        if (hasLeftAccent && leftAccentColor.HasValue)
        {
            Color accent = leftAccentColor.Value;
            resolvedBorder = new Color(accent.R, accent.G, accent.B, Mathf.Min(accent.A, 0.55f));
        }
        else
        {
            resolvedBorder = border ?? BorderSubtle;
        }

        return new StyleBoxFlat
        {
            BgColor = bg ?? CardBg,
            BorderColor = resolvedBorder,
            BorderWidthLeft = hasLeftAccent ? leftAccentWidth : 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = hasLeftAccent ? padH + 2 : padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV,
            CornerRadiusTopLeft = cornerRadius,
            CornerRadiusTopRight = cornerRadius,
            CornerRadiusBottomRight = cornerRadius,
            CornerRadiusBottomLeft = cornerRadius,
        };
    }

    public static StyleBoxFlat CreateRecessStyle(int padH = 10, int padV = 8) =>
        new()
        {
            BgColor = RecessBg,
            BorderColor = BorderSubtle,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };

    public static StyleBoxFlat CreateAccentRecessStyle(
        Color leftAccentColor,
        Color? bg = null,
        int padH = 11,
        int padV = 8
    ) =>
        CreateCardStyle(
            bg: bg ?? RecessBg,
            leftAccentWidth: 3,
            leftAccentColor: leftAccentColor,
            padH: padH,
            padV: padV,
            cornerRadius: 3
        );

    public static StyleBoxFlat CreateBannerStyle(
        Color? bg = null,
        Color? accentBorder = null,
        int padH = 14,
        int padV = 10
    )
    {
        Color border = accentBorder ?? BorderGold;
        return new StyleBoxFlat
        {
            BgColor = bg ?? HeroBannerBg,
            BorderColor = new Color(border.R, border.G, border.B, Mathf.Min(border.A, 0.72f)),
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };
    }

    public static StyleBoxFlat CreateHeroBannerStyle() =>
        new()
        {
            BgColor = HeroBannerBg,
            BorderColor = BorderGold,
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 9,
            ContentMarginBottom = 9,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };

    public static StyleBoxFlat CreateActionDockStyle() =>
        new()
        {
            BgColor = DockBg,
            BorderColor = new Color(0.58f, 0.47f, 0.31f, 0.50f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };

    public static StyleBoxFlat CreatePillStyle(
        Color bg,
        Color border,
        int padH = 8,
        int padV = 2
    ) =>
        new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };

    public static StyleBoxFlat CreateIconFrameStyle(Color? border = null, Color? bg = null) =>
        new()
        {
            BgColor = bg ?? new Color(0.067f, 0.086f, 0.114f, 0.96f),
            BorderColor = border ?? BorderGold,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            ContentMarginLeft = 3,
            ContentMarginRight = 3,
            ContentMarginTop = 3,
            ContentMarginBottom = 3,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };

    public static StyleBoxFlat CreateProgressTrackStyle() =>
        new()
        {
            BgColor = new Color(0.045f, 0.058f, 0.078f, 0.96f),
            BorderColor = new Color(0.46f, 0.38f, 0.26f, 0.48f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };

    public static StyleBoxFlat CreateProgressFillStyle(Color fillColor) =>
        new()
        {
            BgColor = fillColor,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };

    public static StyleBoxFlat CreateCompactButtonStyle(
        bool primary = false,
        bool hover = false,
        bool pressed = false,
        bool disabled = false
    )
    {
        Color bg;
        Color border;
        int borderBottom = 1;
        int borderLeft = 1;

        if (disabled)
        {
            bg = new Color(0.055f, 0.062f, 0.072f, 0.45f);
            border = new Color(0.40f, 0.36f, 0.29f, 0.22f);
        }
        else if (primary)
        {
            if (pressed)
            {
                bg = new Color(0.28f, 0.20f, 0.09f, 0.96f);
                border = BorderActive;
                borderBottom = 2;
            }
            else if (hover)
            {
                bg = new Color(0.36f, 0.26f, 0.12f, 0.96f);
                border = BorderActive;
            }
            else
            {
                bg = new Color(0.24f, 0.17f, 0.08f, 0.92f);
                border = BorderGold;
            }
        }
        else
        {
            if (pressed)
            {
                bg = new Color(0.22f, 0.16f, 0.08f, 0.92f);
                border = BorderGold;
                borderLeft = 2;
            }
            else if (hover)
            {
                bg = new Color(0.19f, 0.15f, 0.095f, 0.88f);
                border = BorderGold;
            }
            else
            {
                bg = new Color(0.075f, 0.090f, 0.112f, 0.88f);
                border = BorderSubtle;
            }
        }

        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = borderLeft,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = borderBottom,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 5,
            ContentMarginBottom = 5,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };
    }

    public static void ApplyCompactButtonStyles(Button button, bool primary = false)
    {
        if (button == null)
            return;

        button.AddThemeStyleboxOverride("normal", CreateCompactButtonStyle(primary: primary));
        button.AddThemeStyleboxOverride(
            "hover",
            CreateCompactButtonStyle(primary: primary, hover: true)
        );
        button.AddThemeStyleboxOverride(
            "pressed",
            CreateCompactButtonStyle(primary: primary, pressed: true)
        );
        button.AddThemeStyleboxOverride(
            "hover_pressed",
            CreateCompactButtonStyle(primary: primary, pressed: true)
        );
        button.AddThemeStyleboxOverride(
            "disabled",
            CreateCompactButtonStyle(primary: primary, disabled: true)
        );
        button.AddThemeColorOverride("font_color", primary ? TextBrightGold : TextIvory);
        button.AddThemeColorOverride("font_hover_color", TextBrightGold);
        button.AddThemeColorOverride("font_pressed_color", TextBrightGold);
        button.AddThemeColorOverride(
            "font_disabled_color",
            new Color(0.52f, 0.51f, 0.47f, 0.62f)
        );
        button.AddThemeFontSizeOverride("font_size", 14);
    }

    public static void ApplyChronicleTabStyles(TabContainer tabs)
    {
        if (tabs == null)
            return;

        var tabSelected = new StyleBoxFlat
        {
            BgColor = new Color(0.24f, 0.18f, 0.09f, 0.42f),
            BorderColor = BorderActive,
            BorderWidthLeft = 0,
            BorderWidthTop = 1,
            BorderWidthRight = 0,
            BorderWidthBottom = 2,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 7,
            ContentMarginBottom = 7,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
        };
        var tabUnselected = new StyleBoxFlat
        {
            BgColor = new Color(0.04f, 0.05f, 0.065f, 0.35f),
            BorderColor = new Color(0.56f, 0.46f, 0.31f, 0.18f),
            BorderWidthLeft = 0,
            BorderWidthTop = 0,
            BorderWidthRight = 0,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 7,
            ContentMarginBottom = 7,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
        };
        var tabHovered = new StyleBoxFlat
        {
            BgColor = new Color(0.20f, 0.16f, 0.10f, 0.48f),
            BorderColor = BorderGold,
            BorderWidthLeft = 0,
            BorderWidthTop = 0,
            BorderWidthRight = 0,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 7,
            ContentMarginBottom = 7,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
        };
        var tabDisabled = new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.035f, 0.045f, 0.25f),
            BorderColor = new Color(0.40f, 0.36f, 0.29f, 0.12f),
            BorderWidthBottom = 1,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 7,
            ContentMarginBottom = 7,
        };
        var tabFocus = new StyleBoxFlat
        {
            BgColor = new Color(0f, 0f, 0f, 0f),
            BorderColor = BorderGold,
            BorderWidthBottom = 2,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 7,
            ContentMarginBottom = 7,
        };
        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.025f, 0.032f, 0.042f, 0.46f),
            BorderColor = new Color(0.58f, 0.47f, 0.31f, 0.42f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 8,
            ContentMarginBottom = 6,
            CornerRadiusTopLeft = 0,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };

        tabs.AddThemeStyleboxOverride("tab_selected", tabSelected);
        tabs.AddThemeStyleboxOverride("tab_unselected", tabUnselected);
        tabs.AddThemeStyleboxOverride("tab_hovered", tabHovered);
        tabs.AddThemeStyleboxOverride("tab_disabled", tabDisabled);
        tabs.AddThemeStyleboxOverride("tab_focus", tabFocus);
        tabs.AddThemeStyleboxOverride("panel", panelStyle);

        tabs.AddThemeFontSizeOverride("font_size", 15);
        tabs.AddThemeColorOverride("font_selected_color", TextBrightGold);
        tabs.AddThemeColorOverride("font_unselected_color", TextMuted);
        tabs.AddThemeColorOverride("font_hovered_color", TextIvory);
        tabs.AddThemeColorOverride("font_disabled_color", TextSubtle);
        tabs.AddThemeConstantOverride("side_margin", 2);
    }

    // =========================================================================
    // Reusable Control Builders (All non-interactive nodes use Pass/Ignore)
    // =========================================================================

    public static HBoxContainer CreateSectionHeader(
        string title,
        string badgeText = null,
        Color? badgeAccent = null
    )
    {
        var row = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Begin,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        row.AddThemeConstantOverride("separation", 8);

        var glyph = new Label
        {
            Text = "◆",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        glyph.AddThemeFontSizeOverride("font_size", 12);
        glyph.AddThemeColorOverride("font_color", BorderGold);
        row.AddChild(glyph);

        var titleLabel = new Label
        {
            Text = title ?? "",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 16);
        titleLabel.AddThemeColorOverride("font_color", TextGold);
        row.AddChild(titleLabel);

        var rule = new ColorRect
        {
            Color = DividerColor,
            CustomMinimumSize = new Vector2(16, 1),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        row.AddChild(rule);

        if (!string.IsNullOrWhiteSpace(badgeText))
            row.AddChild(CreatePill(badgeText, badgeAccent ?? BorderGold, fontSize: 12));

        return row;
    }

    public static PanelContainer CreatePill(
        string text,
        Color accent,
        Color? bgOverride = null,
        int fontSize = 12
    )
    {
        Color pillBg = bgOverride ?? new Color(
            accent.R * 0.24f,
            accent.G * 0.24f,
            accent.B * 0.24f,
            0.88f
        );
        Color pillBorder = new(accent.R, accent.G, accent.B, 0.72f);
        Color pillText = accent.Lerp(TextIvory, 0.42f);

        var pill = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        pill.AddThemeStyleboxOverride("panel", CreatePillStyle(pillBg, pillBorder));

        var label = new Label
        {
            Text = text ?? "",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", pillText);
        pill.AddChild(label);

        return pill;
    }

    public static PanelContainer CreateCompactPill(
        string text,
        Color accent,
        Color? bgOverride = null,
        int fontSize = 11
    )
    {
        Color pillBg = bgOverride ?? new Color(
            accent.R * 0.22f,
            accent.G * 0.22f,
            accent.B * 0.22f,
            0.86f
        );
        Color pillBorder = new(accent.R, accent.G, accent.B, 0.62f);
        Color pillText = accent.Lerp(TextIvory, 0.45f);

        var pill = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        pill.AddThemeStyleboxOverride("panel", CreatePillStyle(pillBg, pillBorder, padH: 6, padV: 1));

        var label = new Label
        {
            Text = text ?? "",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", pillText);
        pill.AddChild(label);

        return pill;
    }

    public static (PanelContainer card, VBoxContainer body) CreateCard(
        Color? accentColor = null,
        bool highlighted = false,
        int padH = 14,
        int padV = 11
    )
    {
        Color bg = highlighted ? CardHighlightBg : CardBg;
        StyleBoxFlat style;
        if (accentColor.HasValue)
        {
            Color c = accentColor.Value;
            style = CreateCardStyle(
                bg: bg,
                leftAccentWidth: 3,
                leftAccentColor: new Color(c.R, c.G, c.B, Mathf.Min(c.A, 0.78f)),
                padH: padH,
                padV: padV
            );
        }
        else if (highlighted)
        {
            style = CreateCardStyle(
                bg: bg,
                border: BorderGold,
                leftAccentWidth: 3,
                leftAccentColor: BorderGold,
                padH: padH,
                padV: padV
            );
        }
        else
        {
            style = CreateCardStyle(
                bg: bg,
                border: BorderSubtle,
                padH: padH,
                padV: padV
            );
        }

        var card = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        card.AddThemeStyleboxOverride("panel", style);

        var body = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        body.AddThemeConstantOverride("separation", 6);
        card.AddChild(body);

        return (card, body);
    }

    public static PanelContainer CreateStatTile(
        string label,
        string value,
        string subBadge = null,
        Color? valueColor = null
    )
    {
        var tile = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        tile.AddThemeStyleboxOverride(
            "panel",
            CreateCardStyle(bg: RecessBg, border: BorderSubtle, padH: 10, padV: 8, cornerRadius: 3)
        );

        var body = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        body.AddThemeConstantOverride("separation", 4);
        tile.AddChild(body);

        var topRow = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        topRow.AddThemeConstantOverride("separation", 6);
        body.AddChild(topRow);

        var nameLabel = new Label
        {
            Text = label ?? "",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 12);
        nameLabel.AddThemeColorOverride("font_color", TextMuted);
        topRow.AddChild(nameLabel);

        if (!string.IsNullOrWhiteSpace(subBadge))
            topRow.AddChild(CreatePill(subBadge, BorderGold, fontSize: 11));

        var valueLabel = new Label
        {
            Text = value ?? "",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        valueLabel.AddThemeFontSizeOverride("font_size", 20);
        valueLabel.AddThemeColorOverride("font_color", valueColor ?? TextIvory);
        body.AddChild(valueLabel);

        return tile;
    }

    public static HBoxContainer CreateKeyValueRow(
        string key,
        string value,
        Color? valueColor = null,
        int fontSize = 14
    )
    {
        var row = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        row.AddThemeConstantOverride("separation", 10);

        var keyLabel = new Label
        {
            Text = key ?? "",
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        keyLabel.AddThemeFontSizeOverride("font_size", fontSize);
        keyLabel.AddThemeColorOverride("font_color", TextMuted);
        row.AddChild(keyLabel);

        string safeValue = value ?? "";
        bool shortSingleLine = safeValue.Length <= 18 && !safeValue.Contains('\n');

        var valueLabel = new Label
        {
            Text = safeValue,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = shortSingleLine
                ? HorizontalAlignment.Right
                : HorizontalAlignment.Left,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        valueLabel.AddThemeFontSizeOverride("font_size", fontSize);
        valueLabel.AddThemeColorOverride("font_color", valueColor ?? TextIvory);
        row.AddChild(valueLabel);

        return row;
    }

    public static ProgressBar CreateResourceGauge(
        string label,
        int current,
        int max,
        Color fillColor,
        string valueTextOverride = null,
        int height = 18
    )
    {
        int clampedHeight = Math.Max(14, height);
        int fontSize = Math.Clamp(clampedHeight - 6, 10, 13);

        ProgressBar bar = CreateProgressBar(current, max, fillColor, clampedHeight);
        bar.CustomMinimumSize = new Vector2(140, clampedHeight);

        var overlayMargin = new MarginContainer
        {
            LayoutMode = 1,
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            OffsetLeft = 0f,
            OffsetTop = 0f,
            OffsetRight = 0f,
            OffsetBottom = 0f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        overlayMargin.AddThemeConstantOverride("margin_left", 8);
        overlayMargin.AddThemeConstantOverride("margin_right", 8);
        overlayMargin.AddThemeConstantOverride("margin_top", 0);
        overlayMargin.AddThemeConstantOverride("margin_bottom", 0);
        bar.AddChild(overlayMargin);

        var overlayRow = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        overlayRow.AddThemeConstantOverride("separation", 6);
        overlayMargin.AddChild(overlayRow);

        var nameLabel = new Label
        {
            Text = label ?? "",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", fontSize);
        nameLabel.AddThemeColorOverride("font_color", TextIvory);
        nameLabel.AddThemeColorOverride("font_outline_color", TextOutlineDark);
        nameLabel.AddThemeConstantOverride("outline_size", 3);
        overlayRow.AddChild(nameLabel);

        var valueLabel = new Label
        {
            Text = valueTextOverride ?? $"{current} / {max}",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        valueLabel.AddThemeFontSizeOverride("font_size", fontSize);
        valueLabel.AddThemeColorOverride("font_color", TextIvory);
        valueLabel.AddThemeColorOverride("font_outline_color", TextOutlineDark);
        valueLabel.AddThemeConstantOverride("outline_size", 3);
        overlayRow.AddChild(valueLabel);

        return bar;
    }

    public static ProgressBar CreateProgressBar(
        double value,
        double max,
        Color fillColor,
        int height = 8
    )
    {
        double safeMax = max > 0.0 ? max : 1.0;
        double safeValue = max > 0.0 ? Math.Clamp(value, 0.0, safeMax) : 0.0;

        var bar = new ProgressBar
        {
            ShowPercentage = false,
            MinValue = 0.0,
            MaxValue = safeMax,
            Value = safeValue,
            CustomMinimumSize = new Vector2(0, Math.Max(4, height)),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        bar.AddThemeStyleboxOverride("background", CreateProgressTrackStyle());
        bar.AddThemeStyleboxOverride("fill", CreateProgressFillStyle(fillColor));
        return bar;
    }

    public static PanelContainer CreateIconBox(
        Node host,
        string iconAssetId,
        string fallbackText,
        Color borderColor,
        int size = 48
    )
    {
        int safeSize = Math.Max(24, size);
        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(safeSize, safeSize),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        frame.AddThemeStyleboxOverride("panel", CreateIconFrameStyle(borderColor));

        Texture2D texture = TryLoadContentTexture(host, iconAssetId);
        if (texture != null)
        {
            var rect = new TextureRect
            {
                Texture = texture,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            frame.AddChild(rect);
        }
        else
        {
            var monogram = new Label
            {
                Text = BuildMonogram(fallbackText),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            monogram.AddThemeFontSizeOverride("font_size", Math.Clamp(safeSize / 3, 12, 22));
            monogram.AddThemeColorOverride("font_color", borderColor.Lerp(TextIvory, 0.48f));
            monogram.AddThemeColorOverride("font_outline_color", TextOutlineDark);
            monogram.AddThemeConstantOverride("outline_size", 2);
            frame.AddChild(monogram);
        }

        return frame;
    }

    public static PanelContainer CreateProfessionCrestBox(
        string displayName,
        string subLabel,
        Color accentColor,
        int size = 48
    )
    {
        int safeSize = Math.Max(36, size);
        Color crestBg = new(
            accentColor.R * 0.14f + 0.030f,
            accentColor.G * 0.14f + 0.036f,
            accentColor.B * 0.14f + 0.050f,
            0.96f
        );
        Color crestBorder = new(accentColor.R, accentColor.G, accentColor.B, 0.85f);

        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(safeSize, safeSize),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        frame.AddThemeStyleboxOverride("panel", CreateIconFrameStyle(crestBorder, crestBg));

        var content = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        content.AddThemeConstantOverride("separation", 0);
        frame.AddChild(content);

        string monogramText = BuildMonogram(displayName);
        var monogramLabel = new Label
        {
            Text = monogramText,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        int monogramSize = monogramText.Length >= 2
            ? Math.Clamp(safeSize / 3 - 2, 11, 16)
            : Math.Clamp(safeSize / 3 + 1, 13, 20);
        monogramLabel.AddThemeFontSizeOverride("font_size", monogramSize);
        monogramLabel.AddThemeColorOverride("font_color", accentColor.Lerp(TextIvory, 0.52f));
        monogramLabel.AddThemeColorOverride("font_outline_color", TextOutlineDark);
        monogramLabel.AddThemeConstantOverride("outline_size", 2);
        content.AddChild(monogramLabel);

        if (!string.IsNullOrWhiteSpace(subLabel))
        {
            var sub = new Label
            {
                Text = subLabel.Trim(),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            sub.AddThemeFontSizeOverride("font_size", 10);
            sub.AddThemeColorOverride("font_color", TextGold);
            sub.AddThemeColorOverride("font_outline_color", TextOutlineDark);
            sub.AddThemeConstantOverride("outline_size", 2);
            content.AddChild(sub);
        }

        return frame;
    }

    public static PanelContainer CreateEmptyStateCard(string title, string subtitle = null)
    {
        var card = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        card.AddThemeStyleboxOverride(
            "panel",
            CreateCardStyle(bg: CardMutedBg, border: BorderMuted, padH: 18, padV: 18)
        );

        var body = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        body.AddThemeConstantOverride("separation", 6);
        card.AddChild(body);

        var ornament = new Label
        {
            Text = "◆",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ornament.AddThemeFontSizeOverride("font_size", 14);
        ornament.AddThemeColorOverride(
            "font_color",
            new Color(TextGold.R, TextGold.G, TextGold.B, 0.72f)
        );
        body.AddChild(ornament);

        var titleLabel = new Label
        {
            Text = title ?? "",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 15);
        titleLabel.AddThemeColorOverride("font_color", TextMuted);
        body.AddChild(titleLabel);

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            var subtitleLabel = new Label
            {
                Text = subtitle,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            subtitleLabel.AddThemeFontSizeOverride("font_size", 13);
            subtitleLabel.AddThemeColorOverride("font_color", TextSubtle);
            body.AddChild(subtitleLabel);
        }

        return card;
    }

    // =========================================================================
    // Safe Asset Resolution & Lifecycle Helpers
    // =========================================================================

    public static Texture2D TryLoadContentTexture(Node host, string assetId)
    {
        if (string.IsNullOrWhiteSpace(assetId))
            return null;

        string trimmed = assetId.Trim();
        if (
            trimmed.Contains("/", StringComparison.Ordinal)
            || trimmed.Contains("\\", StringComparison.Ordinal)
            || trimmed.Contains("://", StringComparison.Ordinal)
        )
        {
            return null;
        }

        if (host == null || !GodotObject.IsInstanceValid(host) || !host.IsInsideTree())
            return null;

        SceneTree tree = host.GetTree();
        if (tree?.Root?.GetNodeOrNull("ApplicationLifetimeCoordinator") == null)
            return null;

        try
        {
            return EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
                host,
                new StringName(trimmed)
            );
        }
        catch (KeyNotFoundException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public static void ClearVisualContainer(Node container)
    {
        if (container == null || !GodotObject.IsInstanceValid(container))
            return;

        ReleaseBorrowedTextures(container);

        for (int index = container.GetChildCount() - 1; index >= 0; index--)
        {
            Node child = container.GetChild(index);
            container.RemoveChild(child);
            if (GodotObject.IsInstanceValid(child))
                child.Free();
        }
    }

    public static void ReleaseBorrowedTextures(Node root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root))
            return;

        if (root is TextureRect textureRect)
            textureRect.Texture = null;

        int childCount = root.GetChildCount();
        for (int index = 0; index < childCount; index++)
            ReleaseBorrowedTextures(root.GetChild(index));
    }

    private static string BuildMonogram(string fallbackText)
    {
        string trimmed = (fallbackText ?? "").Trim();
        if (trimmed.Length == 0)
            return "◆";
        if (trimmed.Length == 1)
            return trimmed.ToUpperInvariant();
        return trimmed.Substring(0, 2).ToUpperInvariant();
    }
}
