using System;
using Godot;

public partial class BattleMapPanel
{
    private const string DEFAULT_CANCEL_CAST_LABEL = "取消读条";
    private const string SYSTEM_MENU_RETREAT_LABEL = "撤退 / 认输";
    private const string SYSTEM_MENU_RETREAT_CONFIRM_LABEL = "确认撤退？";
    private const string SYSTEM_MENU_RETURN_TITLE_LABEL = "返回标题";
    private const string SYSTEM_MENU_RETURN_TITLE_CONFIRM_LABEL = "确认返回标题？";
    private const string SYSTEM_MENU_DEFAULT_HINT =
        "可随时调整显示设置、读取存档或结束当前战斗（Esc 关闭菜单）。";
    private const string SYSTEM_MENU_RETREAT_CONFIRM_HINT =
        "再次点击“确认撤退？”将立即退出当前战斗，保留当前战损与大地图遭遇。";
    private const string SYSTEM_MENU_RETURN_TITLE_CONFIRM_HINT =
        "再次点击“确认返回标题？”将放弃当前未结束战斗并返回标题画面。";

    private enum BattleSystemMenuConfirmKind
    {
        None = 0,
        Retreat,
        ReturnToTitle,
    }

    [Signal]
    public delegate void battle_display_settings_requestedEventHandler();

    [Signal]
    public delegate void battle_load_save_requestedEventHandler();

    [Signal]
    public delegate void battle_retreat_requestedEventHandler();

    [Signal]
    public delegate void battle_return_to_title_requestedEventHandler();

    [Signal]
    public delegate void battle_cancel_cast_requestedEventHandler();

    public Button BattleMenuButton { get; private set; }
    public Button CancelCastButton { get; private set; }
    public Button PlaybackSpeedButton { get; private set; }
    public Button SkipPresentationButton { get; private set; }

    private Control _battle_system_menu_overlay;
    private CanvasLayer _battle_system_menu_canvas;
    private ColorRect _battle_system_menu_shade;
    private Button _battle_system_menu_resume_button;
    private Button _battle_system_menu_display_settings_button;
    private Button _battle_system_menu_load_save_button;
    private Button _battle_system_menu_retreat_button;
    private Button _battle_system_menu_return_title_button;
    private Label _battle_system_menu_hint_label;
    private BattleSystemMenuConfirmKind _pending_system_menu_confirm =
        BattleSystemMenuConfirmKind.None;
    private bool _last_can_cancel_cast;
    private string _last_cancel_cast_label = DEFAULT_CANCEL_CAST_LABEL;

    public bool IsBattleSystemMenuOpen =>
        _battle_system_menu_overlay != null
        && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        && _battle_system_menu_overlay.Visible;

    internal void CreateSystemMenuAndSpeedControls(HBoxContainer rightCell)
    {
        if (rightCell == null)
            return;

        if (CancelCastButton == null || !GodotObject.IsInstanceValid(CancelCastButton))
        {
            CancelCastButton = new Button
            {
                Name = "CancelCastButton",
                Text = DEFAULT_CANCEL_CAST_LABEL,
                FocusMode = FocusModeEnum.None,
                Visible = false,
                Disabled = true,
                TooltipText = "取消当前正在准备的法术读条（返还部分消耗）",
                MouseDefaultCursorShape = CursorShape.Arrow,
            };
            _apply_tactical_action_button_skin(CancelCastButton);
            CancelCastButton.Pressed += OnCancelCastButtonPressed;
            Container cancelHost = _tactical_action_strip != null && GodotObject.IsInstanceValid(_tactical_action_strip)
                ? _tactical_action_strip
                : rightCell;
            cancelHost.AddChild(CancelCastButton);
        }

        if (SkipPresentationButton == null || !GodotObject.IsInstanceValid(SkipPresentationButton))
        {
            SkipPresentationButton = new Button
            {
                Name = "SkipPresentationButton",
                Text = "跳过动画",
                FocusMode = FocusModeEnum.None,
                Visible = false,
                Disabled = true,
                TooltipText = "跳过当前演出动画",
                MouseDefaultCursorShape = CursorShape.Arrow,
            };
            _apply_button_skin(SkipPresentationButton, true, false);
            SkipPresentationButton.Pressed += OnSkipPresentationButtonPressed;
            rightCell.AddChild(SkipPresentationButton);
        }

        if (PlaybackSpeedButton == null || !GodotObject.IsInstanceValid(PlaybackSpeedButton))
        {
            PlaybackSpeedButton = new Button
            {
                Name = "PlaybackSpeedButton",
                Text = BattleAnimationTemplate.FormatPlaybackSpeedLabel(
                    BattleAnimationTemplate.PlaybackSpeedMultiplier
                ),
                FocusMode = FocusModeEnum.None,
                TooltipText = "切换战斗演出倍速 (1× / 2× / 4×)",
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            _apply_button_skin(PlaybackSpeedButton, true, false);
            PlaybackSpeedButton.Pressed += OnPlaybackSpeedButtonPressed;
            rightCell.AddChild(PlaybackSpeedButton);
        }

        if (BattleMenuButton == null || !GodotObject.IsInstanceValid(BattleMenuButton))
        {
            BattleMenuButton = new Button
            {
                Name = "BattleMenuButton",
                Text = "菜单",
                FocusMode = FocusModeEnum.None,
                TooltipText = "战斗菜单 (Esc)",
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            _apply_button_skin(BattleMenuButton, true, false);
            BattleMenuButton.Pressed += OnBattleMenuButtonPressed;
            rightCell.AddChild(BattleMenuButton);
        }

        EnsureBattleSystemMenuOverlay();
        SyncSystemMenuAndSpeedControls();
    }

    public void OpenBattleSystemMenu()
    {
        EnsureBattleSystemMenuOverlay();
        if (
            _battle_system_menu_overlay == null
            || !GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        )
            return;
        TryCloseBattleEquipmentPanel();
        ResetSystemMenuConfirmState();
        _battle_system_menu_overlay.Visible = true;
        if (
            _battle_system_menu_canvas != null
            && GodotObject.IsInstanceValid(_battle_system_menu_canvas)
        )
            _battle_system_menu_canvas.Visible = _battle_system_menu_overlay.IsVisibleInTree();
    }

    public void CloseBattleSystemMenu()
    {
        ResetSystemMenuConfirmState();
        if (
            _battle_system_menu_overlay != null
            && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        )
            _battle_system_menu_overlay.Visible = false;
        if (
            _battle_system_menu_canvas != null
            && GodotObject.IsInstanceValid(_battle_system_menu_canvas)
        )
            _battle_system_menu_canvas.Visible = false;
    }

    public bool TryCloseBattleSystemMenu()
    {
        if (!IsBattleSystemMenuOpen)
            return false;
        CloseBattleSystemMenu();
        return true;
    }

    public void ToggleBattleSystemMenu()
    {
        if (IsBattleSystemMenuOpen)
            CloseBattleSystemMenu();
        else
            OpenBattleSystemMenu();
    }

    public float CycleBattlePlaybackSpeed()
    {
        float nextSpeed = BattleAnimationTemplate.CyclePlaybackSpeed();
        SyncSystemMenuAndSpeedControls();
        return nextSpeed;
    }

    public void SetBattlePlaybackSpeed(float multiplier)
    {
        BattleAnimationTemplate.PlaybackSpeedMultiplier = multiplier;
        SyncSystemMenuAndSpeedControls();
    }

    internal void ApplySystemMenuCommandDock(BattleHudCommandDockSnapshot dock)
    {
        _last_can_cancel_cast = dock?.CanCancelCast == true;
        _last_cancel_cast_label = string.IsNullOrWhiteSpace(dock?.CancelCastLabel)
            ? DEFAULT_CANCEL_CAST_LABEL
            : dock.CancelCastLabel.Trim();
        SyncSystemMenuAndSpeedControls();
    }

    internal void SyncSystemMenuAndSpeedControls()
    {
        bool presentationBusy = IsPresentationBusy;
        bool loadingBattle = IsLoadingBattle();

        if (CancelCastButton != null && GodotObject.IsInstanceValid(CancelCastButton))
        {
            bool canCancel = _last_can_cancel_cast && !presentationBusy && !loadingBattle;
            CancelCastButton.Visible = _last_can_cancel_cast;
            CancelCastButton.Disabled = !canCancel;
            CancelCastButton.Text = string.IsNullOrWhiteSpace(_last_cancel_cast_label)
                ? DEFAULT_CANCEL_CAST_LABEL
                : _last_cancel_cast_label;
            CancelCastButton.MouseDefaultCursorShape = canCancel
                ? CursorShape.PointingHand
                : CursorShape.Arrow;
            _set_button_accent_highlight(CancelCastButton, canCancel);
        }
        _sync_tactical_action_strip_visibility();

        if (SkipPresentationButton != null && GodotObject.IsInstanceValid(SkipPresentationButton))
        {
            SkipPresentationButton.Visible = presentationBusy;
            SkipPresentationButton.Disabled = !presentationBusy;
            SkipPresentationButton.MouseDefaultCursorShape = presentationBusy
                ? CursorShape.PointingHand
                : CursorShape.Arrow;
            _set_button_accent_highlight(SkipPresentationButton, presentationBusy);
        }

        if (PlaybackSpeedButton != null && GodotObject.IsInstanceValid(PlaybackSpeedButton))
        {
            float speed = BattleAnimationTemplate.PlaybackSpeedMultiplier;
            PlaybackSpeedButton.Text = BattleAnimationTemplate.FormatPlaybackSpeedLabel(speed);
            PlaybackSpeedButton.MouseDefaultCursorShape = CursorShape.PointingHand;
            _set_button_accent_highlight(PlaybackSpeedButton, speed > 1.5f);
        }
    }

    internal void CleanupSystemMenuAndSpeedControls()
    {
        if (BattleMenuButton != null && GodotObject.IsInstanceValid(BattleMenuButton))
            BattleMenuButton.Pressed -= OnBattleMenuButtonPressed;
        if (CancelCastButton != null && GodotObject.IsInstanceValid(CancelCastButton))
            CancelCastButton.Pressed -= OnCancelCastButtonPressed;
        if (PlaybackSpeedButton != null && GodotObject.IsInstanceValid(PlaybackSpeedButton))
            PlaybackSpeedButton.Pressed -= OnPlaybackSpeedButtonPressed;
        if (SkipPresentationButton != null && GodotObject.IsInstanceValid(SkipPresentationButton))
            SkipPresentationButton.Pressed -= OnSkipPresentationButtonPressed;
        DisconnectBattleSystemMenuOverlaySignals();
        BattleMenuButton = null;
        CancelCastButton = null;
        PlaybackSpeedButton = null;
        SkipPresentationButton = null;
        _battle_system_menu_overlay = null;
        _battle_system_menu_canvas = null;
        _battle_system_menu_shade = null;
        _battle_system_menu_resume_button = null;
        _battle_system_menu_display_settings_button = null;
        _battle_system_menu_load_save_button = null;
        _battle_system_menu_retreat_button = null;
        _battle_system_menu_return_title_button = null;
        _battle_system_menu_hint_label = null;
        _pending_system_menu_confirm = BattleSystemMenuConfirmKind.None;
    }

    private void EnsureBattleSystemMenuOverlay()
    {
        if (
            _battle_system_menu_overlay != null
            && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        )
            return;

        Control hudRoot = GetNodeOrNull<Control>("HudRoot") ?? this;
        Theme chronicleTheme = GD.Load<Theme>("res://scenes/ui/styles/chronicle_theme.tres");
        _battle_system_menu_overlay = new Control
        {
            Name = "BattleSystemMenuOverlay",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
            ZIndex = 1040,
            Theme = chronicleTheme,
        };
        _set_control_full_rect(_battle_system_menu_overlay);
        _battle_system_menu_overlay.TreeExiting += OnBattleSystemMenuOverlayTreeExiting;
        _battle_system_menu_overlay.VisibilityChanged += OnBattleSystemMenuOverlayVisibilityChanged;
        hudRoot.AddChild(_battle_system_menu_overlay);

        _battle_system_menu_canvas = new CanvasLayer
        {
            Name = "BattleSystemMenuCanvas",
            Layer = 25,
            Visible = false,
        };
        _battle_system_menu_overlay.AddChild(_battle_system_menu_canvas);

        _battle_system_menu_shade = new ColorRect
        {
            Name = "BattleSystemMenuShade",
            Color = new Color(0.018f, 0.023f, 0.03f, 0.56f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _set_control_full_rect(_battle_system_menu_shade);
        _battle_system_menu_shade.GuiInput += OnBattleSystemMenuShadeGuiInput;
        _battle_system_menu_canvas.AddChild(_battle_system_menu_shade);

        var center = new CenterContainer
        {
            Name = "BattleSystemMenuCenter",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _set_control_full_rect(center);
        _battle_system_menu_canvas.AddChild(center);

        var panel = new PanelContainer
        {
            Name = "BattleSystemMenuPanel",
            CustomMinimumSize = new Vector2(400, 0),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Stop,
            Theme = chronicleTheme,
        };
        StyleBox chroniclePanelBase = GD.Load<StyleBox>("res://scenes/ui/styles/chronicle_panel.tres");
        StyleBox panelStyle = chroniclePanelBase != null
            ? (StyleBox)chroniclePanelBase.Duplicate()
            : _build_panel_style(
                BattleUiTheme.PANEL_BG_ALT(),
                BattleUiTheme.PANEL_EDGE(),
                BattleUiTheme.PANEL_RADIUS_MEDIUM(),
                BattleUiTheme.PANEL_BORDER()
            );
        panelStyle.ContentMarginLeft = 28;
        panelStyle.ContentMarginRight = 28;
        panelStyle.ContentMarginTop = 24;
        panelStyle.ContentMarginBottom = 24;
        panel.AddThemeStyleboxOverride("panel", panelStyle);
        center.AddChild(panel);

        var content = new VBoxContainer { Name = "BattleSystemMenuContent" };
        content.AddThemeConstantOverride("separation", 12);
        panel.AddChild(content);

        var titleLabel = new Label
        {
            Name = "BattleSystemMenuTitleLabel",
            Text = "战斗菜单",
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "ChronicleTitle",
        };
        content.AddChild(titleLabel);

        var subtitleLabel = new Label
        {
            Name = "BattleSystemMenuSubtitleLabel",
            Text = "暂停操作 · 系统与战局选项",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _style_header_label(subtitleLabel, 12, BattleUiTheme.TEXT_SECONDARY());
        content.AddChild(subtitleLabel);

        content.AddChild(new HSeparator { Name = "BattleSystemMenuSeparator" });

        _battle_system_menu_resume_button = CreateSystemMenuModalButton(
            "BattleSystemMenuResumeButton",
            "继续战斗",
            "ChroniclePrimary"
        );
        _battle_system_menu_resume_button.Pressed += OnSystemMenuResumePressed;
        content.AddChild(_battle_system_menu_resume_button);

        _battle_system_menu_display_settings_button = CreateSystemMenuModalButton(
            "BattleSystemMenuDisplaySettingsButton",
            "显示设置",
            "ChronicleQuiet"
        );
        _battle_system_menu_display_settings_button.Pressed += OnSystemMenuDisplaySettingsPressed;
        content.AddChild(_battle_system_menu_display_settings_button);

        _battle_system_menu_load_save_button = CreateSystemMenuModalButton(
            "BattleSystemMenuLoadSaveButton",
            "读取存档",
            "ChronicleQuiet"
        );
        _battle_system_menu_load_save_button.Pressed += OnSystemMenuLoadSavePressed;
        content.AddChild(_battle_system_menu_load_save_button);

        _battle_system_menu_retreat_button = CreateSystemMenuModalButton(
            "BattleSystemMenuRetreatButton",
            SYSTEM_MENU_RETREAT_LABEL,
            "ChronicleQuiet"
        );
        _battle_system_menu_retreat_button.Pressed += OnSystemMenuRetreatPressed;
        content.AddChild(_battle_system_menu_retreat_button);

        _battle_system_menu_return_title_button = CreateSystemMenuModalButton(
            "BattleSystemMenuReturnTitleButton",
            SYSTEM_MENU_RETURN_TITLE_LABEL,
            "ChronicleQuiet"
        );
        _battle_system_menu_return_title_button.Pressed += OnSystemMenuReturnTitlePressed;
        content.AddChild(_battle_system_menu_return_title_button);

        _battle_system_menu_hint_label = new Label
        {
            Name = "BattleSystemMenuHintLabel",
            Text = SYSTEM_MENU_DEFAULT_HINT,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(320, 0),
        };
        _style_header_label(_battle_system_menu_hint_label, 12, BattleUiTheme.TEXT_SECONDARY());
        content.AddChild(_battle_system_menu_hint_label);
    }

    private static Button CreateSystemMenuModalButton(
        string name,
        string text,
        string themeTypeVariation
    ) =>
        new()
        {
            Name = name,
            Text = text,
            CustomMinimumSize = new Vector2(0, 40),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            ThemeTypeVariation = themeTypeVariation,
        };

    private void ResetSystemMenuConfirmState()
    {
        _pending_system_menu_confirm = BattleSystemMenuConfirmKind.None;
        RefreshSystemMenuConfirmButtons();
    }

    private void RefreshSystemMenuConfirmButtons()
    {
        bool confirmingRetreat = _pending_system_menu_confirm == BattleSystemMenuConfirmKind.Retreat;
        bool confirmingReturnTitle =
            _pending_system_menu_confirm == BattleSystemMenuConfirmKind.ReturnToTitle;

        if (
            _battle_system_menu_retreat_button != null
            && GodotObject.IsInstanceValid(_battle_system_menu_retreat_button)
        )
        {
            _battle_system_menu_retreat_button.Text = confirmingRetreat
                ? SYSTEM_MENU_RETREAT_CONFIRM_LABEL
                : SYSTEM_MENU_RETREAT_LABEL;
            _battle_system_menu_retreat_button.ThemeTypeVariation = confirmingRetreat
                ? "ChroniclePrimary"
                : "ChronicleQuiet";
            _set_button_accent_highlight(_battle_system_menu_retreat_button, confirmingRetreat);
        }

        if (
            _battle_system_menu_return_title_button != null
            && GodotObject.IsInstanceValid(_battle_system_menu_return_title_button)
        )
        {
            _battle_system_menu_return_title_button.Text = confirmingReturnTitle
                ? SYSTEM_MENU_RETURN_TITLE_CONFIRM_LABEL
                : SYSTEM_MENU_RETURN_TITLE_LABEL;
            _battle_system_menu_return_title_button.ThemeTypeVariation = confirmingReturnTitle
                ? "ChroniclePrimary"
                : "ChronicleQuiet";
            _set_button_accent_highlight(
                _battle_system_menu_return_title_button,
                confirmingReturnTitle
            );
        }

        if (
            _battle_system_menu_hint_label != null
            && GodotObject.IsInstanceValid(_battle_system_menu_hint_label)
        )
        {
            _battle_system_menu_hint_label.Text = confirmingRetreat
                ? SYSTEM_MENU_RETREAT_CONFIRM_HINT
                : confirmingReturnTitle
                    ? SYSTEM_MENU_RETURN_TITLE_CONFIRM_HINT
                    : SYSTEM_MENU_DEFAULT_HINT;
        }
    }

    private void OnBattleMenuButtonPressed() => ToggleBattleSystemMenu();

    private void OnCancelCastButtonPressed() => EmitSignal(SignalName.battle_cancel_cast_requested);

    private void OnPlaybackSpeedButtonPressed() => CycleBattlePlaybackSpeed();

    private void OnSkipPresentationButtonPressed() => SkipCurrentPresentation();

    private void OnSystemMenuResumePressed() => CloseBattleSystemMenu();

    private void OnSystemMenuDisplaySettingsPressed()
    {
        CloseBattleSystemMenu();
        EmitSignal(SignalName.battle_display_settings_requested);
    }

    private void OnSystemMenuLoadSavePressed()
    {
        CloseBattleSystemMenu();
        EmitSignal(SignalName.battle_load_save_requested);
    }

    private void OnSystemMenuRetreatPressed()
    {
        if (_pending_system_menu_confirm != BattleSystemMenuConfirmKind.Retreat)
        {
            _pending_system_menu_confirm = BattleSystemMenuConfirmKind.Retreat;
            RefreshSystemMenuConfirmButtons();
            return;
        }
        CloseBattleSystemMenu();
        EmitSignal(SignalName.battle_retreat_requested);
    }

    private void OnSystemMenuReturnTitlePressed()
    {
        if (_pending_system_menu_confirm != BattleSystemMenuConfirmKind.ReturnToTitle)
        {
            _pending_system_menu_confirm = BattleSystemMenuConfirmKind.ReturnToTitle;
            RefreshSystemMenuConfirmButtons();
            return;
        }
        CloseBattleSystemMenu();
        EmitSignal(SignalName.battle_return_to_title_requested);
    }

    private void OnBattleSystemMenuShadeGuiInput(InputEvent @event)
    {
        if (!IsBattleSystemMenuOpen)
            return;
        if (
            @event is InputEventMouseButton
            {
                Pressed: true,
                ButtonIndex: MouseButton.Left
            }
        )
        {
            _battle_system_menu_shade?.AcceptEvent();
            CloseBattleSystemMenu();
        }
    }

    private void OnBattleSystemMenuOverlayVisibilityChanged()
    {
        if (
            _battle_system_menu_canvas != null
            && GodotObject.IsInstanceValid(_battle_system_menu_canvas)
            && _battle_system_menu_overlay != null
            && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        )
            _battle_system_menu_canvas.Visible = _battle_system_menu_overlay.IsVisibleInTree();
    }

    private void OnBattleSystemMenuOverlayTreeExiting()
    {
        DisconnectBattleSystemMenuOverlaySignals();
        _battle_system_menu_overlay = null;
        _battle_system_menu_canvas = null;
        _battle_system_menu_shade = null;
        _battle_system_menu_resume_button = null;
        _battle_system_menu_display_settings_button = null;
        _battle_system_menu_load_save_button = null;
        _battle_system_menu_retreat_button = null;
        _battle_system_menu_return_title_button = null;
        _battle_system_menu_hint_label = null;
        _pending_system_menu_confirm = BattleSystemMenuConfirmKind.None;
    }

    private void DisconnectBattleSystemMenuOverlaySignals()
    {
        if (
            _battle_system_menu_overlay != null
            && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        )
        {
            _battle_system_menu_overlay.TreeExiting -= OnBattleSystemMenuOverlayTreeExiting;
            _battle_system_menu_overlay.VisibilityChanged -=
                OnBattleSystemMenuOverlayVisibilityChanged;
        }
        if (
            _battle_system_menu_shade != null
            && GodotObject.IsInstanceValid(_battle_system_menu_shade)
        )
            _battle_system_menu_shade.GuiInput -= OnBattleSystemMenuShadeGuiInput;
        if (
            _battle_system_menu_resume_button != null
            && GodotObject.IsInstanceValid(_battle_system_menu_resume_button)
        )
            _battle_system_menu_resume_button.Pressed -= OnSystemMenuResumePressed;
        if (
            _battle_system_menu_display_settings_button != null
            && GodotObject.IsInstanceValid(_battle_system_menu_display_settings_button)
        )
            _battle_system_menu_display_settings_button.Pressed -=
                OnSystemMenuDisplaySettingsPressed;
        if (
            _battle_system_menu_load_save_button != null
            && GodotObject.IsInstanceValid(_battle_system_menu_load_save_button)
        )
            _battle_system_menu_load_save_button.Pressed -= OnSystemMenuLoadSavePressed;
        if (
            _battle_system_menu_retreat_button != null
            && GodotObject.IsInstanceValid(_battle_system_menu_retreat_button)
        )
            _battle_system_menu_retreat_button.Pressed -= OnSystemMenuRetreatPressed;
        if (
            _battle_system_menu_return_title_button != null
            && GodotObject.IsInstanceValid(_battle_system_menu_return_title_button)
        )
            _battle_system_menu_return_title_button.Pressed -= OnSystemMenuReturnTitlePressed;
    }
}
