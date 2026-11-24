using Godot;

public partial class BattleMapPanel
{
    [Signal]
    public delegate void battle_hunt_capture_mode_selectedEventHandler(int mode);

    private void RefreshHuntCaptureSelection() =>
        ApplyHuntCaptureSelection(
            _runtime_proxy?.GetHuntCaptureSelection() ?? BattleHuntCaptureSelectionSnapshot.Empty
        );

    internal void ApplyHuntCaptureSelection(BattleHuntCaptureSelectionSnapshot selection) =>
        _castModifierStripPresenter?.ApplyHuntCaptureSelection(selection);
}
