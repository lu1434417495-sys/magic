using System;
using System.Collections.Generic;
using Godot;

public partial class ItemTooltipPanel : Control
{
    public const float DefaultWidth = 364f;
    public const float WideViewportWidth = 420f;
    public const float MaxExpandedWidth = 460f;
    public const string ScrollFooterHint = "滚轮查看完整内容";

    private const float WideViewportThresholdX = 1600f;
    private const float ViewportMargin = 16f;
    private const float AnchorGap = 12f;
    private const float HorizontalPadding = 18f;
    private const float VerticalPadding = 16f;
    private const float ContentWidth = DefaultWidth - HorizontalPadding * 2f;
    private const float MinCardHeight = 120f;
    private const double HoverExitGraceSeconds = 0.15;
    private const float EntryContentHorizontalReserve = 22f;
    private const float EntryTitleWithTagReserve = 88f;

    public static readonly Color InkColor = new("ece6d6");
    public static readonly Color MutedColor = new("a6afa9");
    public static readonly Color SubtleFooterColor = new("8d958f");
    public static readonly Color GoldColor = new("c9ad75");
    public static readonly Color PositiveColor = new("6cc982");
    public static readonly Color DangerColor = new("e87868");

    private static readonly Color RuleColor = new(0.65f, 0.55f, 0.35f, 0.32f);
    private static readonly Color IconRecessColor = new("121921");

    private static readonly Color EntryBodyTextColor = new("ded8c8");

    private static readonly Color StatEntryAccentColor = new("c9ad75");
    private static readonly Color StatEntryBgColor = new(0.085f, 0.098f, 0.118f, 0.90f);
    private static readonly Color StatEntryBadgeTextColor = new("e8d2a2");
    private static readonly Color StatEntryTitleTextColor = new("f4eedf");

    private static readonly Color FixedTraitEntryAccentColor = new("5da4df");
    private static readonly Color FixedTraitEntryBgColor = new(0.065f, 0.105f, 0.150f, 0.92f);
    private static readonly Color FixedTraitEntryBadgeTextColor = new("b8dcfa");
    private static readonly Color FixedTraitEntryTitleTextColor = new("e1effc");

    private static readonly Color RandomAffixEntryAccentColor = new("6cc982");
    private static readonly Color RandomAffixEntryBgColor = new(0.065f, 0.125f, 0.095f, 0.92f);
    private static readonly Color RandomAffixEntryBadgeTextColor = new("b4efc1");
    private static readonly Color RandomAffixEntryTitleTextColor = new("e2f7e7");

    private static readonly Color EffectNoteEntryAccentColor = new("e0a458");
    private static readonly Color EffectNoteEntryBgColor = new(0.130f, 0.098f, 0.058f, 0.90f);
    private static readonly Color EffectNoteEntryBadgeTextColor = new("f6d4a2");
    private static readonly Color EffectNoteEntryTitleTextColor = new("faf0df");

    private static readonly Color GearSetEntryAccentColor = new("e5be67");
    private static readonly Color GearSetEntryBgColor = new(0.145f, 0.115f, 0.055f, 0.94f);
    private static readonly Color GearSetEntryBadgeTextColor = new("fae3a4");
    private static readonly Color GearSetEntryTitleTextColor = new("fdf1cf");

    private static readonly Color GearSetThresholdEntryAccentColor = new("c996dc");
    private static readonly Color GearSetThresholdEntryBgColor = new(0.112f, 0.082f, 0.136f, 0.93f);
    private static readonly Color GearSetThresholdEntryBadgeTextColor = new("f2d59e");
    private static readonly Color GearSetThresholdEntryTitleTextColor = new("f4e7fa");

    private static readonly Color NeutralCalloutBgColor = new(0.08f, 0.10f, 0.13f, 0.90f);
    private static readonly Color NeutralCalloutBorderColor = new(0.55f, 0.50f, 0.38f, 0.65f);

    private static readonly Color SkillCalloutBgColor = new(0.07f, 0.12f, 0.18f, 0.90f);
    private static readonly Color SkillCalloutBorderColor = new(0.40f, 0.60f, 0.81f, 0.75f);
    private static readonly Color SkillCalloutTextColor = new("cde2f7");

    private static readonly Color GoldCalloutBgColor = new(0.16f, 0.12f, 0.05f, 0.92f);
    private static readonly Color GoldCalloutBorderColor = new(0.84f, 0.67f, 0.32f, 0.82f);
    private static readonly Color GoldCalloutTextColor = new("f5e0ad");

    private static readonly Color DangerCalloutBgColor = new(0.20f, 0.07f, 0.07f, 0.92f);
    private static readonly Color DangerCalloutBorderColor = new(0.84f, 0.34f, 0.28f, 0.84f);
    private static readonly Color DangerCalloutTextColor = new("ffd6cf");

    public static float ResolveCardWidth(Vector2 viewportSize) =>
        viewportSize.X >= WideViewportThresholdX ? WideViewportWidth : DefaultWidth;

    public TextureRect IconRect { get; private set; }
    public Control IconFrame { get; private set; }
    public Label TitleLabel { get; private set; }
    public Label SubtitleLabel { get; private set; }
    public RichTextLabel DescriptionLabel { get; private set; }
    public Label MetaSummaryLabel { get; private set; }
    public Label CalloutLabel => _calloutLabel;
    public VBoxContainer EntriesSection => _entriesSection;
    public Label FooterHintLabel => _footerHintLabel;
    public ScrollContainer BodyScroll { get; private set; }
    public bool IsBodyScrollable { get; private set; }
    public ItemTooltipData DisplayedData { get; private set; }

    private readonly record struct EntryWrapBinding(
        Label Label,
        float HorizontalReserve,
        Control LeadingBadge = null
    );

    private bool _initialized;
    private float _activeCardWidth = DefaultWidth;
    private ItemTooltipFrame _frameBackdrop;
    private MarginContainer _contentMargin;
    private VBoxContainer _scrollContent;
    private Control _anchorControl;
    private double _pendingHideSeconds = -1;
    private StyleBoxFlat _iconFrameStyle;
    private VBoxContainer _metricsSection;
    private HBoxContainer _metricsRow;
    private VBoxContainer[] _metricColumns;
    private Label[] _metricTitleLabels;
    private Label[] _metricValueLabels;
    private PanelContainer _calloutPanel;
    private StyleBoxFlat _calloutStyle;
    private Label _calloutLabel;
    private ColorRect _bodyRule;
    private VBoxContainer _entriesSection;
    private ColorRect _entriesDescriptionRule;
    private readonly List<EntryWrapBinding> _entryWrapLabels = new();
    private Label _footerHintLabel;

    public override void _Ready()
    {
        EnsureInitialized();
        base._Ready();
    }

    public override void _ExitTree()
    {
        _anchorControl = null;
        _pendingHideSeconds = -1;
        if (IsQueuedForDeletion())
        {
            ClearEntriesSection();
            DisplayedData = null;
            IsBodyScrollable = false;
            _activeCardWidth = DefaultWidth;
            if (IconRect != null && GodotObject.IsInstanceValid(IconRect))
                IconRect.Texture = null;
        }
        base._ExitTree();
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;

        if (
            _anchorControl != null
            && (
                !GodotObject.IsInstanceValid(_anchorControl)
                || _anchorControl.IsQueuedForDeletion()
                || !_anchorControl.IsVisibleInTree()
            )
        )
        {
            HideTooltip();
            return;
        }

        if (_pendingHideSeconds < 0)
            return;

        // Use GUI hit testing so viewport scaling, clipped anchors and child scrollbars
        // share the same hover ownership as the input event that requested the hide.
        Control hovered = GetViewport().GuiGetHoveredControl();
        if (
            hovered != null
            && (
                hovered == this
                || IsAncestorOf(hovered)
                || (_anchorControl != null && (
                    hovered == _anchorControl || _anchorControl.IsAncestorOf(hovered)))
            )
        )
        {
            _pendingHideSeconds = -1;
            return;
        }

        _pendingHideSeconds -= delta;
        if (_pendingHideSeconds <= 0)
            HideTooltip();
    }

    public void RequestHideTooltip()
    {
        if (Visible)
            _pendingHideSeconds = HoverExitGraceSeconds;
    }

    public void ShowTooltip(
        ItemTooltipData data,
        Rect2 anchorGlobalRect,
        Vector2 viewportSize,
        Control anchorControl = null
    )
    {
        EnsureInitialized();
        if (data == null)
        {
            HideTooltip();
            return;
        }

        DisplayedData = data;
        _anchorControl = anchorControl;
        _pendingHideSeconds = -1;
        BodyScroll.ScrollVertical = 0;
        IsBodyScrollable = false;
        Color accent = data.AccentColor;
        _frameBackdrop.AccentColor = accent;
        _frameBackdrop.QueueRedraw();

        bool hasIcon = data.IconTexture != null;
        if (hasIcon)
        {
            IconRect.Texture = data.IconTexture;
            _iconFrameStyle.BorderColor = accent;
            IconFrame.Visible = true;
        }
        else
        {
            IconRect.Texture = null;
            IconFrame.Visible = false;
        }

        float baseCardWidth = ResolveCardWidth(viewportSize);
        _activeCardWidth = baseCardWidth;

        TitleLabel.Text = data.Title ?? "";
        TitleLabel.AddThemeColorOverride("font_color", data.TitleColorOverride ?? InkColor);

        bool hasSubtitle = !string.IsNullOrWhiteSpace(data.Subtitle);
        SubtitleLabel.Text = hasSubtitle ? data.Subtitle : "";
        SubtitleLabel.Visible = hasSubtitle;
        SubtitleLabel.AddThemeColorOverride(
            "font_color",
            data.SubtitleColorOverride ?? accent.Lerp(MutedColor, 0.35f)
        );

        IReadOnlyList<ItemTooltipMetricData> metrics = data.Metrics;
        int metricCount = metrics == null ? 0 : Math.Min(metrics.Count, 3);
        _metricsRow.Visible = metricCount > 0;
        for (int i = 0; i < 3; i++)
        {
            if (i < metricCount)
            {
                ItemTooltipMetricData metric = metrics[i];
                _metricTitleLabels[i].Text = metric.Title ?? "";
                _metricValueLabels[i].Text = metric.Value ?? "";
                _metricValueLabels[i].AddThemeColorOverride("font_color", metric.ValueColor);
                _metricColumns[i].Visible = true;
            }
            else
            {
                _metricTitleLabels[i].Text = "";
                _metricValueLabels[i].Text = "";
                _metricColumns[i].Visible = false;
            }
        }

        bool hasMetaSummary = !string.IsNullOrWhiteSpace(data.MetaSummary);
        MetaSummaryLabel.Text = hasMetaSummary ? data.MetaSummary : "";
        MetaSummaryLabel.Visible = hasMetaSummary;
        _metricsSection.Visible = metricCount > 0 || hasMetaSummary;

        bool hasCallout = !string.IsNullOrWhiteSpace(data.CalloutText);
        if (hasCallout)
        {
            ApplyCalloutTone(data.CalloutTone);
            _calloutLabel.Text = data.CalloutText;
            _calloutPanel.Visible = true;
        }
        else
        {
            _calloutLabel.Text = "";
            _calloutPanel.Visible = false;
        }

        ClearEntriesSection();
        bool hasEntries = data.Entries != null && data.Entries.Count > 0;
        if (hasEntries)
        {
            for (int i = 0; i < data.Entries.Count; i++)
                _entriesSection.AddChild(BuildEntryCard(i, data.Entries[i]));
            _entriesSection.Visible = true;
        }

        bool hasDescriptionText = !string.IsNullOrWhiteSpace(data.Description);
        bool showDescription = !hasEntries || hasDescriptionText;
        string descriptionText = showDescription
            ? (hasDescriptionText ? data.Description : "暂无说明。")
            : "";
        DescriptionLabel.Visible = showDescription;
        if (!showDescription)
            DescriptionLabel.Text = "";

        _bodyRule.Visible = _metricsSection.Visible || _calloutPanel.Visible;
        _entriesDescriptionRule.Visible = hasEntries && showDescription;

        bool hasFooter = !string.IsNullOrWhiteSpace(data.FooterHint);
        _footerHintLabel.Text = hasFooter ? data.FooterHint : "";
        _footerHintLabel.Visible = hasFooter;
        _footerHintLabel.AddThemeColorOverride("font_color", SubtleFooterColor);

        ApplyCardWidthLayout(baseCardWidth, hasIcon, descriptionText);

        float maxCardHeight = ResolveMaxCardHeight(viewportSize);
        if (MeasureNaturalCardHeight() > maxCardHeight)
        {
            float maxAllowedWidth = viewportSize.X > ViewportMargin * 2f
                ? viewportSize.X - ViewportMargin * 2f
                : MaxExpandedWidth;
            float expandedWidth = Mathf.Max(
                baseCardWidth,
                Mathf.Min(MaxExpandedWidth, maxAllowedWidth)
            );
            if (expandedWidth > baseCardWidth + 1f)
            {
                _activeCardWidth = expandedWidth;
                ApplyCardWidthLayout(expandedWidth, hasIcon, descriptionText);
            }
        }

        IsBodyScrollable = MeasureNaturalCardHeight() > maxCardHeight;
        if (IsBodyScrollable)
        {
            _footerHintLabel.Text = hasFooter
                ? $"{data.FooterHint}\n{ScrollFooterHint}"
                : ScrollFooterHint;
            _footerHintLabel.Visible = true;
            _footerHintLabel.AddThemeColorOverride("font_color", GoldColor);
            // Account for both the fixed footer and the scrollbar before measuring wrapped text.
            ApplyCardWidthLayout(_activeCardWidth, hasIcon, descriptionText, true);
        }

        float scrollBaseMinHeight = BodyScroll.GetCombinedMinimumSize().Y;
        float fixedHeight = _contentMargin.GetCombinedMinimumSize().Y - scrollBaseMinHeight;
        float naturalBodyHeight = _scrollContent.GetCombinedMinimumSize().Y;
        BodyScroll.CustomMinimumSize = new Vector2(
            0f,
            Mathf.Min(naturalBodyHeight, Mathf.Max(0f, maxCardHeight - fixedHeight))
        );
        ApplyMeasuredCardSize(viewportSize);
        Visible = true;
        // GUI hit testing follows sibling order, independently of the visual ZIndex.
        Node parent = GetParent();
        if (parent != null)
            parent.MoveChild(this, parent.GetChildCount() - 1);
        SetProcess(true);
        PositionNear(anchorGlobalRect, viewportSize);
    }

    public virtual void HideTooltip()
    {
        EnsureInitialized();
        ClearEntriesSection();
        DisplayedData = null;
        IsBodyScrollable = false;
        _anchorControl = null;
        _pendingHideSeconds = -1;
        BodyScroll.ScrollVertical = 0;
        _activeCardWidth = DefaultWidth;
        if (IconRect != null && GodotObject.IsInstanceValid(IconRect))
            IconRect.Texture = null;
        if (IconFrame != null && GodotObject.IsInstanceValid(IconFrame))
            IconFrame.Visible = false;
        Visible = false;
        SetProcess(false);
    }

    public void PositionNear(Rect2 anchorGlobalRect, Vector2 viewportSize)
    {
        EnsureInitialized();
        Vector2 cardSize = ApplyMeasuredCardSize(viewportSize);

        float x = anchorGlobalRect.End.X + AnchorGap;
        if (x + cardSize.X > viewportSize.X - ViewportMargin)
            x = anchorGlobalRect.Position.X - cardSize.X - AnchorGap;

        float maxX = Mathf.Max(ViewportMargin, viewportSize.X - cardSize.X - ViewportMargin);
        x = Mathf.Clamp(x, ViewportMargin, maxX);

        float y = anchorGlobalRect.Position.Y - 8f;
        float maxY = Mathf.Max(ViewportMargin, viewportSize.Y - cardSize.Y - ViewportMargin);
        y = Mathf.Clamp(y, ViewportMargin, maxY);

        Vector2 targetPosition = new(Mathf.Round(x), Mathf.Round(y));
        if (IsInsideTree())
            GlobalPosition = targetPosition;
        else
            Position = targetPosition;
    }

    private Vector2 ApplyMeasuredCardSize(Vector2 viewportSize)
    {
        Vector2 contentMin = _contentMargin != null
            ? _contentMargin.GetCombinedMinimumSize()
            : GetCombinedMinimumSize();
        float maxCardHeight = ResolveMaxCardHeight(viewportSize);
        float minCardWidth = Mathf.Max(ResolveCardWidth(viewportSize), _activeCardWidth);
        float cardWidth = Mathf.Max(minCardWidth, contentMin.X);
        float cardHeight = Mathf.Min(Mathf.Max(contentMin.Y, MinCardHeight), maxCardHeight);
        Vector2 cardSize = new(cardWidth, cardHeight);
        CustomMinimumSize = cardSize;
        Size = cardSize;
        if (_contentMargin != null)
            _contentMargin.Size = cardSize;
        return cardSize;
    }

    private static float ResolveMaxCardHeight(Vector2 viewportSize) =>
        viewportSize.Y > ViewportMargin * 2f + MinCardHeight
            ? viewportSize.Y - ViewportMargin * 2f
            : float.MaxValue;

    private void ApplyCardWidthLayout(
        float cardWidth,
        bool hasIcon,
        string descriptionText,
        bool reserveScrollbar = false
    )
    {
        float contentWidth = Mathf.Max(80f, cardWidth - HorizontalPadding * 2f);
        BodyScroll.CustomMinimumSize = Vector2.Zero;
        BodyScroll.VerticalScrollMode = reserveScrollbar
            ? ScrollContainer.ScrollMode.ShowAlways
            : ScrollContainer.ScrollMode.ShowNever;
        float bodyWidth = contentWidth;
        if (reserveScrollbar)
            bodyWidth -= BodyScroll.GetVScrollBar().GetCombinedMinimumSize().X
                + BodyScroll.GetThemeConstant("scrollbar_v_separation");
        float headerTextWidth = hasIcon ? contentWidth - 76f : contentWidth;
        ApplyWrappedLabelWidth(TitleLabel, headerTextWidth);
        ApplyWrappedLabelWidth(SubtitleLabel, headerTextWidth);
        ApplyWrappedLabelWidth(MetaSummaryLabel, bodyWidth);
        ApplyWrappedLabelWidth(_calloutLabel, bodyWidth - 24f);
        ApplyWrappedLabelWidth(_footerHintLabel, contentWidth);

        foreach (EntryWrapBinding binding in _entryWrapLabels)
        {
            if (binding.Label == null || !GodotObject.IsInstanceValid(binding.Label))
                continue;
            float horizontalReserve = binding.HorizontalReserve;
            if (binding.LeadingBadge != null && GodotObject.IsInstanceValid(binding.LeadingBadge))
            {
                float badgeWidth = binding.LeadingBadge.GetCombinedMinimumSize().X;
                if (badgeWidth > 0f)
                {
                    horizontalReserve =
                        EntryContentHorizontalReserve + Mathf.Ceil(badgeWidth) + 6f;
                }
            }
            ApplyWrappedLabelWidth(binding.Label, bodyWidth - horizontalReserve);
        }

        if (_entriesSection != null && GodotObject.IsInstanceValid(_entriesSection))
        {
            if (_entriesSection.Visible)
            {
                _entriesSection.CustomMinimumSize = new Vector2(bodyWidth, 0f);
                _entriesSection.Size = new Vector2(bodyWidth, 0f);
            }
            else
            {
                _entriesSection.CustomMinimumSize = Vector2.Zero;
                _entriesSection.Size = Vector2.Zero;
            }
        }

        if (DescriptionLabel.Visible)
        {
            DescriptionLabel.BbcodeEnabled = false;
            DescriptionLabel.FitContent = true;
            DescriptionLabel.ScrollActive = false;
            DescriptionLabel.ClipContents = false;
            DescriptionLabel.CustomMinimumSize = new Vector2(bodyWidth, 0f);
            DescriptionLabel.Size = new Vector2(bodyWidth, 0f);
            DescriptionLabel.Text = descriptionText;
            // RichTextLabel shapes lazily. Refresh its height at this width before the
            // containers measure it, including the second pass after widening the card.
            _ = DescriptionLabel.GetContentHeight();
            DescriptionLabel.UpdateMinimumSize();
        }
        else
        {
            DescriptionLabel.FitContent = true;
            DescriptionLabel.ScrollActive = false;
            DescriptionLabel.ClipContents = false;
            DescriptionLabel.CustomMinimumSize = Vector2.Zero;
            DescriptionLabel.Size = Vector2.Zero;
            DescriptionLabel.Text = "";
        }

        _scrollContent.CustomMinimumSize = new Vector2(bodyWidth, 0f);
        _scrollContent.Size = new Vector2(bodyWidth, 0f);
        _scrollContent.ResetSize();
        _contentMargin.CustomMinimumSize = new Vector2(cardWidth, 0f);
        _contentMargin.Size = new Vector2(cardWidth, 0f);
        _contentMargin.ResetSize();
    }

    private float MeasureNaturalCardHeight() =>
        (_contentMargin.GetCombinedMinimumSize().Y - BodyScroll.GetCombinedMinimumSize().Y)
        + _scrollContent.GetCombinedMinimumSize().Y;

    private void ClearEntriesSection()
    {
        _entryWrapLabels.Clear();
        if (_entriesSection != null && GodotObject.IsInstanceValid(_entriesSection))
        {
            for (int i = _entriesSection.GetChildCount() - 1; i >= 0; i--)
            {
                Node child = _entriesSection.GetChild(i);
                _entriesSection.RemoveChild(child);
                if (GodotObject.IsInstanceValid(child))
                    child.Free();
            }
            _entriesSection.Visible = false;
        }
        if (
            _entriesDescriptionRule != null
            && GodotObject.IsInstanceValid(_entriesDescriptionRule)
        )
        {
            _entriesDescriptionRule.Visible = false;
        }
    }

    private PanelContainer BuildEntryCard(int index, ItemTooltipEntryData entry)
    {
        (Color accent, Color bg, Color badgeTextColor, Color titleTextColor) = ResolveEntryPalette(
            entry.Tone
        );

        var entryCard = new PanelContainer
        {
            Name = $"TooltipEntry_{index}",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var cardStyle = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = new Color(accent.R, accent.G, accent.B, 0.82f),
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
            ContentMarginLeft = 9,
            ContentMarginRight = 9,
            ContentMarginTop = 5,
            ContentMarginBottom = 5,
        };
        entryCard.AddThemeStyleboxOverride("panel", cardStyle);

        var entryContent = new VBoxContainer
        {
            Name = "EntryContent",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        entryContent.AddThemeConstantOverride("separation", 3);
        entryCard.AddChild(entryContent);

        var headerRow = new HBoxContainer
        {
            Name = "EntryHeader",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        headerRow.AddThemeConstantOverride("separation", 6);
        entryContent.AddChild(headerRow);

        bool hasTag = !string.IsNullOrWhiteSpace(entry.CategoryTag);
        PanelContainer badge = null;
        if (hasTag)
        {
            badge = new PanelContainer
            {
                Name = "CategoryBadge",
                SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
                SizeFlagsVertical = SizeFlags.ShrinkBegin,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            var badgeStyle = new StyleBoxFlat
            {
                BgColor = new Color(accent.R, accent.G, accent.B, 0.18f),
                BorderColor = new Color(accent.R, accent.G, accent.B, 0.62f),
                BorderWidthLeft = 1,
                BorderWidthTop = 1,
                BorderWidthRight = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 2,
                CornerRadiusTopRight = 2,
                CornerRadiusBottomRight = 2,
                CornerRadiusBottomLeft = 2,
                ContentMarginLeft = 5,
                ContentMarginRight = 5,
                ContentMarginTop = 1,
                ContentMarginBottom = 1,
            };
            badge.AddThemeStyleboxOverride("panel", badgeStyle);

            Label badgeLabel = CreateLabel("CategoryLabel", 10, badgeTextColor, false);
            badgeLabel.Text = entry.CategoryTag.Trim();
            badge.AddChild(badgeLabel);
            headerRow.AddChild(badge);
        }

        Label titleLabel = CreateLabel("EntryTitle", 13, titleTextColor, true);
        titleLabel.Text = (entry.Title ?? "").Trim();
        titleLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        headerRow.AddChild(titleLabel);
        _entryWrapLabels.Add(
            new EntryWrapBinding(
                titleLabel,
                hasTag ? EntryTitleWithTagReserve : EntryContentHorizontalReserve,
                badge
            )
        );

        if (!string.IsNullOrWhiteSpace(entry.Body))
        {
            Label bodyLabel = CreateLabel("EntryBody", 12, EntryBodyTextColor, true);
            bodyLabel.Text = entry.Body.Trim();
            bodyLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            entryContent.AddChild(bodyLabel);
            _entryWrapLabels.Add(
                new EntryWrapBinding(bodyLabel, EntryContentHorizontalReserve)
            );
        }

        IgnoreMouseRecursive(entryCard);
        return entryCard;
    }

    private static (
        Color Accent,
        Color Bg,
        Color BadgeText,
        Color TitleText
    ) ResolveEntryPalette(ItemTooltipEntryTone tone) =>
        tone switch
        {
            ItemTooltipEntryTone.FixedTrait => (
                FixedTraitEntryAccentColor,
                FixedTraitEntryBgColor,
                FixedTraitEntryBadgeTextColor,
                FixedTraitEntryTitleTextColor
            ),
            ItemTooltipEntryTone.RandomAffix => (
                RandomAffixEntryAccentColor,
                RandomAffixEntryBgColor,
                RandomAffixEntryBadgeTextColor,
                RandomAffixEntryTitleTextColor
            ),
            ItemTooltipEntryTone.EffectNote => (
                EffectNoteEntryAccentColor,
                EffectNoteEntryBgColor,
                EffectNoteEntryBadgeTextColor,
                EffectNoteEntryTitleTextColor
            ),
            ItemTooltipEntryTone.GearSet => (
                GearSetEntryAccentColor,
                GearSetEntryBgColor,
                GearSetEntryBadgeTextColor,
                GearSetEntryTitleTextColor
            ),
            ItemTooltipEntryTone.GearSetThreshold => (
                GearSetThresholdEntryAccentColor,
                GearSetThresholdEntryBgColor,
                GearSetThresholdEntryBadgeTextColor,
                GearSetThresholdEntryTitleTextColor
            ),
            _ => (
                StatEntryAccentColor,
                StatEntryBgColor,
                StatEntryBadgeTextColor,
                StatEntryTitleTextColor
            ),
        };

    private void ApplyCalloutTone(ItemTooltipCalloutTone tone)
    {
        (Color bg, Color border, Color ink) = tone switch
        {
            ItemTooltipCalloutTone.SkillBook => (
                SkillCalloutBgColor,
                SkillCalloutBorderColor,
                SkillCalloutTextColor
            ),
            ItemTooltipCalloutTone.Gold => (
                GoldCalloutBgColor,
                GoldCalloutBorderColor,
                GoldCalloutTextColor
            ),
            ItemTooltipCalloutTone.Danger => (
                DangerCalloutBgColor,
                DangerCalloutBorderColor,
                DangerCalloutTextColor
            ),
            _ => (NeutralCalloutBgColor, NeutralCalloutBorderColor, InkColor),
        };
        _calloutStyle.BgColor = bg;
        _calloutStyle.BorderColor = border;
        _calloutLabel.AddThemeColorOverride("font_color", ink);
    }

    private void EnsureInitialized()
    {
        if (_initialized)
            return;
        _initialized = true;

        Name = string.IsNullOrEmpty(Name) ? GetType().Name : Name;
        MouseFilter = MouseFilterEnum.Stop;
        MouseForcePassScrollEvents = false;
        Visible = false;
        SetProcess(false);
        MouseEntered += () => _pendingHideSeconds = -1;
        MouseExited += RequestHideTooltip;
        ZIndex = 60;
        CustomMinimumSize = new Vector2(DefaultWidth, 0f);
        Size = new Vector2(DefaultWidth, 0f);
        if (Theme == null && ResourceLoader.Exists("res://scenes/ui/styles/chronicle_theme.tres"))
            Theme = GD.Load<Theme>("res://scenes/ui/styles/chronicle_theme.tres");

        _frameBackdrop = new ItemTooltipFrame
        {
            Name = "TooltipFrameBackdrop",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_frameBackdrop);
        _frameBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _contentMargin = new MarginContainer
        {
            Name = "ContentMargin",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _contentMargin.AddThemeConstantOverride("margin_left", (int)HorizontalPadding);
        _contentMargin.AddThemeConstantOverride("margin_right", (int)HorizontalPadding);
        _contentMargin.AddThemeConstantOverride("margin_top", (int)VerticalPadding);
        _contentMargin.AddThemeConstantOverride("margin_bottom", (int)VerticalPadding);
        AddChild(_contentMargin);
        _contentMargin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var body = new VBoxContainer
        {
            Name = "Body",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        body.AddThemeConstantOverride("separation", 10);
        _contentMargin.AddChild(body);

        // 1. Header: 64x64 IconFrame + Title/Subtitle
        var header = new HBoxContainer { Name = "Header" };
        header.AddThemeConstantOverride("separation", 12);
        body.AddChild(header);

        var iconFrame = new PanelContainer
        {
            Name = "IconFrame",
            CustomMinimumSize = new Vector2(64f, 64f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            Visible = false,
        };
        _iconFrameStyle = new StyleBoxFlat
        {
            BgColor = IconRecessColor,
            BorderColor = GoldColor,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
            ContentMarginLeft = 2,
            ContentMarginRight = 2,
            ContentMarginTop = 2,
            ContentMarginBottom = 2,
        };
        iconFrame.AddThemeStyleboxOverride("panel", _iconFrameStyle);
        IconFrame = iconFrame;
        header.AddChild(iconFrame);

        IconRect = new TextureRect
        {
            Name = "IconRect",
            CustomMinimumSize = new Vector2(60f, 60f),
            TextureFilter = TextureFilterEnum.LinearWithMipmaps,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        iconFrame.AddChild(IconRect);

        var titleColumn = new VBoxContainer
        {
            Name = "TitleColumn",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        titleColumn.AddThemeConstantOverride("separation", 4);
        header.AddChild(titleColumn);

        TitleLabel = CreateLabel("TitleLabel", 20, InkColor, true);
        SubtitleLabel = CreateLabel("SubtitleLabel", 13, MutedColor, true);
        ApplyWrappedLabelWidth(TitleLabel, ContentWidth - 76f);
        ApplyWrappedLabelWidth(SubtitleLabel, ContentWidth - 76f);
        titleColumn.AddChild(TitleLabel);
        titleColumn.AddChild(SubtitleLabel);

        // 2. Gold Hairline Rule
        body.AddChild(CreateRule());

        BodyScroll = new ScrollContainer
        {
            Name = "BodyScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop,
            MouseForcePassScrollEvents = false,
        };
        body.AddChild(BodyScroll);
        BodyScroll.MouseEntered += () => _pendingHideSeconds = -1;
        BodyScroll.MouseExited += RequestHideTooltip;
        VScrollBar bodyVScrollBar = BodyScroll.GetVScrollBar();
        if (bodyVScrollBar != null)
        {
            bodyVScrollBar.MouseEntered += () => _pendingHideSeconds = -1;
            bodyVScrollBar.MouseExited += RequestHideTooltip;
        }
        _scrollContent = new VBoxContainer
        {
            Name = "ScrollContent",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _scrollContent.AddThemeConstantOverride("separation", 10);
        BodyScroll.AddChild(_scrollContent);

        // 3. Compact 3-Column Stats Strip + MetaSummaryLabel
        _metricsSection = new VBoxContainer { Name = "MetricsSection" };
        _metricsSection.AddThemeConstantOverride("separation", 6);
        _scrollContent.AddChild(_metricsSection);

        _metricsRow = new HBoxContainer { Name = "MetricsRow" };
        _metricsRow.AddThemeConstantOverride("separation", 12);
        _metricsSection.AddChild(_metricsRow);

        _metricColumns = new VBoxContainer[3];
        _metricTitleLabels = new Label[3];
        _metricValueLabels = new Label[3];
        for (int i = 0; i < 3; i++)
        {
            var col = new VBoxContainer
            {
                Name = $"MetricColumn{i}",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            col.AddThemeConstantOverride("separation", 2);
            Label metricTitle = CreateLabel($"MetricTitle{i}", 11, MutedColor, false);
            Label metricValue = CreateLabel($"MetricValue{i}", 14, InkColor, false);
            _metricColumns[i] = col;
            _metricTitleLabels[i] = metricTitle;
            _metricValueLabels[i] = metricValue;
            col.AddChild(metricTitle);
            col.AddChild(metricValue);
            _metricsRow.AddChild(col);
        }

        MetaSummaryLabel = CreateLabel("MetaSummaryLabel", 12, MutedColor, true);
        ApplyWrappedLabelWidth(MetaSummaryLabel, ContentWidth);
        _metricsSection.AddChild(MetaSummaryLabel);

        // 4. Contextual Callout Box (skill book / unique / warning / origin)
        _calloutPanel = new PanelContainer
        {
            Name = "CalloutPanel",
            Visible = false,
        };
        _calloutStyle = new StyleBoxFlat
        {
            BgColor = NeutralCalloutBgColor,
            BorderColor = NeutralCalloutBorderColor,
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 7,
            ContentMarginBottom = 7,
        };
        _calloutPanel.AddThemeStyleboxOverride("panel", _calloutStyle);
        _calloutLabel = CreateLabel("CalloutLabel", 13, InkColor, true);
        ApplyWrappedLabelWidth(_calloutLabel, ContentWidth - 24f);
        _calloutPanel.AddChild(_calloutLabel);
        _scrollContent.AddChild(_calloutPanel);

        // 5. Gold Hairline Rule
        _bodyRule = CreateRule();
        _scrollContent.AddChild(_bodyRule);

        // 5b. Structured Per-Trait / Per-Affix Entry Cards
        _entriesSection = new VBoxContainer
        {
            Name = "EntriesSection",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _entriesSection.AddThemeConstantOverride("separation", 6);
        _scrollContent.AddChild(_entriesSection);

        _entriesDescriptionRule = CreateRule();
        _entriesDescriptionRule.Visible = false;
        _scrollContent.AddChild(_entriesDescriptionRule);

        // 6. Description Body (strictly plain text: BbcodeEnabled = false)
        DescriptionLabel = new RichTextLabel
        {
            Name = "DescriptionLabel",
            BbcodeEnabled = false,
            FitContent = true,
            ScrollActive = false,
            SelectionEnabled = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        DescriptionLabel.AddThemeFontSizeOverride("normal_font_size", 14);
        DescriptionLabel.AddThemeColorOverride("default_color", InkColor);
        DescriptionLabel.AddThemeConstantOverride("line_separation", 4);
        VScrollBar descriptionScroll = DescriptionLabel.GetVScrollBar();
        if (descriptionScroll != null)
            descriptionScroll.MouseFilter = MouseFilterEnum.Ignore;
        _scrollContent.AddChild(DescriptionLabel);

        // 7. Footer Hint
        _footerHintLabel = CreateLabel("FooterHintLabel", 12, SubtleFooterColor, true);
        ApplyWrappedLabelWidth(_footerHintLabel, ContentWidth);
        body.AddChild(_footerHintLabel);

        IgnoreMouseRecursive(header);
        IgnoreMouseRecursive(_scrollContent);
    }

    private static void ApplyWrappedLabelWidth(Label label, float width)
    {
        if (label == null)
            return;
        float clampedWidth = Mathf.Max(40f, width);
        label.CustomMinimumSize = new Vector2(clampedWidth, 0f);
        label.Size = new Vector2(clampedWidth, 0f);
        label.UpdateMinimumSize();
    }

    private static Label CreateLabel(string name, int fontSize, Color color, bool wrap)
    {
        var label = new Label
        {
            Name = name,
            MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static ColorRect CreateRule() =>
        new()
        {
            CustomMinimumSize = new Vector2(0f, 1f),
            Color = RuleColor,
            MouseFilter = MouseFilterEnum.Ignore,
        };

    private static void IgnoreMouseRecursive(Control node)
    {
        node.MouseFilter = MouseFilterEnum.Ignore;
        foreach (Node child in node.GetChildren())
        {
            if (child is Control control)
                IgnoreMouseRecursive(control);
        }
    }
}

public partial class ItemTooltipFrame : Control
{
    private static readonly Color ObsidianFill = new(0.051f, 0.078f, 0.102f, 0.97f); // #0d141a @ 97%
    private static readonly Color OuterShadow = new(0.015f, 0.024f, 0.035f, 0.92f);
    private static readonly Color AntiqueGold = new("a68b58");
    private static readonly Color GoldShine = new("e0c58b");
    private static readonly Color InnerSlate = new("3c4844");

    public Color AccentColor { get; set; } = AntiqueGold;

    public override void _Ready()
    {
        Resized += QueueRedraw;
    }

    public override void _ExitTree()
    {
        Resized -= QueueRedraw;
        base._ExitTree();
    }

    public override void _Draw()
    {
        if (Size.X < 28f || Size.Y < 28f)
            return;

        Vector2[] outerBevel = BuildBevel(2f, 9f);
        DrawColoredPolygon(outerBevel, ObsidianFill);

        // Rarity-tinted header gradient band across the upper header area.
        float headerHeight = Mathf.Min(86f, Size.Y - 16f);
        if (headerHeight > 8f)
        {
            float bandWidth = Size.X - 16f;
            DrawRect(
                new Rect2(8f, 8f, bandWidth, headerHeight * 0.55f),
                new Color(AccentColor.R, AccentColor.G, AccentColor.B, 0.18f)
            );
            DrawRect(
                new Rect2(8f, 8f + headerHeight * 0.55f, bandWidth, headerHeight * 0.45f),
                new Color(AccentColor.R, AccentColor.G, AccentColor.B, 0.06f)
            );
        }

        Color borderGold = AntiqueGold.Lerp(AccentColor, 0.25f);
        DrawPolyline(outerBevel, OuterShadow, 4.5f, true);
        DrawPolyline(outerBevel, borderGold, 1.8f, true);
        DrawPolyline(BuildBevel(6f, 6f), InnerSlate, 1.0f, true);

        // Subtle corner filigree accents.
        Vector2[] corners =
        {
            new(7f, 7f),
            new(Size.X - 7f, 7f),
            new(7f, Size.Y - 7f),
            new(Size.X - 7f, Size.Y - 7f),
        };
        foreach (Vector2 corner in corners)
        {
            float dx = corner.X < Size.X * 0.5f ? 1f : -1f;
            float dy = corner.Y < Size.Y * 0.5f ? 1f : -1f;
            Vector2 P(float x, float y) => corner + new Vector2(dx * x, dy * y);
            DrawPolyline(
                new[] { P(0f, 18f), P(0f, 5f), P(5f, 0f), P(18f, 0f) },
                GoldShine,
                1.5f,
                true
            );
        }
    }

    private Vector2[] BuildBevel(float inset, float cut) =>
        new[]
        {
            new Vector2(inset + cut, inset),
            new Vector2(Size.X - inset - cut, inset),
            new Vector2(Size.X - inset, inset + cut),
            new Vector2(Size.X - inset, Size.Y - inset - cut),
            new Vector2(Size.X - inset - cut, Size.Y - inset),
            new Vector2(inset + cut, Size.Y - inset),
            new Vector2(inset, Size.Y - inset - cut),
            new Vector2(inset, inset + cut),
            new Vector2(inset + cut, inset),
        };
}
