using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Stack-scoped runtime borrowers. Published lists contain only detached visual facts.
internal sealed class BattlePathSweepPresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source;
    private readonly BattleEventBatch _batch;
    private readonly Vector2I _direction;
    private readonly BattleActionUnitSnapshot _sourceBefore;
    private readonly IReadOnlyList<BattleActionUnitSnapshot> _before;
    private readonly Dictionary<StringName, BattleUnitState> _participants = new();
    private readonly List<BattlePathSweepStep> _steps = new();
    private readonly List<BattlePathSweepStatus> _statuses = new();
    private readonly BattleEventBatch.ActionPresentationAggregationScope _aggregate;
    private readonly int _slot;
    private bool _completed, _disposed;
    private string _stopReason = "";

    internal static BattlePathSweepPresentationCapture TryCreate(BattleState state,
        BattleUnitState source, BattleEventBatch batch, Vector2I direction,
        IReadOnlyList<CombatEffectDefinition> effects, CombatEffectDefinition sweep)
        => state != null && batch != null
            && BattlePathSweepPresentationRules.Resolve(source, effects, sweep) != BattlePathSweepPresentationStyle.None
            ? new(state, source, batch, direction) : null;

    private BattlePathSweepPresentationCapture(BattleState state, BattleUnitState source,
        BattleEventBatch batch, Vector2I direction)
    {
        _state = state; _source = source; _batch = batch; _direction = direction;
        _sourceBefore = Snapshot(source);
        // Baselines include potential reaction participants before they are mutated.
        _before = Snapshots();
        _slot = batch.ReserveActionPresentation();
        _aggregate = batch.BeginActionPresentationAggregation(id =>
        {
            BattleUnitState unit = state.GetUnit(id);
            if (unit != null) _participants[id] = unit;
        });
    }

    private BattleActionUnitSnapshot Snapshot(BattleUnitState unit) =>
        BattleActionUnitSnapshotCapture.Snapshot(_state, unit);

    private IReadOnlyList<BattleActionUnitSnapshot> Snapshots()
    {
        foreach (BattleUnitState unit in _state.Units()) _participants[unit.unit_id] = unit;
        return Array.AsReadOnly(_participants.Values.Select(unit =>
        {
            var snapshot = Snapshot(unit);
            return _state.GetUnit(unit.unit_id) == null ? snapshot with { IsAlive = false } : snapshot;
        }).ToArray());
    }

    internal StepCapture BeginStep() => new(this, _steps.Count);
    internal void RecordStatus(BattleUnitState unit, StringName status) => _statuses.Add(new(unit.unit_id, status));
    internal void Complete(string stopReason) { _completed = true; _stopReason = stopReason; }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var after = Snapshots();
        _aggregate.Dispose();
        if (!_completed) return;
        _batch.AddActionPresentation(new BattlePathSweepPresentation(BattlePathSweepPresentationStyle.MeleeWhirl,
            _sourceBefore, _direction, _before, Array.AsReadOnly(_steps.ToArray()), after,
            Array.AsReadOnly(_statuses.ToArray()), _stopReason)
            { BarrierInteractions = BattleBarrierPresentation.Freeze(_steps.SelectMany(step => step.BarrierPassages)) }, _slot);
    }

    internal sealed class StepCapture : IDisposable
    {
        private readonly BattlePathSweepPresentationCapture _owner;
        private readonly int _index;
        private readonly int _actionStart;
        private readonly BattleActionUnitSnapshot _sourceBefore;
        private readonly IReadOnlyList<BattleActionUnitSnapshot> _before;
        private IReadOnlyList<BattleActionUnitSnapshot> _beforeMove, _beforeSweep, _afterSweep;
        private BattleActionUnitSnapshot _entry;
        private readonly List<BattlePathSweepContact> _contacts = new();
        private IReadOnlyList<BattlePathSweepCell> _cells = Array.Empty<BattlePathSweepCell>();
        private bool _moved, _attack, _disposed;

        internal StepCapture(BattlePathSweepPresentationCapture owner, int index)
        {
            _owner = owner; _index = index;
            _actionStart = owner._batch.ActionPresentations.Count;
            _sourceBefore = owner.Snapshot(owner._source); _before = owner.Snapshots();
        }
        internal void BeforeMove() => _beforeMove = _owner.Snapshots();
        internal void Moved() { _moved = true; _entry = _owner.Snapshot(_owner._source); }
        internal void BeginSweep(IReadOnlyList<Vector2I> candidates, IReadOnlyList<Vector2I> allowed)
        {
            _attack = true; _beforeSweep = _owner.Snapshots();
            var allow = new HashSet<Vector2I>(allowed);
            _cells = Array.AsReadOnly(candidates.Select(c => new BattlePathSweepCell(c,
                _owner._state.GetCell(c)?.current_height ?? 0, allow.Contains(c))).ToArray());
        }
        internal BattleActionUnitSnapshot BeforeTarget(BattleUnitState target) => _owner.Snapshot(target);
        internal void Contact(BattleActionUnitSnapshot target, AttackEffectResolutionResult result) =>
            _contacts.Add(new(target, result.AttackSuccess, result.CriticalHit,
                result.HpDamage, result.ShieldAbsorbed, result.AnyImmune)
                { DamagePresentation = BattleDamagePresentation.From(result) });
        internal void EndSweep() => _afterSweep = _owner.Snapshots();
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            var after = _owner.Snapshots();
            _owner._steps.Add(new(_index, _moved, _attack, _sourceBefore, _entry,
                _before, _beforeMove ?? after, _beforeSweep ?? after, _afterSweep ?? after,
                after, _cells, Array.AsReadOnly(_contacts.ToArray()))
                { BarrierPassages = BattleBarrierPresentation.Freeze(_owner._batch.ActionPresentations
                    .Skip(_actionStart).OfType<BattleBarrierPresentation>().Where(fact => fact.PassageFrom.HasValue)) });
        }
    }
}
