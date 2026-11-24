using System;
using System.Collections.Generic;
using Godot;

public partial class BattleMapPanel
{
    private const float PRESENTATION_CAMERA_SAFE_MARGIN_X = 0.12f;
    private const float PRESENTATION_CAMERA_SAFE_MARGIN_Y = 0.16f;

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
        FocusOffscreenPresentation(facts);
        return true;
    }

    internal bool PlayMovements(IReadOnlyList<BattleMovementPresentation> movements)
    {
        if (!IsVisibleInTree() || IsPresentationBusy || _presentationState == PresentationPlaybackState.Disposed
            || IsLoadingBattle() || _battle_board?._controller == null
            || !_battle_board._controller.PlayMovements(movements))
            return false;
        PreparePresentationPlayback();
        FocusOffscreenMovements(movements);
        return true;
    }

    private void FocusOffscreenMovements(IReadOnlyList<BattleMovementPresentation> movements)
    {
        if (movements == null || movements.Count == 0)
            return;
        var coords = new List<Vector2I>();
        foreach (BattleMovementPresentation movement in movements)
            CollectPresentationKeyCoords(movement, coords);
        FocusFirstOffscreenCoord(coords);
    }

    private void FocusOffscreenPresentation(IReadOnlyList<BattleActionPresentation> facts)
    {
        if (facts == null || facts.Count == 0)
            return;
        var coords = new List<Vector2I>();
        foreach (BattleActionPresentation fact in facts)
            CollectPresentationKeyCoords(fact, coords);
        FocusFirstOffscreenCoord(coords);
    }

    private void FocusFirstOffscreenCoord(List<Vector2I> keyCoords)
    {
        BattleBoardRenderSnapshot snapshot = _battle_board?._pending_snapshot;
        if (snapshot == null || keyCoords == null || keyCoords.Count == 0)
            return;
        foreach (Vector2I coord in keyCoords)
        {
            if (!snapshot.ContainsCell(coord))
                continue;
            if (
                !_battle_board.IsCoordInViewportSafeArea(
                    coord,
                    PRESENTATION_CAMERA_SAFE_MARGIN_X,
                    PRESENTATION_CAMERA_SAFE_MARGIN_Y
                )
            )
            {
                CenterBattleCameraOnCoord(coord, preserveZoom: true, instant: false);
                return;
            }
        }
    }

    private void CollectPresentationKeyCoords(BattleActionPresentation fact, List<Vector2I> coords)
    {
        if (fact == null)
            return;
        switch (fact)
        {
            case BattleMovementPresentation movement:
                if (movement.Path.Count > 0)
                {
                    AddDistinctCoord(coords, movement.Path[^1]);
                    AddDistinctCoord(coords, movement.Path[0]);
                }
                break;
            case BattleMeleeStrikePresentation melee:
                AddUnitSnapshotCoord(coords, melee.SourceBefore);
                AddUnitSnapshotCoord(coords, melee.TargetBefore);
                break;
            case BattleRangedShotPresentation ranged:
                AddUnitSnapshotCoord(coords, ranged.SourceBefore);
                AddUnitSnapshotCoord(coords, ranged.TargetBefore);
                break;
            case BattleUnitSpellPresentation spell:
                AddUnitSnapshotCoord(coords, spell.SourceBefore);
                AddUnitSnapshotCoord(coords, spell.TargetBefore);
                break;
            case BattleGroundImpactPresentation impact:
                AddUnitSnapshotCoord(coords, impact.SourceBefore);
                AddDistinctCoord(coords, impact.TargetCoord);
                break;
            case BattleBlinkStrikePresentation blink:
                AddDistinctCoord(coords, blink.Destination);
                AddDistinctCoord(coords, blink.Origin);
                AddUnitSnapshotCoord(coords, blink.TargetBefore);
                break;
            case BattleTeleportPresentation teleport:
                AddUnitSnapshotCoord(coords, teleport.SourceAfter);
                AddUnitSnapshotCoord(coords, teleport.SourceBefore);
                break;
            case BattleJumpPresentation jump:
                AddUnitSnapshotCoord(coords, jump.SourceAfter);
                AddUnitSnapshotCoord(coords, jump.SourceBefore);
                break;
            case BattlePositionSwapPresentation swap:
                AddUnitSnapshotCoord(coords, swap.SourceBefore);
                AddUnitSnapshotCoord(coords, swap.TargetBefore);
                break;
            case BattleEnergySlashPresentation slash:
                AddUnitSnapshotCoord(coords, slash.SourceBefore);
                AddUnitSnapshotCoord(coords, slash.TargetBefore);
                break;
            case BattleDirectionalBeamPresentation beam:
                AddUnitSnapshotCoord(coords, beam.SourceBefore);
                AddDistinctCoord(coords, beam.TargetCoord);
                break;
            case BattleChainPresentation chain:
                AddUnitSnapshotCoord(coords, chain.SourceBefore);
                if (chain.Hops != null)
                {
                    foreach (BattleChainPresentationHop hop in chain.Hops)
                        if (hop != null) AddDistinctCoord(coords, hop.TargetCoord);
                }
                break;
            case BattlePathSweepPresentation sweep:
                AddUnitSnapshotCoord(coords, sweep.SourceBefore);
                if (sweep.Steps != null && sweep.Steps.Count > 0)
                    AddUnitSnapshotCoord(coords, sweep.Steps[^1]?.SourceAtEntry);
                break;
            case BattleRepeatAttackPresentation repeat:
                AddUnitSnapshotCoord(coords, repeat.SourceBefore);
                AddUnitSnapshotCoord(coords, repeat.TargetBefore);
                break;
            case BattleSequentialLancePresentation lance:
                AddUnitSnapshotCoord(coords, lance.SourceBefore);
                if (lance.Contacts != null)
                {
                    foreach (BattleSequentialLanceContact contact in lance.Contacts)
                        AddUnitSnapshotCoord(coords, contact?.TargetBefore);
                }
                break;
            case BattleWindupPresentation windup:
                AddUnitSnapshotCoord(coords, windup.SourceBefore);
                AddUnitSnapshotCoord(coords, windup.TargetBefore);
                break;
            case BattleOrderedProjectilePresentation ordered:
                AddUnitSnapshotCoord(coords, ordered.SourceBefore);
                if (ordered.Slots != null)
                {
                    foreach (BattleOrderedProjectileSlot slot in ordered.Slots)
                        AddUnitSnapshotCoord(coords, slot?.TargetBefore);
                }
                break;
            case BattleOrbitFormationPresentation formation:
                AddUnitSnapshotCoord(coords, formation.Before);
                break;
            case BattleOrbitReactionPresentation reaction:
                AddUnitSnapshotCoord(coords, reaction.SourceBefore);
                AddUnitSnapshotCoord(coords, reaction.TargetBefore);
                break;
            case BattleBarrierPresentation barrier:
                if (barrier.PassageTo.HasValue)
                    AddDistinctCoord(coords, barrier.PassageTo.Value);
                if (barrier.PassageFrom.HasValue)
                    AddDistinctCoord(coords, barrier.PassageFrom.Value);
                AddUnitSnapshotCoord(coords, barrier.UnitBefore);
                AddDistinctCoord(
                    coords,
                    new Vector2I(
                        Mathf.RoundToInt(barrier.ContactCoord.X),
                        Mathf.RoundToInt(barrier.ContactCoord.Y)
                    )
                );
                break;
        }

        if (fact.Participants?.UnitsBefore != null)
        {
            foreach (BattleActionUnitSnapshot participant in fact.Participants.UnitsBefore)
                AddUnitSnapshotCoord(coords, participant);
        }

        BattleBoardRenderSnapshot snapshot = _battle_board?._pending_snapshot;
        if (snapshot != null && fact.PresentedUnitIds != null)
        {
            foreach (StringName unitId in fact.PresentedUnitIds)
            {
                BattleBoardUnitSnapshot unit = snapshot.GetUnit(unitId);
                if (unit != null)
                    AddDistinctCoord(coords, unit.AnchorCoord);
            }
        }
    }

    private static void AddUnitSnapshotCoord(List<Vector2I> coords, BattleActionUnitSnapshot unit)
    {
        if (unit != null)
            AddDistinctCoord(coords, unit.Anchor);
    }

    private static void AddDistinctCoord(List<Vector2I> coords, Vector2I coord)
    {
        if (!coords.Contains(coord))
            coords.Add(coord);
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
        SetPresentationBusyVisualState(true, -1, "");
        SyncSystemMenuAndSpeedControls();
        _request_map_viewport_update();
    }

    public bool SkipCurrentPresentation()
    {
        if (!IsPresentationBusy)
            return false;
        CancelPresentationPlayback(PresentationEndReason.Skipped);
        return true;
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
            SyncSystemMenuAndSpeedControls();
            return;
        }
        if (_presentationState != PresentationPlaybackState.Playing)
        {
            SyncSystemMenuAndSpeedControls();
            return;
        }
        _presentationEndReason = reason;
        _presentationState = IsVisibleInTree() && reason != PresentationEndReason.Hidden
            ? PresentationPlaybackState.AwaitingSnapshot : PresentationPlaybackState.Hidden;
        SyncSystemMenuAndSpeedControls();
        RequestPresentationSynchronization();
    }

    private void ForgetPresentationPlayback()
    {
        _presentationGeneration++;
        if (_presentationState != PresentationPlaybackState.Disposed)
            _presentationState = PresentationPlaybackState.Idle;
        _battle_board?._controller?.CancelPresentation();
        _battle_board?._controller?.ClearWindupVisuals();
        SetPresentationBusyVisualState(false, -1, "");
        SyncSystemMenuAndSpeedControls();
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
        SetPresentationBusyVisualState(false, -1, "");
        SyncSystemMenuAndSpeedControls();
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
        if (
            _battle_board?._controller?.AdvanceFacingLockReleases(
                BattleAnimationTemplate.ScaleDeltaSeconds(delta)
            ) == true
        )
            _request_map_viewport_update();
        if (_presentationState != PresentationPlaybackState.Playing)
            return;
        if (IsPresentationPlaying)
            AdvancePresentationWithPlaybackSpeed(delta);
        _request_map_viewport_update();
        if (!IsPresentationPlaying)
        {
            _presentationEndReason = PresentationEndReason.Completed;
            _presentationState = PresentationPlaybackState.AwaitingSnapshot;
            SyncSystemMenuAndSpeedControls();
            RequestPresentationSynchronization();
        }
    }

    private void AdvancePresentationWithPlaybackSpeed(double delta)
    {
        if (_battle_board?._controller == null || !IsPresentationPlaying)
            return;
        if (IsMovementPlaying)
        {
            // Movement already divides MovementSecondsPerCell by PlaybackSpeedMultiplier.
            _battle_board._controller.AdvancePresentation(delta);
            return;
        }
        int steps = Math.Max(1, Mathf.RoundToInt(BattleAnimationTemplate.PlaybackSpeedMultiplier));
        for (int step = 0; step < steps && IsPresentationPlaying; step++)
        {
            if (IsMovementPlaying)
            {
                _battle_board._controller.AdvancePresentation(delta / steps);
                break;
            }
            _battle_board._controller.AdvancePresentation(delta);
        }
    }
}
