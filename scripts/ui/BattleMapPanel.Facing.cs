using System;
using Godot;

public partial class BattleMapPanel
{
    [Signal]
    public delegate void battle_facing_direction_selectedEventHandler(Vector2I direction);

    private Control _facingChooser;
    private Button _facingCancel;
    private readonly BattleFacingDirectionButton[] _facingButtons = new BattleFacingDirectionButton[4];
    private BattleHudCommandDockSnapshot _facingDock = BattleHudCommandDockSnapshot.Empty;
    private StringName _facingMarkerHiddenUnitId = "";

    private void CreateFacingChooser()
    {
        _facingChooser = new Control { Name = "FacingChooser", Visible = false,
            MouseFilter = MouseFilterEnum.Ignore };
        GetNode<Control>("%HudRoot").AddChild(_facingChooser);
        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
        {
            Vector2I direction = BattleFacingRules.Direction(facing);
            var button = new BattleFacingDirectionButton { Name = $"Face{facing}", Facing = facing,
                Text = "", Flat = true, Size = new(44, 36), FocusMode = FocusModeEnum.None,
                TooltipText = $"面向{BattleFacingRules.DisplayName(facing)}并结束行动" };
            button.Pressed += () => EmitSignal(SignalName.battle_facing_direction_selected, direction);
            button.MouseEntered += () =>
            {
                button.SetState(facing == _facingDock.Facing, true);
                PreviewFacing(facing);
            };
            button.MouseExited += () =>
            {
                button.SetState(facing == _facingDock.Facing, false);
                PreviewFacing(_facingDock.Facing);
            };
            _facingButtons[(int)facing] = button;
            _facingChooser.AddChild(button);
        }
        _facingCancel = new Button { Name = "CancelFacing", Text = "返回行动 Esc",
            Position = new(-55, 52), Size = new(110, 30), FocusMode = FocusModeEnum.None };
        _facingCancel.Pressed += _on_clear_skill_pressed;
        _facingChooser.AddChild(_facingCancel);
    }

    private void ApplyFacingChooser(BattleHudCommandDockSnapshot dock)
    {
        _facingDock = dock;
        if (_facingChooser == null) return;
        _facingChooser.Visible = dock.ChoosingFacing && !IsPresentationBusy;
        _facingCancel.Visible = dock.ClearSkillEnabled;
        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
            _facingButtons[(int)facing].SetState(facing == dock.Facing,
                _facingButtons[(int)facing].Hovered);
        UpdateFacingChooserPosition();
    }

    private void UpdateFacingChooserPosition()
    {
        StringName hiddenUnitId = _facingChooser?.Visible == true ? _facingDock.FacingUnitId : "";
        bool markerChanged = false;
        if (_facingMarkerHiddenUnitId != hiddenUnitId && _facingMarkerHiddenUnitId != "")
            markerChanged = _battle_board?._controller?.SetFacingMarkerVisible(_facingMarkerHiddenUnitId, true) == true;
        _facingMarkerHiddenUnitId = hiddenUnitId;
        if (hiddenUnitId != "")
            markerChanged |= _battle_board?._controller?.SetFacingMarkerVisible(hiddenUnitId, false) == true;
        if (markerChanged) _request_map_viewport_update();
        if (_facingChooser?.Visible != true || _battle_board == null || map_viewport_container == null) return;
        if (!_battle_board.TryGetFacingProjection(_facingDock.FacingCoord,
            out Vector2 viewportCenter, out Vector2 viewportEast, out Vector2 viewportSouth))
        {
            _facingChooser.Visible = false;
            return;
        }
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
