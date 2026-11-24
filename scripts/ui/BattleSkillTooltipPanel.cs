using Godot;

public partial class BattleSkillTooltipPanel : Control
{
    private const float MinTooltipWidth = 340.0f;
    private const float MaxTooltipWidth = 440.0f;
    private const float PreferredWidthRatio = 0.28f;
    private const float MinTooltipHeight = 220.0f;
    private const float MaxTooltipHeight = 520.0f;
    private const int PaddingLeft = 22;
    private const int PaddingRight = 22;
    private const int PaddingTop = 24;
    private const int PaddingBottom = 20;
    private const int BodySeparation = 10;
    private static readonly Color Ink = new("ece6d6");
    private static readonly Color Muted = new("a6afa9");
    private static readonly Color Gold = new("c9ad75");

    private MarginContainer _padding;
    private VBoxContainer _body;
    private ScrollContainer _scroll;
    private Label _effectLabel;
    private Label _scrollHint;

    internal static Vector2 ResolveFrameSize(Vector2 viewportSize)
    {
        float safeWidth = Mathf.Max(viewportSize.X - 32.0f, 240.0f);
        float safeHeight = Mathf.Max(viewportSize.Y - 40.0f, MinTooltipHeight);
        float width = Mathf.Min(
            Mathf.Clamp(
                Mathf.Round(viewportSize.X * PreferredWidthRatio),
                MinTooltipWidth,
                MaxTooltipWidth
            ),
            safeWidth
        );
        float height = Mathf.Min(MaxTooltipHeight, safeHeight);
        return new Vector2(Mathf.Round(width), Mathf.Round(height));
    }

    internal static Vector2 ResolveAdaptiveSize(Vector2 viewportSize, Control panel) =>
        panel is BattleSkillTooltipPanel tooltipPanel
            ? tooltipPanel.FitHeightToContent(viewportSize)
            : ResolveFrameSize(viewportSize);

    internal Vector2 FitHeightToContent(Vector2 viewportSize)
    {
        Vector2 maxSize = ResolveFrameSize(viewportSize);
        float width = maxSize.X;
        float maxHeight = maxSize.Y;
        float minHeight = Mathf.Min(MinTooltipHeight, maxHeight);

        if (_body == null || _padding == null || _scroll == null || _effectLabel == null)
        {
            CustomMinimumSize = maxSize;
            Size = maxSize;
            return maxSize;
        }

        int marginH = PaddingLeft + PaddingRight;
        int marginV = PaddingTop + PaddingBottom;
        // Reserve a small allowance for the vertical scrollbar so line wrapping matches layout.
        float innerWidth = Mathf.Max(width - marginH - 10.0f, 160.0f);

        float nonScrollHeight = 0.0f;
        int visibleChildren = 0;
        foreach (Node child in _body.GetChildren())
        {
            if (child is not Control control || !control.Visible)
                continue;
            visibleChildren++;
            if (control == _scroll)
                continue;
            nonScrollHeight += MeasureControlHeight(control, innerWidth);
        }
        if (visibleChildren > 1)
            nonScrollHeight += (visibleChildren - 1) * BodySeparation;

        float effectHeight = MeasureWrappedLabelHeight(_effectLabel, innerWidth);
        float desiredHeight = marginV + nonScrollHeight + effectHeight + 10.0f;
        float finalHeight = Mathf.Clamp(Mathf.Ceil(desiredHeight), minHeight, maxHeight);
        Vector2 adaptiveSize = new(width, finalHeight);
        CustomMinimumSize = adaptiveSize;
        Size = adaptiveSize;
        if (_scrollHint != null)
            _scrollHint.Visible = desiredHeight > maxHeight + 1.0f;
        return adaptiveSize;
    }

    internal static BattleSkillTooltipPanel Create(BattleHudSkillSlotSnapshot slot, Texture2D icon, Vector2 size,
        System.Action discardTemporarySkill = null)
    {
        var root = new BattleSkillTooltipPanel
        {
            Name = "BattleSkillTooltip", Size = size, CustomMinimumSize = size,
            MouseFilter = MouseFilterEnum.Stop,
            Theme = GD.Load<Theme>("res://scenes/ui/styles/chronicle_theme.tres"),
        };
        var frame = new BattleSkillTooltipFrame { Name = "MetalFrame", MouseFilter = MouseFilterEnum.Ignore };
        root.AddChild(frame);
        frame.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var padding = new MarginContainer { MouseFilter = MouseFilterEnum.Pass };
        root._padding = padding;
        root.AddChild(padding);
        padding.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        padding.AddThemeConstantOverride("margin_left", PaddingLeft);
        padding.AddThemeConstantOverride("margin_right", PaddingRight);
        padding.AddThemeConstantOverride("margin_top", PaddingTop);
        padding.AddThemeConstantOverride("margin_bottom", PaddingBottom);
        var body = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        root._body = body;
        body.AddThemeConstantOverride("separation", BodySeparation);
        padding.AddChild(body);
        body.AddChild(BuildHeader(slot, icon));
        body.AddChild(Rule());

        BattleHudSkillTooltipSnapshot data = slot.Tooltip;
        var metrics = new HBoxContainer();
        metrics.AddThemeConstantOverride("separation", 14);
        metrics.AddChild(Metric(data?.UsesTargetSlotCosts == true ? "单目标消耗" : "消耗",
            data != null ? FormatCosts(data.Costs) : "—", 2));
        metrics.AddChild(Metric("射程", data != null ? $"{data.Range} 格" : "—"));
        metrics.AddChild(Metric("冷却", data?.Costs.CooldownTu > 0 ? $"{data.Costs.CooldownTu} TU" : "无"));
        body.AddChild(metrics);
        body.AddChild(Rule());
        string effectBody = ResolveEffectBody(data, out string effectHeadingTitle);
        var effectHeading = new HBoxContainer();
        var effectTitle = MakeLabel(effectHeadingTitle, 14, Gold);
        effectTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        effectHeading.AddChild(effectTitle);
        var scrollHint = MakeLabel("滚轮查看", 12, Muted);
        scrollHint.Visible = false;
        root._scrollHint = scrollHint;
        effectHeading.AddChild(scrollHint);
        body.AddChild(effectHeading);
        var scroll = new ScrollContainer
        {
            Name = "LevelEffectScroll", SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            MouseFilter = MouseFilterEnum.Stop,
        };
        root._scroll = scroll;
        var effect = MakeLabel(effectBody, 18, Ink, true);
        effect.Name = "LevelEffectText";
        effect.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        effect.AddThemeConstantOverride("line_spacing", 5);
        root._effectLabel = effect;
        scroll.AddChild(effect);
        body.AddChild(scroll);
        VScrollBar scrollbar = scroll.GetVScrollBar();
        scrollbar.AddThemeStyleboxOverride("scroll", new StyleBoxFlat { BgColor = new Color("1d272c"), ContentMarginLeft = 3, ContentMarginRight = 3 });
        scrollbar.AddThemeStyleboxOverride("grabber", new StyleBoxFlat { BgColor = new Color("8b7954"), ContentMarginLeft = 3, ContentMarginRight = 3 });
        scrollbar.AddThemeStyleboxOverride("grabber_highlight", new StyleBoxFlat { BgColor = Gold });
        scrollbar.Changed += () => scrollHint.Visible = scrollbar.MaxValue > scrollbar.Page + 1;
        body.AddChild(Rule());
        body.AddChild(data?.TemporarySkill != null
            ? MakeLabel("临时授权 · 固定等级 · 不获得熟练度", 13, Muted, true)
            : BuildMastery(data?.Mastery, slot.SkillLevel));
        var footer = new VBoxContainer();
        footer.AddThemeConstantOverride("separation", 3);
        string availability = slot.IsDisabled ? "暂不可用" : "可施放";
        if (slot.Cooldown > 0) availability += $"  ·  剩余冷却 {slot.Cooldown} TU";
        if (data != null) availability += $"  ·  {ResolveCastTimingLabel(data)}";
        footer.AddChild(MakeLabel(availability, 13, slot.IsDisabled ? BattleUiTheme.FATE_WARNING() : new Color("91bda7"), true));
        if (data?.Usage != null)
        {
            var usage = data.Usage;
            string period = usage.Period switch
            {
                EquipmentAbilityUsagePeriodKind.PerBattle => "每战",
                EquipmentAbilityUsagePeriodKind.PerWorldDay => "每日",
                EquipmentAbilityUsagePeriodKind.PerWorldMonth => "每月",
                _ => "当前周期",
            };
            string remaining = usage.Remaining < 0 ? "不可查询" : $"{usage.Remaining}/{usage.Maximum}";
            footer.AddChild(MakeLabel($"{period}剩余 {remaining}{(usage.IsShared ? "（同组共享）" : "")}", 13, Muted, true));
        }
        Button discardButton = null;
        if (data?.TemporarySkill != null)
        {
            BattleHudTemporarySkillSnapshot temporary = data.TemporarySkill;
            footer.AddChild(MakeLabel($"{temporary.OriginLabel} · 剩余 {temporary.RemainingUses} 次 · 截止 {temporary.ExpiresAtTu} TU", 13, Muted, true));
            if (temporary.CanDiscard && discardTemporarySkill != null)
            {
                discardButton = new Button { Name = "DiscardTemporarySkill", Text = "丢弃授权（免费，额度不退）",
                    FocusMode = FocusModeEnum.All, MouseFilter = MouseFilterEnum.Stop };
                discardButton.Pressed += discardTemporarySkill;
                footer.AddChild(discardButton);
            }
        }
        if (!string.IsNullOrEmpty(slot.DisabledReason))
            footer.AddChild(MakeLabel(slot.DisabledReason, 13, BattleUiTheme.FATE_WARNING(), true));
        body.AddChild(footer);
        IgnoreLayoutMouse(body);
        if (discardButton != null) discardButton.MouseFilter = MouseFilterEnum.Stop;
        scroll.MouseFilter = MouseFilterEnum.Stop;
        scrollbar.MouseFilter = MouseFilterEnum.Stop;
        return root;
    }

    private static HBoxContainer BuildHeader(BattleHudSkillSlotSnapshot slot, Texture2D icon)
    {
        var header = new HBoxContainer { CustomMinimumSize = new Vector2(0, 60) };
        header.AddThemeConstantOverride("separation", 14);
        var iconFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(56, 56), SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        iconFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("17252d"), BorderColor = Gold,
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 8, CornerRadiusBottomRight = 8,
            ContentMarginLeft = 5, ContentMarginRight = 5, ContentMarginTop = 5, ContentMarginBottom = 5,
            ShadowColor = new Color(0, 0, 0, 0.5f), ShadowSize = 4,
        });
        header.AddChild(iconFrame);
        if (icon != null)
            iconFrame.AddChild(new TextureRect { Texture = icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
        else
        {
            var glyph = MakeLabel(slot.ShortName, 22, Gold);
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            iconFrame.AddChild(glyph);
        }
        var heading = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        heading.AddThemeConstantOverride("separation", 4);
        header.AddChild(heading);
        heading.AddChild(MakeLabel(slot.DisplayName, 22, Ink, true));
        string source = slot.Tooltip?.TemporarySkill?.OriginLabel ?? (slot.IsBattleOnly ? "战斗授予" : "");
        heading.AddChild(MakeLabel($"主动技能  /  等级 {slot.SkillLevel}" + (string.IsNullOrEmpty(source) ? "" : $"  /  {source}"), 13, Muted, true));
        return header;
    }

    private static VBoxContainer BuildMastery(BattleHudSkillMasterySnapshot mastery, int displayedLevel)
    {
        var section = new VBoxContainer();
        section.AddThemeConstantOverride("separation", 6);
        var row = new HBoxContainer();
        var title = MakeLabel(mastery != null && mastery.LearnedLevel != displayedLevel
            ? $"熟练度 · 已学等级 {mastery.LearnedLevel}" : "熟练度", 13, Muted);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(title);
        string value = mastery == null ? "暂无成长进度"
            : mastery.IsAtMaxLevel ? $"已达当前上限 · 等级 {mastery.MaxLevel}"
            : mastery.Required > 0 ? $"{mastery.Current} / {mastery.Required}"
            : $"{mastery.Current} · 暂无升级进度";
        row.AddChild(MakeLabel(value, 13, Gold));
        section.AddChild(row);
        if (mastery != null && !mastery.IsAtMaxLevel && mastery.Required > 0)
        {
            var bar = new ProgressBar { Name = "MasteryProgress", CustomMinimumSize = new Vector2(0, 6),
                MaxValue = mastery.Required, Value = mastery.Current, ShowPercentage = false };
            bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color("263034") });
            bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Gold });
            section.AddChild(bar);
        }
        return section;
    }

    private static VBoxContainer Metric(string title, string value, float ratio = 1)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = ratio };
        column.AddThemeConstantOverride("separation", 4);
        column.AddChild(MakeLabel(title, 12, Muted));
        column.AddChild(MakeLabel(value, 18, Ink, true));
        return column;
    }

    private static float MeasureControlHeight(Control control, float availableWidth)
    {
        if (control == null || !control.Visible)
            return 0.0f;

        if (control is Label label)
            return Mathf.Max(MeasureWrappedLabelHeight(label, availableWidth), control.CustomMinimumSize.Y);

        if (control is VBoxContainer vbox)
        {
            int separation = vbox.GetThemeConstant("separation");
            float sum = 0.0f;
            int visibleCount = 0;
            foreach (Node child in vbox.GetChildren())
            {
                if (child is not Control childControl || !childControl.Visible)
                    continue;
                sum += MeasureControlHeight(childControl, availableWidth);
                visibleCount++;
            }
            if (visibleCount > 1)
                sum += (visibleCount - 1) * separation;
            return Mathf.Max(sum, vbox.CustomMinimumSize.Y);
        }

        if (control is HBoxContainer hbox)
        {
            int separation = hbox.GetThemeConstant("separation");
            var visibleChildren = new System.Collections.Generic.List<Control>();
            float fixedWidth = 0.0f;
            float totalStretch = 0.0f;
            foreach (Node child in hbox.GetChildren())
            {
                if (child is not Control childControl || !childControl.Visible)
                    continue;
                visibleChildren.Add(childControl);
                if (childControl.SizeFlagsHorizontal.HasFlag(SizeFlags.Expand))
                    totalStretch += Mathf.Max(childControl.SizeFlagsStretchRatio, 0.01f);
                else
                    fixedWidth += Mathf.Max(childControl.GetCombinedMinimumSize().X, childControl.CustomMinimumSize.X);
            }
            float totalGap = visibleChildren.Count > 1 ? (visibleChildren.Count - 1) * separation : 0.0f;
            float flexWidth = Mathf.Max(availableWidth - fixedWidth - totalGap, 64.0f);
            float maxHeight = hbox.CustomMinimumSize.Y;
            foreach (Control childControl in visibleChildren)
            {
                float childWidth = childControl.SizeFlagsHorizontal.HasFlag(SizeFlags.Expand) && totalStretch > 0.0f
                    ? flexWidth * (Mathf.Max(childControl.SizeFlagsStretchRatio, 0.01f) / totalStretch)
                    : Mathf.Max(childControl.GetCombinedMinimumSize().X, childControl.CustomMinimumSize.X);
                maxHeight = Mathf.Max(maxHeight, MeasureControlHeight(childControl, childWidth));
            }
            return maxHeight;
        }

        return Mathf.Max(control.GetCombinedMinimumSize().Y, control.CustomMinimumSize.Y);
    }

    private static float MeasureWrappedLabelHeight(Label label, float maxWidth)
    {
        if (label == null || !label.Visible)
            return 0.0f;
        string text = label.Text ?? "";
        int fontSize = label.GetThemeFontSize("font_size");
        if (fontSize <= 0)
            fontSize = 16;
        Font font = label.GetThemeFont("font") ?? ThemeDB.FallbackFont;
        float singleLineHeight = font != null ? font.GetHeight(fontSize) : fontSize * 1.35f;
        if (string.IsNullOrEmpty(text))
            return Mathf.Ceil(singleLineHeight);

        float effectiveWidth = label.AutowrapMode == TextServer.AutowrapMode.Off
            ? -1.0f
            : Mathf.Max(maxWidth, 64.0f);
        if (font == null)
        {
            int approxCharsPerLine = Mathf.Max(Mathf.FloorToInt(maxWidth / Mathf.Max(fontSize * 0.9f, 8.0f)), 1);
            int approxLines = Mathf.Max(1, Mathf.CeilToInt((float)text.Length / approxCharsPerLine));
            return Mathf.Ceil(approxLines * (singleLineHeight + Mathf.Max(label.GetThemeConstant("line_spacing"), 0)));
        }

        Vector2 measured = font.GetMultilineStringSize(
            text,
            HorizontalAlignment.Left,
            effectiveWidth,
            fontSize
        );
        float baseHeight = Mathf.Max(measured.Y, singleLineHeight);
        int lineSpacing = label.GetThemeConstant("line_spacing");
        if (lineSpacing > 0 && singleLineHeight > 0.5f)
        {
            int estimatedLines = Mathf.Max(1, Mathf.RoundToInt(baseHeight / singleLineHeight));
            baseHeight += (estimatedLines - 1) * lineSpacing;
        }
        return Mathf.Ceil(baseHeight);
    }

    private static string ResolveEffectBody(
        BattleHudSkillTooltipSnapshot data,
        out string headingTitle
    )
    {
        if (!string.IsNullOrWhiteSpace(data?.LevelEffect))
        {
            headingTitle = "当前等级效果";
            return data.LevelEffect;
        }
        string fallbackDesc = data?.FallbackDescription?.Trim() ?? "";
        string structured = data?.StructuredEffectSummary?.Trim() ?? "";
        if (!string.IsNullOrEmpty(fallbackDesc) && !string.IsNullOrEmpty(structured))
        {
            headingTitle = "技能效果";
            return $"{fallbackDesc}\n\n{structured}";
        }
        if (!string.IsNullOrEmpty(fallbackDesc))
        {
            headingTitle = "技能说明";
            return fallbackDesc;
        }
        if (!string.IsNullOrEmpty(structured))
        {
            headingTitle = "效果摘要";
            return structured;
        }
        headingTitle = "当前等级效果";
        return "暂无等级说明。";
    }

    private static string ResolveCastTimingLabel(BattleHudSkillTooltipSnapshot data)
    {
        if (!string.IsNullOrWhiteSpace(data?.CastTimingLabel))
            return data.CastTimingLabel.Trim();
        return data?.CastingTimeTu > 0 ? $"读条 {data.CastingTimeTu} TU" : "即时施放";
    }

    private static string FormatCosts(CombatSkillResourceCosts costs) =>
        BattleHudFormatting.FormatSkillTooltipCosts(costs);

    private static Label MakeLabel(string text, int fontSize, Color color, bool wrap = false)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static ColorRect Rule() => new() { CustomMinimumSize = new Vector2(0, 1),
        Color = new Color(0.65f, 0.55f, 0.35f, 0.3f), MouseFilter = MouseFilterEnum.Ignore };

    private static void IgnoreLayoutMouse(Control node)
    {
        node.MouseFilter = MouseFilterEnum.Ignore;
        foreach (Node child in node.GetChildren())
            if (child is Control control) IgnoreLayoutMouse(control);
    }
}

public partial class BattleSkillTooltipFrame : Control
{
    public override void _Ready() => Resized += QueueRedraw;

    public override void _Draw()
    {
        var gold = new Color("a68b58");
        var shine = new Color("e0c58b");
        Vector2[] outline = Bevel(3, 13);
        DrawColoredPolygon(outline, new Color("0e171d"));
        DrawPolyline(outline, new Color("05090c"), 6, true);
        DrawPolyline(outline, gold, 2, true);
        DrawPolyline(Bevel(8, 10), new Color("455047"), 1, true);
        DrawPolyline(Bevel(11, 8), new Color(0.65f, 0.55f, 0.35f, 0.2f), 1, true);
        DrawRect(
            new Rect2(17, 18, Mathf.Max(Size.X - 34, 0), Mathf.Min(82f, Mathf.Max(Size.Y - 36f, 0f))),
            new Color(0.13f, 0.19f, 0.22f, 0.38f)
        );
        foreach (Vector2 corner in new[] { new Vector2(9, 9), new Vector2(Size.X - 9, 9),
            new Vector2(9, Size.Y - 9), Size - new Vector2(9, 9) })
        {
            float dx = corner.X < Size.X / 2 ? 1 : -1;
            float dy = corner.Y < Size.Y / 2 ? 1 : -1;
            Vector2 P(float x, float y) => corner + new Vector2(dx * x, dy * y);
            DrawPolyline(new[] { P(0, 38), P(0, 10), P(10, 0), P(38, 0) }, shine, 2, true);
            DrawPolyline(new[] { P(5, 27), P(5, 13), P(13, 5), P(27, 5) }, gold, 1, true);
            DrawColoredPolygon(new[] { P(8, 17), P(17, 8), P(13, 17), P(8, 22) }, gold);
        }
        float lineHalf = Mathf.Min(90f, Mathf.Max(Size.X * 0.25f, 24f));
        foreach (float y in new[] { 9f, Size.Y - 9 })
        {
            float x = Size.X / 2;
            DrawLine(new Vector2(x - lineHalf, y), new Vector2(x - 12, y), gold, 1, true);
            DrawLine(new Vector2(x + 12, y), new Vector2(x + lineHalf, y), gold, 1, true);
            var diamond = new[] { new Vector2(x, y - 5), new Vector2(x + 7, y),
                new Vector2(x, y + 5), new Vector2(x - 7, y), new Vector2(x, y - 5) };
            DrawColoredPolygon(diamond, new Color("293d42"));
            DrawPolyline(diamond, shine, 1, true);
        }
    }

    private Vector2[] Bevel(float inset, float cut) => new[]
    {
        new Vector2(inset + cut, inset), new Vector2(Size.X - inset - cut, inset),
        new Vector2(Size.X - inset, inset + cut), new Vector2(Size.X - inset, Size.Y - inset - cut),
        new Vector2(Size.X - inset - cut, Size.Y - inset), new Vector2(inset + cut, Size.Y - inset),
        new Vector2(inset, Size.Y - inset - cut), new Vector2(inset, inset + cut), new Vector2(inset + cut, inset),
    };
}
