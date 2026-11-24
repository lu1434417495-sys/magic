using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleRangedShotPresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source, _target;
    private readonly BattleActionUnitSnapshot _sourceBefore, _targetBefore;
    private readonly BattlePresentationParticipantCapture _participants;
    private readonly string _profileId;
    private readonly BattleFacing _facing;
    private readonly bool _usesArrow;
    private int _blockedHeight;
    private AttackEffectResolutionResult _result;
    private BattleBarrierInteractionResult _barrier;
    private BattleActionUnitSnapshot _impact;
    private bool _recorded, _disposed;
    private BattleRangedShotControl _controlAttempt, _controlApplied;
    private int _controlDurationTu;
    private bool _armorBreakAttempt;
    private BattleRangedShotArmorBreak _armorBreakAtImpact;

    internal BattleRangedShotPresentationCapture(BattleState state, BattleUnitState source,
        BattleUnitState target, BattleEventBatch batch, string profileId)
    {
        _state = state; _source = source; _target = target; _profileId = profileId;
        _sourceBefore = Snapshot(source); _targetBefore = Snapshot(target);
        _usesArrow = source.GetWeaponProjectionReadViewTyped().Values.Family == "bow";
        _facing = BattleFacingRules.FaceVector(
            BattleFacingRules.CenterTwice(target) - BattleFacingRules.CenterTwice(source), source.Facing);
        _participants = new(state, batch, source, target);
    }

    private BattleActionUnitSnapshot Snapshot(BattleUnitState unit)
    {
        var result = BattleActionUnitSnapshotCapture.Snapshot(_state, unit);
        return _state.GetUnit(unit.unit_id) == null ? result with { IsAlive = false } : result;
    }

    internal void BeforeContact(IReadOnlyList<CombatEffectDefinition> effects)
    {
        foreach (var effect in effects)
            if (effect.EffectKind is BattleEffectKind.Status or BattleEffectKind.ApplyStatus)
            {
                _controlAttempt = BattleRangedShotContentRules.ControlForStatus(effect.StatusId);
                _armorBreakAttempt = effect.StatusId == "armor_break";
            }
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
    }

    internal void Record(BattleBarrierInteractionResult barrier, AttackEffectResolutionResult result = default)
    {
        _barrier = barrier; _result = result;
        if (barrier.BlockedCoord is { } coord)
            _blockedHeight = _state.GetCell(new(Mathf.RoundToInt(coord.X), Mathf.RoundToInt(coord.Y)))?.current_height
                ?? _targetBefore.Height;
        _recorded = barrier.Blocked || result.AttackResolution != AttackResolutionKind.None;
        _impact = Snapshot(_target);
        // Only newly applied/refreshed effects from this resolution count. Existing
        // target statuses must not turn a miss into a successful control animation.
        if (!barrier.Blocked && result.AttackSuccess && _impact.IsAlive && result.StatusEffectIds != null)
            foreach (var statusId in result.StatusEffectIds)
            {
                var control = BattleRangedShotContentRules.ControlForStatus(statusId);
                var status = _target.GetStatusEffect(statusId);
                if (_armorBreakAttempt && statusId == "armor_break" && status != null)
                    _armorBreakAtImpact = new(BattleHitResolver.GetArmorBreakPenalty(_target), status.duration);
                if (control == BattleRangedShotControl.None || control != _controlAttempt || status == null) continue;
                _controlApplied = control;
                _controlDurationTu = status.duration;
            }
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!_recorded) { _participants.Dispose(); return; }
        _participants.Complete(new BattleRangedShotPresentation(_sourceBefore, _targetBefore,
            Snapshot(_source), Snapshot(_target), _impact, _facing,
            _result.AttackSuccess, _result.CriticalHit, _result.HpDamage, _result.ShieldAbsorbed,
            _barrier.Blocked, _barrier.BlockedCoord, _profileId)
            { DamagePresentation = BattleDamagePresentation.From(_result),
                BarrierInteractions = BattleBarrierPresentation.Freeze(new[] { _barrier.Contact }),
                UsesArrow = _usesArrow, BlockedHeight = _blockedHeight,
                ControlAttempt = _controlAttempt, ControlApplied = _controlApplied, ControlDurationTu = _controlDurationTu,
                ArmorBreakAttempt = _armorBreakAttempt, ArmorBreakAtImpact = _armorBreakAtImpact });
    }
}
