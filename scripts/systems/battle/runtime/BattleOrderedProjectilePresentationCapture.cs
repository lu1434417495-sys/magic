using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleOrderedProjectilePresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source;
    private readonly BattleUnitState[] _units;
    private readonly BattleActionUnitSnapshot _before;
    private readonly string _profile;
    private readonly BattlePresentationParticipantCapture _participants;
    private readonly List<BattleOrderedProjectileSlot> _slots = new();
    private BattleActionUnitSnapshot _slotSource, _slotTarget;
    private BattleUnitState _target;
    private bool _disposed, _recorded;

    internal static BattleOrderedProjectilePresentationCapture TryCreate(BattleState state,
        BattleUnitState source, IReadOnlyList<BattleUnitState> targets, SkillDefinition skill, BattleEventBatch batch) =>
        BattleOrderedProjectileContentRules.Enabled(skill) ? new(state, source, targets, skill.CombatProfile.AnimationProfileId, batch) : null;

    private BattleOrderedProjectilePresentationCapture(BattleState state, BattleUnitState source,
        IReadOnlyList<BattleUnitState> targets, string profile, BattleEventBatch batch)
    {
        _state = state; _source = source; _profile = profile;
        _units = targets.Prepend(source).Where(unit => unit != null).Distinct().ToArray();
        _before = Snapshot(source);
        _participants = new(state, batch, _units);
    }

    private BattleActionUnitSnapshot Snapshot(BattleUnitState unit)
    {
        var snapshot = BattleActionUnitSnapshotCapture.Snapshot(_state, unit);
        return _state.GetUnit(unit.unit_id) == null ? snapshot with { IsAlive = false } : snapshot;
    }

    internal SlotCapture BeginSlot(BattleUnitState target)
    {
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
        _participants.Checkpoint(BattlePresentationCheckpointKind.BeforeContact, _slots.Count);
        _target = target; _slotSource = Snapshot(_source); _slotTarget = target == null ? null : Snapshot(target);
        _recorded = false;
        return new(this);
    }

    internal void Record(BattleBarrierInteractionResult barrier, AttackEffectResolutionResult result = default)
    {
        _recorded = true;
        int height = barrier.BlockedCoord is { } coord
            ? _state.GetCell(new(Mathf.RoundToInt(coord.X), Mathf.RoundToInt(coord.Y)))?.current_height ?? 0 : 0;
        _slots.Add(new(_slotSource, _slotTarget, Snapshot(_target),
            barrier.Blocked ? BattleOrderedProjectileOutcome.Blocked : BattleOrderedProjectileOutcome.Hit,
            result.HpDamage, result.ShieldAbsorbed, result.AnyImmune, barrier.BlockedCoord, height, barrier.Contact)
            { DamagePresentation = BattleDamagePresentation.From(result) });
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact, _slots.Count - 1);
    }

    internal void EndSlot()
    {
        if (!_recorded)
        {
            _slots.Add(new(_slotSource, _slotTarget, _slotTarget, BattleOrderedProjectileOutcome.Fizzle, 0, 0, false));
            _participants.Checkpoint(BattlePresentationCheckpointKind.Contact, _slots.Count - 1);
        }
        // Defeat and reaction hooks have completed by this boundary.
        _participants.Checkpoint(BattlePresentationCheckpointKind.Landing, _slots.Count - 1);
    }

    internal sealed class SlotCapture(BattleOrderedProjectilePresentationCapture owner) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner.EndSlot();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
        _participants.Complete(new BattleOrderedProjectilePresentation(_before, Array.AsReadOnly(_slots.ToArray()),
            Array.AsReadOnly(_units.Select(Snapshot).ToArray()), _profile)
            { BarrierInteractions = BattleBarrierPresentation.Freeze(_slots.Select(slot => slot.BarrierContact)) });
    }
}
