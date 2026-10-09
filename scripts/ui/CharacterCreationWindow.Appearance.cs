using Godot;

public partial class CharacterCreationWindow
{
    private Label _creationChapterTitle;
    private Label _creationChapterSubtitle;
    private Control _revealedCreationPhase;
    private Tween _creationRevealTween;

    private Color _creation_color(string name) => Theme.GetColor(name, "Creation");

    private void _configure_creation_appearance()
    {
        var margin = _creationPanel.GetNode<MarginContainer>("Margin");
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_top", 18);
        margin.AddThemeConstantOverride("margin_bottom", 18);
        content_root.AddThemeConstantOverride("separation", 12);

        foreach (Node node in content_root.FindChildren("*", "Label", true, false))
        {
            if (node is Label label)
                label.AddThemeColorOverride("font_color", _creation_color("text"));
        }
        var titleRow = content_root.GetNode<HBoxContainer>("TitleRow");
        titleRow.Alignment = BoxContainer.AlignmentMode.Begin;
        titleRow.AddThemeConstantOverride("separation", 14);
        foreach (Control child in titleRow.GetChildren())
            child.Visible = child.Name == "TitleLabel" || child.Name == "TitleLineLeft";
        titleRow.GetNode<Control>("TitleLineLeft").CustomMinimumSize = new Vector2(2, 42);
        _creationChapterTitle = titleRow.GetNode<Label>("TitleLabel");
        _creationChapterTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _creationChapterTitle.ThemeTypeVariation = "CreationHeading";
        _creationChapterTitle.RemoveThemeFontSizeOverride("font_size");
        _creationChapterSubtitle = content_root.GetNode<Label>("ChapterSubtitle");
        _creationChapterSubtitle.AddThemeFontSizeOverride("font_size", 17);
        _creationChapterSubtitle.AddThemeColorOverride("font_color", _creation_color("muted"));
        var chapterLabel = content_root.GetNode<Label>("ChapterLabel");
        chapterLabel.AddThemeColorOverride("font_color", _creation_color("accent"));
        chapterLabel.AddThemeFontSizeOverride("font_size", 14);

        var status = content_root.GetNode<HBoxContainer>("StatusRow");
        status.Alignment = BoxContainer.AlignmentMode.Begin;
        status.AddThemeConstantOverride("separation", 28);
        reroll_count_label.CustomMinimumSize = new Vector2(128, 0);
        reroll_count_label.AddThemeFontSizeOverride("font_size", 15);
        reroll_count_label.AddThemeColorOverride("font_color", _creation_color("muted"));
        luck_tier_label.AddThemeFontSizeOverride("font_size", 15);
        name_input.CustomMinimumSize = new Vector2(0, 68);
        name_input.ThemeTypeVariation = "CreationNameInput";
        var nameBody = name_phase.GetNode<VBoxContainer>("BodyScroll/Body");
        var nameIntro = nameBody.GetNode<Label>("NameIntroLabel");
        nameIntro.Text = "最多 24 个字符，留空时使用“主角”。";
        nameIntro.AddThemeFontSizeOverride("font_size", 16);
        nameIntro.AddThemeColorOverride("font_color", _creation_color("muted"));
        nameBody.SizeFlagsVertical = SizeFlags.ShrinkCenter;

        var attributeBody = attribute_phase.GetNode<VBoxContainer>("BodyScroll/Body");
        var hint = attributeBody.GetNode<Label>("AttributeHint");
        hint.Text = "属性范围 4–14。设置预期下限后，可连续重掷至全部达标；点击“停止”随时结束。";
        hint.AddThemeFontSizeOverride("font_size", 15);
        hint.AddThemeColorOverride("font_color", _creation_color("muted"));
        var attributeHeader = new HBoxContainer { Name = "AttributeHeader" };
        attributeHeader.CustomMinimumSize = new Vector2(700, 0);
        attributeHeader.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        attributeHeader.AddThemeConstantOverride("separation", 12);
        attributeHeader.AddChild(new Control { CustomMinimumSize = new Vector2(4, 0) });
        var attributeHeading = _creation_label("基础属性", 14, "muted");
        attributeHeading.CustomMinimumSize = new Vector2(100, 0);
        attributeHeader.AddChild(attributeHeading);
        attributeHeader.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var rollHeading = _creation_label("掷骰结果", 14, "muted");
        rollHeading.CustomMinimumSize = new Vector2(72, 0);
        rollHeading.HorizontalAlignment = HorizontalAlignment.Right;
        attributeHeader.AddChild(rollHeading);
        attributeHeader.AddChild(new Control { CustomMinimumSize = new Vector2(24, 0) });
        var thresholdHeading = _creation_label("预期下限", 14, "muted");
        thresholdHeading.CustomMinimumSize = new Vector2(104, 0);
        thresholdHeading.HorizontalAlignment = HorizontalAlignment.Center;
        attributeHeader.AddChild(thresholdHeading);
        attributeBody.AddChild(attributeHeader);
        attributeBody.MoveChild(attributeHeader, attributeBody.GetNode("AttributeList").GetIndex());
        var attributeList = attributeBody.GetNode<VBoxContainer>("AttributeList");
        attributeList.CustomMinimumSize = new Vector2(700, 0);
        attributeList.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        foreach (var entry in _attributeRowPanels)
        {
            PanelContainer row = entry.Value;
            row.CustomMinimumSize = new Vector2(0, 54);
            var rowContent = row.GetNode<HBoxContainer>("HBox");
            rowContent.AddThemeConstantOverride("separation", 12);
            var badge = row.GetNode<ColorRect>("HBox/Badge");
            badge.CustomMinimumSize = new Vector2(4, 22);
            var nameLabel = row.GetNode<Label>("HBox/NameLabel");
            nameLabel.CustomMinimumSize = new Vector2(100, 0);
            nameLabel.ThemeTypeVariation = "CreationAttributeName";
            nameLabel.RemoveThemeFontSizeOverride("font_size");
            Label valueLabel = _attributeValueLabels[entry.Key];
            valueLabel.CustomMinimumSize = new Vector2(72, 0);
            valueLabel.ThemeTypeVariation = "CreationAttributeValue";
            valueLabel.RemoveThemeFontSizeOverride("font_size");
            var comparisonLabel = row.GetNode<Label>("HBox/GeqLabel");
            comparisonLabel.CustomMinimumSize = new Vector2(24, 0);
            comparisonLabel.AddThemeColorOverride("font_color", _creation_color("muted"));
        }
        foreach (SpinBox threshold in _attributeThresholdSpinboxes.Values)
        {
            threshold.CustomMinimumSize = new Vector2(104, 42);
            threshold.GetLineEdit().ThemeTypeVariation = "CreationThresholdInput";
        }
        reroll_button.ThemeTypeVariation = "CreationRollButton";

        foreach (Control phase in _creation_phases())
        {
            phase.AddThemeConstantOverride("separation", 16);
            var scroll = phase.GetNode<ScrollContainer>("BodyScroll");
            scroll.FollowFocus = true;
            var body = phase.GetNode<VBoxContainer>("BodyScroll/Body");
            body.AddThemeConstantOverride("separation", 14);
            if (phase != name_phase && phase != attribute_phase)
                body.GetChild<Control>(0).Visible = false;
            phase.VisibilityChanged += _refresh_creation_chapter;
        }

        _configure_creation_detail_sections();
        race_card_flow.Resized += () => _size_creation_choices(race_card_flow);
        age_stage_card_flow.Resized += () => _size_creation_choices(age_stage_card_flow);
        _configure_creation_summary();
        VisibilityChanged += _refresh_creation_chapter;
        _refresh_creation_chapter();
        _update_creation_layout();
    }

    private Control[] _creation_phases() =>
        new[] { name_phase, attribute_phase, race_phase, age_phase, identity_options_phase };

    private void _configure_creation_detail_sections()
    {
        var raceBody = race_phase.GetNode<VBoxContainer>("BodyScroll/Body");
        var subraceHeading = _creation_label("亚种与出身", 17, "accent");
        subraceHeading.ThemeTypeVariation = "CreationSectionHeading";
        raceBody.AddChild(subraceHeading);
        raceBody.MoveChild(subraceHeading, 2);
        subrace_variant_button.CustomMinimumSize = new Vector2(320, 50);
        origin_variant_button.CustomMinimumSize = new Vector2(320, 50);
        race_preview_label.ThemeTypeVariation = "CreationPreviewLabel";
        race_preview_label.RemoveThemeFontSizeOverride("font_size");
        race_preview_label.RemoveThemeColorOverride("font_color");
        race_preview_label.AddThemeConstantOverride("line_spacing", 5);

        var ageBody = age_phase.GetNode<VBoxContainer>("BodyScroll/Body");
        var ageHeading = _creation_label("所选岁月", 17, "accent");
        ageHeading.ThemeTypeVariation = "CreationSectionHeading";
        ageBody.AddChild(ageHeading);
        ageBody.MoveChild(ageHeading, 2);
        age_preview_label.ThemeTypeVariation = "CreationPreviewLabel";
        age_preview_label.RemoveThemeFontSizeOverride("font_size");
        age_preview_label.RemoveThemeColorOverride("font_color");
        age_preview_label.AddThemeConstantOverride("line_spacing", 5);

        versatility_variant_button.CustomMinimumSize = new Vector2(320, 50);
    }

    private Label _creation_label(string text, int size, string color = "text")
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", _creation_color(color));
        return label;
    }

    private void _refresh_creation_chapter()
    {
        if (_creationChapterTitle == null)
            return;
        Control[] phases = _creation_phases();
        int current = System.Array.FindIndex(phases, phase => phase.Visible);
        if (current < 0)
            return;
        (_creationChapterTitle.Text, _creationChapterSubtitle.Text) = current switch
        {
            0 => ("你的名字", "在书卷上写下旅者的名字。"),
            1 => ("天赋初显", "掷出初始天赋，选择接受这份命运。"),
            2 => ("血脉与出身", "选择你的种族与亚种。"),
            3 => ("岁月之痕", "选择旅程开始时的年龄。"),
            _ => ("启程之前", "查看你的身份与天赋，准备踏入世界。"),
        };
        content_root.GetNode<Control>("StatusRow").Visible = current == 1 || current == 4;
        scan_container.Visible = current == 1;
        if (!IsVisibleInTree())
        {
            _creationRevealTween?.Kill();
            _revealedCreationPhase = null;
            return;
        }
        if (_revealedCreationPhase == phases[current])
            return;
        _creationRevealTween?.Kill();
        if (_revealedCreationPhase != null)
            _revealedCreationPhase.Modulate = Colors.White;
        _revealedCreationPhase = phases[current];
        _revealedCreationPhase.Modulate = new Color(1, 1, 1, 0.5f);
        _creationRevealTween = _revealedCreationPhase.CreateTween();
        _creationRevealTween.TweenProperty(_revealedCreationPhase, "modulate:a", 1.0f, 0.28)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private PanelContainer _build_creation_choice(string title, string summary)
    {
        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(320, 108),
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        card.AddThemeStyleboxOverride("panel", _identityCardStyleNormal);
        var button = new Button
        {
            Name = "Select", ThemeTypeVariation = "CreationChoiceButton",
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = $"{title}\n{summary}",
            AccessibilityName = title,
        };
        card.AddChild(button);
        var margin = new MarginContainer { Name = "Margin", MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        card.AddChild(margin);
        var details = new VBoxContainer { Name = "Details", MouseFilter = MouseFilterEnum.Ignore };
        details.AddThemeConstantOverride("separation", 8);
        margin.AddChild(details);
        var heading = new HBoxContainer { Name = "Heading", MouseFilter = MouseFilterEnum.Ignore };
        var titleLabel = _creation_label(title, 21);
        titleLabel.ThemeTypeVariation = "CreationChoiceTitle";
        titleLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        heading.AddChild(titleLabel);
        var mark = _creation_label("○", 18, "muted");
        mark.Name = "SelectionMark";
        mark.ThemeTypeVariation = "CreationChoiceMark";
        heading.AddChild(mark);
        details.AddChild(heading);
        var description = _creation_label(summary, 15, "muted");
        description.ThemeTypeVariation = "CreationChoiceSummary";
        description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        description.AddThemeConstantOverride("line_spacing", 3);
        details.AddChild(description);
        return card;
    }

    private static void _size_creation_choices(HFlowContainer flow)
    {
        if (flow.Size.X < 100)
            return;
        int columns = flow.Size.X >= 900 ? 3 : flow.Size.X >= 560 ? 2 : 1;
        columns = Mathf.Min(columns, Mathf.Max(1, flow.GetChildCount()));
        float width = Mathf.Floor((flow.Size.X - (columns - 1) * 12) / columns);
        foreach (Control child in flow.GetChildren())
            child.CustomMinimumSize = new Vector2(width, 108);
    }

    private void _configure_creation_summary()
    {
        var body = identity_options_phase.GetNode<VBoxContainer>("BodyScroll/Body");
        var columns = new HBoxContainer { Name = "SummaryColumns" };
        columns.AddThemeConstantOverride("separation", 28);
        body.AddChild(columns);
        Label[] previews = { identity_options_label, final_attribute_preview_label };
        string[] headings = { "身份脉络", "最终属性" };
        for (int index = 0; index < previews.Length; index++)
        {
            Label preview = previews[index];
            var section = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            section.AddThemeConstantOverride("separation", 10);
            columns.AddChild(section);
            var heading = _creation_label(headings[index], 17, "accent");
            heading.ThemeTypeVariation = "CreationSectionHeading";
            section.AddChild(heading);
            section.AddChild(new HSeparator());
            preview.Reparent(section, false);
            preview.ThemeTypeVariation = "CreationSummaryLabel";
            preview.RemoveThemeFontSizeOverride("font_size");
            preview.AddThemeConstantOverride("line_spacing", 9);
        }
    }
}
