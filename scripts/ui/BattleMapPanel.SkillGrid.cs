using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleMapPanel
{
    private const string SKILL_ICON_GRAYSCALE_SHADER =
        "res://assets/shaders/skill_icon_grayscale.gdshader";
    private const int SKILL_COST_STRIP_HEIGHT = 14;
    private static readonly Color SKILL_ICON_COOLDOWN_MODULATE = new(0.52f, 0.64f, 0.82f, 0.86f);
    private static readonly Color SKILL_ICON_INSUFFICIENT_RESOURCE_MODULATE = new(0.76f, 0.54f, 0.48f, 0.86f);
    private static readonly Color SKILL_ICON_USES_EXHAUSTED_MODULATE = new(0.36f, 0.36f, 0.38f, 0.72f);
    private static readonly Color SKILL_ICON_CONDITION_MODULATE = new(0.54f, 0.57f, 0.63f, 0.80f);

    private static readonly Color SKILL_BUSY_DIM_MODULATE = new(0.76f, 0.78f, 0.84f, 0.88f);
    private static readonly Color SKILL_BUFFERED_BORDER = new(0.42f, 0.88f, 1.0f, 1.0f);
    private static readonly BattleHudSkillCategory[] SkillCategoryDisplayOrder =
    {
        BattleHudSkillCategory.Weapon,
        BattleHudSkillCategory.Profession,
        BattleHudSkillCategory.Equipment,
        BattleHudSkillCategory.Temporary,
    };

    private readonly List<TextureRect> _skill_icon_nodes = new();
    private readonly Dictionary<int, PanelContainer> _skill_slot_panels_by_index = new();
    private readonly Dictionary<int, BattleHudSkillSlotSnapshot> _skill_slot_snapshots_by_index = new();
    private string _last_skill_grid_signature = "";
    private string _last_skill_category_tabs_signature = "";
    private IReadOnlyList<BattleHudSkillSlotSnapshot> _skill_all_slots =
        Array.Empty<BattleHudSkillSlotSnapshot>();
    private BattleHudSkillCategory? _active_skill_category;
    private int _non_empty_skill_category_count;
    private bool _skill_navigation_allowed = true;
    private bool _skill_grid_busy;
    private int _buffered_skill_slot_index = -1;
    private string _skill_grid_unit_id = "";
    private string _skill_selected_entry_id = "";
    private HBoxContainer _skill_category_tabs;

    private void _rebuild_skill_grid(
        IReadOnlyList<BattleHudSkillSlotSnapshot> slots,
        string activeUnitId = ""
    )
    {
        _skill_all_slots = slots ?? Array.Empty<BattleHudSkillSlotSnapshot>();
        if (_skill_grid_unit_id != activeUnitId)
        {
            _skill_grid_unit_id = activeUnitId;
            _active_skill_category = null;
            _skill_selected_entry_id = "";
            if (skill_grid?.GetParent() is ScrollContainer unitScroll)
                unitScroll.ScrollVertical = 0;
        }

        BattleHudSkillSlotSnapshot selected = _skill_all_slots.FirstOrDefault(
            slot => slot != null && !slot.IsEmpty && slot.IsSelected
        );
        string selectedEntry = selected?.SkillEntryId ?? "";
        int scrollTargetIndex = -1;
        if (selectedEntry.Length > 0 && selectedEntry != _skill_selected_entry_id)
        {
            if (
                _active_skill_category.HasValue
                && selected.SkillCategory != _active_skill_category.Value
            )
            {
                _active_skill_category = null;
            }
            scrollTargetIndex = selected.Index;
        }
        _skill_selected_entry_id = selectedEntry;

        _render_skill_grid();

        if (scrollTargetIndex >= 0)
            CallDeferred(MethodName._scroll_skill_slot_into_view, scrollTargetIndex);
    }

    private void SetSkillNavigationVisible(bool visible)
    {
        if (_skill_navigation_allowed == visible)
            return;
        _skill_navigation_allowed = visible;
        bool visibilityChanged = _sync_skill_category_tabs_visibility();
        if (visibilityChanged)
            _update_hud_layout();
    }

    private void SyncSkillGridBusyVisualState(bool busy, int bufferedSlotIndex = -1)
    {
        int normalizedBuffered = busy ? bufferedSlotIndex : -1;
        if (_skill_grid_busy == busy && _buffered_skill_slot_index == normalizedBuffered)
            return;
        _skill_grid_busy = busy;
        _buffered_skill_slot_index = normalizedBuffered;

        if (busy && normalizedBuffered >= 0)
        {
            BattleHudSkillSlotSnapshot bufferedSlot = _skill_all_slots.FirstOrDefault(
                slot => slot != null && !slot.IsEmpty && slot.Index == normalizedBuffered
            );
            if (
                bufferedSlot != null
                && _active_skill_category.HasValue
                && bufferedSlot.SkillCategory != _active_skill_category.Value
            )
            {
                _active_skill_category = null;
                _render_skill_grid();
            }
            CallDeferred(MethodName._scroll_skill_slot_into_view, normalizedBuffered);
        }

        _apply_skill_grid_busy_visuals();
    }

    private void _render_skill_grid()
    {
        _ensure_skill_category_tabs();

        var categoryCounts = new Dictionary<BattleHudSkillCategory, int>(4);
        int totalSkillCount = 0;
        foreach (BattleHudSkillSlotSnapshot slot in _skill_all_slots)
        {
            if (slot == null || slot.IsEmpty)
                continue;
            totalSkillCount++;
            categoryCounts[slot.SkillCategory] =
                categoryCounts.TryGetValue(slot.SkillCategory, out int count) ? count + 1 : 1;
        }

        _non_empty_skill_category_count = categoryCounts.Count;
        if (
            _active_skill_category.HasValue
            && (
                _non_empty_skill_category_count <= 1
                || !categoryCounts.TryGetValue(_active_skill_category.Value, out int activeCount)
                || activeCount <= 0
            )
        )
        {
            _active_skill_category = null;
        }

        bool tabsVisibilityChanged = _refresh_skill_category_tabs(totalSkillCount, categoryCounts);

        IReadOnlyList<BattleHudSkillSlotSnapshot> slots = _skill_all_slots
            .Where(
                slot =>
                    slot != null
                    && !slot.IsEmpty
                    && (!_active_skill_category.HasValue || slot.SkillCategory == _active_skill_category.Value)
            )
            .ToArray();

        // Rebuilding slot nodes (panels + margins + glyphs + labels + styleboxes)
        // on every battle snapshot apply is expensive. Skip teardown+recreate when
        // the render-affecting data is identical to the last build.
        string signature = _build_skill_grid_signature(slots, _active_skill_category);
        if (skill_grid.GetChildCount() == slots.Count && signature == _last_skill_grid_signature)
        {
            _apply_skill_grid_busy_visuals();
            if (tabsVisibilityChanged)
                _update_hud_layout();
            return;
        }
        _last_skill_grid_signature = signature;

        ClearSkillIconPresentationBindings();
        _skill_slot_panels_by_index.Clear();
        _skill_slot_snapshots_by_index.Clear();
        _clear_container(skill_grid);
        foreach (BattleHudSkillSlotSnapshot slot in slots)
        {
            // Keep canonical command indices stable without presenting unused placeholders.
            if (!slot.IsEmpty)
            {
                PanelContainer slotPanel = _create_skill_slot(slot);
                skill_grid.AddChild(slotPanel);
                _skill_slot_panels_by_index[slot.Index] = slotPanel;
                _skill_slot_snapshots_by_index[slot.Index] = slot;
            }
        }
        _update_skill_grid_columns();
        _apply_skill_grid_busy_visuals();
        if (tabsVisibilityChanged)
            _update_hud_layout();
    }

    private void _ensure_skill_category_tabs()
    {
        if (_skill_category_tabs != null || skill_grid == null)
            return;
        _skill_category_tabs = new HBoxContainer
        {
            Name = "SkillCategoryTabs",
            Alignment = BoxContainer.AlignmentMode.Begin,
            Visible = false,
            MouseFilter = MouseFilterEnum.Pass,
        };
        _skill_category_tabs.AddThemeConstantOverride("separation", 4);
        Node scroll = skill_grid.GetParent();
        Node layout = scroll?.GetParent();
        if (layout == null)
            return;
        layout.AddChild(_skill_category_tabs);
        layout.MoveChild(_skill_category_tabs, scroll.GetIndex());
    }

    private bool _sync_skill_category_tabs_visibility()
    {
        if (_skill_category_tabs == null)
            return false;
        bool shouldBeVisible = _skill_navigation_allowed && _non_empty_skill_category_count >= 2;
        if (_skill_category_tabs.Visible == shouldBeVisible)
            return false;
        _skill_category_tabs.Visible = shouldBeVisible;
        return true;
    }

    private bool _refresh_skill_category_tabs(
        int totalSkillCount,
        IReadOnlyDictionary<BattleHudSkillCategory, int> categoryCounts
    )
    {
        if (_skill_category_tabs == null)
            return false;
        bool visibilityChanged = _sync_skill_category_tabs_visibility();

        var sigBuilder = new System.Text.StringBuilder();
        sigBuilder.Append(totalSkillCount).Append('|');
        sigBuilder.Append(_active_skill_category.HasValue ? ((int)_active_skill_category.Value).ToString() : "all").Append('|');
        foreach (BattleHudSkillCategory category in SkillCategoryDisplayOrder)
        {
            int count = categoryCounts.TryGetValue(category, out int c) ? c : 0;
            sigBuilder.Append((int)category).Append(':').Append(count).Append(';');
        }
        string tabSignature = sigBuilder.ToString();
        if (tabSignature == _last_skill_category_tabs_signature)
            return visibilityChanged;
        _last_skill_category_tabs_signature = tabSignature;

        _clear_container(_skill_category_tabs);
        if (_non_empty_skill_category_count < 2)
            return visibilityChanged;

        _skill_category_tabs.AddChild(
            _create_skill_category_tab_button(
                "SkillCategoryTab_All",
                $"全部 ({totalSkillCount})",
                null,
                !_active_skill_category.HasValue
            )
        );
        foreach (BattleHudSkillCategory category in SkillCategoryDisplayOrder)
        {
            if (!categoryCounts.TryGetValue(category, out int count) || count <= 0)
                continue;
            string label = $"{_format_skill_category_label(category)} ({count})";
            _skill_category_tabs.AddChild(
                _create_skill_category_tab_button(
                    $"SkillCategoryTab_{category}",
                    label,
                    category,
                    _active_skill_category == category
                )
            );
        }
        return visibilityChanged;
    }

    private Button _create_skill_category_tab_button(
        string name,
        string text,
        BattleHudSkillCategory? category,
        bool isActive
    )
    {
        var button = new Button
        {
            Name = name,
            Text = text,
            FocusMode = FocusModeEnum.None,
            ToggleMode = true,
            ButtonPressed = isActive,
            CustomMinimumSize = new Vector2(0, 20),
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        button.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
        Color normalBg = isActive
            ? BattleUiTheme.CHIP_BG().Lerp(BattleUiTheme.TEXT_ACCENT(), 0.22f)
            : BattleUiTheme.PANEL_BG_DEEP();
        Color normalEdge = isActive
            ? BattleUiTheme.TEXT_ACCENT()
            : BattleUiTheme.PANEL_EDGE_SOFT();
        StyleBoxFlat normalStyle = _build_button_style(normalBg, normalEdge, 3, 1);
        normalStyle.ContentMarginLeft = 7;
        normalStyle.ContentMarginRight = 7;
        normalStyle.ContentMarginTop = 1;
        normalStyle.ContentMarginBottom = 1;
        StyleBoxFlat hoverStyle = _build_button_style(
            normalBg.Lightened(0.08f),
            isActive ? BattleUiTheme.TEXT_ACCENT() : BattleUiTheme.PANEL_EDGE(),
            3,
            1
        );
        hoverStyle.ContentMarginLeft = 7;
        hoverStyle.ContentMarginRight = 7;
        hoverStyle.ContentMarginTop = 1;
        hoverStyle.ContentMarginBottom = 1;
        button.AddThemeStyleboxOverride("normal", normalStyle);
        button.AddThemeStyleboxOverride("hover", hoverStyle);
        button.AddThemeStyleboxOverride("pressed", normalStyle);
        button.AddThemeStyleboxOverride("hover_pressed", hoverStyle);
        Color fontColor = isActive ? BattleUiTheme.TEXT_ACCENT() : BattleUiTheme.TEXT_SECONDARY();
        button.AddThemeColorOverride("font_color", fontColor);
        button.AddThemeColorOverride("font_pressed_color", BattleUiTheme.TEXT_ACCENT());
        button.AddThemeColorOverride("font_hover_color", BattleUiTheme.TEXT_PRIMARY());
        button.AddThemeColorOverride("font_hover_pressed_color", BattleUiTheme.TEXT_ACCENT());
        button.Pressed += () => _select_skill_category(category);
        return button;
    }

    private void _select_skill_category(BattleHudSkillCategory? category)
    {
        if (_active_skill_category == category)
            return;
        _active_skill_category = category;
        if (skill_grid?.GetParent() is ScrollContainer scroll)
            scroll.ScrollVertical = 0;
        _render_skill_grid();
        _update_hud_layout();
    }

    private static string _format_skill_category_label(BattleHudSkillCategory category) =>
        category switch
        {
            BattleHudSkillCategory.Weapon => "武器",
            BattleHudSkillCategory.Profession => "职业",
            BattleHudSkillCategory.Equipment => "装备",
            BattleHudSkillCategory.Temporary => "临时",
            _ => "职业",
        };

    private void _scroll_skill_slot_into_view(int slotIndex)
    {
        if (!IsInsideTree() || IsQueuedForDeletion() || skill_grid == null)
            return;
        if (skill_grid.GetParent() is not ScrollContainer scroll)
            return;
        if (
            !_skill_slot_panels_by_index.TryGetValue(slotIndex, out PanelContainer slotPanel)
            || !GodotObject.IsInstanceValid(slotPanel)
            || !slotPanel.IsInsideTree()
        )
            return;
        float viewHeight = scroll.Size.Y;
        if (viewHeight <= 0.0f)
            return;
        float slotTop = slotPanel.Position.Y;
        float slotBottom = slotTop + slotPanel.Size.Y;
        float currentTop = scroll.ScrollVertical;
        float currentBottom = currentTop + viewHeight;
        if (slotTop < currentTop)
            scroll.ScrollVertical = Mathf.Max(0, Mathf.FloorToInt(slotTop));
        else if (slotBottom > currentBottom)
            scroll.ScrollVertical = Mathf.Max(0, Mathf.CeilToInt(slotBottom - viewHeight));
    }

    private void _apply_skill_grid_busy_visuals()
    {
        foreach (KeyValuePair<int, PanelContainer> entry in _skill_slot_panels_by_index)
        {
            PanelContainer panel = entry.Value;
            if (!GodotObject.IsInstanceValid(panel))
                continue;
            int slotIndex = entry.Key;
            bool isBuffered = _skill_grid_busy && slotIndex == _buffered_skill_slot_index;
            panel.Modulate = !_skill_grid_busy || isBuffered
                ? Colors.White
                : SKILL_BUSY_DIM_MODULATE;

            if (_skill_slot_snapshots_by_index.TryGetValue(slotIndex, out BattleHudSkillSlotSnapshot slot))
            {
                StyleBoxFlat style = isBuffered
                    ? _build_panel_style(
                        BattleUiTheme.PANEL_BG_ALT(),
                        SKILL_BUFFERED_BORDER,
                        BattleUiTheme.PANEL_RADIUS_TINY(),
                        2,
                        new Color(0, 0, 0, 0)
                    )
                    : _build_skill_slot_style(slot, _resolve_disabled_category(slot));
                panel.AddThemeStyleboxOverride("panel", style);
            }

            Control overlay = panel.GetNodeOrNull<Control>("SlotOverlay");
            if (overlay == null)
                continue;
            Control existingBadge = overlay.GetNodeOrNull<Control>("BufferedSkillBadge");
            if (isBuffered)
            {
                if (existingBadge == null)
                    overlay.AddChild(_create_buffered_skill_badge());
                else
                    existingBadge.Visible = true;
            }
            else if (existingBadge != null)
            {
                existingBadge.Visible = false;
            }
        }
    }

    private static PanelContainer _create_buffered_skill_badge()
    {
        var badge = new PanelContainer
        {
            Name = "BufferedSkillBadge",
            MouseFilter = MouseFilterEnum.Ignore,
            LayoutMode = 1,
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            GrowHorizontal = GrowDirection.Begin,
            OffsetLeft = -2.0f,
            OffsetRight = -2.0f,
            OffsetTop = 2.0f,
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.22f, 0.30f, 0.95f),
            BorderColor = SKILL_BUFFERED_BORDER,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
            ContentMarginLeft = 3,
            ContentMarginRight = 3,
            ContentMarginTop = 0,
            ContentMarginBottom = 0,
        };
        badge.AddThemeStyleboxOverride("panel", style);
        var label = new Label
        {
            Name = "BufferedSkillLabel",
            Text = "预选",
            MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", 9);
        label.AddThemeColorOverride("font_color", new Color(0.78f, 0.96f, 1.0f, 1.0f));
        badge.AddChild(label);
        return badge;
    }

    private static string _build_skill_grid_signature(
        IReadOnlyList<BattleHudSkillSlotSnapshot> slots,
        BattleHudSkillCategory? activeCategory
    )
    {
        var builder = new System.Text.StringBuilder();
        builder.Append(activeCategory.HasValue ? ((int)activeCategory.Value).ToString() : "all").Append('#');
        foreach (BattleHudSkillSlotSnapshot slot in slots)
        {
            builder.Append(slot.Index).Append('|');
            if (slot.IsEmpty)
            {
                builder.Append("e;");
                continue;
            }
            builder
                .Append(slot.SkillEntryId).Append('|')
                .Append(slot.DisplayName).Append('|')
                .Append(slot.Description).Append('|')
                .Append(slot.DisabledReason).Append('|')
                .Append(slot.SkillLevel).Append('|')
                .Append(slot.IsBattleOnly).Append('|')
                .Append(slot.Tooltip).Append('|')
                .Append(slot.AccentColor).Append('|')
                .Append(slot.ShortName).Append('|')
                .Append(slot.FooterText).Append('|')
                .Append(slot.CompactCostText).Append('|')
                .Append(slot.RemainingUsesText).Append('|')
                .Append((int)slot.DisabledCategory).Append('|')
                .Append((int)slot.SkillCategory).Append('|')
                .Append(slot.IconKey).Append('|')
                .Append(slot.IsSelected ? '1' : '0')
                .Append(slot.IsDisabled ? '1' : '0')
                .Append(slot.Cooldown)
                .Append(';');
        }
        return builder.ToString();
    }

    private void _update_skill_grid_columns()
    {
        if (skill_grid == null)
            return;
        int slotCount = skill_grid.GetChildCount();
        var scroll = skill_grid.GetParent<ScrollContainer>();
        scroll.Visible = slotCount > 0;
        if (slotCount == 0)
        {
            scroll.ScrollVertical = 0;
            scroll.CustomMinimumSize = Vector2.Zero;
            return;
        }
        // Reserve scrollbar width even before overflow so the grid does not
        // oscillate between two and three rows as the scrollbar appears.
        float available = scroll.Size.X - scroll.GetVScrollBar().GetCombinedMinimumSize().X;
        if (available <= 0.0f)
            return;
        int hSeparation = skill_grid.GetThemeConstant("h_separation");
        float cellStride = BattleUiTheme.SKILL_SLOT_SIZE() + hSeparation;
        int columns = Mathf.FloorToInt((available + hSeparation) / cellStride);
        columns = Mathf.Clamp(columns, 1, slotCount);
        if (skill_grid.Columns != columns)
            skill_grid.Columns = columns;
        int rows = (slotCount + columns - 1) / columns;
        int visibleRows = Mathf.Min(rows, 2);
        scroll.CustomMinimumSize = new Vector2(0,
            visibleRows * BattleUiTheme.SKILL_SLOT_SIZE()
            + (visibleRows - 1) * skill_grid.GetThemeConstant("v_separation"));
    }

    private static BattleHudSkillDisabledCategory _resolve_disabled_category(
        BattleHudSkillSlotSnapshot slot
    )
    {
        if (slot == null || slot.IsEmpty || !slot.IsDisabled)
            return BattleHudSkillDisabledCategory.None;
        if (slot.DisabledCategory != BattleHudSkillDisabledCategory.None)
            return slot.DisabledCategory;
        return slot.Cooldown > 0
            ? BattleHudSkillDisabledCategory.Cooldown
            : BattleHudSkillDisabledCategory.ConditionNotMet;
    }

    private PanelContainer _create_skill_slot(BattleHudSkillSlotSnapshot slot)
    {
        bool isEmpty = slot?.IsEmpty != false;
        bool isDisabled = slot?.IsDisabled == true;
        BattleHudSkillDisabledCategory disabledCategory = _resolve_disabled_category(slot);

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(
                BattleUiTheme.SKILL_SLOT_SIZE(),
                BattleUiTheme.SKILL_SLOT_SIZE()
            ),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            ClipContents = true,
        };
        panel.AddThemeStyleboxOverride("panel", _build_skill_slot_style(slot, disabledCategory));

        // The artwork fills the slot inside its border; status indicators
        // overlay the image instead of shrinking it.
        Control glyphNode = _create_skill_glyph_node(slot, isEmpty, isDisabled, disabledCategory);
        panel.AddChild(glyphNode);

        if (!isEmpty)
        {
            // A PanelContainer stretches direct children; anchor the overlays inside
            // a plain Control so they cannot shrink the artwork.
            var overlay = new Control { Name = "SlotOverlay", MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(overlay);

            if (isDisabled)
            {
                var tintRect = new ColorRect
                {
                    Name = "DisabledTint",
                    MouseFilter = MouseFilterEnum.Ignore,
                    Color = _resolve_disabled_overlay_tint(disabledCategory),
                };
                overlay.AddChild(tintRect);
                tintRect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            }

            if (!string.IsNullOrWhiteSpace(slot.RemainingUsesText))
            {
                overlay.AddChild(
                    _create_remaining_uses_badge(slot.RemainingUsesText, disabledCategory)
                );
            }

            int cdValue = slot.Cooldown;
            if (cdValue > 0)
            {
                var cdLabel = new Label
                {
                    Name = "CooldownLabel",
                    Text = $"CD {cdValue}",
                    HorizontalAlignment = HorizontalAlignment.Right,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                overlay.AddChild(cdLabel);
                cdLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                cdLabel.OffsetLeft = 3;
                cdLabel.OffsetTop = 2;
                cdLabel.OffsetRight = -3;
                cdLabel.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
                cdLabel.AddThemeColorOverride(
                    "font_color",
                    disabledCategory == BattleHudSkillDisabledCategory.Cooldown
                        ? new Color(0.72f, 0.89f, 1.0f, 1.0f)
                        : BattleUiTheme.TEXT_ACCENT()
                );
                cdLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.025f, 0.04f, 0.95f));
                cdLabel.AddThemeConstantOverride("outline_size", 5);
            }
            else if (isDisabled)
            {
                Control disabledBadge = _create_disabled_state_badge(disabledCategory);
                if (disabledBadge != null)
                    overlay.AddChild(disabledBadge);
            }

            if (!string.IsNullOrWhiteSpace(slot.CompactCostText))
            {
                overlay.AddChild(
                    _create_compact_cost_badge(slot.CompactCostText, isDisabled, disabledCategory)
                );
            }

            var glowBand = new ColorRect
            {
                Name = "FateGlow",
                MouseFilter = MouseFilterEnum.Ignore,
                LayoutMode = 1,
                AnchorLeft = 0.0f,
                AnchorRight = 1.0f,
                AnchorTop = 1.0f,
                AnchorBottom = 1.0f,
                OffsetTop = -BattleUiTheme.SKILL_GLOW_BAND_HEIGHT(),
                OffsetLeft = 0.0f,
                OffsetRight = 0.0f,
                OffsetBottom = 0.0f,
            };
            Color accentColor = isDisabled
                ? _resolve_disabled_glow_color(slot?.AccentColor ?? BattleUiTheme.FATE_GATE(), disabledCategory)
                : slot?.AccentColor ?? BattleUiTheme.FATE_GATE();
            glowBand.Color = accentColor;
            overlay.AddChild(glowBand);
        }

        bool buttonDisabled = isEmpty || isDisabled;
        var clickTarget = new BattleSkillSlotButton
        {
            Flat = true,
            FocusMode = FocusModeEnum.None,
            LayoutMode = 1,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            GrowHorizontal = GrowDirection.Both,
            GrowVertical = GrowDirection.Both,
            Disabled = buttonDisabled,
            Text = "",
            MouseDefaultCursorShape = buttonDisabled
                ? CursorShape.Arrow
                : CursorShape.PointingHand,
        };
        if (!isEmpty)
        {
            clickTarget.SetSnapshot(slot);
        }
        // Keep the artwork visible under the button's hover and press feedback.
        _cached_skill_slot_hover_style ??= _build_panel_style(
            new Color(0.95f, 0.85f, 0.62f, 0.14f),
            Colors.Transparent,
            0,
            0
        );
        _cached_skill_slot_pressed_style ??= _build_panel_style(
            new Color(0, 0, 0, 0.26f),
            Colors.Transparent,
            0,
            0
        );
        clickTarget.AddThemeStyleboxOverride("hover", _cached_skill_slot_hover_style);
        clickTarget.AddThemeStyleboxOverride("pressed", _cached_skill_slot_pressed_style);
        int slotIndex = slot?.Index ?? -1;
        clickTarget.Pressed += () => _on_skill_slot_pressed(slotIndex);
        clickTarget.DiscardRequested += temporary =>
        {
            BattleHudSnapshot refreshed = _hud_adapter.DiscardTemporarySkill(temporary.UnitId, temporary.GrantId);
            if (refreshed == null) return;
            ClearSelectedSkillPreviewCache();
            _apply_snapshot(refreshed);
        };
        panel.AddChild(clickTarget);
        return panel;
    }

    private static PanelContainer _create_remaining_uses_badge(
        string text,
        BattleHudSkillDisabledCategory disabledCategory
    )
    {
        bool exhausted = disabledCategory == BattleHudSkillDisabledCategory.UsesExhausted;
        var badge = new PanelContainer
        {
            Name = "RemainingUsesBadge",
            MouseFilter = MouseFilterEnum.Ignore,
            LayoutMode = 1,
            AnchorLeft = 0.0f,
            AnchorRight = 0.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = 2.0f,
            OffsetTop = 2.0f,
        };
        StyleBoxFlat style = new()
        {
            BgColor = exhausted
                ? new Color(0.14f, 0.11f, 0.12f, 0.92f)
                : new Color(0.04f, 0.06f, 0.09f, 0.86f),
            BorderColor = exhausted
                ? new Color(0.45f, 0.34f, 0.34f, 0.90f)
                : new Color(0.76f, 0.65f, 0.42f, 0.78f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
            ContentMarginLeft = 3,
            ContentMarginRight = 3,
            ContentMarginTop = 0,
            ContentMarginBottom = 0,
        };
        badge.AddThemeStyleboxOverride("panel", style);
        var label = new Label
        {
            Name = "RemainingUsesLabel",
            Text = text,
            MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", 9);
        label.AddThemeColorOverride(
            "font_color",
            exhausted
                ? new Color(0.76f, 0.60f, 0.58f, 0.95f)
                : new Color(0.96f, 0.91f, 0.72f, 1.0f)
        );
        badge.AddChild(label);
        return badge;
    }

    private static Control _create_disabled_state_badge(
        BattleHudSkillDisabledCategory disabledCategory
    )
    {
        (string text, Color bg, Color border, Color fg) = disabledCategory switch
        {
            BattleHudSkillDisabledCategory.InsufficientResource => (
                "缺源",
                new Color(0.28f, 0.09f, 0.07f, 0.92f),
                new Color(0.88f, 0.42f, 0.30f, 0.95f),
                new Color(1.0f, 0.68f, 0.52f, 1.0f)
            ),
            BattleHudSkillDisabledCategory.UsesExhausted => (
                "已耗尽",
                new Color(0.10f, 0.10f, 0.12f, 0.92f),
                new Color(0.34f, 0.35f, 0.38f, 0.90f),
                new Color(0.70f, 0.71f, 0.74f, 0.95f)
            ),
            BattleHudSkillDisabledCategory.Cooldown => (
                "冷却",
                new Color(0.09f, 0.15f, 0.25f, 0.92f),
                new Color(0.42f, 0.64f, 0.90f, 0.92f),
                new Color(0.74f, 0.90f, 1.0f, 1.0f)
            ),
            BattleHudSkillDisabledCategory.ConditionNotMet => (
                "受限",
                new Color(0.11f, 0.13f, 0.17f, 0.90f),
                new Color(0.44f, 0.49f, 0.58f, 0.90f),
                new Color(0.78f, 0.82f, 0.88f, 0.95f)
            ),
            _ => ("", Colors.Transparent, Colors.Transparent, Colors.Transparent),
        };
        if (string.IsNullOrEmpty(text))
            return null;

        var badge = new PanelContainer
        {
            Name = "DisabledStateBadge",
            MouseFilter = MouseFilterEnum.Ignore,
            LayoutMode = 1,
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            GrowHorizontal = GrowDirection.Begin,
            OffsetLeft = -2.0f,
            OffsetRight = -2.0f,
            OffsetTop = 2.0f,
        };
        StyleBoxFlat style = new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
            ContentMarginLeft = 3,
            ContentMarginRight = 3,
            ContentMarginTop = 0,
            ContentMarginBottom = 0,
        };
        badge.AddThemeStyleboxOverride("panel", style);
        var label = new Label
        {
            Name = "DisabledStateLabel",
            Text = text,
            MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", 9);
        label.AddThemeColorOverride("font_color", fg);
        badge.AddChild(label);
        return badge;
    }

    private static PanelContainer _create_compact_cost_badge(
        string compactCostText,
        bool isDisabled,
        BattleHudSkillDisabledCategory disabledCategory
    )
    {
        bool insufficient = isDisabled && disabledCategory == BattleHudSkillDisabledCategory.InsufficientResource;
        var strip = new PanelContainer
        {
            Name = "CompactCostBadge",
            MouseFilter = MouseFilterEnum.Ignore,
            LayoutMode = 1,
            AnchorLeft = 0.0f,
            AnchorRight = 1.0f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 1.0f,
            OffsetRight = -1.0f,
            OffsetTop = -(BattleUiTheme.SKILL_GLOW_BAND_HEIGHT() + SKILL_COST_STRIP_HEIGHT),
            OffsetBottom = -BattleUiTheme.SKILL_GLOW_BAND_HEIGHT(),
        };
        Color bgColor = insufficient
            ? new Color(0.28f, 0.08f, 0.07f, 0.92f)
            : isDisabled
                ? disabledCategory switch
                {
                    BattleHudSkillDisabledCategory.Cooldown => new Color(0.06f, 0.10f, 0.17f, 0.86f),
                    BattleHudSkillDisabledCategory.UsesExhausted => new Color(0.06f, 0.06f, 0.07f, 0.86f),
                    _ => new Color(0.07f, 0.08f, 0.11f, 0.86f),
                }
                : new Color(0.03f, 0.04f, 0.06f, 0.82f);
        StyleBoxFlat style = new()
        {
            BgColor = bgColor,
            BorderColor = insufficient
                ? new Color(0.90f, 0.44f, 0.32f, 0.95f)
                : new Color(0.0f, 0.0f, 0.0f, 0.0f),
            BorderWidthTop = insufficient ? 1 : 0,
            ContentMarginLeft = 2,
            ContentMarginRight = 2,
            ContentMarginTop = 0,
            ContentMarginBottom = 0,
        };
        strip.AddThemeStyleboxOverride("panel", style);
        var label = new Label
        {
            Name = "CompactCostLabel",
            Text = compactCostText,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 9);
        label.AddThemeColorOverride(
            "font_color",
            insufficient
                ? new Color(1.0f, 0.62f, 0.48f, 1.0f)
                : isDisabled
                    ? new Color(0.68f, 0.72f, 0.78f, 0.90f)
                    : new Color(0.95f, 0.94f, 0.88f, 1.0f)
        );
        strip.AddChild(label);
        return strip;
    }

    private static Color _resolve_disabled_overlay_tint(BattleHudSkillDisabledCategory category) =>
        category switch
        {
            BattleHudSkillDisabledCategory.Cooldown => new Color(0.10f, 0.18f, 0.32f, 0.28f),
            BattleHudSkillDisabledCategory.InsufficientResource => new Color(0.34f, 0.11f, 0.08f, 0.22f),
            BattleHudSkillDisabledCategory.UsesExhausted => new Color(0.05f, 0.05f, 0.06f, 0.44f),
            _ => new Color(0.11f, 0.13f, 0.17f, 0.30f),
        };

    private static Color _resolve_disabled_icon_modulate(BattleHudSkillDisabledCategory category) =>
        category switch
        {
            BattleHudSkillDisabledCategory.Cooldown => SKILL_ICON_COOLDOWN_MODULATE,
            BattleHudSkillDisabledCategory.InsufficientResource => SKILL_ICON_INSUFFICIENT_RESOURCE_MODULATE,
            BattleHudSkillDisabledCategory.UsesExhausted => SKILL_ICON_USES_EXHAUSTED_MODULATE,
            _ => SKILL_ICON_CONDITION_MODULATE,
        };

    private static Color _resolve_disabled_glow_color(
        Color accentColor,
        BattleHudSkillDisabledCategory category
    ) =>
        category switch
        {
            BattleHudSkillDisabledCategory.Cooldown => new Color(0.38f, 0.60f, 0.88f, 0.72f),
            BattleHudSkillDisabledCategory.InsufficientResource => new Color(0.88f, 0.38f, 0.28f, 0.82f),
            BattleHudSkillDisabledCategory.UsesExhausted => new Color(0.28f, 0.29f, 0.32f, 0.55f),
            BattleHudSkillDisabledCategory.ConditionNotMet => new Color(0.42f, 0.46f, 0.54f, 0.62f),
            _ => new Color(accentColor.R, accentColor.G, accentColor.B, 0.32f),
        };

    public void _on_skill_slot_pressed(int index)
    {
        if (index < 0)
            return;
        EmitSignal(SignalName.battle_skill_slot_selected, index);
    }

    private Control _create_skill_glyph_node(
        BattleHudSkillSlotSnapshot slot,
        bool is_empty,
        bool is_disabled,
        BattleHudSkillDisabledCategory disabledCategory
    )
    {
        if (is_empty)
        {
            return new Control
            {
                SizeFlagsVertical = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore,
            };
        }

        string iconKey = slot?.IconKey ?? "";
        Texture2D texture = _resolve_skill_icon(iconKey);
        if (texture != null)
        {
            var icon = new TextureRect
            {
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            if (is_disabled)
            {
                icon.Modulate = _resolve_disabled_icon_modulate(disabledCategory);
                icon.Material = _get_skill_icon_grayscale_material();
            }
            _skill_icon_nodes.Add(icon);
            return icon;
        }

        string fallbackText = !string.IsNullOrEmpty(slot?.ShortName) ? slot.ShortName.Trim() : "--";
        int glyphFontSize = fallbackText.Length <= 2
            ? 16
            : fallbackText.Length == 3
                ? 14
                : 12;
        var glyphMargin = new MarginContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        glyphMargin.AddThemeConstantOverride("margin_left", 4);
        glyphMargin.AddThemeConstantOverride("margin_right", 4);
        glyphMargin.AddThemeConstantOverride("margin_top", 4);
        glyphMargin.AddThemeConstantOverride(
            "margin_bottom",
            SKILL_COST_STRIP_HEIGHT + BattleUiTheme.SKILL_GLOW_BAND_HEIGHT() + 2
        );
        var glyphLabel = new Label
        {
            Text = fallbackText,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.Off,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        glyphLabel.AddThemeFontSizeOverride("font_size", glyphFontSize);
        glyphLabel.AddThemeColorOverride(
            "font_color",
            is_disabled ? BattleUiTheme.TEXT_MUTED() : BattleUiTheme.TEXT_PRIMARY()
        );
        glyphMargin.AddChild(glyphLabel);
        return glyphMargin;
    }

    private void ClearSkillIconPresentationBindings()
    {
        foreach (TextureRect icon in _skill_icon_nodes)
        {
            if (!GodotObject.IsInstanceValid(icon))
                continue;
            icon.Material = null;
            icon.Texture = null;
        }
        _skill_icon_nodes.Clear();
        _skill_slot_panels_by_index.Clear();
        _skill_slot_snapshots_by_index.Clear();
    }

    private Texture2D _resolve_skill_icon(string icon_key)
    {
        if (string.IsNullOrEmpty(icon_key))
            return null;
        if (_skill_icon_cache.TryGetValue(icon_key, out Texture2D cachedTexture))
            return cachedTexture;
        Texture2D texture = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
            this,
            icon_key
        );
        _skill_icon_cache[icon_key] = texture;
        return texture;
    }

    private ShaderMaterial _get_skill_icon_grayscale_material()
    {
        if (_skill_icon_grayscale_material?.Shader != null)
            return _skill_icon_grayscale_material;
        if (ResourceLoader.Exists(SKILL_ICON_GRAYSCALE_SHADER, "Shader")
            && EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                this,
                SKILL_ICON_GRAYSCALE_SHADER
            ) is Shader shader)
        {
            _skill_icon_grayscale_material = EnsurePresentationLease().Value;
            _skill_icon_grayscale_material.Shader = shader;
        }
        return _skill_icon_grayscale_material?.Shader != null
            ? _skill_icon_grayscale_material
            : null;
    }

    private GodotProjectionLease<ShaderMaterial> EnsurePresentationLease()
    {
        if (_presentationLease != null)
            return _presentationLease;
        var material = new ShaderMaterial();
        try
        {
            _presentationLease = GodotProjectionLease<ShaderMaterial>.CreateOwnedRoot(
                material,
                "battle-map-panel-presentation",
                LifetimeDomain.SceneTree,
                "BattleMapPanel.skill_icon_grayscale_material"
            );
            _skill_icon_grayscale_material = material;
            return _presentationLease;
        }
        catch
        {
            if (GodotObject.IsInstanceValid(material))
                material.Dispose();
            throw;
        }
    }

    internal ShaderMaterial ResolveSkillIconGrayscaleMaterialForTest() =>
        _get_skill_icon_grayscale_material();

    internal Texture2D ResolveSkillIconForTest(string iconKey) =>
        _resolve_skill_icon(iconKey);

    internal bool HasPresentationLeaseForTest() =>
        _presentationLease != null;

    private StyleBoxFlat _build_skill_slot_style(
        BattleHudSkillSlotSnapshot slot,
        BattleHudSkillDisabledCategory disabledCategory
    )
    {
        int radius = BattleUiTheme.PANEL_RADIUS_TINY();
        if (slot == null || slot.IsEmpty)
        {
            Color edge = BattleUiTheme.PANEL_EDGE_SOFT();
            Color emptyEdge = new(edge.R, edge.G, edge.B, 0.4f);
            return _build_panel_style(
                BattleUiTheme.PANEL_BG_DEEP(),
                emptyEdge,
                radius,
                1,
                new Color(0, 0, 0, 0)
            );
        }
        if (slot.IsSelected)
            return _build_panel_style(
                BattleUiTheme.PANEL_BG_ALT(),
                BattleUiTheme.TEXT_ACCENT(),
                radius,
                2,
                new Color(0, 0, 0, 0)
            );
        if (slot.IsDisabled)
        {
            (Color bg, Color edge) = disabledCategory switch
            {
                BattleHudSkillDisabledCategory.Cooldown => (
                    new Color(0.05f, 0.08f, 0.14f, 0.88f),
                    new Color(0.36f, 0.56f, 0.82f, 0.92f)
                ),
                BattleHudSkillDisabledCategory.InsufficientResource => (
                    new Color(0.14f, 0.06f, 0.06f, 0.88f),
                    new Color(0.80f, 0.36f, 0.28f, 0.92f)
                ),
                BattleHudSkillDisabledCategory.UsesExhausted => (
                    new Color(0.04f, 0.04f, 0.05f, 0.88f),
                    new Color(0.26f, 0.27f, 0.29f, 0.85f)
                ),
                _ => (
                    new Color(0.05f, 0.06f, 0.08f, 0.84f),
                    new Color(0.38f, 0.42f, 0.48f, 0.88f)
                ),
            };
            return _build_panel_style(
                bg,
                edge,
                radius,
                1,
                new Color(0, 0, 0, 0)
            );
        }
        Color semanticEdge = slot.AccentColor.A > 0.01f
            ? slot.AccentColor.Lerp(BattleUiTheme.PANEL_EDGE_SOFT(), 0.35f)
            : BattleUiTheme.PANEL_EDGE_GLOW();
        return _build_panel_style(
            BattleUiTheme.PANEL_BG_DEEP(),
            semanticEdge,
            radius,
            2,
            new Color(0, 0, 0, 0)
        );
    }
}
