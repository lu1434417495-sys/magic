using System;
using Godot;

public partial class BattleMapPanel
{
    [Signal]
    public delegate void battle_facing_direction_selectedEventHandler(Vector2I direction);

    private Control _facingChooser;
    private Button _facingCancel;
    private readonly BattleFacingDirectionButton[] _facingButtons = new BattleFacingDirectionButton[4];
    private readonly Action[] _facingPressedHandlers = new Action[4];
    private readonly Action[] _facingEnteredHandlers = new Action[4];
    private readonly Action[] _facingExitedHandlers = new Action[4];
    private HBoxContainer _facingDockBar;
    private readonly Button[] _facingDockButtons = new Button[4];
    private readonly Action[] _facingDockPressedHandlers = new Action[4];
    private readonly Action[] _facingDockEnteredHandlers = new Action[4];
    private readonly Action[] _facingDockExitedHandlers = new Action[4];
    private Button _facingDockCancel;
    private BattleHudCommandDockSnapshot _facingDock = BattleHudCommandDockSnapshot.Empty;
    private StringName _facingMarkerHiddenUnitId = "";
    private bool _wasChoosingFacing;
    private StringName _lastFacingUnitId = "";

    private void CreateFacingChooser()
    {
        _facingChooser = new Control { Name = "FacingChooser", Visible = false,
            MouseFilter = MouseFilterEnum.Ignore };
        GetNode<Control>("%HudRoot").AddChild(_facingChooser);
        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
        {
            int index = (int)facing;
            BattleFacing capturedFacing = facing;
            Vector2I direction = BattleFacingRules.Direction(capturedFacing);
            var button = new BattleFacingDirectionButton { Name = $"Face{capturedFacing}", Facing = capturedFacing,
                Text = "", Flat = true, Size = new(44, 36), FocusMode = FocusModeEnum.None,
                TooltipText = $"面向{BattleFacingRules.DisplayName(capturedFacing)}并结束行动" };
            Action onPressed = () => EmitSignal(SignalName.battle_facing_direction_selected, direction);
            Action onEntered = () =>
            {
                button.SetState(capturedFacing == _facingDock.Facing, true);
                PreviewFacing(capturedFacing);
            };
            Action onExited = () =>
            {
                button.SetState(capturedFacing == _facingDock.Facing, false);
                PreviewFacing(_facingDock.Facing);
            };
            _facingPressedHandlers[index] = onPressed;
            _facingEnteredHandlers[index] = onEntered;
            _facingExitedHandlers[index] = onExited;
            button.Pressed += onPressed;
            button.MouseEntered += onEntered;
            button.MouseExited += onExited;
            _facingButtons[index] = button;
            _facingChooser.AddChild(button);
        }
        _facingCancel = new Button { Name = "CancelFacing", Text = "返回行动 Esc",
            Position = new(-55, 52), Size = new(110, 30), FocusMode = FocusModeEnum.None };
        _facingCancel.Pressed += _on_clear_skill_pressed;
        _facingChooser.AddChild(_facingCancel);

        if (_command_dock_row != null)
        {
            _facingDockBar = new HBoxContainer
            {
                Name = "FacingDockBar",
                Visible = false,
            };
            _facingDockBar.AddThemeConstantOverride("separation", 6);
            var dockLabel = new Label
            {
                Name = "FacingDockLabel",
                Text = "选择面向：",
                VerticalAlignment = VerticalAlignment.Center,
            };
            _facingDockBar.AddChild(dockLabel);
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
            {
                int index = (int)facing;
                BattleFacing capturedFacing = facing;
                Vector2I direction = BattleFacingRules.Direction(capturedFacing);
                Button dockButton = _create_dock_button(
                    $"DockFace{capturedFacing}",
                    $"面向{BattleFacingRules.DisplayName(capturedFacing)}"
                );
                dockButton.TooltipText = $"面向{BattleFacingRules.DisplayName(capturedFacing)}并结束行动";
                Action onPressed = () =>
                    EmitSignal(SignalName.battle_facing_direction_selected, direction);
                Action onEntered = () => PreviewFacing(capturedFacing);
                Action onExited = () => PreviewFacing(_facingDock.Facing);
                _facingDockPressedHandlers[index] = onPressed;
                _facingDockEnteredHandlers[index] = onEntered;
                _facingDockExitedHandlers[index] = onExited;
                dockButton.Pressed += onPressed;
                dockButton.MouseEntered += onEntered;
                dockButton.MouseExited += onExited;
                _facingDockButtons[index] = dockButton;
                _facingDockBar.AddChild(dockButton);
            }
            _facingDockCancel = _create_dock_button("DockCancelFacing", "返回行动 Esc");
            _facingDockCancel.TooltipText = "取消结束面向并返回本回合行动（快捷键 Esc）";
            _facingDockCancel.Pressed += _on_clear_skill_pressed;
            _facingDockBar.AddChild(_facingDockCancel);
            _command_dock_row.AddChild(_facingDockBar);
        }
    }

    private void UnbindFacingControls()
    {
        for (int index = 0; index < _facingButtons.Length; index++)
        {
            BattleFacingDirectionButton button = _facingButtons[index];
            if (button != null && GodotObject.IsInstanceValid(button))
            {
                if (_facingPressedHandlers[index] != null)
                    button.Pressed -= _facingPressedHandlers[index];
                if (_facingEnteredHandlers[index] != null)
                    button.MouseEntered -= _facingEnteredHandlers[index];
                if (_facingExitedHandlers[index] != null)
                    button.MouseExited -= _facingExitedHandlers[index];
            }
            _facingButtons[index] = null;
            _facingPressedHandlers[index] = null;
            _facingEnteredHandlers[index] = null;
            _facingExitedHandlers[index] = null;
        }
        if (_facingCancel != null && GodotObject.IsInstanceValid(_facingCancel))
            _facingCancel.Pressed -= _on_clear_skill_pressed;
        _facingCancel = null;
        _facingChooser = null;

        for (int index = 0; index < _facingDockButtons.Length; index++)
        {
            Button dockButton = _facingDockButtons[index];
            if (dockButton != null && GodotObject.IsInstanceValid(dockButton))
            {
                if (_facingDockPressedHandlers[index] != null)
                    dockButton.Pressed -= _facingDockPressedHandlers[index];
                if (_facingDockEnteredHandlers[index] != null)
                    dockButton.MouseEntered -= _facingDockEnteredHandlers[index];
                if (_facingDockExitedHandlers[index] != null)
                    dockButton.MouseExited -= _facingDockExitedHandlers[index];
            }
            _facingDockButtons[index] = null;
            _facingDockPressedHandlers[index] = null;
            _facingDockEnteredHandlers[index] = null;
            _facingDockExitedHandlers[index] = null;
        }
        if (_facingDockCancel != null && GodotObject.IsInstanceValid(_facingDockCancel))
            _facingDockCancel.Pressed -= _on_clear_skill_pressed;
        _facingDockCancel = null;
        _facingDockBar = null;
        _facingDock = BattleHudCommandDockSnapshot.Empty;
        _facingMarkerHiddenUnitId = "";
        _lastFacingUnitId = "";
        _wasChoosingFacing = false;
    }

    private void ApplyFacingChooser(BattleHudCommandDockSnapshot dock)
    {
        _facingDock = dock;
        bool choosingFacing = dock.ChoosingFacing && !IsPresentationBusy;
        StringName facingUnitId = dock.FacingUnitId ?? new StringName("");
        bool enteredChoosingFacing =
            choosingFacing && (!_wasChoosingFacing || _lastFacingUnitId != facingUnitId);
        _wasChoosingFacing = choosingFacing;
        _lastFacingUnitId = choosingFacing ? facingUnitId : new StringName("");

        if (enteredChoosingFacing)
            CenterBattleCameraOnCoord(dock.FacingCoord, preserveZoom: true, instant: false);

        if (_facingDockBar != null)
        {
            _facingDockBar.Visible = choosingFacing;
            bool dockInteractive = choosingFacing && !IsLoadingBattle();
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
            {
                Button dockButton = _facingDockButtons[(int)facing];
                if (dockButton == null)
                    continue;
                bool isCurrent = facing == dock.Facing;
                dockButton.Text = isCurrent
                    ? $"[当前] {BattleFacingRules.DisplayName(facing)}"
                    : $"面向{BattleFacingRules.DisplayName(facing)}";
                dockButton.Disabled = !dockInteractive;
                _set_button_accent_highlight(dockButton, isCurrent);
            }
            if (_facingDockCancel != null)
            {
                _facingDockCancel.Visible = choosingFacing && dock.ClearSkillEnabled;
                _facingDockCancel.Disabled = !dockInteractive || !dock.ClearSkillEnabled;
            }
        }

        if (_facingChooser == null) return;
        _facingChooser.Visible = choosingFacing;
        _facingCancel.Visible = dock.ClearSkillEnabled;
        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
            _facingButtons[(int)facing].SetState(facing == dock.Facing,
                _facingButtons[(int)facing].Hovered);
        UpdateFacingChooserPosition();
    }

    private void SyncFacingMarkerVisibility(StringName hiddenUnitId)
    {
        hiddenUnitId ??= new StringName("");
        bool markerChanged = false;
        if (_facingMarkerHiddenUnitId != hiddenUnitId && _facingMarkerHiddenUnitId != "")
            markerChanged = _battle_board?._controller?.SetFacingMarkerVisible(_facingMarkerHiddenUnitId, true) == true;
        _facingMarkerHiddenUnitId = hiddenUnitId;
        if (hiddenUnitId != "")
            markerChanged |= _battle_board?._controller?.SetFacingMarkerVisible(hiddenUnitId, false) == true;
        if (markerChanged)
            _request_map_viewport_update();
    }

    private void UpdateFacingChooserPosition()
    {
        bool shouldShowFacing = _facingDock.ChoosingFacing && !IsPresentationBusy;
        if (!shouldShowFacing || _facingChooser == null || _battle_board == null || map_viewport_container == null)
        {
            if (_facingChooser != null)
                _facingChooser.Visible = false;
            SyncFacingMarkerVisibility("");
            return;
        }
        if (!_battle_board.TryGetFacingProjection(_facingDock.FacingCoord,
            out Vector2 viewportCenter, out Vector2 viewportEast, out Vector2 viewportSouth))
        {
            _facingChooser.Visible = false;
            SyncFacingMarkerVisibility("");
            return;
        }
        _facingChooser.Visible = true;
        SyncFacingMarkerVisibility(_facingDock.FacingUnitId);
        Transform2D hudFromViewport = _facingChooser.GetParent<Control>().GetGlobalTransform().AffineInverse()
            * map_viewport_container.GetGlobalTransform();
        Vector2 hudCenter = hudFromViewport * viewportCenter;
        Vector2 hudEast = hudFromViewport * (viewportCenter + viewportEast) - hudCenter;
        Vector2 hudSouth = hudFromViewport * (viewportCenter + viewportSouth) - hudCenter;
        _facingChooser.Position = hudCenter;
        Vector2 buttonSize = BattleFacingDirectionButton.SizeForBasis(hudEast, hudSouth);
        float vertical = Math.Min(Math.Abs(hudEast.Y), Math.Abs(hudSouth.Y));
        float ring = Math.Max(.27f, (buttonSize.Y + 6) / Math.Max(2 * vertical, 1));
        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
        {
            BattleFacingDirectionButton button = _facingButtons[(int)facing];
            button.SetProjection(hudEast, hudSouth);
            if (!button.Size.IsEqualApprox(buttonSize)) button.Size = buttonSize;
            Vector2 center = BattleDirectionMarker.Project(facing, hudEast, hudSouth) * ring;
            button.Position = center - buttonSize * .5f;
        }
        float lower = Math.Max(Math.Abs(hudEast.Y), Math.Abs(hudSouth.Y)) * ring;
        _facingCancel.Position = new Vector2(-_facingCancel.Size.X * .5f,
            lower + buttonSize.Y * .5f + 10);
    }

    private void PreviewFacing(BattleFacing facing)
    {
        if (!_facingDock.ChoosingFacing || IsPresentationBusy) return;
        _battle_board?._controller?.PreviewUnitFacing(_facingDock.FacingUnitId, facing);
        _request_map_viewport_update();
    }
}
