using System;
using System.Linq;

internal sealed class BattleJumpPresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleEventBatch _batch;
    private readonly BattleUnitState _source;
    private readonly BattleActionUnitSnapshot _before;
    private readonly BattlePresentationParticipantCapture _participants;
    private readonly int _arcHeight;
    private readonly int _actionStart;
    private bool _relocated;
    private bool _disposed;

    internal BattleJumpPresentationCapture(
        BattleState state, BattleUnitState source, BattleEventBatch batch, int arcHeight)
    {
        _state = state;
        _batch = batch;
        _source = source;
        _arcHeight = Math.Max(arcHeight, 0);
        _before = BattleActionUnitSnapshotCapture.Snapshot(state, source);
        _participants = new BattlePresentationParticipantCapture(state, batch, source);
        _actionStart = batch.ActionPresentations.Count;
    }

    internal void CaptureBoundary() => _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);

    internal void CaptureLanding()
    {
        _relocated = true;
        _participants.Checkpoint(BattlePresentationCheckpointKind.Landing);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        CaptureBoundary();
        _participants.Complete(new BattleJumpPresentation(_before,
            BattleActionUnitSnapshotCapture.Snapshot(_state, _source), _arcHeight, _relocated)
        {
            BarrierInteractions = BattleBarrierPresentation.Freeze(_batch.ActionPresentations
                .Skip(_actionStart).OfType<BattleBarrierPresentation>()
                .Where(fact => fact.PassageFrom.HasValue)),
        });
    }
}
