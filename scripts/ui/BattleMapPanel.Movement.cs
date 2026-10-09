using System;
using System.Collections.Generic;
using Godot;

public partial class BattleMapPanel
{
    internal enum PresentationEndReason { Completed, Skipped, Hidden, Replaced, Disposed }
    internal readonly record struct PresentationSynchronizationRequest(
        long Generation, StringName BattleId, PresentationEndReason Reason);
    private enum PresentationPlaybackState { Idle, Playing, AwaitingSnapshot, Hidden, Disposed }

    internal event Action PresentationPlaybackFinished;
    internal event Action<PresentationSynchronizationRequest> PresentationSynchronizationRequested;
    private PresentationPlaybackState _presentationState;
    private long _presentationGeneration;
    private StringName _presentationBattleId;
    private PresentationEndReason _presentationEndReason;
    internal bool IsMovementPlaying => _battle_board?._controller?.IsMovementPlaying == true;
    internal bool IsPresentationPlaying => _battle_board?._controller?.IsPresentationPlaying == true;
    internal bool IsPresentationBusy => IsPresentationPlaying || _presentationState is
        PresentationPlaybackState.Playing or PresentationPlaybackState.AwaitingSnapshot or PresentationPlaybackState.Hidden;

    internal bool PlayPresentation(IReadOnlyList<BattleActionPresentation> facts)
    {
        if (!IsVisibleInTree() || IsPresentationBusy || _presentationState == PresentationPlaybackState.Disposed
            || IsLoadingBattle() || _battle_board?._controller == null
            || !_battle_board._controller.PlayPresentation(facts)) return false;
        PreparePresentationPlayback();
        return true;
    }

    internal bool PlayMovements(IReadOnlyList<BattleMovementPresentation> movements)
    {
        if (!IsVisibleInTree() || IsPresentationBusy || _presentationState == PresentationPlaybackState.Disposed
            || IsLoadingBattle() || _battle_board?._controller == null
            || !_battle_board._controller.PlayMovements(movements))
            return false;
        PreparePresentationPlayback();
        return true;
    }

    private void PreparePresentationPlayback()
    {
        _presentationGeneration++;
        _presentationBattleId = _battle_board._pending_snapshot.BattleId;
        _presentationState = PresentationPlaybackState.Playing;
        ClearHoverPreview();
        _battle_board.ClearHover();
        _battle_board.UpdateSelection(new(-1, -1));
        hint_label.Text = IsMovementPlaying ? "移动中…" : "施展技能中…";
        if (_facingChooser != null) _facingChooser.Visible = false;
        _request_map_viewport_update();
    }

    internal void CancelPresentationPlayback(PresentationEndReason reason = PresentationEndReason.Skipped)
    {
        _battle_board?._controller?.CancelPresentation();
        if (reason is PresentationEndReason.Hidden or PresentationEndReason.Disposed)
            _battle_board?._controller?.ClearWindupVisuals();
        if (reason == PresentationEndReason.Disposed)
        {
            _presentationGeneration++;
            _presentationState = PresentationPlaybackState.Disposed;
            return;
        }
        if (_presentationState != PresentationPlaybackState.Playing)
            return;
        _presentationEndReason = reason;
        _presentationState = IsVisibleInTree() && reason != PresentationEndReason.Hidden
            ? PresentationPlaybackState.AwaitingSnapshot : PresentationPlaybackState.Hidden;
        RequestPresentationSynchronization();
    }

    private void ForgetPresentationPlayback()
    {
        _presentationGeneration++;
        if (_presentationState != PresentationPlaybackState.Disposed)
            _presentationState = PresentationPlaybackState.Idle;
        _battle_board?._controller?.CancelPresentation();
        _battle_board?._controller?.ClearWindupVisuals();
    }

    private void OnPresentationVisibilityChanged()
    {
        if (!IsVisibleInTree())
        {
            CancelPresentationPlayback(PresentationEndReason.Hidden);
            if (_presentationState == PresentationPlaybackState.AwaitingSnapshot)
                _presentationState = PresentationPlaybackState.Hidden;
        }
        else if (_presentationState == PresentationPlaybackState.Hidden && !_has_pending_show_battle_payload)
        {
            _presentationState = PresentationPlaybackState.AwaitingSnapshot;
            RequestPresentationSynchronization();
        }
    }

    private void RequestPresentationSynchronization()
    {
        if (_presentationState != PresentationPlaybackState.AwaitingSnapshot || !IsVisibleInTree()) return;
        PresentationSynchronizationRequested?.Invoke(new(
            _presentationGeneration, _presentationBattleId, _presentationEndReason));
    }

    internal bool IsPresentationSynchronizationCurrent(PresentationSynchronizationRequest request) =>
        request.Generation == _presentationGeneration && request.BattleId == _presentationBattleId
        && _presentationState == PresentationPlaybackState.AwaitingSnapshot && IsVisibleInTree();

    // Only a complete board AND HUD projection can release this barrier. A partial
    // unit update cannot restore participants in actions that have not played yet.
    private long BeginPresentationSnapshot(BattleBoardRenderSnapshot snapshot)
    {
        if (snapshot == null || _presentationState == PresentationPlaybackState.Disposed) return -1;
        if (snapshot.BattleId != _presentationBattleId)
        {
            ForgetPresentationPlayback();
            return -1;
        }
        if (_presentationState == PresentationPlaybackState.Playing)
        {
            _battle_board?._controller?.CancelPresentation();
            _presentationEndReason = PresentationEndReason.Replaced;
            _presentationState = PresentationPlaybackState.AwaitingSnapshot;
        }
        return IsPresentationBusy ? _presentationGeneration : -1;
    }

    private void CompletePresentationSnapshot(long generation)
    {
        if (generation < 0 || generation != _presentationGeneration
            || _presentationState is not (PresentationPlaybackState.AwaitingSnapshot or PresentationPlaybackState.Hidden)) return;
        _presentationState = PresentationPlaybackState.Idle;
        ApplyFacingChooser(_facingDock);
        PresentationPlaybackFinished?.Invoke();
    }

    private void ProcessPresentationPlayback(double delta)
    {
        if (!IsVisibleInTree()) return;
        if (_battle_board?._controller?.AdvanceTerrainFieldVisuals(delta) == true)
            _request_map_viewport_update();
        if (_battle_board?._controller?.AdvanceBarrierVisuals(delta) == true)
            _request_map_viewport_update();
        if (_battle_board?._controller?.AdvanceOrbitVisuals(delta) == true)
            _request_map_viewport_update();
        if (_battle_board?._controller?.AdvanceWindupVisuals() == true)
            _request_map_viewport_update();
        if (_battle_board?._controller?.AdvanceFacingLockReleases(delta) == true)
            _request_map_viewport_update();
        if (_presentationState != PresentationPlaybackState.Playing)
            return;
        if (IsPresentationPlaying)
            _battle_board._controller.AdvancePresentation(delta);
        _request_map_viewport_update();
        if (!IsPresentationPlaying)
        {
            _presentationEndReason = PresentationEndReason.Completed;
            _presentationState = PresentationPlaybackState.AwaitingSnapshot;
            RequestPresentationSynchronization();
        }
    }
}
