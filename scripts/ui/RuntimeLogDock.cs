using System;
using System.Collections.Generic;
using System.Text;
using Godot;

[GlobalClass]
public partial class RuntimeLogDock : PanelContainer
{
    [Signal]
    public delegate void panel_layout_changedEventHandler();

    private static readonly Color TextPrimary = new(0.91f, 0.88f, 0.81f, 1.0f);
    private static readonly Color TextMuted = new(0.68f, 0.65f, 0.58f, 0.94f);
    private static readonly Color TitleGold = new(0.95f, 0.86f, 0.62f, 1.0f);
    private static readonly Color PanelFill = new(0.038f, 0.045f, 0.056f, 0.92f);
    private static readonly Color PanelBorderExpanded = new(0.76f, 0.61f, 0.36f, 0.88f);
    private static readonly Color PanelBorderCollapsed = new(0.74f, 0.59f, 0.35f, 0.90f);
    private static readonly Color HeaderDividerColor = new(0.74f, 0.60f, 0.36f, 0.34f);
    private static readonly Color LogTextShadow = new(0.0f, 0.0f, 0.0f, 0.75f);
    private static readonly Color CapsuleFillNormal = new(0.070f, 0.077f, 0.090f, 0.45f);
    private static readonly Color CapsuleFillHover = new(0.24f, 0.18f, 0.09f, 0.88f);
    private static readonly Color CapsuleFillPressed = new(0.18f, 0.13f, 0.06f, 0.94f);
    private static readonly Color CapsuleTextColor = new(0.95f, 0.89f, 0.76f, 1.0f);
    private static readonly Color FilterNormalFill = new(0.068f, 0.074f, 0.084f, 0.84f);
    private static readonly Color FilterNormalBorder = new(0.56f, 0.46f, 0.31f, 0.45f);
    private static readonly Color FilterHoverFill = new(0.22f, 0.17f, 0.10f, 0.88f);
    private static readonly Color FilterHoverBorder = new(0.77f, 0.63f, 0.40f, 0.85f);
    private static readonly Color FilterActiveFill = new(0.24f, 0.17f, 0.08f, 0.94f);
    private static readonly Color FilterActiveBorder = new(0.84f, 0.69f, 0.43f, 0.96f);
    private static readonly Color JumpButtonFill = new(0.20f, 0.145f, 0.075f, 0.90f);
    private static readonly Color JumpButtonHoverFill = new(0.28f, 0.205f, 0.105f, 0.95f);
    private static readonly Color JumpButtonBorder = new(0.84f, 0.69f, 0.43f, 0.90f);
    private static readonly Color JumpButtonAccentText = new(0.95f, 0.84f, 0.56f, 1.0f);

    private const string ColorHexTuPrefix = "#D4BC82";
    private const string ColorHexCritDamage = "#FF7B5C";
    private const string ColorHexDamage = "#F29B74";
    private const string ColorHexHealShield = "#74DEB2";
    private const string ColorHexDebuff = "#E8B86B";
    private const string ColorHexStatus = "#C9A4F5";
    private const string ColorHexAction = "#8EC2F0";
    private const string ColorHexSystem = "#EDE1C9";
    private const string ColorHexMuted = "#C7AD85";

    private static readonly string[] CritDamageToneKeywords =
    {
        "暴击",
        "重击",
        "致命",
        "击碎",
        "击倒",
        "倒下",
        "击败",
        "阵亡",
        "死亡律令",
    };

    private static readonly string[] HealShieldToneKeywords =
    {
        "恢复",
        "治疗",
        "回复",
        "临时生命",
        "护盾",
    };

    private static readonly string[] DebuffToneKeywords =
    {
        "无法行动",
        "眩晕",
        "流血",
        "中毒",
        "灼烧",
        "撕裂",
        "混乱",
        "沉默",
        "冻结",
        "束缚",
        "恐惧",
        "减益",
    };

    private const int PanelCornerRadius = 4;
    private const int PanelBorderWidth = 1;
    private const int PanelExpandedTopBorderWidth = 2;
    private const int PanelExpandedShadowSize = 10;
    private const int PanelCollapsedShadowSize = 8;
    private const float PanelShadowBaseAlpha = 0.45f;
    private const float LockedPanelWidth = 412.0f;
    private const float DesignPanelHeight = 600.0f;
    private const float CompactCollapsedHeight = 36.0f;
    private const float CompactWorldCollapsedWidth = 92.0f;
    private const float CompactBattleCollapsedWidth = 72.0f;
    private const float BattleResponsiveWidthRatio = 0.28f;
    private const float BattleResponsiveMinWidth = 260.0f;
    private const float WorldResponsiveMinWidth = 240.0f;
    private const float WorldResponsiveHorizontalPadding = 32.0f;
    private const double StickyBottomThresholdPx = 24.0;
    private const int DesignMarginLeft = 14;
    private const int DesignMarginTop = 12;
    private const int DesignMarginRight = 14;
    private const int DesignMarginBottom = 12;
    private const int DesignLayoutSeparation = 6;
    private const int DesignHeaderSeparation = 6;
    private const int DesignFilterSeparation = 4;
    private const int DesignTitleFontSize = 15;
    private const int DesignMetaFontSize = 11;
    private const int DesignFilterFontSize = 11;
    private const int DesignLogFontSize = 15;
    private const int DesignButtonFontSize = 12;
    private const int DesignLogLineSeparation = 3;
    private const string CollapseButtonTextExpanded = "—";
    private const string CompactWorldCollapsedText = "日志 · L";
    private const string CompactBattleCollapsedText = "日志";
    private const string WorldLogTitle = "运行日志";
    private const string BattleLogTitle = "战斗日志";
    private const string WorldLogEmptyText = "等待世界运行日志。";
    private const string BattleLogEmptyText = "等待战斗开始后显示完整战斗日志。";
    private const string JumpButtonTextNewLogs = "↓ 新日志";
    private const string JumpButtonTextScrollBottom = "↓ 回到底部";

    private static readonly float[] OpacityLevels = { 1.0f, 0.6f, 0.2f };

    private enum BattleLogFilterKind
    {
        All = 0,
        Damage,
        Status,
        Action,
    }

    public MarginContainer margin;
    public VBoxContainer layout;
    public HBoxContainer header_row;
    public Label title_label;
    public Label meta_label;
    public HBoxContainer filter_bar;
    public Button filter_all_button;
    public Button filter_damage_button;
    public Button filter_status_button;
    public Button filter_action_button;
    public RichTextLabel log_output;
    public Button timestamp_toggle_button;
    public Button opacity_button;
    public Button collapse_button;
    public Button jump_to_bottom_button;

    private StyleBoxFlat _panel_style;
    private HSeparator _header_divider;
    private StyleBoxFlat _header_divider_style;
    private StyleBoxFlat _header_chip_normal_style;
    private StyleBoxFlat _header_chip_hover_style;
    private StyleBoxFlat _header_chip_pressed_style;
    private StyleBoxFlat _capsule_btn_normal_style;
    private StyleBoxFlat _capsule_btn_hover_style;
    private StyleBoxFlat _capsule_btn_pressed_style;
    private VScrollBar _log_vscroll_bar;
    private string _feed_source_id = "";
    private int _feed_entry_count;
    private string _feed_last_entry_key = "";
    private bool _has_rendered_entries;
    private readonly System.Text.StringBuilder _rendered_bbcode_buffer = new();

    internal string LastRenderedBbcode => _rendered_bbcode_buffer.ToString();

    private bool _show_world_timestamps;

    public bool ShowWorldTimestamps
    {
        get => _show_world_timestamps;
        set
        {
            if (_show_world_timestamps == value)
                return;
            _show_world_timestamps = value;
            _sync_timestamp_toggle_button();
            if (!_battle_presentation && _has_cached_world_snapshot)
                _render_cached_world_logs(force_replace: true);
        }
    }

    private readonly record struct WorldRawLogEntry(
        int Seq,
        string EventId,
        string TimeText,
        string Message
    );

    private readonly List<WorldRawLogEntry> _cached_world_entries = new();
    private string _cached_world_source_id = "";
    private string _cached_world_scope_text = "世界地图";
    private string _cached_world_status_text = "";
    private string _cached_world_virtual_path = "";
    private int _cached_world_entry_count;
    private int _cached_world_buffer_limit = 1;
    private bool _has_cached_world_snapshot;

    private string _battle_source_id = "";
    private BattlePhaseKind _battle_phase = BattlePhaseKind.Unknown;
    private IReadOnlyList<BattleObservedLogEntry> _battle_projection_entries =
        Array.Empty<BattleObservedLogEntry>();
    private BattleLogFilterKind _active_battle_filter = BattleLogFilterKind.All;
    private bool _is_collapsed;
    private bool _battle_presentation;
    private int _opacity_level_index;
    private bool _follow_bottom = true;
    private bool _has_unread_below;
    private bool _pending_scroll_to_bottom;
    private bool _suppress_scroll_tracking;
    private double _pending_restore_scroll_value = -1.0;

    private readonly record struct DisplayLogEntry(string Key, string PlainText, string BbcodeText);

    public override void _Ready()
    {
        margin = GetNode<MarginContainer>("Margin");
        layout = GetNode<VBoxContainer>("Margin/Layout");
        header_row = GetNode<HBoxContainer>("Margin/Layout/HeaderRow");
        title_label = GetNode<Label>("%TitleLabel");
        meta_label = GetNode<Label>("%MetaLabel");
        filter_bar = GetNodeOrNull<HBoxContainer>("%FilterBar");
        filter_all_button = GetNodeOrNull<Button>("%FilterAllButton");
        filter_damage_button = GetNodeOrNull<Button>("%FilterDamageButton");
        filter_status_button = GetNodeOrNull<Button>("%FilterStatusButton");
        filter_action_button = GetNodeOrNull<Button>("%FilterActionButton");
        log_output = GetNode<RichTextLabel>("%LogOutput");
        timestamp_toggle_button = GetNodeOrNull<Button>("%TimestampToggleButton");
        opacity_button = GetNode<Button>("%OpacityButton");
        collapse_button = GetNode<Button>("%CollapseButton");
        jump_to_bottom_button = GetNodeOrNull<Button>("%JumpToBottomButton");

        _apply_static_skin();
        collapse_button.Pressed += _toggle_collapsed;
        opacity_button.Pressed += _cycle_opacity;
        if (timestamp_toggle_button != null)
            timestamp_toggle_button.Pressed += _on_timestamp_toggle_pressed;
        if (filter_all_button != null)
            filter_all_button.Pressed += _on_filter_all_pressed;
        if (filter_damage_button != null)
            filter_damage_button.Pressed += _on_filter_damage_pressed;
        if (filter_status_button != null)
            filter_status_button.Pressed += _on_filter_status_pressed;
        if (filter_action_button != null)
            filter_action_button.Pressed += _on_filter_action_pressed;
        if (jump_to_bottom_button != null)
            jump_to_bottom_button.Pressed += _on_jump_to_bottom_pressed;

        log_output.Resized += _on_log_output_resized;
        _log_vscroll_bar = log_output.GetVScrollBar();
        if (_log_vscroll_bar != null)
            _log_vscroll_bar.ValueChanged += _on_log_scroll_value_changed;

        ShowWorldLogs(new Dictionary<string, object>(StringComparer.Ordinal), "", "");
        _toggle_collapsed();
    }

    public override void _ExitTree()
    {
        if (collapse_button != null && GodotObject.IsInstanceValid(collapse_button))
            collapse_button.Pressed -= _toggle_collapsed;
        if (opacity_button != null && GodotObject.IsInstanceValid(opacity_button))
            opacity_button.Pressed -= _cycle_opacity;
        if (timestamp_toggle_button != null && GodotObject.IsInstanceValid(timestamp_toggle_button))
            timestamp_toggle_button.Pressed -= _on_timestamp_toggle_pressed;
        if (filter_all_button != null && GodotObject.IsInstanceValid(filter_all_button))
            filter_all_button.Pressed -= _on_filter_all_pressed;
        if (filter_damage_button != null && GodotObject.IsInstanceValid(filter_damage_button))
            filter_damage_button.Pressed -= _on_filter_damage_pressed;
        if (filter_status_button != null && GodotObject.IsInstanceValid(filter_status_button))
            filter_status_button.Pressed -= _on_filter_status_pressed;
        if (filter_action_button != null && GodotObject.IsInstanceValid(filter_action_button))
            filter_action_button.Pressed -= _on_filter_action_pressed;
        if (jump_to_bottom_button != null && GodotObject.IsInstanceValid(jump_to_bottom_button))
            jump_to_bottom_button.Pressed -= _on_jump_to_bottom_pressed;
        if (log_output != null && GodotObject.IsInstanceValid(log_output))
            log_output.Resized -= _on_log_output_resized;
        if (_log_vscroll_bar != null && GodotObject.IsInstanceValid(_log_vscroll_bar))
            _log_vscroll_bar.ValueChanged -= _on_log_scroll_value_changed;
        _panel_style = null;
        _header_divider = null;
        _header_divider_style = null;
        _header_chip_normal_style = null;
        _header_chip_hover_style = null;
        _header_chip_pressed_style = null;
        _capsule_btn_normal_style = null;
        _capsule_btn_hover_style = null;
        _capsule_btn_pressed_style = null;
        _log_vscroll_bar = null;
        base._ExitTree();
    }

    public bool IsCollapsed()
    {
        return _is_collapsed;
    }

    public void ToggleCollapsed()
    {
        _toggle_collapsed();
    }

    public float GetCollapsedHeight()
    {
        return CompactCollapsedHeight;
    }

    public float GetPreferredHeight(float available_height, float min_height)
    {
        return _is_collapsed ? GetCollapsedHeight() : Mathf.Max(available_height, min_height);
    }

    public float GetResponsivePanelWidth(float viewportWidth)
    {
        if (_is_collapsed)
        {
            return _battle_presentation
                ? CompactBattleCollapsedWidth
                : CompactWorldCollapsedWidth;
        }
        if (_battle_presentation)
            return Mathf.Clamp(
                viewportWidth * BattleResponsiveWidthRatio,
                BattleResponsiveMinWidth,
                LockedPanelWidth
            );
        return Mathf.Min(
            LockedPanelWidth,
            Mathf.Max(WorldResponsiveMinWidth, viewportWidth - WorldResponsiveHorizontalPadding)
        );
    }

    private void _toggle_collapsed()
    {
        _is_collapsed = !_is_collapsed;
        if (!_is_collapsed)
        {
            _follow_bottom = true;
            _has_unread_below = false;
            _pending_restore_scroll_value = -1.0;
        }
        _refresh_collapsed_presentation();
        if (!_is_collapsed)
        {
            _pending_scroll_to_bottom = true;
            CallDeferred(MethodName._scroll_to_bottom);
        }
        EmitSignal(SignalName.panel_layout_changed);
    }

    private void _set_battle_presentation(bool battle)
    {
        if (_battle_presentation == battle)
            return;
        _battle_presentation = battle;
        _active_battle_filter = BattleLogFilterKind.All;
        _sync_filter_button_states();
        if (battle)
        {
            _is_collapsed = true;
        }
        else
        {
            _battle_source_id = "";
            _battle_phase = BattlePhaseKind.Unknown;
            _battle_projection_entries = Array.Empty<BattleObservedLogEntry>();
        }
        _follow_bottom = true;
        _has_unread_below = false;
        _pending_restore_scroll_value = -1.0;
        _refresh_collapsed_presentation();
        EmitSignal(SignalName.panel_layout_changed);
    }

    private void _refresh_collapsed_presentation()
    {
        bool compact = _is_collapsed;
        meta_label.Visible = !_is_collapsed;
        if (_header_divider != null && GodotObject.IsInstanceValid(_header_divider))
            _header_divider.Visible = !_is_collapsed;
        if (filter_bar != null)
            filter_bar.Visible = _battle_presentation && !_is_collapsed;
        if (timestamp_toggle_button != null)
            timestamp_toggle_button.Visible = !_battle_presentation && !_is_collapsed;
        log_output.Visible = !_is_collapsed;
        title_label.Visible = !compact;
        opacity_button.Visible = !compact;
        collapse_button.SizeFlagsHorizontal = compact ? SizeFlags.ExpandFill : SizeFlags.Fill;
        collapse_button.Text = compact
            ? (_battle_presentation ? CompactBattleCollapsedText : CompactWorldCollapsedText)
            : CollapseButtonTextExpanded;
        collapse_button.TooltipText = _is_collapsed
            ? (_battle_presentation ? "展开战斗日志" : "展开运行日志 (L)")
            : "收起日志";
        _sync_collapse_button_skin();
        _apply_panel_opacity(OpacityLevels[_opacity_level_index]);
        _sync_timestamp_toggle_button();
        _refresh_jump_to_bottom_button();
        ApplyLayoutScale(1.0f);
        // Container minimum sizes settle after visibility/theme changes. Ask the
        // host to apply the compact rectangle again once that layout has settled.
        CallDeferred(MethodName._notify_layout_changed);
    }

    private void _notify_layout_changed() => EmitSignal(SignalName.panel_layout_changed);

    private void _cycle_opacity()
    {
        _opacity_level_index = (_opacity_level_index + 1) % OpacityLevels.Length;
        _apply_panel_opacity(OpacityLevels[_opacity_level_index]);
    }

    private void _apply_panel_opacity(float level)
    {
        float clamped = Mathf.Clamp(level, 0.0f, 1.0f);
        Modulate = new Color(Modulate.R, Modulate.G, Modulate.B, 1.0f);
        Color borderBase = _is_collapsed ? PanelBorderCollapsed : PanelBorderExpanded;
        int topBorder = _is_collapsed ? PanelBorderWidth : PanelExpandedTopBorderWidth;
        int shadowSize = _is_collapsed ? PanelCollapsedShadowSize : PanelExpandedShadowSize;
        Vector2 shadowOffset = new(0.0f, _is_collapsed ? 3.0f : 4.0f);
        if (_panel_style == null)
        {
            _panel_style = _build_log_panel_style(clamped, _is_collapsed);
            AddThemeStyleboxOverride("panel", _panel_style);
        }
        else
        {
            _panel_style.BgColor = new Color(
                PanelFill.R,
                PanelFill.G,
                PanelFill.B,
                PanelFill.A * clamped
            );
            _panel_style.BorderColor = new Color(
                borderBase.R,
                borderBase.G,
                borderBase.B,
                borderBase.A * clamped
            );
            _panel_style.BorderWidthTop = topBorder;
            _panel_style.ShadowSize = shadowSize;
            _panel_style.ShadowOffset = shadowOffset;
            _panel_style.ShadowColor = new Color(
                0.0f,
                0.0f,
                0.0f,
                PanelShadowBaseAlpha * clamped
            );
        }
        if (_header_divider_style != null)
        {
            _header_divider_style.BgColor = new Color(
                HeaderDividerColor.R,
                HeaderDividerColor.G,
                HeaderDividerColor.B,
                HeaderDividerColor.A * Mathf.Max(clamped, 0.35f)
            );
        }
        if (opacity_button != null)
            opacity_button.Text = $"{Mathf.RoundToInt(clamped * 100.0f)}%";
    }

    public void ShowWorldLogs(
        IReadOnlyDictionary<string, object> log_snapshot,
        string active_map_display_name = "",
        string status_text = ""
    )
    {
        _set_battle_presentation(false);
        log_snapshot ??= new Dictionary<string, object>(StringComparer.Ordinal);
        _cached_world_entries.Clear();
        foreach (
            IReadOnlyDictionary<string, object> entry in ReadPlainDictionaryItems(
                PlainList(log_snapshot, "entries")
            )
        )
        {
            string message = PlainString(entry, "message", "").StripEdges();
            if (string.IsNullOrEmpty(message))
                continue;
            int seq = PlainInt(entry, "seq", 0);
            string eventId = PlainString(entry, "event_id", "");
            string timeText = _shorten_time_text(PlainString(entry, "time_text", ""));
            _cached_world_entries.Add(new WorldRawLogEntry(seq, eventId, timeText, message));
        }

        _cached_world_virtual_path = PlainString(log_snapshot, "virtual_path", "");
        _cached_world_source_id = $"runtime:{_cached_world_virtual_path}";
        _cached_world_scope_text = !string.IsNullOrEmpty(active_map_display_name)
            ? active_map_display_name
            : "世界地图";
        _cached_world_status_text = status_text ?? "";
        _cached_world_entry_count = PlainInt(
            log_snapshot,
            "entry_count",
            _cached_world_entries.Count
        );
        _cached_world_buffer_limit = Mathf.Max(
            PlainInt(log_snapshot, "buffer_limit", _cached_world_entries.Count),
            1
        );
        _has_cached_world_snapshot = true;

        _render_cached_world_logs(force_replace: false);
    }

    private void _render_cached_world_logs(bool force_replace)
    {
        List<DisplayLogEntry> displayEntries = _build_runtime_log_entries(
            _cached_world_entries,
            _show_world_timestamps
        );
        string metaText =
            $"{_cached_world_scope_text}  ·  最近 {_cached_world_entry_count}/{_cached_world_buffer_limit} 条";

        _sync_entries(
            _cached_world_source_id,
            WorldLogTitle,
            metaText,
            WorldLogEmptyText,
            displayEntries,
            replace_feed: force_replace,
            preserve_scroll_if_not_following: true,
            mark_unread_on_change: !force_replace
        );
        meta_label.TooltipText = _build_runtime_log_meta_tooltip(
            _cached_world_scope_text,
            _cached_world_status_text,
            _cached_world_virtual_path,
            _cached_world_entry_count,
            _cached_world_buffer_limit
        );
    }

    public void ShowBattleLogs(BattleState battle_state)
    {
        _set_battle_presentation(true);
        if (battle_state == null)
        {
            _battle_source_id = "";
            _battle_phase = BattlePhaseKind.Unknown;
            _battle_projection_entries = Array.Empty<BattleObservedLogEntry>();
            _sync_entries(
                "",
                BattleLogTitle,
                _build_default_battle_meta_text(),
                BattleLogEmptyText,
                new List<DisplayLogEntry>()
            );
            meta_label.TooltipText = "";
            return;
        }

        IReadOnlyList<BattleObservedLogEntry> visibleEntries =
            BattleObservedLogProjection.BuildCategorizedEntries(battle_state);
        string sourceId = $"battle:{battle_state.battle_id}";
        bool isSameBattle = sourceId == _battle_source_id;
        if (!isSameBattle)
        {
            _active_battle_filter = BattleLogFilterKind.All;
            _sync_filter_button_states();
        }

        // Observation changes can insert or remove historical lines, so only treat
        // updates as append-only when the previous visible projection is an exact prefix.
        bool isPrefixAppend =
            isSameBattle && _is_prefix_of(_battle_projection_entries, visibleEntries);
        _battle_source_id = sourceId;
        _battle_phase = battle_state.PhaseKind;
        _battle_projection_entries = visibleEntries;

        _render_battle_feed(
            replace_feed: !isPrefixAppend,
            preserve_scroll_if_not_following: isSameBattle
        );
    }

    public void ClearLogs()
    {
        _cached_world_entries.Clear();
        _has_cached_world_snapshot = false;
        _battle_source_id = "";
        _battle_phase = BattlePhaseKind.Unknown;
        _battle_projection_entries = Array.Empty<BattleObservedLogEntry>();
        _sync_entries(
            "",
            WorldLogTitle,
            "等待运行时。",
            WorldLogEmptyText,
            new List<DisplayLogEntry>()
        );
        meta_label.TooltipText = "";
    }

    public Vector2 GetDesignPanelSize()
    {
        if (_is_collapsed)
        {
            return new Vector2(
                _battle_presentation ? CompactBattleCollapsedWidth : CompactWorldCollapsedWidth,
                CompactCollapsedHeight
            );
        }
        return new Vector2(LockedPanelWidth, DesignPanelHeight);
    }

    public void ApplyLayoutScale(float layout_scale)
    {
        float safeScale = Mathf.Max(layout_scale, 0.25f);
        bool compact = _is_collapsed;
        if (margin != null)
        {
            margin.AddThemeConstantOverride(
                "margin_left",
                Mathf.RoundToInt((compact ? 4 : DesignMarginLeft) * safeScale)
            );
            margin.AddThemeConstantOverride(
                "margin_top",
                Mathf.RoundToInt((compact ? 3 : DesignMarginTop) * safeScale)
            );
            margin.AddThemeConstantOverride(
                "margin_right",
                Mathf.RoundToInt((compact ? 4 : DesignMarginRight) * safeScale)
            );
            margin.AddThemeConstantOverride(
                "margin_bottom",
                Mathf.RoundToInt((compact ? 3 : DesignMarginBottom) * safeScale)
            );
        }
        if (layout != null)
            layout.AddThemeConstantOverride(
                "separation",
                Mathf.Max(Mathf.RoundToInt(DesignLayoutSeparation * safeScale), 1)
            );
        if (header_row != null)
            header_row.AddThemeConstantOverride(
                "separation",
                Mathf.Max(Mathf.RoundToInt(DesignHeaderSeparation * safeScale), 1)
            );
        if (filter_bar != null)
            filter_bar.AddThemeConstantOverride(
                "separation",
                Mathf.Max(Mathf.RoundToInt(DesignFilterSeparation * safeScale), 1)
            );
        if (title_label != null)
            title_label.AddThemeFontSizeOverride(
                "font_size",
                Mathf.Max(Mathf.RoundToInt(DesignTitleFontSize * safeScale), 10)
            );
        if (meta_label != null)
            meta_label.AddThemeFontSizeOverride(
                "font_size",
                Mathf.Max(Mathf.RoundToInt(DesignMetaFontSize * safeScale), 8)
            );
        if (log_output != null)
        {
            log_output.AddThemeFontSizeOverride(
                "normal_font_size",
                Mathf.Max(Mathf.RoundToInt(DesignLogFontSize * safeScale), 10)
            );
            log_output.AddThemeConstantOverride(
                "line_separation",
                Mathf.Max(Mathf.RoundToInt(DesignLogLineSeparation * safeScale), 1)
            );
        }

        int buttonFontSize = Mathf.Max(Mathf.RoundToInt(DesignButtonFontSize * safeScale), 9);
        int filterFontSize = Mathf.Max(Mathf.RoundToInt(DesignFilterFontSize * safeScale), 9);
        if (timestamp_toggle_button != null)
            timestamp_toggle_button.AddThemeFontSizeOverride("font_size", buttonFontSize);
        if (opacity_button != null)
            opacity_button.AddThemeFontSizeOverride("font_size", buttonFontSize);
        if (collapse_button != null)
            collapse_button.AddThemeFontSizeOverride("font_size", buttonFontSize);
        if (jump_to_bottom_button != null)
            jump_to_bottom_button.AddThemeFontSizeOverride("font_size", filterFontSize);
        _apply_filter_button_font_size(filterFontSize);
    }

    private void _on_timestamp_toggle_pressed()
    {
        ShowWorldTimestamps = !ShowWorldTimestamps;
    }

    private void _sync_timestamp_toggle_button()
    {
        if (timestamp_toggle_button == null || !GodotObject.IsInstanceValid(timestamp_toggle_button))
            return;
        timestamp_toggle_button.SetPressedNoSignal(_show_world_timestamps);
        timestamp_toggle_button.TooltipText = _show_world_timestamps
            ? "隐藏世界日志时间戳"
            : "显示世界日志时间戳（悬停日志可查看时间）";
    }

    private void _on_filter_all_pressed() => _select_battle_filter(BattleLogFilterKind.All);

    private void _on_filter_damage_pressed() => _select_battle_filter(BattleLogFilterKind.Damage);

    private void _on_filter_status_pressed() => _select_battle_filter(BattleLogFilterKind.Status);

    private void _on_filter_action_pressed() => _select_battle_filter(BattleLogFilterKind.Action);

    private void _select_battle_filter(BattleLogFilterKind filter)
    {
        if (_active_battle_filter == filter)
        {
            _sync_filter_button_states();
            return;
        }
        _active_battle_filter = filter;
        _sync_filter_button_states();
        if (_battle_presentation && !string.IsNullOrEmpty(_battle_source_id))
        {
            _render_battle_feed(
                replace_feed: true,
                preserve_scroll_if_not_following: true,
                mark_unread_on_change: false
            );
        }
    }

    private void _sync_filter_button_states()
    {
        filter_all_button?.SetPressedNoSignal(_active_battle_filter == BattleLogFilterKind.All);
        filter_damage_button?.SetPressedNoSignal(_active_battle_filter == BattleLogFilterKind.Damage);
        filter_status_button?.SetPressedNoSignal(_active_battle_filter == BattleLogFilterKind.Status);
        filter_action_button?.SetPressedNoSignal(_active_battle_filter == BattleLogFilterKind.Action);
    }

    private void _render_battle_feed(
        bool replace_feed,
        bool preserve_scroll_if_not_following,
        bool mark_unread_on_change = true
    )
    {
        List<DisplayLogEntry> displayEntries = _build_battle_log_entries(
            _battle_projection_entries,
            _active_battle_filter
        );
        int totalCount = _battle_projection_entries.Count;
        int filteredCount = displayEntries.Count;
        string filterLabel = _get_filter_display_name(_active_battle_filter);
        string metaText = _active_battle_filter == BattleLogFilterKind.All
            ? $"最近 {totalCount} 条战斗记录"
            : $"{filterLabel} {filteredCount}/{totalCount} 条战斗记录";
        string emptyText = totalCount > 0 && _active_battle_filter != BattleLogFilterKind.All
            ? $"暂无“{filterLabel}”分类的战斗日志。"
            : BattleLogEmptyText;

        _sync_entries(
            _battle_source_id,
            BattleLogTitle,
            metaText,
            emptyText,
            displayEntries,
            replace_feed: replace_feed,
            preserve_scroll_if_not_following: preserve_scroll_if_not_following,
            mark_unread_on_change: mark_unread_on_change
        );

        string phaseLabel = _format_battle_phase_display(_battle_phase);
        meta_label.TooltipText = _active_battle_filter == BattleLogFilterKind.All
            ? $"当前阶段：{phaseLabel}\n可见记录：{totalCount} 条（上限 {BattleState.LogEntryLimit} 条）"
            : $"当前阶段：{phaseLabel}\n当前筛选：{filterLabel}（显示 {filteredCount} / 共 {totalCount} 条）";
    }

    private void _on_jump_to_bottom_pressed()
    {
        _follow_bottom = true;
        _has_unread_below = false;
        _pending_restore_scroll_value = -1.0;
        _scroll_to_bottom();
        _pending_scroll_to_bottom = true;
        CallDeferred(MethodName._scroll_to_bottom);
    }

    private void _on_log_scroll_value_changed(double _value)
    {
        if (_suppress_scroll_tracking || _pending_scroll_to_bottom || _is_collapsed)
            return;
        bool nearBottom = _is_vscroll_near_bottom();
        _follow_bottom = nearBottom;
        if (nearBottom)
            _has_unread_below = false;
        _refresh_jump_to_bottom_button();
    }

    private bool _is_vscroll_near_bottom()
    {
        if (_log_vscroll_bar == null || !GodotObject.IsInstanceValid(_log_vscroll_bar))
            return true;
        if (!_log_vscroll_bar.Visible)
            return true;
        double scrollableMax = Math.Max(
            _log_vscroll_bar.MaxValue - _log_vscroll_bar.Page,
            _log_vscroll_bar.MinValue
        );
        return _log_vscroll_bar.Value >= scrollableMax - StickyBottomThresholdPx;
    }

    private bool _is_log_scrollable()
    {
        return _log_vscroll_bar != null
            && GodotObject.IsInstanceValid(_log_vscroll_bar)
            && _log_vscroll_bar.Visible
            && (_log_vscroll_bar.MaxValue - _log_vscroll_bar.Page)
                > _log_vscroll_bar.MinValue + 1.0;
    }

    private void _refresh_jump_to_bottom_button()
    {
        if (jump_to_bottom_button == null)
            return;
        bool shouldShow = !_is_collapsed
            && !_follow_bottom
            && (_has_unread_below || _is_log_scrollable());
        jump_to_bottom_button.Visible = shouldShow;
        if (!shouldShow)
            return;
        jump_to_bottom_button.Text = _has_unread_below
            ? JumpButtonTextNewLogs
            : JumpButtonTextScrollBottom;
        jump_to_bottom_button.AddThemeColorOverride(
            "font_color",
            _has_unread_below ? JumpButtonAccentText : TextPrimary
        );
    }

    private static List<DisplayLogEntry> _build_runtime_log_entries(
        IReadOnlyList<WorldRawLogEntry> entries,
        bool showTimestamps
    )
    {
        var displayEntries = new List<DisplayLogEntry>(entries.Count);
        for (int index = 0; index < entries.Count; index++)
        {
            WorldRawLogEntry entry = entries[index];
            string plain;
            string bbcode;
            if (showTimestamps)
            {
                string timeBracket = $"[{entry.TimeText}]";
                plain = $"{timeBracket} {entry.Message}";
                bbcode =
                    $"[color={ColorHexTuPrefix}]{_escape_bbcode(timeBracket)}[/color] {_escape_bbcode(entry.Message)}";
            }
            else
            {
                plain = entry.Message;
                string hintTime = _sanitize_bbcode_attr(entry.TimeText);
                bbcode = $"[hint=时间：{hintTime}]{_escape_bbcode(entry.Message)}[/hint]";
            }

            displayEntries.Add(
                new DisplayLogEntry(
                    $"{entry.Seq}:{entry.EventId}:{entry.TimeText}:{(showTimestamps ? 1 : 0)}:{entry.Message}",
                    plain,
                    bbcode
                )
            );
        }

        return displayEntries;
    }

    private static string _sanitize_bbcode_attr(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "--:--:--";
        if (value.IndexOf('[') < 0 && value.IndexOf(']') < 0)
            return value;
        return value.Replace('[', '(').Replace(']', ')');
    }

    private static List<DisplayLogEntry> _build_battle_log_entries(
        IReadOnlyList<BattleObservedLogEntry> logEntries,
        BattleLogFilterKind filter
    )
    {
        var displayEntries = new List<DisplayLogEntry>();
        if (logEntries == null)
            return displayEntries;

        for (int index = 0; index < logEntries.Count; index++)
        {
            BattleObservedLogEntry entry = logEntries[index];
            if (!_matches_battle_filter(entry.Category, filter))
                continue;
            if (string.IsNullOrEmpty(entry.RawLine))
                continue;
            displayEntries.Add(
                new DisplayLogEntry(
                    $"{index}:{entry.RawLine}",
                    entry.RawLine,
                    _format_battle_entry_bbcode(entry)
                )
            );
        }

        return displayEntries;
    }

    private static bool _matches_battle_filter(
        BattleLogCategory category,
        BattleLogFilterKind filter
    )
    {
        return filter switch
        {
            BattleLogFilterKind.Damage => category == BattleLogCategory.Damage,
            BattleLogFilterKind.Status => category == BattleLogCategory.Status,
            BattleLogFilterKind.Action => category == BattleLogCategory.Action,
            _ => true,
        };
    }

    private static string _format_battle_entry_bbcode(BattleObservedLogEntry entry)
    {
        string bodyColorHex = _resolve_battle_entry_color_hex(entry);
        if (!string.IsNullOrEmpty(entry.TuPrefix))
        {
            int separatorLength = entry.RawLine.Length - entry.TuPrefix.Length - entry.Text.Length;
            string separator = separatorLength > 0
                ? entry.RawLine.Substring(entry.TuPrefix.Length, separatorLength)
                : "";
            return $"[color={ColorHexTuPrefix}]{_escape_bbcode(entry.TuPrefix)}[/color]{separator}[color={bodyColorHex}]{_escape_bbcode(entry.Text)}[/color]";
        }
        return $"[color={bodyColorHex}]{_escape_bbcode(entry.Text)}[/color]";
    }

    private static string _resolve_battle_entry_color_hex(BattleObservedLogEntry entry)
    {
        switch (entry.Category)
        {
            case BattleLogCategory.Damage:
                return _contains_any(entry.Text, CritDamageToneKeywords)
                    ? ColorHexCritDamage
                    : ColorHexDamage;
            case BattleLogCategory.Status:
                if (_contains_any(entry.Text, HealShieldToneKeywords))
                    return ColorHexHealShield;
                return _contains_any(entry.Text, DebuffToneKeywords)
                    ? ColorHexDebuff
                    : ColorHexStatus;
            case BattleLogCategory.Action:
                return ColorHexAction;
            default:
                return ColorHexSystem;
        }
    }

    private static bool _contains_any(string text, string[] keywords)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        for (int index = 0; index < keywords.Length; index++)
        {
            if (text.Contains(keywords[index], StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static string _escape_bbcode(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        if (text.IndexOf('[') < 0 && text.IndexOf(']') < 0)
            return text;
        var builder = new StringBuilder(text.Length + 8);
        for (int index = 0; index < text.Length; index++)
        {
            char ch = text[index];
            if (ch == '[')
                builder.Append("[lb]");
            else if (ch == ']')
                builder.Append("[rb]");
            else
                builder.Append(ch);
        }
        return builder.ToString();
    }

    private static bool _is_prefix_of(
        IReadOnlyList<BattleObservedLogEntry> previous,
        IReadOnlyList<BattleObservedLogEntry> current
    )
    {
        if (previous == null || current == null || previous.Count > current.Count)
            return false;
        for (int index = 0; index < previous.Count; index++)
        {
            if (previous[index] != current[index])
                return false;
        }
        return true;
    }

    private void _sync_entries(
        string source_id,
        string title_text,
        string meta_text,
        string empty_text,
        List<DisplayLogEntry> display_entries,
        bool replace_feed = false,
        bool preserve_scroll_if_not_following = true,
        bool mark_unread_on_change = true
    )
    {
        title_label.Text = title_text;
        meta_label.Text = meta_text;
        int entryCount = display_entries.Count;
        string lastEntryKey = _get_last_entry_key(display_entries);
        bool sourceReset = source_id != _feed_source_id;
        bool changed = false;
        bool rebuilt = false;

        if (sourceReset)
        {
            _follow_bottom = true;
            _has_unread_below = false;
            _pending_restore_scroll_value = -1.0;
        }
        else if (!_pending_scroll_to_bottom && !_is_collapsed)
        {
            _follow_bottom = _is_vscroll_near_bottom();
        }

        double savedScrollValue =
            _log_vscroll_bar != null && GodotObject.IsInstanceValid(_log_vscroll_bar)
                ? _log_vscroll_bar.Value
                : 0.0;
        bool hadNewEntries = entryCount > _feed_entry_count
            || (entryCount > 0 && lastEntryKey != _feed_last_entry_key);

        _suppress_scroll_tracking = true;
        try
        {
            if (sourceReset)
            {
                _reset_feed(source_id);
                _rebuild_feed(display_entries, empty_text);
                changed = true;
                rebuilt = true;
            }
            else if (replace_feed || entryCount < _feed_entry_count || (_feed_entry_count == 0 && entryCount > 0))
            {
                _rebuild_feed(display_entries, empty_text);
                changed = true;
                rebuilt = true;
            }
            else if (entryCount == _feed_entry_count && lastEntryKey != _feed_last_entry_key)
            {
                _rebuild_feed(display_entries, empty_text);
                changed = true;
                rebuilt = true;
            }
            else if (entryCount > _feed_entry_count)
            {
                for (int index = _feed_entry_count; index < entryCount; index++)
                    _append_entry(display_entries[index]);
                _feed_entry_count = entryCount;
                _feed_last_entry_key = lastEntryKey;
                changed = true;
            }
        }
        finally
        {
            _suppress_scroll_tracking = false;
        }

        if (!changed)
            return;

        if (entryCount == 0)
        {
            _follow_bottom = true;
            _has_unread_below = false;
            _pending_restore_scroll_value = -1.0;
            _refresh_jump_to_bottom_button();
            return;
        }

        if (_follow_bottom || sourceReset)
        {
            _has_unread_below = false;
            _pending_restore_scroll_value = -1.0;
            _pending_scroll_to_bottom = true;
            CallDeferred(MethodName._scroll_to_bottom);
        }
        else
        {
            if (mark_unread_on_change && hadNewEntries)
                _has_unread_below = true;
            if (rebuilt && preserve_scroll_if_not_following)
            {
                _pending_restore_scroll_value = savedScrollValue;
                CallDeferred(MethodName._apply_pending_scroll_restore);
            }
        }
        _refresh_jump_to_bottom_button();
    }

    private void _reset_feed(string source_id = "")
    {
        _feed_source_id = source_id;
        _feed_entry_count = 0;
        _feed_last_entry_key = "";
        _has_rendered_entries = false;
        _rendered_bbcode_buffer.Clear();
        log_output?.Clear();
    }

    private void _rebuild_feed(List<DisplayLogEntry> display_entries, string empty_text)
    {
        if (log_output == null)
            return;

        log_output.Clear();
        _has_rendered_entries = false;
        _rendered_bbcode_buffer.Clear();
        if (display_entries.Count == 0)
        {
            if (!string.IsNullOrEmpty(empty_text))
            {
                string emptyBbcode = $"[color={ColorHexMuted}]{_escape_bbcode(empty_text)}[/color]";
                log_output.AppendText(emptyBbcode);
                _rendered_bbcode_buffer.Append(emptyBbcode);
            }
            _feed_entry_count = 0;
            _feed_last_entry_key = "";
            return;
        }

        foreach (DisplayLogEntry entry in display_entries)
            _append_entry(entry);
        _feed_entry_count = display_entries.Count;
        _feed_last_entry_key = _get_last_entry_key(display_entries);
    }

    private void _append_entry(DisplayLogEntry entry)
    {
        if (log_output == null || string.IsNullOrEmpty(entry.PlainText))
            return;
        if (_has_rendered_entries)
        {
            log_output.Newline();
            _rendered_bbcode_buffer.Append('\n');
        }
        string bbcode = !string.IsNullOrEmpty(entry.BbcodeText)
            ? entry.BbcodeText
            : _escape_bbcode(entry.PlainText);
        log_output.AppendText(bbcode);
        _rendered_bbcode_buffer.Append(bbcode);
        _has_rendered_entries = true;
    }

    private static string _get_last_entry_key(List<DisplayLogEntry> display_entries)
    {
        if (display_entries.Count == 0)
            return "";
        return display_entries[^1].Key;
    }

    private static string _shorten_time_text(string time_text)
    {
        if (!string.IsNullOrEmpty(time_text) && time_text.Length >= 19)
            return time_text.Substring(11);
        return !string.IsNullOrEmpty(time_text) ? time_text : "--:--:--";
    }

    private static string _build_runtime_log_meta_tooltip(
        string scope_text,
        string status_text,
        string virtual_path,
        int entry_count,
        int buffer_limit
    )
    {
        var lines = new List<string>
        {
            $"区域：{scope_text}",
            $"可见记录：{entry_count}/{buffer_limit} 条",
        };
        if (!string.IsNullOrEmpty(status_text))
            lines.Add($"状态：{status_text}");
        return string.Join("\n", lines);
    }

    private static string _build_default_battle_meta_text()
    {
        return $"上限 {BattleState.LogEntryLimit} 条 / {BattleState.LogTextByteLimit / (1024 * 1024)} MiB";
    }

    private static string _get_filter_display_name(BattleLogFilterKind filter) =>
        filter switch
        {
            BattleLogFilterKind.Damage => "伤害",
            BattleLogFilterKind.Status => "状态",
            BattleLogFilterKind.Action => "行动",
            _ => "全部",
        };

    private static string _format_battle_phase_display(BattlePhaseKind phase) =>
        phase switch
        {
            BattlePhaseKind.TimelineRunning => "时间轴推进中",
            BattlePhaseKind.UnitActing => "单位行动中",
            BattlePhaseKind.ChoosingFacing => "选择朝向",
            BattlePhaseKind.ChoosingBonusStep => "选择撤步",
            BattlePhaseKind.BattleEnded => "战斗已结束",
            _ => "战斗进行中",
        };

    private void _on_log_output_resized()
    {
        if (_is_collapsed || log_output == null || !GodotObject.IsInstanceValid(log_output))
            return;
        if (_follow_bottom || _pending_scroll_to_bottom)
        {
            _pending_scroll_to_bottom = true;
            CallDeferred(MethodName._scroll_to_bottom);
            return;
        }
        if (
            !_is_log_scrollable()
            && _log_vscroll_bar != null
            && GodotObject.IsInstanceValid(_log_vscroll_bar)
        )
        {
            _suppress_scroll_tracking = true;
            try
            {
                _log_vscroll_bar.Value = _log_vscroll_bar.MinValue;
            }
            finally
            {
                _suppress_scroll_tracking = false;
            }
            _follow_bottom = true;
            _has_unread_below = false;
            _refresh_jump_to_bottom_button();
        }
    }

    private void _scroll_to_bottom()
    {
        _pending_scroll_to_bottom = false;
        if (log_output == null || !GodotObject.IsInstanceValid(log_output))
            return;

        float visibleHeight = log_output.Size.Y;
        if (_is_collapsed || !log_output.IsVisibleInTree() || visibleHeight <= 1.0f)
        {
            if (_log_vscroll_bar != null && GodotObject.IsInstanceValid(_log_vscroll_bar))
            {
                _suppress_scroll_tracking = true;
                try
                {
                    _log_vscroll_bar.Value = _log_vscroll_bar.MinValue;
                }
                finally
                {
                    _suppress_scroll_tracking = false;
                }
            }
            return;
        }

        _suppress_scroll_tracking = true;
        try
        {
            int contentHeight = log_output.GetContentHeight();
            if (_log_vscroll_bar != null && GodotObject.IsInstanceValid(_log_vscroll_bar))
            {
                double barScrollableMax = Math.Max(
                    _log_vscroll_bar.MaxValue - _log_vscroll_bar.Page,
                    _log_vscroll_bar.MinValue
                );
                bool barOverflows =
                    _log_vscroll_bar.Visible
                    && _log_vscroll_bar.Page > 1.0
                    && barScrollableMax > _log_vscroll_bar.MinValue + 0.5;
                bool contentOverflows = contentHeight > visibleHeight + 1.0f;

                if (!barOverflows && !contentOverflows)
                {
                    _log_vscroll_bar.Value = _log_vscroll_bar.MinValue;
                }
                else
                {
                    double rawBottom = barOverflows
                        ? barScrollableMax
                        : Math.Max(contentHeight - visibleHeight, _log_vscroll_bar.MinValue);
                    _log_vscroll_bar.Value = _snap_scroll_to_clean_top_line(
                        rawBottom,
                        barScrollableMax,
                        visibleHeight
                    );
                }
            }
        }
        finally
        {
            _suppress_scroll_tracking = false;
        }
        _follow_bottom = true;
        _has_unread_below = false;
        _refresh_jump_to_bottom_button();
    }

    private double _snap_scroll_to_clean_top_line(
        double rawBottomScroll,
        double barScrollableMax,
        float visibleHeight
    )
    {
        if (log_output == null || _log_vscroll_bar == null)
            return rawBottomScroll;
        int lineCount = log_output.GetLineCount();
        if (lineCount <= 1)
            return rawBottomScroll;
        int contentHeight = log_output.GetContentHeight();
        double minScrollToKeepBottomVisible = Math.Max(
            contentHeight - visibleHeight,
            _log_vscroll_bar.MinValue
        );
        // Find the first line whose top offset sits at or just past the minimum scroll
        // needed to keep the final line visible, so the top visible line is never sliced in half.
        for (int line = 0; line < lineCount; line++)
        {
            double lineTop = log_output.GetLineOffset(line);
            if (lineTop >= minScrollToKeepBottomVisible - 0.5)
            {
                double snapped = Math.Clamp(
                    Math.Max(lineTop - 2.0, _log_vscroll_bar.MinValue),
                    _log_vscroll_bar.MinValue,
                    barScrollableMax
                );
                if (barScrollableMax - snapped <= StickyBottomThresholdPx - 1.0)
                    return snapped;
                break;
            }
        }
        return rawBottomScroll;
    }

    private void _apply_pending_scroll_restore()
    {
        double targetValue = _pending_restore_scroll_value;
        _pending_restore_scroll_value = -1.0;
        if (targetValue < 0.0 || _follow_bottom)
            return;
        if (_log_vscroll_bar == null || !GodotObject.IsInstanceValid(_log_vscroll_bar))
            return;
        double maxScroll = Math.Max(
            _log_vscroll_bar.MaxValue - _log_vscroll_bar.Page,
            _log_vscroll_bar.MinValue
        );
        _suppress_scroll_tracking = true;
        try
        {
            _log_vscroll_bar.Value = Math.Clamp(
                targetValue,
                _log_vscroll_bar.MinValue,
                maxScroll
            );
        }
        finally
        {
            _suppress_scroll_tracking = false;
        }
        if (_is_vscroll_near_bottom())
        {
            _follow_bottom = true;
            _has_unread_below = false;
        }
        _refresh_jump_to_bottom_button();
    }

    private void _apply_static_skin()
    {
        _ensure_header_divider();
        _apply_panel_opacity(OpacityLevels[_opacity_level_index]);
        title_label.AddThemeColorOverride("font_color", TitleGold);
        title_label.AddThemeColorOverride("font_shadow_color", LogTextShadow);
        title_label.AddThemeConstantOverride("shadow_offset_x", 1);
        title_label.AddThemeConstantOverride("shadow_offset_y", 1);
        meta_label.MouseFilter = MouseFilterEnum.Pass;
        meta_label.AddThemeColorOverride("font_color", TextMuted);
        _apply_header_button_skin();
        log_output.BbcodeEnabled = true;
        log_output.HintUnderlined = false;
        log_output.FitContent = false;
        var logAreaPadding = new StyleBoxEmpty
        {
            ContentMarginLeft = 2,
            ContentMarginRight = 4,
            ContentMarginTop = 4,
            ContentMarginBottom = 22,
        };
        log_output.AddThemeStyleboxOverride("normal", logAreaPadding);
        log_output.AddThemeStyleboxOverride("focus", logAreaPadding);
        log_output.AddThemeColorOverride("default_color", TextPrimary);
        log_output.AddThemeColorOverride("font_shadow_color", LogTextShadow);
        log_output.AddThemeConstantOverride("shadow_offset_x", 1);
        log_output.AddThemeConstantOverride("shadow_offset_y", 1);
        log_output.ScrollActive = true;
        collapse_button.Text = CollapseButtonTextExpanded;
        _apply_filter_bar_skin();
        _apply_jump_button_skin();
        ApplyLayoutScale(1.0f);
    }

    private void _ensure_header_divider()
    {
        if (layout == null || log_output == null || _header_divider != null)
            return;
        _header_divider_style = new StyleBoxFlat
        {
            BgColor = HeaderDividerColor,
            ContentMarginTop = 1.0f,
            ContentMarginBottom = 0.0f,
        };
        _header_divider = new HSeparator
        {
            Name = "HeaderDivider",
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = !_is_collapsed,
        };
        _header_divider.AddThemeStyleboxOverride("separator", _header_divider_style);
        layout.AddChild(_header_divider);
        layout.MoveChild(_header_divider, log_output.GetIndex());
    }

    private void _apply_header_button_skin()
    {
        _header_chip_normal_style = _build_chip_style(FilterNormalFill, FilterNormalBorder, 7, 2);
        _header_chip_hover_style = _build_chip_style(FilterHoverFill, FilterHoverBorder, 7, 2);
        _header_chip_pressed_style = _build_chip_style(FilterActiveFill, FilterActiveBorder, 7, 2);

        _capsule_btn_normal_style = _build_capsule_button_style(CapsuleFillNormal, Colors.Transparent, 6, 2);
        _capsule_btn_hover_style = _build_capsule_button_style(CapsuleFillHover, FilterHoverBorder, 6, 2);
        _capsule_btn_pressed_style = _build_capsule_button_style(CapsuleFillPressed, FilterActiveBorder, 6, 2);

        foreach (Button button in new[] { timestamp_toggle_button, opacity_button, collapse_button })
        {
            if (button == null)
                continue;
            button.FocusMode = FocusModeEnum.None;
            button.MouseDefaultCursorShape = CursorShape.PointingHand;
            button.AddThemeStyleboxOverride("normal", _header_chip_normal_style);
            button.AddThemeStyleboxOverride("hover", _header_chip_hover_style);
            button.AddThemeStyleboxOverride("pressed", _header_chip_pressed_style);
            button.AddThemeStyleboxOverride("hover_pressed", _header_chip_pressed_style);
            button.AddThemeColorOverride("font_color", TextPrimary);
            button.AddThemeColorOverride("font_hover_color", JumpButtonAccentText);
            button.AddThemeColorOverride("font_pressed_color", JumpButtonAccentText);
            button.AddThemeColorOverride("font_hover_pressed_color", JumpButtonAccentText);
        }
        _sync_collapse_button_skin();
        if (timestamp_toggle_button != null)
        {
            timestamp_toggle_button.ToggleMode = true;
            _sync_timestamp_toggle_button();
        }
    }

    private void _sync_collapse_button_skin()
    {
        if (collapse_button == null || !GodotObject.IsInstanceValid(collapse_button))
            return;
        if (_is_collapsed)
        {
            if (_capsule_btn_normal_style != null)
                collapse_button.AddThemeStyleboxOverride("normal", _capsule_btn_normal_style);
            if (_capsule_btn_hover_style != null)
                collapse_button.AddThemeStyleboxOverride("hover", _capsule_btn_hover_style);
            if (_capsule_btn_pressed_style != null)
            {
                collapse_button.AddThemeStyleboxOverride("pressed", _capsule_btn_pressed_style);
                collapse_button.AddThemeStyleboxOverride("hover_pressed", _capsule_btn_pressed_style);
            }
            collapse_button.AddThemeColorOverride("font_color", CapsuleTextColor);
        }
        else
        {
            if (_header_chip_normal_style != null)
                collapse_button.AddThemeStyleboxOverride("normal", _header_chip_normal_style);
            if (_header_chip_hover_style != null)
                collapse_button.AddThemeStyleboxOverride("hover", _header_chip_hover_style);
            if (_header_chip_pressed_style != null)
            {
                collapse_button.AddThemeStyleboxOverride("pressed", _header_chip_pressed_style);
                collapse_button.AddThemeStyleboxOverride("hover_pressed", _header_chip_pressed_style);
            }
            collapse_button.AddThemeColorOverride("font_color", TextPrimary);
        }
    }

    private void _apply_filter_bar_skin()
    {
        if (filter_bar != null)
            filter_bar.Visible = false;
        StyleBoxFlat normalStyle = _build_chip_style(FilterNormalFill, FilterNormalBorder, 4, 2);
        StyleBoxFlat hoverStyle = _build_chip_style(FilterHoverFill, FilterHoverBorder, 4, 2);
        StyleBoxFlat activeStyle = _build_chip_style(FilterActiveFill, FilterActiveBorder, 4, 2);

        Button[] buttons =
        {
            filter_all_button,
            filter_damage_button,
            filter_status_button,
            filter_action_button,
        };
        foreach (Button button in buttons)
        {
            if (button == null)
                continue;
            button.ToggleMode = true;
            button.FocusMode = FocusModeEnum.None;
            button.MouseFilter = MouseFilterEnum.Stop;
            button.CustomMinimumSize = Vector2.Zero;
            button.AddThemeStyleboxOverride("normal", normalStyle);
            button.AddThemeStyleboxOverride("hover", hoverStyle);
            button.AddThemeStyleboxOverride("pressed", activeStyle);
            button.AddThemeStyleboxOverride("hover_pressed", activeStyle);
            button.AddThemeColorOverride("font_color", TextMuted);
            button.AddThemeColorOverride("font_hover_color", TextPrimary);
            button.AddThemeColorOverride("font_pressed_color", TextPrimary);
            button.AddThemeColorOverride("font_hover_pressed_color", TextPrimary);
        }
        _sync_filter_button_states();
    }

    private void _apply_filter_button_font_size(int fontSize)
    {
        filter_all_button?.AddThemeFontSizeOverride("font_size", fontSize);
        filter_damage_button?.AddThemeFontSizeOverride("font_size", fontSize);
        filter_status_button?.AddThemeFontSizeOverride("font_size", fontSize);
        filter_action_button?.AddThemeFontSizeOverride("font_size", fontSize);
    }

    private void _apply_jump_button_skin()
    {
        if (jump_to_bottom_button == null)
            return;
        jump_to_bottom_button.Visible = false;
        jump_to_bottom_button.FocusMode = FocusModeEnum.None;
        jump_to_bottom_button.MouseFilter = MouseFilterEnum.Stop;
        jump_to_bottom_button.Text = JumpButtonTextScrollBottom;
        jump_to_bottom_button.AddThemeStyleboxOverride(
            "normal",
            _build_chip_style(JumpButtonFill, JumpButtonBorder, 8, 3)
        );
        jump_to_bottom_button.AddThemeStyleboxOverride(
            "hover",
            _build_chip_style(JumpButtonHoverFill, FilterActiveBorder, 8, 3)
        );
        jump_to_bottom_button.AddThemeStyleboxOverride(
            "pressed",
            _build_chip_style(FilterActiveFill, FilterActiveBorder, 8, 3)
        );
        jump_to_bottom_button.AddThemeColorOverride("font_color", TextPrimary);
        jump_to_bottom_button.AddThemeColorOverride("font_hover_color", JumpButtonAccentText);
    }

    private static StyleBoxFlat _build_log_panel_style(float opacityLevel, bool collapsed)
    {
        float clamped = Mathf.Clamp(opacityLevel, 0.0f, 1.0f);
        Color borderBase = collapsed ? PanelBorderCollapsed : PanelBorderExpanded;
        return new StyleBoxFlat
        {
            BgColor = new Color(
                PanelFill.R,
                PanelFill.G,
                PanelFill.B,
                PanelFill.A * clamped
            ),
            BorderColor = new Color(
                borderBase.R,
                borderBase.G,
                borderBase.B,
                borderBase.A * clamped
            ),
            BorderWidthLeft = PanelBorderWidth,
            BorderWidthRight = PanelBorderWidth,
            BorderWidthTop = collapsed ? PanelBorderWidth : PanelExpandedTopBorderWidth,
            BorderWidthBottom = PanelBorderWidth,
            CornerRadiusTopLeft = PanelCornerRadius,
            CornerRadiusTopRight = PanelCornerRadius,
            CornerRadiusBottomLeft = PanelCornerRadius,
            CornerRadiusBottomRight = PanelCornerRadius,
            ShadowColor = new Color(0.0f, 0.0f, 0.0f, PanelShadowBaseAlpha * clamped),
            ShadowSize = collapsed ? PanelCollapsedShadowSize : PanelExpandedShadowSize,
            ShadowOffset = new Vector2(0.0f, collapsed ? 3.0f : 4.0f),
            AntiAliasing = true,
        };
    }

    private static StyleBoxFlat _build_capsule_button_style(
        Color fill,
        Color border,
        int padHorizontal,
        int padVertical
    )
    {
        bool hasBorder = border.A > 0.01f;
        return new StyleBoxFlat
        {
            BgColor = fill,
            BorderColor = border,
            BorderWidthLeft = hasBorder ? 1 : 0,
            BorderWidthRight = hasBorder ? 1 : 0,
            BorderWidthTop = hasBorder ? 1 : 0,
            BorderWidthBottom = hasBorder ? 1 : 0,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ContentMarginLeft = padHorizontal,
            ContentMarginRight = padHorizontal,
            ContentMarginTop = padVertical,
            ContentMarginBottom = padVertical,
            AntiAliasing = true,
        };
    }

    private static StyleBoxFlat _build_chip_style(
        Color fill,
        Color border,
        int padHorizontal,
        int padVertical
    )
    {
        return new StyleBoxFlat
        {
            BgColor = fill,
            BorderColor = border,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ContentMarginLeft = padHorizontal,
            ContentMarginRight = padHorizontal,
            ContentMarginTop = padVertical,
            ContentMarginBottom = padVertical,
            AntiAliasing = true,
        };
    }

    private static IReadOnlyList<object> PlainList(
        IReadOnlyDictionary<string, object> values,
        string key
    )
    {
        return TryReadPlain(values, key, out object value)
            && value is IReadOnlyList<object> items
                ? items
                : Array.Empty<object>();
    }

    private static string PlainString(
        IReadOnlyDictionary<string, object> values,
        string key,
        string defaultValue
    )
    {
        return TryReadPlain(values, key, out object value) && value is string text
            ? text
            : defaultValue;
    }

    private static int PlainInt(
        IReadOnlyDictionary<string, object> values,
        string key,
        int defaultValue
    )
    {
        return TryReadPlain(values, key, out object value) && value is int number
            ? number
            : defaultValue;
    }

    private static IEnumerable<IReadOnlyDictionary<string, object>> ReadPlainDictionaryItems(
        IReadOnlyList<object> items
    )
    {
        if (items == null)
            yield break;
        foreach (object item in items)
        {
            if (item is IReadOnlyDictionary<string, object> dictionary)
                yield return dictionary;
        }
    }

    private static bool TryReadPlain(
        IReadOnlyDictionary<string, object> values,
        string key,
        out object value
    )
    {
        value = null;
        return values != null
            && values.TryGetValue(key, out value)
            && value != null;
    }
}
