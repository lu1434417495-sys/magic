using System;
using System.Collections.Generic;
using Godot;

// The capture lives only on the synchronous resolver stack. Published facts contain
// detached values; playback never reads these runtime borrowers.
internal sealed class BattleRepeatAttackPresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source;
    private readonly BattleUnitState _target;
    private readonly BattleEventBatch _batch;
    private readonly BattleRepeatAttackPresentationStyle _style;
    private readonly CombatResourceKind _costResourceKind;
    private readonly string _animationProfileId;
    private readonly BattleActionUnitSnapshot _sourceBefore;
    private readonly BattleActionUnitSnapshot _targetBefore;
    private readonly List<BattleRepeatAttackPresentationStage> _stages = new();
    private readonly Dictionary<StringName, BattleUnitState> _participants = new();
    private readonly BattleEventBatch.ActionPresentationAggregationScope _aggregate;
    private readonly int _entryIndex;
    private BattleRepeatAttackPresentationEndReason _endReason;
    private Vector2? _blockedCoord;
    private BattleBarrierPresentation _barrierContact;
    private bool _disposed;

    internal static BattleRepeatAttackPresentationCapture TryCreate(BattleState state,
        BattleUnitState source, BattleUnitState target, BattleEventBatch batch,
        IReadOnlyList<CombatEffectDefinition> effects, CombatEffectDefinition repeatEffect,
        string animationProfileId = "")
    {
        BattleRepeatAttackPresentationStyle style =
            BattleRepeatAttackPresentationRules.Resolve(source, effects, repeatEffect);
        return state != null && target != null && batch != null
            && style != BattleRepeatAttackPresentationStyle.None
                ? new(state, source, target, batch, style,
                    BattleRepeatAttackStageSpec.FromRepeatAttackEffect(repeatEffect, 0, 0, 1)
                        .cost_resource_kind, animationProfileId) : null;
    }

    private BattleRepeatAttackPresentationCapture(BattleState state,
        BattleUnitState source, BattleUnitState target, BattleEventBatch batch,
        BattleRepeatAttackPresentationStyle style, CombatResourceKind costResourceKind, string animationProfileId)
    {
        _state = state;
        _source = source;
        _target = target;
        _batch = batch;
        _style = style;
        _costResourceKind = costResourceKind;
        _animationProfileId = animationProfileId;
        _sourceBefore = Snapshot(source);
        _targetBefore = Snapshot(target);
        _participants[source.unit_id] = source;
        _participants[target.unit_id] = target;
        // Reserve outside the aggregate, so only nested presentations are consumed.
        _entryIndex = batch.ReserveActionPresentation();
        _aggregate = batch.BeginActionPresentationAggregation(ObserveChangedUnit);
    }

    internal StageCapture BeginStage(int index, int resourceCost) =>
        new(this, index, resourceCost);

    internal void Stop(BattleRepeatAttackPresentationEndReason reason,
        Vector2? blockedCoord = null, BattleBarrierPresentation barrierContact = null)
    {
        _endReason = reason;
        _blockedCoord = blockedCoord;
        _barrierContact = barrierContact;
    }

    private BattleActionUnitSnapshot Snapshot(BattleUnitState unit) =>
        BattleActionUnitSnapshotCapture.Snapshot(_state, unit);

    private void ObserveChangedUnit(StringName id)
    {
        // Retain the synchronous borrower at notification time: later defeat or
        // removal hooks may make this participant unavailable in the state index.
        BattleUnitState unit = _state.GetUnit(id);
        if (unit != null) _participants[id] = unit;
    }

    private IReadOnlyList<BattleActionUnitSnapshot> CaptureParticipants(
        IReadOnlyList<StringName> changedIds, bool includeAll)
    {
        var selected = new Dictionary<StringName, BattleUnitState>
        {
            [_source.unit_id] = _source,
            [_target.unit_id] = _target,
        };
        foreach (StringName id in changedIds)
        {
            BattleUnitState unit = _state.GetUnit(id);
            if (unit == null) _participants.TryGetValue(id, out unit);
            if (unit == null) continue;
            _participants[id] = unit;
            selected[id] = unit;
        }
        if (includeAll)
            foreach (var entry in _participants) selected[entry.Key] = entry.Value;
        var snapshots = new List<BattleActionUnitSnapshot>(selected.Count);
        foreach (BattleUnitState unit in selected.Values) snapshots.Add(Snapshot(unit));
        return snapshots.AsReadOnly();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IReadOnlyList<BattleActionUnitSnapshot> after =
            CaptureParticipants(_aggregate.ChangedUnitIds, includeAll: true);
        _aggregate.Dispose();
        _batch.AddActionPresentation(new BattleRepeatAttackPresentation(_style,
            _sourceBefore, _targetBefore, Array.AsReadOnly(_stages.ToArray()), after,
            _endReason, _blockedCoord, _costResourceKind)
            { AnimationProfileId = _animationProfileId,
                BarrierInteractions = BattleBarrierPresentation.Freeze(new[] { _barrierContact }) }, _entryIndex);
    }

    internal sealed class StageCapture : IDisposable
    {
        private readonly BattleRepeatAttackPresentationCapture _owner;
        private readonly BattleEventBatch.ActionPresentationAggregationScope _aggregate;
        private readonly int _index;
        private readonly int _resourceCost;
        private readonly BattleActionUnitSnapshot _sourceBefore;
        private readonly BattleActionUnitSnapshot _targetBefore;
        private readonly BattleFacing _attackFacing;
        private BattleActionUnitSnapshot _sourceAtImpact;
        private BattleActionUnitSnapshot _targetAtImpact;
        private bool _hit;
        private bool _criticalHit;
        private bool _criticalFail;
        private int _hpDamage;
        private int _shieldAbsorbed;
        private BattleDamagePresentation _damagePresentation = BattleDamagePresentation.Empty;
        private bool _immune;
        private bool _captured;
        private bool _disposed;

        internal StageCapture(BattleRepeatAttackPresentationCapture owner, int index,
            int resourceCost)
        {
            _owner = owner;
            _index = index;
            _resourceCost = resourceCost;
            _sourceBefore = owner.Snapshot(owner._source);
            _targetBefore = owner.Snapshot(owner._target);
            _attackFacing = BattleFacingRules.FaceVector(
                BattleFacingRules.CenterTwice(owner._target)
                    - BattleFacingRules.CenterTwice(owner._source), owner._source.Facing);
            _aggregate = owner._batch.BeginActionPresentationAggregation();
        }

        internal void CaptureResult(AttackEffectResolutionResult result)
        {
            _sourceAtImpact = _owner.Snapshot(_owner._source);
            _targetAtImpact = _owner.Snapshot(_owner._target);
            _hit = result.AttackSuccess;
            _criticalHit = result.CriticalHit;
            _criticalFail = result.CriticalFail;
            _hpDamage = result.HpDamage;
            _shieldAbsorbed = result.ShieldAbsorbed;
            _damagePresentation = BattleDamagePresentation.From(result);
            _immune = result.AnyImmune;
            _captured = true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            IReadOnlyList<BattleActionUnitSnapshot> after =
                _owner.CaptureParticipants(_aggregate.ChangedUnitIds, includeAll: false);
            _aggregate.Dispose();
            if (_captured)
                _owner._stages.Add(new BattleRepeatAttackPresentationStage(_index,
                    _sourceBefore, _targetBefore, _sourceAtImpact, _targetAtImpact, after,
                    _hit, _criticalHit, _criticalFail, _hpDamage, _shieldAbsorbed, _immune,
                    _resourceCost, _attackFacing)
                    { DamagePresentation = _damagePresentation });
        }
    }
}
