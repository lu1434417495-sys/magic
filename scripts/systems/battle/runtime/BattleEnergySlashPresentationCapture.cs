using System;
using Godot;

// Capture before facing/reactions, publish only committed contact results.
internal sealed class BattleEnergySlashPresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source, _target;
    private readonly BattleActionUnitSnapshot _sourceBefore, _targetBefore;
    private readonly BattlePresentationParticipantCapture _participants;
    private readonly string _profileId;
    private readonly BattleFacing _facing;
    private AttackEffectResolutionResult _result;
    private BattleBarrierInteractionResult _barrier;
    private BattleActionUnitSnapshot _impact;
    private int _blockedHeight;
    private bool _recorded, _disposed;

    internal BattleEnergySlashPresentationCapture(BattleState state, BattleUnitState source,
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
        _barrier = barrier; _result = result;
        _recorded = barrier.Blocked || result.AttackResolution != AttackResolutionKind.None;
        _impact = Snapshot(_target);
        if (barrier.BlockedCoord is { } coord)
            _blockedHeight = _state.GetCell(new(Mathf.RoundToInt(coord.X), Mathf.RoundToInt(coord.Y)))?.current_height
                ?? _targetBefore.Height;
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!_recorded) { _participants.Dispose(); return; }
        _participants.Complete(new BattleEnergySlashPresentation(_sourceBefore, _targetBefore,
            Snapshot(_source), Snapshot(_target), _impact, _facing,
            _result.AttackSuccess, _result.CriticalHit, _result.HpDamage, _result.ShieldAbsorbed,
            _barrier.Blocked, _barrier.BlockedCoord, _blockedHeight, _profileId)
            { DamagePresentation = BattleDamagePresentation.From(_result),
                BarrierInteractions = BattleBarrierPresentation.Freeze(new[] { _barrier.Contact }) });
    }
}
