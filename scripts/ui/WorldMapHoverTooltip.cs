using Godot;

public partial class WorldMapHoverTooltip : PanelContainer
{
    private const float MinCardWidth = 228.0f;
    private const float DefaultCardWidth = 264.0f;
    private const float MaxCardWidth = 290.0f;
    private const float CursorOffset = 18.0f;
    private const float FlipCursorGap = 14.0f;
    private const float SafePadding = 8.0f;
    private const float HorizontalContentPadding = 27.0f; // left 14 (accent stripe) + right 12 + panel border

    private static readonly Color AntiqueGoldBorderColor = WorldMapChronicleSkin.AntiqueGoldBorderColor;
    private static readonly Color WarmIvoryTextColor = WorldMapChronicleSkin.WarmIvoryTextColor;
    private static readonly Color MutedParchmentTextColor = WorldMapChronicleSkin.MutedParchmentTextColor;
    private static readonly Color GoldAccentColor = WorldMapChronicleSkin.GoldAccentColor;

    private static readonly Color RiskSafeColor = new(0.42f, 0.84f, 0.58f, 1.0f);
    private static readonly Color RiskLowColor = new(0.58f, 0.80f, 0.50f, 1.0f);
    private static readonly Color RiskModerateColor = new(0.95f, 0.74f, 0.32f, 1.0f);
    private static readonly Color RiskHighColor = new(0.95f, 0.48f, 0.24f, 1.0f);
    private static readonly Color RiskDeadlyColor = new(0.94f, 0.26f, 0.26f, 1.0f);
    private static readonly Color NestTagColor = new(0.94f, 0.62f, 0.32f, 1.0f);
    private static readonly Color SuppressedTagColor = new(0.68f, 0.66f, 0.62f, 0.95f);

    private bool _isBuilt;
    private Label _accentDiamondLabel;
    private Label _titleLabel;
    private Label _coordLabel;
    private Label _subtitleLabel;
    private HBoxContainer _badgeRow;
    private PanelContainer _riskBadgePanel;
    private Label _riskBadgeLabel;
    private PanelContainer _nestBadgePanel;
    private Label _nestBadgeLabel;
    private PanelContainer _questBadgePanel;
    private Label _questBadgeLabel;
    private PanelContainer _suppressedBadgePanel;
    private Label _suppressedBadgeLabel;
    private Label _detailsLabel;
    private WorldMapChronicleDivider _footerSeparator;
    private Label _distanceLabel;
    private Label _actionHintLabel;
    private WorldMapChronicleFrame _frame;

    private StyleBoxFlat _panelStyle;
    private StyleBoxFlat _riskSafeStyle;
    private StyleBoxFlat _riskLowStyle;
    private StyleBoxFlat _riskModerateStyle;
    private StyleBoxFlat _riskHighStyle;
    private StyleBoxFlat _riskDeadlyStyle;
    private StyleBoxFlat _nestBadgeStyle;
    private StyleBoxFlat _questBadgeStyle;
    private StyleBoxFlat _suppressedBadgeStyle;

    public WorldMapHoverTooltip()
    {
        Name = "WorldMapHoverTooltip";
        Visible = false;
        TopLevel = false;
        ZIndex = 20;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Ready()
    {
        base._Ready();
        EnsureBuilt();
        Visible = false;
    }

    public override void _ExitTree()
    {
        ClearCachedStyles();
        _accentDiamondLabel = null;
        _titleLabel = null;
        _coordLabel = null;
        _subtitleLabel = null;
        _badgeRow = null;
        _riskBadgePanel = null;
        _riskBadgeLabel = null;
        _nestBadgePanel = null;
        _nestBadgeLabel = null;
        _questBadgePanel = null;
        _questBadgeLabel = null;
        _suppressedBadgePanel = null;
        _suppressedBadgeLabel = null;
        _detailsLabel = null;
        _footerSeparator = null;
        _distanceLabel = null;
        _actionHintLabel = null;
        _frame = null;
        _isBuilt = false;
        base._ExitTree();
    }

    internal void ShowCellInfo(
        WorldHoverCellInfo info,
        Vector2 cursorLocalPos,
        Vector2 viewportSize,
        float safeTop,
        float safeBottom,
        float safeLeft,
        float safeRight
    )
    {
        if (!GodotObject.IsInstanceValid(this))
            return;

        if (info == null || string.IsNullOrEmpty(info.Title))
        {
            HideTooltip();
            return;
        }

        EnsureBuilt();

        float usableWidth = Mathf.Max(
            viewportSize.X - safeLeft - safeRight - SafePadding * 2.0f,
            MinCardWidth
        );
        float cardWidth = Mathf.Clamp(
            Mathf.Min(DefaultCardWidth, usableWidth),
            Mathf.Min(MinCardWidth, usableWidth),
            MaxCardWidth
        );
        float innerWidth = Mathf.Max(cardWidth - HorizontalContentPadding, 160.0f);

        Color accentColor = ResolveHeaderAccentColor(info);
        _accentDiamondLabel.AddThemeColorOverride("font_color", accentColor);
        if (_frame != null)
            _frame.AccentColor = new Color(accentColor.R, accentColor.G, accentColor.B, 0.88f);
        _titleLabel.Text = info.Title;
        _coordLabel.Text = $"({info.Coord.X}, {info.Coord.Y})";

        bool hasSubtitle = !string.IsNullOrWhiteSpace(info.Subtitle);
        _subtitleLabel.Text = hasSubtitle ? WrapTextToWidth(info.Subtitle.Trim(), 12, innerWidth) : "";
        _subtitleLabel.Visible = hasSubtitle;

        bool hasRisk = info.RiskLevel != WorldHoverRiskLevel.None;
        if (hasRisk)
        {
            ApplyRiskBadge(info.RiskLevel);
            _riskBadgePanel.Visible = true;
        }
        else
        {
            _riskBadgePanel.Visible = false;
        }

        _nestBadgePanel.Visible = info.IsNest;
        _questBadgePanel.Visible = info.IsQuestTarget;
        _suppressedBadgePanel.Visible = info.IsSuppressed;
        _badgeRow.Visible = hasRisk || info.IsNest || info.IsQuestTarget || info.IsSuppressed;

        bool hasDetails = !string.IsNullOrWhiteSpace(info.Details);
        _detailsLabel.Text = hasDetails ? WrapTextToWidth(info.Details.Trim(), 12, innerWidth) : "";
        _detailsLabel.Visible = hasDetails;

        _distanceLabel.Text = info.DistanceSteps <= 0 ? "当前格" : $"距离 {info.DistanceSteps} 步";
        string actionHint = info.ActionHint?.Trim() ?? "";
        _actionHintLabel.Text = actionHint;
        _actionHintLabel.Visible = actionHint.Length > 0;

        AnchorLeft = 0.0f;
        AnchorTop = 0.0f;
        AnchorRight = 0.0f;
        AnchorBottom = 0.0f;
        CustomMinimumSize = new Vector2(cardWidth, 0.0f);
        Vector2 combinedMin = GetCombinedMinimumSize();
        float estimatedHeight = EstimateCardHeight(cardWidth, hasSubtitle, _badgeRow.Visible, hasDetails);
        float cardHeight = Mathf.Ceil(Mathf.Max(combinedMin.Y, estimatedHeight));
        cardWidth = Mathf.Clamp(Mathf.Max(cardWidth, combinedMin.X), MinCardWidth, MaxCardWidth);

        float minX = safeLeft + SafePadding;
        float maxX = Mathf.Max(minX, viewportSize.X - safeRight - cardWidth - SafePadding);
        float minY = safeTop + SafePadding;
        float maxY = Mathf.Max(minY, viewportSize.Y - safeBottom - cardHeight - SafePadding);

        float posX = cursorLocalPos.X + CursorOffset;
        if (posX > maxX)
            posX = cursorLocalPos.X - cardWidth - FlipCursorGap;

        float posY = cursorLocalPos.Y + CursorOffset;
        if (posY > maxY)
            posY = cursorLocalPos.Y - cardHeight - FlipCursorGap;

        posX = Mathf.Clamp(posX, minX, maxX);
        posY = Mathf.Clamp(posY, minY, maxY);

        OffsetLeft = Mathf.Round(posX);
        OffsetTop = Mathf.Round(posY);
        OffsetRight = Mathf.Round(posX + cardWidth);
        OffsetBottom = Mathf.Round(posY + cardHeight);
        Size = new Vector2(cardWidth, cardHeight);
        Visible = true;
    }

    internal void HideTooltip()
    {
        if (GodotObject.IsInstanceValid(this))
            Visible = false;
    }

    private void EnsureBuilt()
    {
        if (_isBuilt)
            return;
        _isBuilt = true;

        Theme chronicleTheme = WorldMapChronicleSkin.TryLoadChronicleTheme();
        if (chronicleTheme != null)
            Theme = chronicleTheme;
        Font headingFont = WorldMapChronicleSkin.TryGetHeadingFont(chronicleTheme);

        MouseFilter = MouseFilterEnum.Ignore;
        TopLevel = false;
        ZIndex = 20;

        EnsureStyles();
        AddThemeStyleboxOverride("panel", _panelStyle);

        _frame = WorldMapChronicleFrame.Attach(this, cornerSize: 28.0f, headerGlowHeight: 34.0f);
        _frame.GrainAlpha = 0.6f;
        _frame.InsetRuleMargin = 3.0f;

        var margin = new MarginContainer
        {
            Name = "TooltipMargin",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_bottom", 9);
        AddChild(margin);

        var content = new VBoxContainer
        {
            Name = "TooltipContent",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        content.AddThemeConstantOverride("separation", 5);
        margin.AddChild(content);

        var headerRow = new HBoxContainer
        {
            Name = "HeaderRow",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        headerRow.AddThemeConstantOverride("separation", 6);
        content.AddChild(headerRow);

        _accentDiamondLabel = new Label
        {
            Name = "AccentDiamond",
            Text = "◆",
            MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _accentDiamondLabel.AddThemeFontSizeOverride("font_size", 11);
        _accentDiamondLabel.AddThemeColorOverride("font_color", GoldAccentColor);
        headerRow.AddChild(_accentDiamondLabel);

        _titleLabel = new Label
        {
            Name = "TitleLabel",
            Text = "",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", headingFont != null ? 16 : 14);
        if (headingFont != null)
        {
            _titleLabel.AddThemeFontOverride("font", headingFont);
            WorldMapChronicleSkin.ApplyHeadingWeight(_titleLabel, WarmIvoryTextColor);
        }
        _titleLabel.AddThemeColorOverride("font_color", WarmIvoryTextColor);
        WorldMapChronicleSkin.ApplyTextShadow(_titleLabel);
        headerRow.AddChild(_titleLabel);

        _coordLabel = new Label
        {
            Name = "CoordLabel",
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _coordLabel.AddThemeFontSizeOverride("font_size", 11);
        _coordLabel.AddThemeColorOverride("font_color", MutedParchmentTextColor);
        headerRow.AddChild(_coordLabel);

        _subtitleLabel = new Label
        {
            Name = "SubtitleLabel",
            Text = "",
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _subtitleLabel.AddThemeFontSizeOverride("font_size", 12);
        _subtitleLabel.AddThemeColorOverride("font_color", MutedParchmentTextColor);
        content.AddChild(_subtitleLabel);

        _badgeRow = new HBoxContainer
        {
            Name = "BadgeRow",
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _badgeRow.AddThemeConstantOverride("separation", 5);
        content.AddChild(_badgeRow);

        (_riskBadgePanel, _riskBadgeLabel) = CreateBadgePill("RiskBadge", "", _riskSafeStyle, RiskSafeColor);
        _badgeRow.AddChild(_riskBadgePanel);

        (_nestBadgePanel, _nestBadgeLabel) = CreateBadgePill("NestBadge", "巢穴", _nestBadgeStyle, NestTagColor);
        _badgeRow.AddChild(_nestBadgePanel);

        (_questBadgePanel, _questBadgeLabel) = CreateBadgePill("QuestBadge", "★ 任务", _questBadgeStyle, GoldAccentColor);
        _badgeRow.AddChild(_questBadgePanel);

        (_suppressedBadgePanel, _suppressedBadgeLabel) = CreateBadgePill(
            "SuppressedBadge",
            "已压制",
            _suppressedBadgeStyle,
            SuppressedTagColor
        );
        _badgeRow.AddChild(_suppressedBadgePanel);

        _detailsLabel = new Label
        {
            Name = "DetailsLabel",
            Text = "",
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _detailsLabel.AddThemeFontSizeOverride("font_size", 12);
        _detailsLabel.AddThemeColorOverride("font_color", MutedParchmentTextColor);
        content.AddChild(_detailsLabel);

        _footerSeparator = new WorldMapChronicleDivider
        {
            Name = "FooterSeparator",
            LineAlpha = 0.48f,
        };
        content.AddChild(_footerSeparator);

        var footerRow = new HBoxContainer
        {
            Name = "FooterRow",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        footerRow.AddThemeConstantOverride("separation", 8);
        content.AddChild(footerRow);

        _distanceLabel = new Label
        {
            Name = "DistanceLabel",
            Text = "",
            MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _distanceLabel.AddThemeFontSizeOverride("font_size", 11);
        _distanceLabel.AddThemeColorOverride("font_color", MutedParchmentTextColor);
        footerRow.AddChild(_distanceLabel);

        _actionHintLabel = new Label
        {
            Name = "ActionHintLabel",
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Right,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _actionHintLabel.AddThemeFontSizeOverride("font_size", 11);
        _actionHintLabel.AddThemeColorOverride("font_color", GoldAccentColor);
        footerRow.AddChild(_actionHintLabel);
    }

    private void ApplyRiskBadge(WorldHoverRiskLevel riskLevel)
    {
        switch (riskLevel)
        {
            case WorldHoverRiskLevel.Safe:
                _riskBadgeLabel.Text = "安全";
                _riskBadgeLabel.AddThemeColorOverride("font_color", RiskSafeColor);
                _riskBadgePanel.AddThemeStyleboxOverride("panel", _riskSafeStyle);
                break;
            case WorldHoverRiskLevel.Low:
                _riskBadgeLabel.Text = "低危";
                _riskBadgeLabel.AddThemeColorOverride("font_color", RiskLowColor);
                _riskBadgePanel.AddThemeStyleboxOverride("panel", _riskLowStyle);
                break;
            case WorldHoverRiskLevel.Moderate:
                _riskBadgeLabel.Text = "中危";
                _riskBadgeLabel.AddThemeColorOverride("font_color", RiskModerateColor);
                _riskBadgePanel.AddThemeStyleboxOverride("panel", _riskModerateStyle);
                break;
            case WorldHoverRiskLevel.High:
                _riskBadgeLabel.Text = "高危";
                _riskBadgeLabel.AddThemeColorOverride("font_color", RiskHighColor);
                _riskBadgePanel.AddThemeStyleboxOverride("panel", _riskHighStyle);
                break;
            case WorldHoverRiskLevel.Deadly:
                _riskBadgeLabel.Text = "极危";
                _riskBadgeLabel.AddThemeColorOverride("font_color", RiskDeadlyColor);
                _riskBadgePanel.AddThemeStyleboxOverride("panel", _riskDeadlyStyle);
                break;
            default:
                _riskBadgeLabel.Text = "";
                break;
        }
    }

    private static Color ResolveHeaderAccentColor(WorldHoverCellInfo info)
    {
        if (info.IsQuestTarget)
            return GoldAccentColor;
        if (info.FogState == WorldMapFogStateKind.Unexplored)
            return MutedParchmentTextColor;
        return info.RiskLevel switch
        {
            WorldHoverRiskLevel.Safe => RiskSafeColor,
            WorldHoverRiskLevel.Low => RiskLowColor,
            WorldHoverRiskLevel.Moderate => RiskModerateColor,
            WorldHoverRiskLevel.High => RiskHighColor,
            WorldHoverRiskLevel.Deadly => RiskDeadlyColor,
            _ => info.HasContent ? GoldAccentColor : AntiqueGoldBorderColor,
        };
    }

    private string WrapTextToWidth(string rawText, int fontSize, float maxWidth)
    {
        if (string.IsNullOrEmpty(rawText))
            return "";
        Font font = GetThemeDefaultFont();
        if (font == null || maxWidth <= 24.0f)
            return rawText;

        string[] paragraphs = rawText.Split('\n');
        var wrappedLines = new System.Collections.Generic.List<string>(paragraphs.Length);
        foreach (string paragraph in paragraphs)
        {
            if (paragraph.Length == 0)
            {
                wrappedLines.Add("");
                continue;
            }
            if (font.GetStringSize(paragraph, HorizontalAlignment.Left, -1.0f, fontSize).X <= maxWidth)
            {
                wrappedLines.Add(paragraph);
                continue;
            }

            var currentLine = new System.Text.StringBuilder();
            for (int i = 0; i < paragraph.Length; i++)
            {
                char ch = paragraph[i];
                string candidate = currentLine.ToString() + ch;
                if (
                    currentLine.Length > 0
                    && font.GetStringSize(candidate, HorizontalAlignment.Left, -1.0f, fontSize).X
                        > maxWidth
                )
                {
                    wrappedLines.Add(currentLine.ToString().TrimEnd());
                    currentLine.Clear();
                    if (ch == ' ')
                        continue;
                }
                currentLine.Append(ch);
            }
            if (currentLine.Length > 0)
                wrappedLines.Add(currentLine.ToString());
        }
        return string.Join("\n", wrappedLines);
    }

    private float EstimateCardHeight(
        float cardWidth,
        bool hasSubtitle,
        bool hasBadges,
        bool hasDetails
    )
    {
        float innerWidth = Mathf.Max(cardWidth - HorizontalContentPadding, 160.0f);
        float height = 19.0f + 24.0f + 7.0f + 18.0f; // vertical margins + header + divider + footer
        if (hasSubtitle)
            height += EstimateWrappedHeight(_subtitleLabel.Text, 12, innerWidth) + 5.0f;
        if (hasBadges)
            height += 20.0f + 5.0f;
        if (hasDetails)
            height += EstimateWrappedHeight(_detailsLabel.Text, 12, innerWidth) + 5.0f;
        return Mathf.Ceil(height);
    }

    private float EstimateWrappedHeight(string text, int fontSize, float maxWidth)
    {
        if (string.IsNullOrEmpty(text))
            return 0.0f;
        Font font = GetThemeDefaultFont();
        float lineHeight = font != null ? font.GetHeight(fontSize) + 2.0f : fontSize + 6.0f;
        int totalLines = 0;
        string[] paragraphs = text.Split('\n');
        foreach (string paragraph in paragraphs)
        {
            if (paragraph.Length == 0)
            {
                totalLines += 1;
                continue;
            }
            float textWidth = font != null
                ? font.GetStringSize(paragraph, HorizontalAlignment.Left, -1.0f, fontSize).X
                : paragraph.Length * (fontSize * 0.85f);
            totalLines += Mathf.Max(1, Mathf.CeilToInt(textWidth / Mathf.Max(maxWidth, 64.0f)));
        }
        return totalLines * lineHeight;
    }

    private static (PanelContainer Panel, Label Label) CreateBadgePill(
        string name,
        string text,
        StyleBoxFlat style,
        Color textColor
    )
    {
        var panel = new PanelContainer
        {
            Name = name,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        panel.AddThemeStyleboxOverride("panel", style);

        var label = new Label
        {
            Name = $"{name}Label",
            Text = text,
            MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", 11);
        label.AddThemeColorOverride("font_color", textColor);
        panel.AddChild(label);
        return (panel, label);
    }

    private void EnsureStyles()
    {
        if (_panelStyle != null)
            return;

        _panelStyle = WorldMapChronicleSkin.BuildPanelStyle(shadowSize: 16.0f, shadowOffsetY: 5.0f, shadowAlpha: 0.58f);

        _riskSafeStyle = BuildBadgeStyle(
            new Color(0.07f, 0.16f, 0.11f, 0.90f),
            new Color(0.42f, 0.84f, 0.58f, 0.65f)
        );
        _riskLowStyle = BuildBadgeStyle(
            new Color(0.10f, 0.16f, 0.09f, 0.90f),
            new Color(0.58f, 0.80f, 0.50f, 0.65f)
        );
        _riskModerateStyle = BuildBadgeStyle(
            new Color(0.20f, 0.14f, 0.05f, 0.92f),
            new Color(0.95f, 0.74f, 0.32f, 0.72f)
        );
        _riskHighStyle = BuildBadgeStyle(
            new Color(0.22f, 0.10f, 0.05f, 0.94f),
            new Color(0.95f, 0.48f, 0.24f, 0.78f)
        );
        _riskDeadlyStyle = BuildBadgeStyle(
            new Color(0.24f, 0.06f, 0.07f, 0.96f),
            new Color(0.94f, 0.26f, 0.26f, 0.86f)
        );
        _nestBadgeStyle = BuildBadgeStyle(
            new Color(0.20f, 0.11f, 0.06f, 0.92f),
            new Color(0.94f, 0.62f, 0.32f, 0.74f)
        );
        _questBadgeStyle = BuildBadgeStyle(
            new Color(0.22f, 0.17f, 0.06f, 0.95f),
            new Color(0.96f, 0.82f, 0.44f, 0.88f)
        );
        _suppressedBadgeStyle = BuildBadgeStyle(
            new Color(0.11f, 0.11f, 0.12f, 0.90f),
            new Color(0.56f, 0.54f, 0.50f, 0.58f)
        );
    }

    private static StyleBoxFlat BuildBadgeStyle(Color bgColor, Color borderColor) =>
        new()
        {
            BgColor = bgColor,
            BorderColor = borderColor,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusBottomLeft = 8,
            ContentMarginLeft = 8.0f,
            ContentMarginRight = 8.0f,
            ContentMarginTop = 1.0f,
            ContentMarginBottom = 1.0f,
            AntiAliasing = true,
        };

    private void ClearCachedStyles()
    {
        _panelStyle = null;
        _riskSafeStyle = null;
        _riskLowStyle = null;
        _riskModerateStyle = null;
        _riskHighStyle = null;
        _riskDeadlyStyle = null;
        _nestBadgeStyle = null;
        _questBadgeStyle = null;
        _suppressedBadgeStyle = null;
    }
}
