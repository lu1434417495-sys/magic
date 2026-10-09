using System;
using System.Collections.Generic;
using System.Linq;

// Capture only completed results; visual facing never writes to the combat unit.
internal sealed class BattleMeleeStrikePresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source;
    private readonly BattleUnitState _target;
    private readonly BattleEventBatch _batch;
    private readonly IReadOnlyList<CombatEffectDefinition> _effects;
    private readonly BattleActionUnitSnapshot _sourceBefore;
    private readonly BattleActionUnitSnapshot _targetBefore;
    private readonly BattleMeleeStrikePresentationStyle _style;
    private readonly BattlePresentationParticipantCapture _participants;
    private AttackEffectResolutionResult _result;
    private BattleActionUnitSnapshot _targetAtImpact;
    private BattleFacing _attackFacing;
    private bool _captured;
    private bool _disposed;

    internal static BattleMeleeStrikePresentationCapture TryCreate(BattleState state,
        BattleUnitState source, BattleUnitState target, BattleEventBatch batch,
        IReadOnlyList<CombatEffectDefinition> effects)
    {
        if (source == null || target == null || batch == null || effects == null)
            return null;
        bool appliesLock = effects.Any(e => e.LockFacing);
        return appliesLock || BattleFacingRules.IsFacingLocked(source)
            ? new(state, source, target, batch, effects, appliesLock) : null;
    }

    private BattleMeleeStrikePresentationCapture(BattleState state, BattleUnitState source,
        BattleUnitState target, BattleEventBatch batch,
        IReadOnlyList<CombatEffectDefinition> effects, bool appliesLock)
    {
        _state = state; _source = source; _target = target; _batch = batch; _effects = effects;
        _sourceBefore = BattleActionUnitSnapshotCapture.Snapshot(state, source);
        _targetBefore = BattleActionUnitSnapshotCapture.Snapshot(state, target);
        _attackFacing = BattleFacingRules.FaceVector(
            BattleFacingRules.CenterTwice(target) - BattleFacingRules.CenterTwice(source), source.Facing);
        _style = appliesLock ? BattleMeleeStrikePresentationStyle.ShadowStitch
            : BattleMeleeStrikePresentationStyle.WeaponAttack;
        _participants = new BattlePresentationParticipantCapture(state, batch, source, target);
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
    }

    internal void CaptureAttack(AttackEffectResolutionResult result)
    {
        _result = result;
        _captured = result.AttackResolution != AttackResolutionKind.None;
        _targetAtImpact = BattleActionUnitSnapshotCapture.Snapshot(_state, _target);
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!_captured) { _participants.Dispose(); return; }
        bool applied = _targetAtImpact.IsAlive && _targetAtImpact.FacingLocked
            && _effects.Any(e => e.LockFacing && (_result.StatusEffectIds?.Contains(e.StatusId) ?? false));
        _participants.Complete(new BattleMeleeStrikePresentation(_style, _sourceBefore, _targetBefore,
            BattleActionUnitSnapshotCapture.Snapshot(_state, _source),
            BattleActionUnitSnapshotCapture.Snapshot(_state, _target), _targetAtImpact,
            _attackFacing, _result.AttackSuccess, _result.CriticalHit, applied,
            _result.HpDamage, _result.ShieldAbsorbed)
            { DamagePresentation = BattleDamagePresentation.From(_result) });
    }
}
