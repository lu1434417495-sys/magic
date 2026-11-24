using System;
using Godot;

internal sealed class BattlePreparedMovementStageHandler
{
    private readonly GameRuntimeBattleSelection _selection;
    private bool _choosingPreparedMovement;
    private StringName _preparedMovementActorId = "";

    internal BattlePreparedMovementStageHandler(GameRuntimeBattleSelection selection)
    {
        _selection = selection;
    }

    internal bool IsChoosingPreparedMovement => _choosingPreparedMovement;

    internal void SyncDock(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    )
    {
        if (_preparedMovementActorId != actorId)
            _choosingPreparedMovement = false;
        _preparedMovementActorId = actorId;
        if (!dockEnabled || presentationBusy)
            _choosingPreparedMovement = false;
    }

    internal bool ToggleSelection(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    )
    {
        _choosingPreparedMovement = !_choosingPreparedMovement && dockEnabled && !presentationBusy;
        _preparedMovementActorId = actorId;
        return _choosingPreparedMovement;
    }

    internal bool CancelSelection()
    {
        if (!_choosingPreparedMovement)
            return false;
        _choosingPreparedMovement = false;
        return true;
    }

    internal void Reset()
    {
        _choosingPreparedMovement = false;
        _preparedMovementActorId = "";
    }

    internal BattlePreparedMovementHoverPreview PreviewHover(
        StringName actorId,
        Vector2I coord,
        int distance,
        Func<BattleCommand, BattlePreview> fallbackPreview = null
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.PreparedMove,
            unit_id = actorId,
            target_coord = coord,
        };
        BattlePreview preview = _selection.HasPort
            ? _selection.PreviewBattleCommand(command)
            : fallbackPreview?.Invoke(command);
        if (preview?.allowed != true)
            return new BattlePreparedMovementHoverPreview(preview, "");
        string terrain = preview.BonusStepPath?.ExpectedContactDamage > 0
            ? $" · 预计地形伤害 {preview.BonusStepPath.ExpectedContactDamage}"
            : "";
        string stops = preview.BonusStepPath?.Endpoints?.Count > 1
            ? " · 地形可能中断移动"
            : "";
        string hintText = $"登船 {distance} 格 · 0 AP{terrain}{stops}；右键取消。";
        return new BattlePreparedMovementHoverPreview(preview, hintText);
    }
}
