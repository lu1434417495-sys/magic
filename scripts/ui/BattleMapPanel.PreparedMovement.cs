using Godot;

public partial class BattleMapPanel
{
    private BattlePreparedMovementView _preparedMovementDock
    {
        get => _tacticalGearActionPresenter?.PreparedMovementDock ?? BattlePreparedMovementView.Empty;
        set
        {
            if (_tacticalGearActionPresenter != null)
                _tacticalGearActionPresenter.PreparedMovementDock = value;
        }
    }

    private bool IsChoosingPreparedMovement() =>
        _tacticalGearActionPresenter?.IsChoosingPreparedMovement() == true;

    private void SyncPreparedMovementDockSelection(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) => _tacticalGearActionPresenter?.SyncPreparedMovementDockSelection(
        actorId,
        dockEnabled,
        presentationBusy
    );

    private void RefreshPreparedMovementControls() =>
        _tacticalGearActionPresenter?.RefreshPreparedMovementControls();

    private void ApplyPreparedMovementSelection() =>
        _tacticalGearActionPresenter?.ApplyPreparedMovementSelection();

    private bool HandlePreparedMovementClick(Vector2I coord) =>
        _tacticalGearActionPresenter?.HandlePreparedMovementClick(coord) == true;

    private bool CancelPreparedMovementSelection() =>
        _tacticalGearActionPresenter?.CancelPreparedMovementSelection() == true;

    private bool HandlePreparedMovementHover(Vector2I coord) =>
        _tacticalGearActionPresenter?.HandlePreparedMovementHover(coord) == true;
}
