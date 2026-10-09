using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Synchronous borrowers and stage baselines never escape into a published fact.
// Notifications arrive after mutation: freeze baselines before entering reactions.
internal sealed class BattlePresentationParticipantCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleEventBatch _batch;
    private readonly int _slot;
    private readonly BattleEventBatch.ActionPresentationAggregationScope _aggregate;
    private readonly Dictionary<StringName, BattleUnitState> _known = new();
    private readonly Dictionary<StringName, BattleActionUnitSnapshot> _before;
    private readonly HashSet<StringName> _participants = new();
    private readonly List<(BattlePresentationCheckpointKind Kind, int Index,
        Dictionary<StringName, BattleActionUnitSnapshot> Units)> _checkpoints = new();
    private bool _disposed;

    internal BattlePresentationParticipantCapture(BattleState state, BattleEventBatch batch,
        params BattleUnitState[] initialParticipants)
    {
        _state = state;
        _batch = batch;
        _before = SnapshotAll();
        foreach (var unit in initialParticipants)
            if (unit != null) { _participants.Add(unit.unit_id); _known[unit.unit_id] = unit; }
        _slot = batch.ReserveActionPresentation();
        _aggregate = batch.BeginActionPresentationAggregation(Observe);
    }

    private void Observe(StringName id)
    {
        _participants.Add(id);
        var unit = _state.GetUnit(id);
        if (unit != null) _known[id] = unit;
    }

    private Dictionary<StringName, BattleActionUnitSnapshot> SnapshotAll()
    {
        foreach (var unit in _state.Units()) _known[unit.unit_id] = unit;
        var result = new Dictionary<StringName, BattleActionUnitSnapshot>();
        foreach (var pair in _known)
        {
            var current = _state.GetUnit(pair.Key);
            var snapshot = BattleActionUnitSnapshotCapture.Snapshot(_state, current ?? pair.Value);
            result.Add(pair.Key, current == null ? snapshot with { IsAlive = false } : snapshot);
        }
        return result;
    }

    internal void Checkpoint(BattlePresentationCheckpointKind kind, int index = 0)
    {
        // Each phase is committed once; a zero-contact action closes its prelude on exit.
        if (_checkpoints.Any(frame => frame.Kind == kind && frame.Index == index)) return;
        _checkpoints.Add((kind, index, SnapshotAll()));
    }

    private IReadOnlyList<BattleActionUnitSnapshot> Select(
        IReadOnlyDictionary<StringName, BattleActionUnitSnapshot> states)
    {
        var result = new List<BattleActionUnitSnapshot>();
        foreach (StringName id in _participants.OrderBy(id => id.ToString(), StringComparer.Ordinal))
        {
            if (states.TryGetValue(id, out var snapshot)) result.Add(snapshot);
            else if (_known.TryGetValue(id, out var unit))
                result.Add(BattleActionUnitSnapshotCapture.Snapshot(_state, unit)
                    with { Hp = 0, Shield = 0, IsAlive = false });
        }
        return result.AsReadOnly();
    }

    internal void Complete(BattleActionPresentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (_disposed) throw new InvalidOperationException("Presentation capture already closed.");
        Checkpoint(BattlePresentationCheckpointKind.Terminal);
        foreach (StringName id in _aggregate.ChangedUnitIds) Observe(id);
        var frames = _checkpoints.Select(frame => new BattlePresentationParticipantCheckpoint(
            frame.Kind, frame.Index, Select(frame.Units))).ToArray();
        var timeline = new BattlePresentationParticipantTimeline(Select(_before), Array.AsReadOnly(frames));
        _aggregate.Dispose();
        _disposed = true;
        _batch.AddActionPresentation(presentation with { Participants = timeline }, _slot);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _aggregate.KeepNestedPresentations();
        _aggregate.Dispose();
    }
}
