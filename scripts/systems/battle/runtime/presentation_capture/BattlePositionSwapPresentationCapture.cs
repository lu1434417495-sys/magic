using System;

// Scoped to the existing save and atomic commit. No RNG, legality or relocation
// is repeated for the visual record, including a paid but resisted exchange.
internal sealed class BattlePositionSwapPresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source, _target;
    private readonly BattleActionUnitSnapshot _sourceBefore, _targetBefore;
    private readonly BattlePresentationParticipantCapture _participants;
    private BattlePositionSwapOutcome _outcome = BattlePositionSwapOutcome.Failed;
    private bool _disposed;

    internal BattlePositionSwapPresentationCapture(BattleState state,
        BattleUnitState source, BattleUnitState target, BattleEventBatch batch)
    {
        _state = state; _source = source; _target = target;
        _sourceBefore = BattleActionUnitSnapshotCapture.Snapshot(state, source);
        _targetBefore = BattleActionUnitSnapshotCapture.Snapshot(state, target);
        _participants = new BattlePresentationParticipantCapture(state, batch, source, target);
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
    }

    internal void SetOutcome(BattlePositionSwapOutcome outcome)
    {
        _outcome = outcome;
        if (outcome == BattlePositionSwapOutcome.Swapped)
            _participants.Checkpoint(BattlePresentationCheckpointKind.Landing);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _participants.Complete(new BattlePositionSwapPresentation(_sourceBefore, _targetBefore,
            BattleActionUnitSnapshotCapture.Snapshot(_state, _source),
            BattleActionUnitSnapshotCapture.Snapshot(_state, _target), _outcome));
    }
}
