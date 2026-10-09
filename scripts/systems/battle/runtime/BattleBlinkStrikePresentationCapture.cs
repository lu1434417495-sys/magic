using System;
using System.Linq;
using System.Collections.Generic;
using Godot;

// Exists only during synchronous command resolution. Dispose publishes a detached fact even
// when a paid command was interrupted between landing and attack.
internal sealed class BattleBlinkStrikePresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source;
    private readonly BattleUnitState _target;
    private readonly BattleEventBatch _batch;
    private readonly BattleBlinkStrikePresentationStyle _style;
    private readonly BattleActionUnitSnapshot _sourceBefore;
    private readonly BattleActionUnitSnapshot _targetBefore;
    private readonly Vector2I _destination;
    private readonly BattlePresentationParticipantCapture _participants;
    private BattleActionUnitSnapshot _targetAtImpact;
    private BattleFacing _attackFacing;
    private bool _landed;
    private bool _attacked;
    private bool _hit;
    private bool _critical;
    private bool _rearBonus;
    private BattleAttackSide _attackSide;
    private int _damage;
    private int _shieldAbsorbed;
    private BattleDamagePresentation _damagePresentation = BattleDamagePresentation.Empty;
    private int _destinationHeight;
    private IReadOnlyList<int> _destinationFootprintHeights;
    private bool _disposed;
    private readonly int _actionStart;

    internal BattleBlinkStrikePresentationCapture(BattleState state, BattleUnitState source,
        BattleUnitState target, BattleEventBatch batch, BattleRearAttackPlan plan,
        BattleBlinkStrikePresentationStyle style, BattleActionUnitSnapshot sourceBefore,
        BattleActionUnitSnapshot targetBefore)
    {
        _state = state;
        _source = source;
        _target = target;
        _batch = batch;
        _style = style;
        _sourceBefore = sourceBefore;
        _targetBefore = targetBefore;
        _targetAtImpact = targetBefore;
        _destination = plan.Destination;
        _destinationHeight = state?.GetCell(plan.Destination)?.current_height ?? 0;
        _destinationFootprintHeights = BattleActionUnitSnapshotCapture.FootprintHeights(state, plan.Destination, sourceBefore.Footprint);
        _attackFacing = sourceBefore.Facing;
        _participants = new BattlePresentationParticipantCapture(state, batch, source, target);
        _actionStart = batch.ActionPresentations.Count;
    }

    internal void CapturePrelude() => _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);

    internal void CaptureLandingReactions() => _participants.Checkpoint(BattlePresentationCheckpointKind.Landing);

    internal void CaptureLanding()
    {
        _landed = true;
        _destinationHeight = _state?.GetCell(_source.GetAnchorCoord())?.current_height ?? 0;
        _destinationFootprintHeights = BattleActionUnitSnapshotCapture.FootprintHeights(_state,
            _source.GetAnchorCoord(), _source.GetFootprintSize());
    }

    internal void CaptureAttack(AttackEffectResolutionResult result)
    {
        _attacked = result.AttackResolution != AttackResolutionKind.None;
        _attackFacing = BattleFacingRules.IsFacingLocked(_source)
            ? BattleFacingRules.FaceVector(BattleFacingRules.CenterTwice(_target)
                - BattleFacingRules.CenterTwice(_source), _source.Facing)
            : _source.Facing;
        _hit = result.AttackSuccess;
        _critical = result.CriticalHit;
        _attackSide = result.AttackCheck.AttackSide;
        _damage = result.HpDamage;
        _shieldAbsorbed = result.ShieldAbsorbed;
        _damagePresentation = BattleDamagePresentation.From(result);
        _targetAtImpact = BattleActionUnitSnapshotCapture.Snapshot(_state, _target);
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact);
        foreach (DamageEventResult damageEvent in result.DamageEvents ?? Array.Empty<DamageEventResult>())
            if (damageEvent.BonusConditionKind == BattleDamageBonusConditionKind.TargetRear
                && damageEvent.BonusConditionMet && damageEvent.WeaponDamageDice.Count > 0)
                _rearBonus = true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        BattleActionUnitSnapshot sourceAfter = BattleActionUnitSnapshotCapture.Snapshot(_state, _source);
        BattleActionUnitSnapshot targetAfter = BattleActionUnitSnapshotCapture.Snapshot(_state, _target);
        CapturePrelude();
        _participants.Complete(new BattleBlinkStrikePresentation(_style,
            _sourceBefore, _targetBefore, sourceAfter, targetAfter, _targetAtImpact,
            _sourceBefore.Anchor, _destination, _sourceBefore.Facing, _attackFacing,
            _landed, _attacked, _hit, _critical, _rearBonus, _attackSide,
            _damage, _shieldAbsorbed, !targetAfter.IsAlive || targetAfter.Hp <= 0,
            _destinationHeight, _destinationFootprintHeights)
            { DamagePresentation = _damagePresentation,
                BarrierInteractions = BattleBarrierPresentation.Freeze(_batch.ActionPresentations.Skip(_actionStart)
                    .OfType<BattleBarrierPresentation>().Where(fact => fact.PassageFrom.HasValue)) });
    }
}
