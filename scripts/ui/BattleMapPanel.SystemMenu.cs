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

    private SystemMenuOverlay _battle_system_menu_overlay;
    private bool _last_can_cancel_cast;
    private string _last_cancel_cast_label = DEFAULT_CANCEL_CAST_LABEL;

    public bool IsBattleSystemMenuOpen =>
        _battle_system_menu_overlay != null
        && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        && _battle_system_menu_overlay.IsOpen;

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
            Container cancelHost =
                _tactical_action_strip != null
                && GodotObject.IsInstanceValid(_tactical_action_strip)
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
        _battle_system_menu_overlay.Open();
    }

    public void CloseBattleSystemMenu()
    {
        if (
            _battle_system_menu_overlay != null
            && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        )
            _battle_system_menu_overlay.Close();
    }

    public bool TryCloseBattleSystemMenu()
    {
        return _battle_system_menu_overlay != null
            && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
            && _battle_system_menu_overlay.TryClose();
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
        if (
            _battle_system_menu_overlay != null
            && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        )
            _battle_system_menu_overlay.TreeExiting -= OnBattleSystemMenuOverlayTreeExiting;
        BattleMenuButton = null;
        CancelCastButton = null;
        PlaybackSpeedButton = null;
        SkipPresentationButton = null;
        _battle_system_menu_overlay = null;
    }

    private void EnsureBattleSystemMenuOverlay()
    {
        if (
            _battle_system_menu_overlay != null
            && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        )
            return;

        Control hudRoot = GetNodeOrNull<Control>("HudRoot") ?? this;
        var overlay = new SystemMenuOverlay();
        overlay.Configure(
            new SystemMenuConfig
            {
                OverlayName = "BattleSystemMenuOverlay",
                NodeNamePrefix = "BattleSystemMenu",
                CanvasLayerIndex = 25,
                Title = "战斗菜单",
                Subtitle = "暂停操作 · 系统与战局选项",
                DefaultHint = SYSTEM_MENU_DEFAULT_HINT,
                Actions = new[]
                {
                    new SystemMenuActionSpec
                    {
                        ActionId = "resume",
                        NodeName = "BattleSystemMenuResumeButton",
                        Label = "继续战斗",
                        ThemeTypeVariation = "ChroniclePrimary",
                        CloseOnTrigger = true,
                    },
                    new SystemMenuActionSpec
                    {
                        ActionId = "display_settings",
                        NodeName = "BattleSystemMenuDisplaySettingsButton",
                        Label = "显示设置",
                        ThemeTypeVariation = "ChronicleQuiet",
                        CloseOnTrigger = true,
                        OnTriggered = OnSystemMenuDisplaySettingsTriggered,
                    },
                    new SystemMenuActionSpec
                    {
                        ActionId = "load_save",
                        NodeName = "BattleSystemMenuLoadSaveButton",
                        Label = "读取存档",
                        ThemeTypeVariation = "ChronicleQuiet",
                        CloseOnTrigger = true,
                        OnTriggered = OnSystemMenuLoadSaveTriggered,
                    },
                    new SystemMenuActionSpec
                    {
                        ActionId = "retreat",
                        NodeName = "BattleSystemMenuRetreatButton",
                        Label = SYSTEM_MENU_RETREAT_LABEL,
                        ThemeTypeVariation = "ChronicleQuiet",
                        RequiresDoubleConfirm = true,
                        ConfirmLabel = SYSTEM_MENU_RETREAT_CONFIRM_LABEL,
                        ConfirmHint = SYSTEM_MENU_RETREAT_CONFIRM_HINT,
                        CloseOnTrigger = true,
                        OnTriggered = OnSystemMenuRetreatTriggered,
                    },
                    new SystemMenuActionSpec
                    {
                        ActionId = "return_title",
                        NodeName = "BattleSystemMenuReturnTitleButton",
                        Label = SYSTEM_MENU_RETURN_TITLE_LABEL,
                        ThemeTypeVariation = "ChronicleQuiet",
                        RequiresDoubleConfirm = true,
                        ConfirmLabel = SYSTEM_MENU_RETURN_TITLE_CONFIRM_LABEL,
                        ConfirmHint = SYSTEM_MENU_RETURN_TITLE_CONFIRM_HINT,
                        CloseOnTrigger = true,
                        OnTriggered = OnSystemMenuReturnTitleTriggered,
                    },
                },
            }
        );
        overlay.TreeExiting += OnBattleSystemMenuOverlayTreeExiting;
        hudRoot.AddChild(overlay);
        _battle_system_menu_overlay = overlay;
    }

    private void OnBattleMenuButtonPressed() => ToggleBattleSystemMenu();

    private void OnCancelCastButtonPressed() => EmitSignal(SignalName.battle_cancel_cast_requested);

    private void OnPlaybackSpeedButtonPressed() => CycleBattlePlaybackSpeed();

    private void OnSkipPresentationButtonPressed() => SkipCurrentPresentation();

    private void OnSystemMenuDisplaySettingsTriggered() =>
        EmitSignal(SignalName.battle_display_settings_requested);

    private void OnSystemMenuLoadSaveTriggered() =>
        EmitSignal(SignalName.battle_load_save_requested);

    private void OnSystemMenuRetreatTriggered() =>
        EmitSignal(SignalName.battle_retreat_requested);

    private void OnSystemMenuReturnTitleTriggered() =>
        EmitSignal(SignalName.battle_return_to_title_requested);

    private void OnBattleSystemMenuOverlayTreeExiting()
    {
        if (
            _battle_system_menu_overlay != null
            && GodotObject.IsInstanceValid(_battle_system_menu_overlay)
        )
            _battle_system_menu_overlay.TreeExiting -= OnBattleSystemMenuOverlayTreeExiting;
        _battle_system_menu_overlay = null;
    }
}
