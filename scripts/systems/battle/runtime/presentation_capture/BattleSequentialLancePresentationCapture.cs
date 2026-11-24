using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleSequentialLancePresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source;
    private readonly BattleUnitState[] _units;
    private readonly BattleActionUnitSnapshot _before;
    private readonly string _profile;
    private readonly BattleSequentialLineHitPlan _plan;
    private readonly BattlePresentationParticipantCapture _participants;
    private readonly List<BattleSequentialLanceContact> _contacts = new();
    private BattleUnitState _target;
    private BattleActionUnitSnapshot _targetBefore;
    private BattleSequentialLanceStop _stop = BattleSequentialLanceStop.Interrupted;
    private Vector2 _terminal;
    private int _height;
    private bool _recorded, _disposed;

    internal static BattleSequentialLancePresentationCapture TryCreate(BattleState state, BattleUnitState source,
        BattleSequentialLineHitPlan plan, SkillDefinition skill, BattleEventBatch batch) =>
        BattleSequentialLanceContentRules.Enabled(skill) ? new(state, source, plan, skill.CombatProfile.AnimationProfileId, batch) : null;

    private BattleSequentialLancePresentationCapture(BattleState state, BattleUnitState source,
        BattleSequentialLineHitPlan plan, string profile, BattleEventBatch batch)
    {
        _state = state; _source = source; _plan = plan; _profile = profile;
        _units = plan.Targets.Prepend(source).Distinct().ToArray();
        _before = Snapshot(source); _terminal = _before.Anchor; _height = _before.Height;
        _participants = new(state, batch, _units);
    }

    private BattleActionUnitSnapshot Snapshot(BattleUnitState unit)
    {
        var result = BattleActionUnitSnapshotCapture.Snapshot(_state, unit);
        return _state.GetUnit(unit.unit_id) == null ? result with { IsAlive = false } : result;
    }

    internal ContactScope BeginContact(BattleUnitState target)
    {
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
        _participants.Checkpoint(BattlePresentationCheckpointKind.BeforeContact, _contacts.Count);
        _target = target; _targetBefore = Snapshot(target); _recorded = false;
        return new(this);
    }

    internal void Record(BattleBarrierInteractionResult barrier, AttackEffectResolutionResult result = default)
    {
        _recorded = true;
        var impact = Snapshot(_target);
        var outcome = barrier.Blocked ? BattleSequentialLanceOutcome.Blocked
            : result.AttackSuccess ? BattleSequentialLanceOutcome.Hit : BattleSequentialLanceOutcome.Miss;
        _terminal = barrier.BlockedCoord ?? _targetBefore.Anchor;
        _height = barrier.BlockedCoord is { } coord
            ? _state.GetCell(new(Mathf.RoundToInt(coord.X), Mathf.RoundToInt(coord.Y)))?.current_height ?? _targetBefore.Height
            : _targetBefore.Height;
        _stop = barrier.Blocked ? BattleSequentialLanceStop.Obstruction
            : result.AttackSuccess ? BattleSequentialLanceStop.TargetLimit : BattleSequentialLanceStop.Miss;
        _contacts.Add(new(_targetBefore, impact, outcome, result.HpDamage, result.ShieldAbsorbed,
            result.CriticalHit, result.AnyImmune, barrier.BlockedCoord, _height, barrier.Contact)
            { DamagePresentation = BattleDamagePresentation.From(result) });
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact, _contacts.Count - 1);
    }

    private void EndContact()
    {
        if (!_recorded)
        {
            _terminal = _targetBefore.Anchor; _height = _targetBefore.Height;
            _stop = BattleSequentialLanceStop.TargetLost;
            _contacts.Add(new(_targetBefore, Snapshot(_target), BattleSequentialLanceOutcome.Fizzle, 0, 0, false, false));
            _participants.Checkpoint(BattlePresentationCheckpointKind.Contact, _contacts.Count - 1);
        }
        _participants.Checkpoint(BattlePresentationCheckpointKind.Landing, _contacts.Count - 1);
    }

    internal void Stop(BattleSequentialLanceStop reason) => _stop = reason;

    internal void CompletePath()
    {
        if (_contacts.Count != _plan.Targets.Count || _contacts.Any(contact => contact.Outcome != BattleSequentialLanceOutcome.Hit)) return;
        _stop = _plan.StopKind switch
        {
            BattleSequentialLineStopKind.Obstruction => BattleSequentialLanceStop.Obstruction,
            BattleSequentialLineStopKind.NonHostile => BattleSequentialLanceStop.NonHostile,
            BattleSequentialLineStopKind.RangeEnd => BattleSequentialLanceStop.RangeEnd,
            _ => BattleSequentialLanceStop.TargetLimit,
        };
        _terminal = _plan.TerminalCoord;
        var lastCoord = _plan.PathCoords.Count > 0 ? _plan.PathCoords[^1] : _source.GetAnchorCoord();
        _height = _state.GetCell(lastCoord)?.current_height ?? _height;
    }

    internal sealed class ContactScope(BattleSequentialLancePresentationCapture owner) : IDisposable
    {
        private bool _disposed;
        public void Dispose() { if (_disposed) return; _disposed = true; owner.EndContact(); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
        _participants.Complete(new BattleSequentialLancePresentation(_before, Array.AsReadOnly(_contacts.ToArray()),
            _terminal, _height, _stop, Array.AsReadOnly(_units.Select(Snapshot).ToArray()), _profile)
            { BarrierInteractions = BattleBarrierPresentation.Freeze(_contacts.Select(contact => contact.BarrierContact)) });
    }
}
