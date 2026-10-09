using System;

// Lives only within one synchronous pending-cast resolution. Reserving the queue slot
// before resolution keeps nested reaction facts behind the action that caused them.
internal sealed class BattleWindupPresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source;
    private readonly BattleUnitState _target;
    private readonly BattleEventBatch _batch;
    private readonly BattleWindupPresentationStyle _style;
    private readonly BattlePendingCastState _pending;
    private readonly BattleActionUnitSnapshot _sourceBefore;
    private readonly BattleActionUnitSnapshot _targetBefore;
    private readonly BattlePresentationParticipantCapture _participants;
    private readonly BattleFacing _attackFacing;
    private BattleActionUnitSnapshot _targetAtImpact;
    private bool _attacked;
    private bool _hit;
    private bool _critical;
    private int _damage;
    private int _shieldAbsorbed;
    private BattleDamagePresentation _damagePresentation = BattleDamagePresentation.Empty;
    private bool _immune;
    private BattleWindupStopReason _stopReason;
    private string _stopMessage = "";
    private bool _disposed;

    private BattleWindupPresentationCapture(BattleState state, BattleUnitState source,
        BattleUnitState target, BattlePendingCastState pending, BattleEventBatch batch,
        BattleWindupPresentationStyle style)
    {
        _state = state;
        _source = source;
        _target = target;
        _pending = pending;
        _batch = batch;
        _style = style;
        _sourceBefore = BattleActionUnitSnapshotCapture.Snapshot(state, source);
        _targetBefore = BattleActionUnitSnapshotCapture.Snapshot(state, target);
        _targetAtImpact = _targetBefore;
        _attackFacing = target == null ? source.Facing : BattleFacingRules.FaceVector(
            BattleFacingRules.CenterTwice(target) - BattleFacingRules.CenterTwice(source), source.Facing);
        _participants = new BattlePresentationParticipantCapture(state, batch, source, target);
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
    }

    // Callers resolve the skill; the capture never reaches back into the runtime hub.
    internal static BattleWindupPresentationCapture Begin(BattleState state, SkillDefinition skill,
        BattleUnitState source, BattlePendingCastState pending, BattleEventBatch batch)
    {
        BattleWindupPresentationStyle style = GetStyle(skill, pending);
        if (style == BattleWindupPresentationStyle.None || source == null || batch == null)
            return null;
        return new BattleWindupPresentationCapture(state, source,
            GetTarget(state, pending), pending, batch, style);
    }

    internal static void RecordLifecycle(BattleState state, SkillDefinition skill, BattleUnitState source,
        BattlePendingCastState pending, BattleEventBatch batch, BattleWindupPresentationKind kind,
        BattleWindupStopReason stopReason = BattleWindupStopReason.None, string stopMessage = "")
    {
        BattleWindupPresentationStyle style = GetStyle(skill, pending);
        if (style == BattleWindupPresentationStyle.None || source == null || batch == null)
            return;
        BattleActionUnitSnapshot sourceSnapshot = BattleActionUnitSnapshotCapture.Snapshot(state, source);
        BattleActionUnitSnapshot targetSnapshot = BattleActionUnitSnapshotCapture.Snapshot(
            state, GetTarget(state, pending));
        batch.AddActionPresentation(new BattleWindupPresentation(style, kind, pending.CastSequence,
            pending.WindupSnapshot.Tier, sourceSnapshot, targetSnapshot, sourceSnapshot, targetSnapshot,
            targetSnapshot, source.Facing, false, false, false, 0, 0, false, stopReason, stopMessage));
    }

    internal void CaptureAttack(AttackEffectResolutionResult result)
    {
        _attacked = result.AttackResolution != AttackResolutionKind.None;
        _hit = result.AttackSuccess;
        _critical = result.CriticalHit;
        _damage = result.HpDamage;
        _shieldAbsorbed = result.ShieldAbsorbed;
        _damagePresentation = BattleDamagePresentation.From(result);
        _immune = result.AnyImmune;
        _targetAtImpact = BattleActionUnitSnapshotCapture.Snapshot(_state, _target);
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact);
        if (!_attacked)
            Stop(BattleWindupStopReason.Blocked, result.BlockedReason ?? "");
    }

    internal void Stop(BattleWindupStopReason reason, string message)
    {
        _stopReason = reason;
        _stopMessage = message ?? "";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!_attacked && _stopReason == BattleWindupStopReason.None)
            _stopReason = BattleWindupStopReason.Blocked;
        _participants.Complete(new BattleWindupPresentation(_style,
            BattleWindupPresentationKind.Released, _pending.CastSequence, _pending.WindupSnapshot.Tier,
            _sourceBefore, _targetBefore, BattleActionUnitSnapshotCapture.Snapshot(_state, _source),
            BattleActionUnitSnapshotCapture.Snapshot(_state, _target), _targetAtImpact, _attackFacing,
            _attacked, _hit, _critical, _damage, _shieldAbsorbed, _immune, _stopReason, _stopMessage)
            { DamagePresentation = _damagePresentation });
    }

    private static BattleWindupPresentationStyle GetStyle(SkillDefinition skill,
        BattlePendingCastState pending) => pending?.IsWindup == true && skill?.SkillId == pending.SkillId
        ? skill.CombatProfile?.Windup?.PresentationStyle ?? BattleWindupPresentationStyle.None
        : BattleWindupPresentationStyle.None;

    private static BattleUnitState GetTarget(BattleState state, BattlePendingCastState pending) =>
        pending?.TargetUnitIds.Count > 0 ? state?.GetUnit(pending.TargetUnitIds[0]) : null;
}
