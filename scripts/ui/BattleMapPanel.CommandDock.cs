using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleMapPanel
{
    [Signal]
    public delegate void battle_confirm_multi_target_pressedEventHandler();

    private const int AP_DOT_MAX_PIPS = 8;
    private static readonly Vector2 AP_DOT_SIZE = new(9, 9);
    private static readonly Color MOVE_DOT_FILL = new(0.28f, 0.84f, 0.88f, 1.0f);
    private static readonly Color MOVE_DOT_EMPTY = new(0.28f, 0.84f, 0.88f, 0.18f);
    private static readonly Color SHIELD_BAR_FILL = new(0.32f, 0.84f, 1.0f, 0.88f);
    private HBoxContainer _command_dock_row;
    public Button confirm_multi_target_button;
    public HBoxContainer move_dot_row;
    public HBoxContainer move_dot_container;
    public Label move_value_label;
    public ColorRect hp_shield_overlay;
    public PanelContainer reaction_budget_badge;
    public Label reaction_budget_label;
    public PanelContainer gear_set_summary_badge;
    public Label gear_set_summary_label;
    public Label header_subtitle_label;
    public PanelContainer right_action_dock;
    private VBoxContainer _action_dock_layout;
    private HFlowContainer _tactical_action_strip;
    private PanelContainer _mini_battle_feed_panel;
    private Button _mini_battle_feed_toggle_button;
    private bool _mini_battle_feed_collapsed;
    private PanelContainer _barrier_status_pill;
    private Control _portrait_image_clip;
    private TextureRect _portrait_texture_rect;
    private HFlowContainer _unit_card_meta_badge_row;
    private StringName _focus_unit_id = "";
    private Vector2I _focus_unit_coord = InvalidHoverCoord;

    private void _create_command_dock()
    {
        right_action_dock = GetNodeOrNull<PanelContainer>("%RightActionDock");
        _action_dock_layout = right_action_dock?.GetNodeOrNull<VBoxContainer>("ActionDockLayout");
        _tactical_action_strip = GetNodeOrNull<HFlowContainer>("%TacticalActionStrip");

        HBoxContainer rightCell = mode_chip?.GetParent() as HBoxContainer;
        Container tacticalHost = _tactical_action_strip ?? (Container)rightCell;
        if (tacticalHost != null)
        {
            _tacticalGearActionPresenter = new BattleTacticalGearActionPresenter(
                new BattleTacticalGearActionPresenter.HostAdapter
                {
                    CreateDockButton = _create_dock_button,
                    ApplyTacticalButtonSkin = _apply_tactical_action_button_skin,
                    BuildPanelStyle = (bg, border, radius, width, shadow) =>
                        _build_panel_style(bg, border, radius, width, shadow),
                    GetRuntimeProxy = () => _runtime_proxy,
                    IsBusy = () => IsPresentationBusy || IsLoadingBattle(),
                    IsPresentationBusy = () => IsPresentationBusy,
                    GetBattleBoard = () => _battle_board,
                    GetHintLabel = () => hint_label,
                    GetResolveButton = () => resolve_button,
                    GetSkillPanel = () => skill_panel,
                    EmitClearSkillPressed = () => EmitSignal(SignalName.battle_clear_skill_pressed),
                    RequestMapViewportUpdate = _request_map_viewport_update,
                    SyncTacticalActionStripVisibility = _sync_tactical_action_strip_visibility,
                    RefreshCurrentHover = RefreshCurrentHover,
                }
            );
            _tacticalGearActionPresenter.CreateControls(tacticalHost, this);
        }

        Container resolveHost = _action_dock_layout ?? (Container)rightCell;
        if (resolveHost != null)
        {
            resolve_button = _create_dock_button("ResolveBattleButton", "结算 ⏎");
            resolve_button.TooltipText = "结束当前行动 / 确认当前操作（快捷键 Enter）";
            _apply_resolve_button_skin(resolve_button);
            resolve_button.Pressed += _on_resolve_pressed;
            resolveHost.AddChild(resolve_button);
            if (resolveHost == rightCell)
                rightCell.MoveChild(resolve_button, 0);
        }

        if (rightCell != null)
            CreateSystemMenuAndSpeedControls(rightCell);

        if (skill_panel?.GetNodeOrNull<VBoxContainer>("SkillLayout") is not VBoxContainer skillLayout)
            return;
        skillLayout.AddThemeConstantOverride("separation", 3);

        var dockRow = new HBoxContainer { Name = "CommandDock", Visible = false };
        _command_dock_row = dockRow;
        dockRow.AddThemeConstantOverride("separation", 6);

        clear_skill_button = _create_dock_button("ClearSkillButton", "取消 Esc");
        clear_skill_button.Pressed += _on_clear_skill_pressed;
        confirm_multi_target_button = _create_dock_button("ConfirmMultiTargetButton", "确认施放");
        confirm_multi_target_button.Visible = false;
        confirm_multi_target_button.TooltipText = "确认当前已选目标并施放技能（快捷键 Enter）";
        confirm_multi_target_button.Pressed += _on_confirm_multi_target_pressed;
        prev_variant_button = _create_dock_button("PrevVariantButton", "◀ Q");
        prev_variant_button.Pressed += _on_prev_variant_pressed;
        variant_name_label = new Label
        {
            Name = "VariantNameLabel",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Pass,
        };
        variant_name_label.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_LABEL());
        next_variant_button = _create_dock_button("NextVariantButton", "E ▶");
        next_variant_button.Pressed += _on_next_variant_pressed;
        foreach (
            Button compactButton in new[]
            {
                clear_skill_button,
                confirm_multi_target_button,
                prev_variant_button,
                next_variant_button,
            }
        )
        {
            _apply_button_skin(compactButton, true, false);
            compactButton.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_LABEL());
            compactButton.CustomMinimumSize = new Vector2(0, 22);
        }
        command_summary_label = new Label
        {
            Name = "CommandSummaryLabel",
            HorizontalAlignment = HorizontalAlignment.Right,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };

        dockRow.AddChild(clear_skill_button);
        dockRow.AddChild(confirm_multi_target_button);
        dockRow.AddChild(prev_variant_button);
        dockRow.AddChild(variant_name_label);
        dockRow.AddChild(next_variant_button);
        dockRow.AddChild(command_summary_label);
        skillLayout.AddChild(dockRow);
        skillLayout.MoveChild(dockRow, 1);

        hint_label = new Label
        {
            Name = "HintLabel",
            AnchorLeft = 0.0f,
            AnchorRight = 0.0f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        hint_label.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        hint_label.AddThemeColorOverride("font_outline_color", Colors.Black);
        hint_label.AddThemeConstantOverride("outline_size", 2);
        hint_label.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_BODY());
        Color hintBg = BattleUiTheme.PANEL_BG_DEEP();
        hintBg.A = 0.88f;
        StyleBoxFlat hintPillStyle = _build_panel_style(
            hintBg,
            BattleUiTheme.PANEL_EDGE_SOFT(),
            BattleUiTheme.PANEL_RADIUS_MEDIUM(),
            1
        );
        hintPillStyle.ContentMarginLeft = 12;
        hintPillStyle.ContentMarginRight = 12;
        hintPillStyle.ContentMarginTop = 4;
        hintPillStyle.ContentMarginBottom = 4;
        hint_label.AddThemeStyleboxOverride("normal", hintPillStyle);

        _barrier_status_pill = new PanelContainer
        {
            Name = "BarrierStatusPill",
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Pass,
            Visible = false,
        };
        StyleBoxFlat barrierPillStyle = _build_button_style(
            BattleUiTheme.PANEL_BG_DEEP().Lerp(BattleUiTheme.FATE_GATE(), 0.24f),
            BattleUiTheme.PANEL_EDGE_GLOW(),
            999,
            1
        );
        barrierPillStyle.ContentMarginLeft = 12;
        barrierPillStyle.ContentMarginRight = 12;
        barrierPillStyle.ContentMarginTop = 3;
        barrierPillStyle.ContentMarginBottom = 3;
        _barrier_status_pill.AddThemeStyleboxOverride("panel", barrierPillStyle);

        barrier_status_label = new Label
        {
            Name = "BarrierStatusLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Pass,
            Visible = false,
        };
        barrier_status_label.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_LABEL());
        barrier_status_label.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_ACCENT());
        _barrier_status_pill.AddChild(barrier_status_label);

        Control hudRoot = GetNode<Control>("%HudRoot");
        if (top_bar?.GetNodeOrNull<VBoxContainer>("TopLayoutVbox") is VBoxContainer topLayoutVbox)
        {
            topLayoutVbox.AddChild(_barrier_status_pill);
            if (fate_badge_row != null && fate_badge_row.GetParent() == topLayoutVbox)
                topLayoutVbox.MoveChild(_barrier_status_pill, fate_badge_row.GetIndex());
        }
        else
        {
            skillLayout.AddChild(_barrier_status_pill);
        }
        hudRoot.AddChild(hint_label);
        _create_mini_battle_feed(hudRoot);
        CreateFacingChooser();
        _ensure_unit_card_tactical_controls();
        _bind_focus_unit_inspect_inputs();
        EnsureAllyOverviewStrip();
        _sync_tactical_action_strip_visibility();
    }

    private void _create_mini_battle_feed(Control hudRoot)
    {
        if (hudRoot == null || _mini_battle_feed_panel != null)
            return;

        _mini_battle_feed_panel = new PanelContainer
        {
            Name = "MiniBattleFeedPanel",
            Visible = false,
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            MouseFilter = MouseFilterEnum.Stop,
        };
        Color feedBg = BattleUiTheme.PANEL_BG_DEEP();
        feedBg.A = 0.84f;
        StyleBoxFlat feedStyle = _build_panel_style(
            feedBg,
            BattleUiTheme.PANEL_EDGE_SOFT(),
            BattleUiTheme.PANEL_RADIUS_SMALL(),
            1
        );
        feedStyle.ContentMarginLeft = 10;
        feedStyle.ContentMarginRight = 10;
        feedStyle.ContentMarginTop = 5;
        feedStyle.ContentMarginBottom = 6;
        _mini_battle_feed_panel.AddThemeStyleboxOverride("panel", feedStyle);

        var feedLayout = new VBoxContainer
        {
            Name = "MiniBattleFeedLayout",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        feedLayout.AddThemeConstantOverride("separation", 3);
        _mini_battle_feed_panel.AddChild(feedLayout);

        var headerRow = new HBoxContainer
        {
            Name = "MiniBattleFeedHeader",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        headerRow.AddThemeConstantOverride("separation", 6);
        feedLayout.AddChild(headerRow);

        var titleLabel = new Label
        {
            Name = "MiniBattleFeedTitle",
            Text = "战报速览",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        titleLabel.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
        titleLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_SECONDARY());
        headerRow.AddChild(titleLabel);

        _mini_battle_feed_toggle_button = new Button
        {
            Name = "MiniBattleFeedToggleButton",
            Text = "收起",
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(40, 18),
            TooltipText = "收起迷你战报",
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        _apply_button_skin(_mini_battle_feed_toggle_button, true, false);
        _mini_battle_feed_toggle_button.AddThemeFontSizeOverride(
            "font_size",
            BattleUiTheme.FONT_CAPTION()
        );
        _mini_battle_feed_toggle_button.Pressed += _on_mini_battle_feed_toggle_pressed;
        headerRow.AddChild(_mini_battle_feed_toggle_button);

        log_label = new Label
        {
            Name = "LogLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MaxLinesVisible = 3,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = true,
        };
        log_label.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_LABEL());
        log_label.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        feedLayout.AddChild(log_label);

        hudRoot.AddChild(_mini_battle_feed_panel);
    }

    private void _on_mini_battle_feed_toggle_pressed()
    {
        _mini_battle_feed_collapsed = !_mini_battle_feed_collapsed;
        _refresh_mini_battle_feed_visibility();
        _update_hud_layout();
    }

    private void _refresh_mini_battle_feed_visibility()
    {
        if (_mini_battle_feed_panel == null || log_label == null)
            return;
        bool hasLines = !string.IsNullOrWhiteSpace(log_label.Text);
        bool showPanel = hasLines && !_log_dock_expanded;
        _mini_battle_feed_panel.Visible = showPanel;
        log_label.Visible = showPanel && !_mini_battle_feed_collapsed;
        if (_mini_battle_feed_toggle_button != null)
        {
            _mini_battle_feed_toggle_button.Text = _mini_battle_feed_collapsed ? "展开" : "收起";
            _mini_battle_feed_toggle_button.TooltipText = _mini_battle_feed_collapsed
                ? "展开迷你战报"
                : "收起迷你战报";
        }
    }

    private void _sync_tactical_action_strip_visibility()
    {
        if (_tactical_action_strip == null || !GodotObject.IsInstanceValid(_tactical_action_strip))
            return;
        bool anyVisible = false;
        foreach (Node child in _tactical_action_strip.GetChildren())
        {
            if (child is Control control && control.Visible)
            {
                anyVisible = true;
                break;
            }
        }
        if (_tactical_action_strip.Visible != anyVisible)
        {
            _tactical_action_strip.Visible = anyVisible;
            _schedule_deferred_hud_layout();
        }
    }

    private void _bind_focus_unit_inspect_inputs()
    {
        if (portrait_frame != null)
        {
            portrait_frame.MouseFilter = MouseFilterEnum.Stop;
            portrait_frame.GuiInput += _on_focus_unit_header_gui_input;
        }
        if (unit_name_label != null)
        {
            unit_name_label.MouseFilter = MouseFilterEnum.Pass;
            unit_name_label.GuiInput += _on_focus_unit_header_gui_input;
        }
    }

    private void _unbind_focus_unit_inspect_inputs()
    {
        if (portrait_frame != null)
            portrait_frame.GuiInput -= _on_focus_unit_header_gui_input;
        if (unit_name_label != null)
            unit_name_label.GuiInput -= _on_focus_unit_header_gui_input;
    }

    private void _on_focus_unit_header_gui_input(InputEvent @event)
    {
        if (
            @event is not InputEventMouseButton
            {
                Pressed: true,
                ButtonIndex: MouseButton.Left,
            }
        )
            return;
        if (StringNameIsEmpty(_focus_unit_id) && (_focus_unit_coord.X < 0 || _focus_unit_coord.Y < 0))
            return;
        EmitSignal(SignalName.battle_unit_inspect_requested, _focus_unit_id, _focus_unit_coord);
        GetViewport()?.SetInputAsHandled();
    }

    private void UnbindCommandDockControls()
    {
        if (resolve_button != null && GodotObject.IsInstanceValid(resolve_button))
            resolve_button.Pressed -= _on_resolve_pressed;
        if (clear_skill_button != null && GodotObject.IsInstanceValid(clear_skill_button))
            clear_skill_button.Pressed -= _on_clear_skill_pressed;
        if (confirm_multi_target_button != null && GodotObject.IsInstanceValid(confirm_multi_target_button))
            confirm_multi_target_button.Pressed -= _on_confirm_multi_target_pressed;
        if (prev_variant_button != null && GodotObject.IsInstanceValid(prev_variant_button))
            prev_variant_button.Pressed -= _on_prev_variant_pressed;
        if (next_variant_button != null && GodotObject.IsInstanceValid(next_variant_button))
            next_variant_button.Pressed -= _on_next_variant_pressed;
        resolve_button = null;
        clear_skill_button = null;
        confirm_multi_target_button = null;
        prev_variant_button = null;
        next_variant_button = null;
        _command_dock_row = null;
    }

    private void RefreshSearchButton() =>
        _tacticalGearActionPresenter?.RefreshSearchButton();

    // 视口控制（C5）：缩放指示 chip + 重置视角按钮，挂在 TopBar 右格。摄像机操作是
    // 纯本地视口行为，不走命令通道，也不受"技能选择拉慢"约束。

    private void _create_viewport_controls()
    {
        if (mode_chip?.GetParent() is not HBoxContainer rightCell)
            return;
        _zoom_chip = new PanelContainer { Name = "ZoomChip" };
        _zoom_value_label = new Label
        {
            Name = "ZoomValueLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            TooltipText = "滚轮缩放 · 中键拖拽平移",
            MouseFilter = MouseFilterEnum.Pass,
        };
        _zoom_chip.AddChild(_zoom_value_label);
        _zoom_chip.MouseFilter = MouseFilterEnum.Stop;
        _zoom_chip.TooltipText = "滚轮缩放 · 中键拖拽平移";
        _reset_view_button = new Button
        {
            Name = "ResetViewButton",
            Text = "视角",
            FocusMode = FocusModeEnum.None,
            TooltipText = "恢复默认缩放并居中当前行动单位（Space 仅居中不改缩放）",
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        _apply_button_skin(_reset_view_button, true, false);
        _reset_view_button.Pressed += _on_reset_view_pressed;
        rightCell.AddChild(_zoom_chip);
        _zoom_chip.Visible = false;
        rightCell.AddChild(_reset_view_button);
        rightCell.MoveChild(_zoom_chip, 0);
        int targetResetIndex = mode_chip != null ? mode_chip.GetIndex() + 1 : 1;
        rightCell.MoveChild(_reset_view_button, targetResetIndex);
    }

    private void _on_reset_view_pressed()
    {
        if (_battle_board == null)
            return;
        _battle_board.ResetViewportCamera();
        _request_map_viewport_update();
    }

    private void _update_zoom_chip()
    {
        if (_zoom_value_label == null)
            return;
        _zoom_value_label.Text = _battle_board != null
            ? $"×{_battle_board.GetCameraZoom():0.0}"
            : "×-.-";
    }

    private static Button _create_dock_button(string name, string text)
    {
        return new Button
        {
            Name = name,
            Text = text,
            FocusMode = FocusModeEnum.None,
            Disabled = true,
        };
    }

    private void _on_resolve_pressed() => EmitSignal(SignalName.battle_resolve_pressed);

    private void _on_clear_skill_pressed() => EmitSignal(SignalName.battle_clear_skill_pressed);

    private void _on_confirm_multi_target_pressed() =>
        EmitSignal(SignalName.battle_confirm_multi_target_pressed);

    private void _on_prev_variant_pressed() =>
        EmitSignal(SignalName.battle_cycle_variant_pressed, -1);

    private void _on_next_variant_pressed() =>
        EmitSignal(SignalName.battle_cycle_variant_pressed, 1);

    private void _apply_command_dock(BattleHudSnapshot snapshot)
    {
        BattleHudCommandDockSnapshot dock = snapshot?.CommandDock
            ?? BattleHudCommandDockSnapshot.Empty;
        ApplySystemMenuCommandDock(dock);
        _bonusStepDock = dock.BonusStep ?? BattleHudBonusStepSnapshot.Empty;
        _preparedMovementDock = dock.PreparedMovement ?? BattlePreparedMovementView.Empty;
        SyncPreparedMovementDockSelection(
            _preparedMovementDock.ActorId,
            _preparedMovementDock.Enabled,
            IsPresentationBusy || IsLoadingBattle()
        );
        bool isMultiUnitMode = snapshot?.SelectedSkillTargetSelectionMode == "multi_unit";
        bool multiTargetConfirmReady =
            snapshot?.SelectedSkillConfirmReady == true
            || (isMultiUnitMode && snapshot?.SelectedSkillAutoCastReady == true);
        if (resolve_button != null)
        {
            string skipBonusStepLabel = !string.IsNullOrEmpty(_bonusStepDock.SkipLabel)
                ? $"{_bonusStepDock.SkipLabel} ⏎"
                : "跳过位移 ⏎";
            resolve_button.Disabled = !dock.ResolveEnabled;
            resolve_button.Text = dock.ChoosingFacing
                ? "确认面向 ⏎"
                : _bonusStepDock.Choosing
                    ? skipBonusStepLabel
                    : multiTargetConfirmReady
                        ? "确认施放 ⏎"
                        : "结算 ⏎";
            _set_resolve_highlight(
                !dock.ChoosingFacing && !_bonusStepDock.Choosing && multiTargetConfirmReady
            );
        }
        bool showClearSkill = dock.ClearSkillEnabled && !dock.ChoosingFacing;
        if (clear_skill_button != null)
        {
            clear_skill_button.Disabled = !showClearSkill;
            clear_skill_button.Visible = showClearSkill;
        }
        bool showConfirmMultiTarget =
            isMultiUnitMode && !dock.ChoosingFacing && !_bonusStepDock.Choosing;
        if (confirm_multi_target_button != null)
        {
            int selectedCount = snapshot?.SelectedSkillTargetCount ?? 0;
            int minCount = Mathf.Max(snapshot?.SelectedSkillTargetMinCount ?? 1, 1);
            int maxCount = Mathf.Max(snapshot?.SelectedSkillTargetMaxCount ?? 1, minCount);
            bool canConfirm =
                showConfirmMultiTarget
                && dock.ResolveEnabled
                && multiTargetConfirmReady
                && !IsPresentationBusy
                && !IsLoadingBattle();
            confirm_multi_target_button.Visible = showConfirmMultiTarget;
            confirm_multi_target_button.Disabled = !canConfirm;
            confirm_multi_target_button.Text = $"确认施放 (已选 {selectedCount}/{maxCount})";
            confirm_multi_target_button.TooltipText = canConfirm
                ? "确认当前已选目标并施放技能（快捷键 Enter）"
                : $"至少选择 {minCount} 个目标后可确认施放（当前已选 {selectedCount}/{maxCount}）";
            _set_button_accent_highlight(confirm_multi_target_button, canConfirm);
        }
        if (prev_variant_button != null)
            prev_variant_button.Disabled = !dock.PrevVariantEnabled;
        if (next_variant_button != null)
            next_variant_button.Disabled = !dock.NextVariantEnabled;
        if (variant_name_label != null)
        {
            variant_name_label.Text = snapshot?.SelectedSkillVariantName ?? "";
            variant_name_label.TooltipText = variant_name_label.Text;
        }
        bool hasVariantControls = dock.PrevVariantEnabled || dock.NextVariantEnabled;
        if (prev_variant_button != null) prev_variant_button.Visible = hasVariantControls;
        if (next_variant_button != null) next_variant_button.Visible = hasVariantControls;
        if (variant_name_label != null) variant_name_label.Visible = hasVariantControls;
        if (command_summary_label != null)
        {
            command_summary_label.Text = dock.ChoosingFacing ? "" : _build_command_summary(snapshot);
            command_summary_label.Visible = !string.IsNullOrEmpty(command_summary_label.Text);
        }
        _last_snapshot_hint_text = snapshot?.HintText ?? "";
        _last_snapshot_mode_text = string.IsNullOrEmpty(snapshot?.ModeText)
            ? "手动"
            : snapshot.ModeText;
        if (hint_label != null)
        {
            if (_presentation_busy_visual_active && !string.IsNullOrEmpty(_buffered_action_hint))
            {
                hint_label.Text = _buffered_action_hint;
                hint_label.Visible = true;
            }
            else
            {
                hint_label.Text = _last_snapshot_hint_text;
                hint_label.Visible = !string.IsNullOrEmpty(hint_label.Text);
            }
        }
        if (barrier_status_label != null)
        {
            string barrierText = snapshot?.BarrierSummaryText ?? "";
            bool hasBarrier = !string.IsNullOrEmpty(barrierText);
            barrier_status_label.Text = barrierText;
            barrier_status_label.TooltipText = barrierText;
            barrier_status_label.Visible = hasBarrier;
            if (_barrier_status_pill != null)
            {
                _barrier_status_pill.TooltipText = barrierText;
                _barrier_status_pill.Visible = hasBarrier;
            }
        }
        _refresh_header_subtitle(snapshot?.HeaderSubtitle);
        _refresh_gear_set_summary_badge(
            snapshot?.GearSetHud?.FocusUnitGearSets ?? snapshot?.GearSetSummaries
        );
        if (snapshot == null || snapshot.IsEmpty)
        {
            _rebuild_move_dots(0, 2);
            _apply_focus_shield_overlay(null);
            _refresh_reaction_budget_badge(null);
        }
        RefreshAllyOverviewStrip(snapshot?.AllyOverviewEntries);
        if (log_label != null)
            log_label.Text = _join_recent_log_lines(snapshot);
        _refresh_mini_battle_feed_visibility();
        ApplyFacingChooser(dock);
        bool showFacingDock = _facingDockBar?.Visible == true;
        if (_command_dock_row != null)
            _command_dock_row.Visible =
                showFacingDock
                || showClearSkill
                || showConfirmMultiTarget
                || hasVariantControls
                || !string.IsNullOrEmpty(command_summary_label?.Text);
        if (skill_grid?.GetParent() is ScrollContainer skillScroll)
            skillScroll.Visible = !dock.ChoosingFacing && skill_grid.GetChildCount() > 0;
        SetSkillNavigationVisible(!dock.ChoosingFacing);
        _sync_cast_modifier_strip_visibility_without_layout();
        if (skill_panel != null)
            skill_panel.Visible =
                showFacingDock
                || (!dock.ChoosingFacing
                    && (
                        skill_grid.GetChildCount() > 0
                        || _command_dock_row?.Visible == true
                        || _castModifierStripPresenter?.IsStripVisible == true
                    ));
        RefreshBonusStepControls();
        RefreshPreparedMovementControls();
        if (dock.ChoosingFacing)
            _tacticalGearActionPresenter?.SetSearchButtonVisible(false);
        _sync_tactical_action_strip_visibility();
        _update_hud_layout();
    }

    private void _set_resolve_highlight(bool highlighted) =>
        _set_button_accent_highlight(resolve_button, highlighted);

    private static void _set_button_accent_highlight(Button button, bool highlighted)
    {
        if (button == null)
            return;
        if (highlighted)
            button.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_ACCENT());
        else
            button.RemoveThemeColorOverride("font_color");
    }

    private static string _build_command_summary(BattleHudSnapshot snapshot)
    {
        if (snapshot?.SelectedSkillTargetSelectionMode != "multi_unit")
            return "";
        int count = snapshot.SelectedSkillTargetCount;
        int maxCount = Mathf.Max(snapshot.SelectedSkillTargetMaxCount, 1);
        return $"已选 {count}/{maxCount} 目标";
    }

    private static string _join_recent_log_lines(BattleHudSnapshot snapshot)
    {
        var parts = new List<string>();
        foreach (string line in snapshot?.RecentBattleLogLines ?? Array.Empty<string>())
        {
            if (!string.IsNullOrEmpty(line))
                parts.Add(line);
        }
        if (parts.Count > 3)
            parts.RemoveRange(0, parts.Count - 3);
        return string.Join("\n", parts);
    }

    private void _refresh_focus_unit_card(BattleHudFocusUnitSnapshot focusUnit)
    {
        _ensure_unit_card_tactical_controls();
        foreach (
            Label statLabel in new[]
            {
                hp_value_label,
                stamina_value_label,
                mp_value_label,
                aura_value_label,
            }
        )
        {
            if (statLabel != null)
            {
                statLabel.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_LABEL());
                statLabel.VerticalAlignment = VerticalAlignment.Center;
            }
        }
        _focus_unit_id = NormalizeStringName(focusUnit?.UnitId);
        _focus_unit_coord = focusUnit?.Coord ?? InvalidHoverCoord;
        bool canInspectFocus =
            !StringNameIsEmpty(_focus_unit_id)
            || (_focus_unit_coord.X >= 0 && _focus_unit_coord.Y >= 0);
        Color edgeColor = focusUnit != null
            ? focusUnit.EdgeColor.Lerp(BattleUiTheme.PANEL_EDGE_GLOW(), 0.45f)
            : BattleUiTheme.PANEL_EDGE();
        Color primaryColor = focusUnit?.PrimaryColor ?? BattleUiTheme.PANEL_BG_ALT();
        _cached_portrait_frame_style ??= _build_panel_style(
            BattleUiTheme.PANEL_BG_DEEP(),
            BattleUiTheme.PANEL_EDGE_GLOW(),
            BattleUiTheme.PANEL_RADIUS_SMALL(),
            BattleUiTheme.PANEL_BORDER()
        );
        _cached_portrait_frame_style.BgColor = primaryColor.Darkened(0.32f);
        _cached_portrait_frame_style.BorderColor = edgeColor;
        if (portrait_frame.GetThemeStylebox("panel") != _cached_portrait_frame_style)
            portrait_frame.AddThemeStyleboxOverride("panel", _cached_portrait_frame_style);
        portrait_frame.MouseDefaultCursorShape = canInspectFocus
            ? CursorShape.PointingHand
            : CursorShape.Arrow;
        portrait_frame.TooltipText = canInspectFocus ? "点击查看人物详情" : "";
        _refresh_focus_portrait_artwork(focusUnit);
        unit_name_label.Text = focusUnit?.Name ?? "待命";
        unit_role_label.Text = focusUnit?.RoleText ?? "未选中单位";
        unit_name_label.MouseDefaultCursorShape = canInspectFocus
            ? CursorShape.PointingHand
            : CursorShape.Arrow;
        unit_name_label.TooltipText = canInspectFocus
            ? $"{unit_name_label.Text}\n{unit_role_label.Text}\n点击查看人物详情"
            : $"{unit_name_label.Text}\n{unit_role_label.Text}";
        BattleHudResourceInfoSnapshot resourceInfo = focusUnit?.ResourceInfo;

        _set_progress_bar_values(
            hp_bar,
            hp_value_label,
            focusUnit?.HpCurrent ?? 0,
            focusUnit?.HpMax ?? 1,
            "HP",
            BattleUiTheme.RESOURCE_HP()
        );
        _apply_focus_shield_overlay(focusUnit);
        _set_progress_bar_values(
            stamina_bar,
            stamina_value_label,
            focusUnit?.StaminaCurrent ?? resourceInfo?.Stamina?.Current ?? 0,
            focusUnit?.StaminaMax ?? resourceInfo?.Stamina?.Max ?? 1,
            "体力",
            BattleUiTheme.RESOURCE_STAMINA()
        );
        _set_progress_bar_values(
            mp_bar,
            mp_value_label,
            focusUnit?.MpCurrent ?? 0,
            focusUnit?.MpMax ?? 1,
            "MP",
            BattleUiTheme.RESOURCE_MP()
        );
        _set_progress_bar_values(
            aura_bar,
            aura_value_label,
            focusUnit?.AuraCurrent ?? resourceInfo?.Aura?.Current ?? 0,
            focusUnit?.AuraMax ?? resourceInfo?.Aura?.Max ?? 1,
            "斗气",
            BattleUiTheme.RESOURCE_AURA()
        );
        _rebuild_ap_dots(
            focusUnit?.ApCurrent ?? 0,
            focusUnit?.ApMax ?? 2
        );
        _rebuild_move_dots(
            focusUnit?.MoveCurrent ?? 0,
            focusUnit?.MoveMax ?? 2
        );
        _refresh_reaction_budget_badge(focusUnit?.ReactionBudget);
        _rebuild_status_badges(focusUnit?.StatusEffects);
        _set_resource_row_visible(mp_bar, mp_value_label, resourceInfo?.Mp?.Visible ?? true);
        _set_resource_row_visible(
            aura_bar,
            aura_value_label,
            resourceInfo?.Aura?.Visible ?? true
        );
    }

    private void _refresh_focus_portrait_artwork(BattleHudFocusUnitSnapshot focusUnit)
    {
        Texture2D portraitTexture = _resolve_unit_portrait_texture(focusUnit?.SpriteAssetId);
        if (
            portraitTexture != null
            && _portrait_image_clip != null
            && _portrait_texture_rect != null
        )
        {
            _configure_cropped_portrait_texture_rect(
                _portrait_texture_rect,
                portraitTexture,
                squareFrame: false
            );
            _portrait_image_clip.Visible = true;
            if (portrait_glyph_label != null)
                portrait_glyph_label.Visible = false;
            return;
        }
        _clear_focus_portrait_binding();
        if (portrait_glyph_label != null)
        {
            portrait_glyph_label.Text = focusUnit?.Glyph ?? "?";
            portrait_glyph_label.Visible = true;
        }
    }

    private void _clear_focus_portrait_binding()
    {
        if (_portrait_texture_rect != null && GodotObject.IsInstanceValid(_portrait_texture_rect))
            _portrait_texture_rect.Texture = null;
        if (_portrait_image_clip != null && GodotObject.IsInstanceValid(_portrait_image_clip))
            _portrait_image_clip.Visible = false;
    }

    private void _ensure_unit_card_tactical_controls()
    {
        if (_portrait_image_clip == null && portrait_frame != null)
        {
            _portrait_image_clip = new Control
            {
                Name = "PortraitImageClip",
                ClipContents = true,
                MouseFilter = MouseFilterEnum.Ignore,
                Visible = false,
            };
            _portrait_texture_rect = new TextureRect
            {
                Name = "PortraitTextureRect",
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
                AnchorLeft = 0.0f,
                AnchorRight = 1.0f,
                AnchorTop = 0.0f,
                AnchorBottom = 1.0f,
            };
            _portrait_image_clip.AddChild(_portrait_texture_rect);
            portrait_frame.AddChild(_portrait_image_clip);
            portrait_frame.MoveChild(_portrait_image_clip, 0);
        }

        if (ap_dot_container?.GetParent() is HBoxContainer apRow)
        {
            var apPrefix = apRow.GetNodeOrNull<Label>("ApPrefixLabel");
            if (apPrefix != null)
            {
                apPrefix.Text = "AP";
                apPrefix.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
                apPrefix.AddThemeColorOverride("font_color", BattleUiTheme.AP_DOT_FILL());
            }

            if (move_dot_row == null && apRow.GetParent() is VBoxContainer infoColumn)
            {
                infoColumn.AddThemeConstantOverride("separation", 2);
                foreach (ProgressBar bar in new[] { hp_bar, stamina_bar, mp_bar, aura_bar })
                {
                    if (bar != null)
                        bar.CustomMinimumSize = new Vector2(
                            bar.CustomMinimumSize.X,
                            BattleUiTheme.PROGRESS_BAR_HEIGHT_PRIMARY()
                        );
                }
                foreach (
                    Label statLabel in new[]
                    {
                        hp_value_label,
                        stamina_value_label,
                        mp_value_label,
                        aura_value_label,
                    }
                )
                {
                    if (statLabel != null)
                    {
                        statLabel.VerticalAlignment = VerticalAlignment.Center;
                        statLabel.ClipText = true;
                        statLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                    }
                }

                move_dot_row = new HBoxContainer { Name = "MoveDotRow" };
                move_dot_row.AddThemeConstantOverride("separation", 6);

                var movePrefix = new Label { Name = "MovePrefixLabel", Text = "移动" };
                movePrefix.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
                movePrefix.AddThemeColorOverride("font_color", MOVE_DOT_FILL);
                move_dot_row.AddChild(movePrefix);

                move_dot_container = new HBoxContainer
                {
                    Name = "MoveDotContainer",
                    SizeFlagsVertical = SizeFlags.ShrinkCenter,
                };
                move_dot_container.AddThemeConstantOverride("separation", 4);
                move_dot_row.AddChild(move_dot_container);

                move_value_label = new Label { Name = "MoveValueLabel", Text = "移动 0/2" };
                _style_ap_value_label(move_value_label);
                move_dot_row.AddChild(move_value_label);

                infoColumn.AddChild(move_dot_row);
                infoColumn.MoveChild(move_dot_row, apRow.GetIndex() + 1);

                _unit_card_meta_badge_row = new HFlowContainer
                {
                    Name = "UnitCardMetaBadgeRow",
                    Visible = false,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                };
                _unit_card_meta_badge_row.AddThemeConstantOverride("h_separation", 4);
                _unit_card_meta_badge_row.AddThemeConstantOverride("v_separation", 2);
                if (equipment_button_slot != null)
                {
                    equipment_button_slot.AddChild(_unit_card_meta_badge_row);
                }
                else
                {
                    infoColumn.AddChild(_unit_card_meta_badge_row);
                    infoColumn.MoveChild(_unit_card_meta_badge_row, move_dot_row.GetIndex() + 1);
                }

                reaction_budget_badge = _create_meta_badge_pill(
                    "ReactionBudgetBadge",
                    "ReactionBudgetLabel",
                    BattleUiTheme.FATE_CALM(),
                    out reaction_budget_label
                );
                reaction_budget_badge.Visible = false;
                _unit_card_meta_badge_row.AddChild(reaction_budget_badge);

                gear_set_summary_badge = _create_meta_badge_pill(
                    "GearSetSummaryBadge",
                    "GearSetSummaryLabel",
                    BattleUiTheme.TEXT_ACCENT(),
                    out gear_set_summary_label
                );
                gear_set_summary_badge.Visible = false;
                _unit_card_meta_badge_row.AddChild(gear_set_summary_badge);
            }
        }

        if (hp_shield_overlay == null && hp_bar != null)
        {
            hp_shield_overlay = new ColorRect
            {
                Name = "HpShieldOverlay",
                MouseFilter = MouseFilterEnum.Ignore,
                Color = SHIELD_BAR_FILL,
                AnchorTop = 0.0f,
                AnchorBottom = 1.0f,
                AnchorLeft = 0.0f,
                AnchorRight = 0.0f,
                Visible = false,
            };
            hp_bar.AddChild(hp_shield_overlay);
            hp_bar.MoveChild(hp_shield_overlay, 0);
        }

        if (header_subtitle_label == null && header_title_label?.GetParent() is HBoxContainer leftCell)
        {
            header_subtitle_label = new Label
            {
                Name = "HeaderSubtitleLabel",
                Visible = false,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = MouseFilterEnum.Pass,
            };
            header_subtitle_label.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_LABEL());
            header_subtitle_label.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
            header_subtitle_label.AddThemeColorOverride(
                "font_outline_color",
                new Color(0.03f, 0.04f, 0.06f, 0.92f)
            );
            header_subtitle_label.AddThemeConstantOverride("outline_size", 2);
            Color subtitleBg = BattleUiTheme.PANEL_BG_DEEP();
            subtitleBg.A = 0.80f;
            StyleBoxFlat subtitleStyle = _build_panel_style(
                subtitleBg,
                BattleUiTheme.PANEL_EDGE_SOFT(),
                BattleUiTheme.PANEL_RADIUS_SMALL(),
                1
            );
            subtitleStyle.ContentMarginLeft = 8;
            subtitleStyle.ContentMarginRight = 8;
            subtitleStyle.ContentMarginTop = 3;
            subtitleStyle.ContentMarginBottom = 3;
            header_subtitle_label.AddThemeStyleboxOverride("normal", subtitleStyle);
            leftCell.AddChild(header_subtitle_label);
        }
    }

    private PanelContainer _create_meta_badge_pill(
        string panelName,
        string labelName,
        Color accentColor,
        out Label label
    )
    {
        var badge = new PanelContainer
        {
            Name = panelName,
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Pass,
        };
        StyleBoxFlat style = _build_button_style(
            BattleUiTheme.CHIP_BG().Lerp(accentColor, 0.18f),
            accentColor,
            999,
            1
        );
        style.ContentMarginLeft = 6;
        style.ContentMarginRight = 6;
        style.ContentMarginTop = 1;
        style.ContentMarginBottom = 1;
        badge.AddThemeStyleboxOverride("panel", style);

        label = new Label
        {
            Name = labelName,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
        label.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        badge.AddChild(label);
        return badge;
    }

    private void _apply_focus_shield_overlay(BattleHudFocusUnitSnapshot focusUnit)
    {
        if (hp_bar == null || hp_value_label == null)
            return;
        int hpCurrent = focusUnit?.HpCurrent ?? 0;
        int hpMax = Mathf.Max(focusUnit?.HpMax ?? 1, 1);
        int shieldCurrent = Math.Max(focusUnit?.ShieldCurrent ?? 0, 0);
        int shieldMax = Math.Max(focusUnit?.ShieldMax ?? 0, shieldCurrent);
        int shieldRemainingTu = focusUnit?.ShieldRemainingTu ?? -1;

        if (shieldCurrent <= 0)
        {
            if (hp_shield_overlay != null)
                hp_shield_overlay.Visible = false;
            hp_bar.TooltipText = "";
            return;
        }

        if (hp_shield_overlay != null)
        {
            float hpFrac = Mathf.Clamp(hpCurrent / (float)hpMax, 0.0f, 1.0f);
            float shieldFrac = Mathf.Clamp(
                shieldCurrent / (float)Mathf.Max(hpMax, shieldMax),
                0.08f,
                1.0f
            );
            float left = hpFrac + shieldFrac <= 1.0f ? hpFrac : Mathf.Max(1.0f - shieldFrac, 0.0f);
            float right = Mathf.Clamp(left + shieldFrac, left, 1.0f);
            hp_shield_overlay.AnchorLeft = left;
            hp_shield_overlay.AnchorRight = right;
            hp_shield_overlay.OffsetLeft = 0.0f;
            hp_shield_overlay.OffsetRight = 0.0f;
            hp_shield_overlay.OffsetTop = 1.0f;
            hp_shield_overlay.OffsetBottom = -1.0f;
            hp_shield_overlay.Visible = true;
        }
        hp_value_label.Text = $"HP {hpCurrent}/{hpMax} +护盾{shieldCurrent}";
        hp_bar.TooltipText = !string.IsNullOrEmpty(focusUnit?.ShieldSummaryText)
            ? $"HP {hpCurrent}/{hpMax}\n{focusUnit.ShieldSummaryText}"
            : shieldRemainingTu >= 0
                ? $"HP {hpCurrent}/{hpMax}\n护盾 {shieldCurrent}/{shieldMax}（剩 {shieldRemainingTu} TU）"
                : $"HP {hpCurrent}/{hpMax}\n护盾 {shieldCurrent}/{shieldMax}";
    }

    private void _refresh_reaction_budget_badge(BattleHudReactionBudgetSnapshot reactionBudget)
    {
        if (reaction_budget_badge == null || reaction_budget_label == null)
            return;
        bool visible = reactionBudget?.Visible == true;
        reaction_budget_badge.Visible = visible;
        if (!visible)
        {
            reaction_budget_label.Text = "";
            reaction_budget_badge.TooltipText = "";
            _refresh_unit_card_meta_badge_row_visibility();
            return;
        }
        int remaining = Math.Max(reactionBudget.ChargesRemaining, 0);
        int capacity = Math.Max(reactionBudget.ChargeCapacity, remaining);
        reaction_budget_label.Text = $"反应 {remaining}/{capacity}";
        reaction_budget_badge.TooltipText = reactionBudget.NextRechargeAtTu > 0
            ? $"反应次数：{remaining}/{capacity}\n下次充能：TU {reactionBudget.NextRechargeAtTu}"
            : $"反应次数：{remaining}/{capacity}";
        StyleBoxFlat style = remaining > 0
            ? (_cached_reaction_badge_active_style ??= _build_reaction_badge_style(BattleUiTheme.FATE_CALM()))
            : (_cached_reaction_badge_empty_style ??= _build_reaction_badge_style(BattleUiTheme.TEXT_MUTED()));
        if (reaction_budget_badge.GetThemeStylebox("panel") != style)
            reaction_budget_badge.AddThemeStyleboxOverride("panel", style);
        _refresh_unit_card_meta_badge_row_visibility();
    }

    private static StyleBoxFlat _build_reaction_badge_style(Color accent)
    {
        StyleBoxFlat style = _build_button_style(
            BattleUiTheme.CHIP_BG().Lerp(accent, 0.18f),
            accent,
            999,
            1
        );
        style.ContentMarginLeft = 6;
        style.ContentMarginRight = 6;
        style.ContentMarginTop = 1;
        style.ContentMarginBottom = 1;
        return style;
    }

    private void _refresh_gear_set_summary_badge(
        IReadOnlyList<BattleHudGearSetSummarySnapshot> gearSetSummaries
    )
    {
        if (gear_set_summary_badge == null || gear_set_summary_label == null)
            return;
        if (gearSetSummaries == null || gearSetSummaries.Count == 0)
        {
            gear_set_summary_badge.Visible = false;
            gear_set_summary_label.Text = "";
            gear_set_summary_badge.TooltipText = "";
            _refresh_unit_card_meta_badge_row_visibility();
            return;
        }

        BattleHudGearSetSummarySnapshot first = gearSetSummaries[0];
        string firstName = string.IsNullOrEmpty(first.DisplayName)
            ? first.GearSetId
            : first.DisplayName;
        gear_set_summary_label.Text = gearSetSummaries.Count > 1
            ? $"套装 {firstName} {first.EquippedPieceCount}/{first.TotalPieceCount} +{gearSetSummaries.Count - 1}"
            : $"套装 {firstName} {first.EquippedPieceCount}/{first.TotalPieceCount}";

        var tooltipBlocks = new List<string>();
        foreach (BattleHudGearSetSummarySnapshot set in gearSetSummaries)
        {
            if (set == null)
                continue;
            string name = string.IsNullOrEmpty(set.DisplayName) ? set.GearSetId : set.DisplayName;
            var lines = new List<string> { $"{name}（{set.EquippedPieceCount}/{set.TotalPieceCount}件）" };
            foreach (BattleHudGearSetThresholdSnapshot threshold in set.Thresholds)
            {
                if (threshold == null)
                    continue;
                string stateText = threshold.IsActive ? "已激活" : "未激活";
                string mandatorySuffix = threshold.MissingMandatoryMembers.Count > 0
                    ? $"（缺少必需件：{string.Join("、", threshold.MissingMandatoryMembers)}）"
                    : threshold.MandatoryMembers.Count > 0
                        ? $"（含必需件：{string.Join("、", threshold.MandatoryMembers)}）"
                        : "";
                lines.Add(
                    $"  [{stateText}] {threshold.RequiredPieceCount}件 · {threshold.DisplayName}{mandatorySuffix}"
                );
            }
            foreach (BattleHudGearSetGrantedActionSnapshot action in set.GrantedActions)
            {
                if (action == null)
                    continue;
                string usageText = action.RemainingUses >= 0
                    ? $"（剩余 {action.RemainingUses}/{action.MaxUsesPerPeriod} 次）"
                    : "";
                string localizedDisabled = !string.IsNullOrEmpty(action.DisabledReasonLabel)
                    ? action.DisabledReasonLabel
                    : !string.IsNullOrEmpty(action.DisabledReason)
                        ? GearSetGrantedActionProjection.FormatDisabledReasonLabel(action.DisabledReason)
                        : "";
                string disabledText = !action.IsAvailable && !string.IsNullOrEmpty(localizedDisabled)
                    ? $" [{localizedDisabled}]"
                    : "";
                lines.Add($"  技能「{action.DisplayName}」{usageText}{disabledText}");
            }
            tooltipBlocks.Add(string.Join("\n", lines));
        }
        gear_set_summary_badge.TooltipText = string.Join("\n\n", tooltipBlocks);
        gear_set_summary_badge.Visible = true;
        _refresh_unit_card_meta_badge_row_visibility();
    }

    private void _refresh_unit_card_meta_badge_row_visibility()
    {
        if (_unit_card_meta_badge_row == null)
            return;
        _unit_card_meta_badge_row.Visible =
            reaction_budget_badge?.Visible == true
            || gear_set_summary_badge?.Visible == true;
    }

    private void _refresh_header_subtitle(string headerSubtitle)
    {
        if (header_subtitle_label == null)
            return;
        string trimmed = headerSubtitle?.Trim() ?? "";
        header_subtitle_label.Text = trimmed;
        header_subtitle_label.TooltipText = trimmed;
        header_subtitle_label.Visible = !string.IsNullOrEmpty(trimmed);
    }

    private void _apply_chip_skin(PanelContainer panel, Color edge)
    {
        if (panel == null)
            return;
        if (!_cached_chip_styles.TryGetValue(edge, out StyleBoxFlat chipStyle))
        {
            chipStyle = _build_panel_style(
                BattleUiTheme.CHIP_BG(),
                edge,
                BattleUiTheme.PANEL_RADIUS_SMALL(),
                BattleUiTheme.PANEL_BORDER(),
                new Color(0, 0, 0, 0)
            );
            chipStyle.ContentMarginLeft = 10;
            chipStyle.ContentMarginRight = 10;
            chipStyle.ContentMarginTop = 4;
            chipStyle.ContentMarginBottom = 4;
            _cached_chip_styles[edge] = chipStyle;
        }
        if (panel.GetThemeStylebox("panel") != chipStyle)
            panel.AddThemeStyleboxOverride("panel", chipStyle);
    }

    private static void _set_resource_row_visible(ProgressBar bar, Label label, bool is_visible)
    {
        if (bar != null)
            bar.Visible = is_visible;
        if (label != null)
            label.Visible = is_visible;
    }

    private static void _style_ap_value_label(Label label)
    {
        if (label == null)
            return;
        label.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
        label.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
    }

    private void _style_ap_prefix_label()
    {
        var prefix = ap_dot_container.GetParent().GetNodeOrNull<Label>("ApPrefixLabel");
        if (prefix == null)
            return;
        prefix.Text = "AP";
        prefix.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
        prefix.AddThemeColorOverride("font_color", BattleUiTheme.AP_DOT_FILL());
    }

    private void _rebuild_ap_dots(int current, int max_value)
    {
        _rebuild_pip_row(
            ap_dot_container,
            ap_value_label,
            current,
            max_value,
            "AP",
            BattleUiTheme.AP_DOT_FILL(),
            BattleUiTheme.AP_DOT_EMPTY()
        );
    }

    private void _rebuild_move_dots(int current, int max_value)
    {
        _rebuild_pip_row(
            move_dot_container,
            move_value_label,
            current,
            max_value,
            "移动",
            MOVE_DOT_FILL,
            MOVE_DOT_EMPTY
        );
    }

    private void _rebuild_pip_row(
        HBoxContainer dotContainer,
        Label valueLabel,
        int current,
        int maxValue,
        string labelPrefix,
        Color fillColor,
        Color emptyColor
    )
    {
        if (dotContainer == null)
            return;
        int safeMax = Mathf.Max(maxValue, 0);
        int safeCurrent = Mathf.Clamp(current, 0, safeMax);
        _clear_container(dotContainer);
        if (safeMax <= AP_DOT_MAX_PIPS)
        {
            for (int index = 0; index < safeMax; index++)
                dotContainer.AddChild(_create_resource_dot(index < safeCurrent, fillColor, emptyColor));
        }
        else
        {
            int visiblePips = Mathf.Min(safeCurrent, AP_DOT_MAX_PIPS);
            for (int index = 0; index < visiblePips; index++)
                dotContainer.AddChild(_create_resource_dot(true, fillColor, emptyColor));
        }
        if (valueLabel != null)
        {
            valueLabel.Visible = true;
            valueLabel.Text = $"{labelPrefix} {safeCurrent}/{safeMax}";
        }
    }

    private Control _create_ap_dot(bool is_filled) =>
        _create_resource_dot(is_filled, BattleUiTheme.AP_DOT_FILL(), BattleUiTheme.AP_DOT_EMPTY());

    private Control _create_resource_dot(bool isFilled, Color fillColor, Color emptyColor)
    {
        Color dotColor = isFilled ? fillColor : emptyColor;
        if (!_cached_pip_dot_styles.TryGetValue(dotColor, out StyleBoxFlat dotStyle))
        {
            dotStyle = _build_panel_style(
                dotColor,
                Colors.Transparent,
                (int)(AP_DOT_SIZE.X / 2),
                0
            );
            _cached_pip_dot_styles[dotColor] = dotStyle;
        }
        var dot = new Panel
        {
            CustomMinimumSize = AP_DOT_SIZE,
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        dot.AddThemeStyleboxOverride("panel", dotStyle);
        return dot;
    }

    private void _apply_button_skin(Button button, bool is_compact, bool is_primary = false)
    {
        int radius = is_compact
            ? BattleUiTheme.PANEL_RADIUS_SMALL()
            : BattleUiTheme.PANEL_RADIUS_MEDIUM();
        Color primaryEdge = BattleUiTheme.PANEL_EDGE_GLOW();
        Color normalBg = !is_primary ? BattleUiTheme.CHIP_BG() : BattleUiTheme.PANEL_BG_ALT();
        Color normalEdge = !is_primary ? BattleUiTheme.PANEL_EDGE_SOFT() : primaryEdge;
        int padX = is_compact ? 8 : 12;
        int padY = is_compact ? 3 : 5;
        button.AddThemeFontSizeOverride(
            "font_size",
            is_compact ? BattleUiTheme.FONT_BODY() : BattleUiTheme.FONT_HEADING()
        );
        button.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        button.AddThemeColorOverride("font_focus_color", BattleUiTheme.TEXT_PRIMARY());
        button.AddThemeStyleboxOverride(
            "normal",
            _build_padded_button_style(normalBg, normalEdge, radius, BattleUiTheme.PANEL_BORDER(), padX, padY)
        );
        button.AddThemeStyleboxOverride(
            "hover",
            _build_padded_button_style(
                normalBg.Lightened(0.06f),
                normalEdge.Lightened(0.18f),
                radius,
                BattleUiTheme.PANEL_BORDER(),
                padX,
                padY
            )
        );
        button.AddThemeStyleboxOverride(
            "pressed",
            _build_padded_button_style(
                BattleUiTheme.PANEL_BG_DEEP(),
                normalEdge.Darkened(0.12f),
                radius,
                BattleUiTheme.PANEL_BORDER(),
                padX,
                padY
            )
        );
        button.AddThemeStyleboxOverride(
            "disabled",
            _build_padded_button_style(
                BattleUiTheme.PANEL_BG_DEEP(),
                BattleUiTheme.PANEL_EDGE_SOFT(),
                radius,
                BattleUiTheme.PANEL_BORDER(),
                padX,
                padY
            )
        );
    }

    private void _apply_tactical_action_button_skin(Button button)
    {
        if (button == null)
            return;
        _apply_button_skin(button, true, false);
        button.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_LABEL());
        button.CustomMinimumSize = new Vector2(0, 24);
        button.MouseDefaultCursorShape = CursorShape.PointingHand;
    }

    private void _apply_resolve_button_skin(Button button)
    {
        if (button == null)
            return;
        int radius = BattleUiTheme.PANEL_RADIUS_MEDIUM();
        Color accentBorder = BattleUiTheme.TEXT_ACCENT();
        Color normalBg = new(0.24f, 0.17f, 0.08f, 0.94f);
        Color hoverBg = new(0.34f, 0.25f, 0.12f, 0.96f);
        Color pressedBg = new(0.16f, 0.11f, 0.05f, 0.98f);
        button.CustomMinimumSize = new Vector2(120, 38);
        button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        button.MouseDefaultCursorShape = CursorShape.PointingHand;
        button.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_HEADING());
        button.AddThemeColorOverride("font_hover_color", BattleUiTheme.TEXT_ACCENT());
        button.AddThemeColorOverride("font_focus_color", BattleUiTheme.TEXT_PRIMARY());
        button.AddThemeColorOverride("font_disabled_color", BattleUiTheme.TEXT_MUTED());
        button.AddThemeStyleboxOverride(
            "normal",
            _build_padded_button_style(normalBg, accentBorder, radius, 2, 12, 6)
        );
        button.AddThemeStyleboxOverride(
            "hover",
            _build_padded_button_style(hoverBg, accentBorder.Lightened(0.14f), radius, 2, 12, 6)
        );
        button.AddThemeStyleboxOverride(
            "pressed",
            _build_padded_button_style(pressedBg, accentBorder.Darkened(0.12f), radius, 2, 12, 6)
        );
        button.AddThemeStyleboxOverride(
            "disabled",
            _build_padded_button_style(
                BattleUiTheme.PANEL_BG_DEEP(),
                BattleUiTheme.PANEL_EDGE_SOFT(),
                radius,
                1,
                12,
                6
            )
        );
    }

    private static StyleBoxFlat _build_padded_button_style(
        Color backgroundColor,
        Color borderColor,
        int radius,
        int borderWidth,
        int padX,
        int padY
    )
    {
        StyleBoxFlat style = _build_button_style(backgroundColor, borderColor, radius, borderWidth);
        style.ContentMarginLeft = padX;
        style.ContentMarginRight = padX;
        style.ContentMarginTop = padY;
        style.ContentMarginBottom = padY;
        return style;
    }

    private static StyleBoxFlat _build_button_style(
        Color background_color,
        Color border_color,
        int radius = 14,
        int border_width = 2
    )
    {
        return new StyleBoxFlat
        {
            BgColor = background_color,
            BorderWidthLeft = border_width,
            BorderWidthTop = border_width,
            BorderWidthRight = border_width,
            BorderWidthBottom = border_width,
            BorderColor = border_color,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomRight = radius,
            CornerRadiusBottomLeft = radius,
        };
    }
}
