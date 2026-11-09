using System.Linq;
using Godot;

public partial class BattleMapPanel
{
    private Button _preparedMovementButton;
    private BattlePreparedMovementView _preparedMovementDock = BattlePreparedMovementView.Empty;
    private bool _choosingPreparedMovement;

    private void CreatePreparedMovementControls(HBoxContainer parent)
    {
        _preparedMovementButton = _create_dock_button("PreparedMovementButton", "登船步 · 0 AP");
        _preparedMovementButton.Visible = false;
        _preparedMovementButton.Pressed += () =>
        {
            _choosingPreparedMovement = !_choosingPreparedMovement && _preparedMovementDock.Enabled;
            // Clear the skill selector through its existing owner before showing movement endpoints.
            EmitSignal(SignalName.battle_clear_skill_pressed);
            RefreshPreparedMovementControls();
            ApplyPreparedMovementSelection();
        };
        parent.AddChild(_preparedMovementButton);
    }

    private void RefreshPreparedMovementControls()
    {
        if (_preparedMovementButton == null) return;
        bool enabled = _preparedMovementDock.Enabled && !IsPresentationBusy && !IsLoadingBattle();
        if (!enabled) _choosingPreparedMovement = false;
        _preparedMovementButton.Visible = _preparedMovementDock.Visible;
        _preparedMovementButton.Disabled = !enabled;
        _preparedMovementButton.Text = _choosingPreparedMovement ? "取消登船选点" : "登船步 · 0 AP";
        _preparedMovementButton.TooltipText = $"向 {_preparedMovementDock.TargetDisplayName} 接舷 · 剩余 {_preparedMovementDock.RemainingTu} TU\n{_preparedMovementDock.Reason}";
        if (_choosingPreparedMovement && hint_label != null)
        {
            hint_label.Text = "登船步：选择高亮落点；右键或点击取消可保留准备。";
            hint_label.Visible = true;
        }
    }

    private void ApplyPreparedMovementSelection()
    {
        if (!_choosingPreparedMovement || _battle_board == null) return;
        var coords = _preparedMovementDock.Choices.Where(choice => choice.Enabled).Select(choice => choice.Coord).ToArray();
        var badges = _preparedMovementDock.Choices.Where(choice => choice.Enabled)
            .ToDictionary(choice => choice.Coord, choice => $"登船 {choice.Distance} 格");
        _battle_board.UpdateSelection(new Vector2I(-1, -1), valid_target_coords: coords,
            target_selection_mode: "movement", target_hit_badges: badges);
        _request_map_viewport_update();
    }

    private bool HandlePreparedMovementClick(Vector2I coord)
    {
        if (!_choosingPreparedMovement) return false;
        if (IsPresentationBusy || !_preparedMovementDock.Enabled) return true;
        var choice = _preparedMovementDock.Choices.FirstOrDefault(candidate => candidate.Coord == coord && candidate.Enabled);
        if (choice == null) return true;
        var command = new BattleCommand { CommandKind = BattleCommandKind.PreparedMove,
            unit_id = _preparedMovementDock.ActorId, target_coord = coord };
        // Revalidate the selected endpoint immediately; the dock is a detached snapshot.
        BattlePreview preview = _runtime_proxy?.PreviewBattleCommand(command);
        if (preview?.allowed != true) return true;
        _choosingPreparedMovement = false;
        _runtime_proxy.IssueBattleCommand(command);
        RefreshPreparedMovementControls();
        return true;
    }

    private bool CancelPreparedMovementSelection()
    {
        if (!_choosingPreparedMovement) return false;
        _choosingPreparedMovement = false;
        EmitSignal(SignalName.battle_clear_skill_pressed);
        RefreshPreparedMovementControls();
        return true;
    }

    private bool HandlePreparedMovementHover(Vector2I coord)
    {
        if (!_choosingPreparedMovement) return false;
        var choice = _preparedMovementDock.Choices.FirstOrDefault(candidate => candidate.Coord == coord && candidate.Enabled);
        BattlePreview preview = choice == null ? null : _runtime_proxy?.PreviewBattleCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.PreparedMove, unit_id = _preparedMovementDock.ActorId,
            target_coord = coord,
        });
        _battle_board?.SetEffectPreviewCoords(preview?.allowed == true ? preview.SourceRetreatPathTyped : null);
        if (hint_label != null && preview?.allowed == true)
        {
            string terrain = preview.BonusStepPath?.ExpectedContactDamage > 0
                ? $" · 预计地形伤害 {preview.BonusStepPath.ExpectedContactDamage}" : "";
            string stops = preview.BonusStepPath?.Endpoints?.Count > 1 ? " · 地形可能中断移动" : "";
            hint_label.Text = $"登船 {choice.Distance} 格 · 0 AP{terrain}{stops}；右键取消。";
        }
        else RefreshPreparedMovementControls();
        _request_map_viewport_update();
        return true;
    }
}
