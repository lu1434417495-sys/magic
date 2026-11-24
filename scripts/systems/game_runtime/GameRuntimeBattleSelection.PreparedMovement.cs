using System;
using Godot;

public sealed record BattlePreparedMovementHoverPreview(
    BattlePreview Preview,
    string HintText
);

public sealed partial class GameRuntimeBattleSelection
{
    internal bool IsChoosingPreparedMovement =>
        _preparedMovementHandler.IsChoosingPreparedMovement;

    internal void SyncPreparedMovementDock(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) => _preparedMovementHandler.SyncDock(actorId, dockEnabled, presentationBusy);

    internal bool TogglePreparedMovementSelection(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) => _preparedMovementHandler.ToggleSelection(actorId, dockEnabled, presentationBusy);

    internal bool CancelPreparedMovementSelection() =>
        _preparedMovementHandler.CancelSelection();

    internal BattlePreparedMovementHoverPreview PreviewPreparedMovementHover(
        StringName actorId,
        Vector2I coord,
        int distance,
        Func<BattleCommand, BattlePreview> fallbackPreview = null
    ) => _preparedMovementHandler.PreviewHover(actorId, coord, distance, fallbackPreview);

    bool IBattleSelectionSessionSurface.IsChoosingPreparedMovement => IsChoosingPreparedMovement;

    void IBattleSelectionSessionSurface.SyncPreparedMovementDock(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) => SyncPreparedMovementDock(actorId, dockEnabled, presentationBusy);

    bool IBattleSelectionSessionSurface.TogglePreparedMovementSelection(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) => TogglePreparedMovementSelection(actorId, dockEnabled, presentationBusy);

    bool IBattleSelectionSessionSurface.CancelPreparedMovementSelection() =>
        CancelPreparedMovementSelection();

    BattlePreparedMovementHoverPreview IBattleSelectionSessionSurface.PreviewPreparedMovementHover(
        StringName actorId,
        Vector2I coord,
        int distance,
        Func<BattleCommand, BattlePreview> fallbackPreview
    ) => PreviewPreparedMovementHover(actorId, coord, distance, fallbackPreview);
}
