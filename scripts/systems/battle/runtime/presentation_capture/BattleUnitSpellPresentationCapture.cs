using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Reserved after payment and before facing/spell reactions; contacts and terminal
// snapshots remain distinct even when reactions change the same target again.
internal sealed class BattleUnitSpellPresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source, _target;
    private readonly BattleActionUnitSnapshot _sourceBefore, _targetBefore;
    private readonly BattlePresentationParticipantCapture _participants;
    private readonly string _profileId;
    private readonly BattleFacing _facing;
    private readonly List<BattleUnitSpellStatusPresentation> _statuses = new();
    private BattleDamagePresentation _damage = BattleDamagePresentation.Empty;
    private BattleBarrierInteractionResult _barrier;
    private BattleActionUnitSnapshot _impact;
    private int _blockedHeight, _hpDamage, _shieldAbsorbed;
    private bool _released, _hit, _criticalHit, _disposed;

    internal BattleUnitSpellPresentationCapture(BattleState state, BattleUnitState source,
        BattleUnitState target, BattleEventBatch batch, string profileId)
    {
        _state = state; _source = source; _target = target; _profileId = profileId;
        _sourceBefore = Snapshot(source); _targetBefore = Snapshot(target);
        _facing = BattleFacingRules.FaceVector(
            BattleFacingRules.CenterTwice(target) - BattleFacingRules.CenterTwice(source), source.Facing);
        _participants = new(state, batch, source, target);
    }

    private BattleActionUnitSnapshot Snapshot(BattleUnitState unit)
    {
        var snapshot = BattleActionUnitSnapshotCapture.Snapshot(_state, unit);
        return _state.GetUnit(unit.unit_id) == null ? snapshot with { IsAlive = false } : snapshot;
    }

    internal void BeforeContact() => _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);

    internal void Record(BattleBarrierInteractionResult barrier, AttackEffectResolutionResult result = default)
    {
        _released = true;
        _barrier = barrier;
        _hit = !barrier.Blocked && result.AttackSuccess;
        _criticalHit = !barrier.Blocked && result.CriticalHit;
        _hpDamage = result.HpDamage; _shieldAbsorbed = result.ShieldAbsorbed;
        _damage = BattleDamagePresentation.From(result);
        _impact = Snapshot(_target);
        if (barrier.BlockedCoord is { } coord)
            _blockedHeight = barrier.Contact?.ContactHeight
                ?? _state.GetCell(new(Mathf.RoundToInt(coord.X), Mathf.RoundToInt(coord.Y)))?.current_height
                ?? _targetBefore.Height;
        if (_hit && _impact.IsAlive && result.StatusEffectIds != null)
            foreach (StringName statusId in result.StatusEffectIds)
            {
                var status = _target.GetStatusEffect(statusId);
                if (status != null) _statuses.Add(new(statusId, status.duration));
            }
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // Interrupted/fizzled casts still own their payment/facing/reaction timeline,
        // but have no fictitious projectile, impact or newly applied status.
        BeforeContact();
        _participants.Complete(new BattleUnitSpellPresentation(_sourceBefore, _targetBefore,
            Snapshot(_source), Snapshot(_target), _impact ?? Snapshot(_target), _facing,
            _released, _hit, _criticalHit, _hpDamage, _shieldAbsorbed,
            _barrier.Blocked, _barrier.BlockedCoord, _blockedHeight, _profileId)
            { DamagePresentation = _damage,
                AppliedStatuses = Array.AsReadOnly(_statuses.ToArray()),
                BarrierInteractions = BattleBarrierPresentation.Freeze(
                    (_barrier.Passages ?? Array.Empty<BattleBarrierPresentation>()).Concat(new[] { _barrier.Contact })) });
    }
}
