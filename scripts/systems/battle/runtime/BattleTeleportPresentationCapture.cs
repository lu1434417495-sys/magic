using System;
using System.Linq;

// Scoped to the real blink relocation, including boundary reactions. The record
// contains no runtime references and does not invent a successful destination.
internal sealed class BattleTeleportPresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleEventBatch _batch;
    private readonly BattleUnitState _source;
    private readonly BattleActionUnitSnapshot _before;
    private readonly BattlePresentationParticipantCapture _participants;
    private bool _relocated;
    private bool _disposed;
    private readonly int _actionStart;

    internal BattleTeleportPresentationCapture(BattleState state, BattleUnitState source, BattleEventBatch batch)
    {
        _state = state; _batch = batch;
        _source = source;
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
        if (_disposed) return;
        _disposed = true;
        CaptureBoundary();
        _participants.Complete(new BattleTeleportPresentation(_before,
            BattleActionUnitSnapshotCapture.Snapshot(_state, _source), _relocated)
            { BarrierInteractions = BattleBarrierPresentation.Freeze(_batch.ActionPresentations.Skip(_actionStart)
                .OfType<BattleBarrierPresentation>().Where(fact => fact.PassageFrom.HasValue)) });
    }
}
