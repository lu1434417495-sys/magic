using System;
using Godot;

internal sealed class BattleBarrierPresentationPlayer : IBattleActionPresentationPlayer
{
    private readonly BattleBoardController _stage;
    private readonly BattleBarrierPresentation _fact;
    private readonly Node2D _caster;
    private readonly BattlePresentationBodyPose _pose;
    private readonly BattleUnitAttackFrames _frames;
    private double _elapsed;
    private bool _disposed;
    internal double Duration => _fact.Kind switch
    {
        BattleBarrierPresentationKind.Created => 1.35,
        BattleBarrierPresentationKind.Expired => .85,
        BattleBarrierPresentationKind.LayerBroken => .85,
        BattleBarrierPresentationKind.Passage => .18,
        _ => .48
    };
    public bool IsPlaying { get; private set; } = true;
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; } = BattleActionPresentationStage.Anticipation;
    public double DurationSeconds => Duration;

    internal BattleBarrierPresentationPlayer(BattleBoardController stage, BattleBarrierPresentation fact)
    {
        _stage = stage; _fact = fact;
        if (fact.Kind == BattleBarrierPresentationKind.Created && fact.UnitBefore != null)
        {
            _caster = stage.PreparePresentationToken(fact.UnitBefore);
            _pose = new(_caster, stage.PresentationGroundBias);
            _frames = stage.ResolvePresentationAttackFrames(fact.UnitBefore, fact.UnitBefore.Facing);
        }
        if (fact.Kind is BattleBarrierPresentationKind.Created or BattleBarrierPresentationKind.Expired)
            stage.SetBarrierPresentation(fact, 0);
        else { stage.PresentBarrierContact(fact); ImpactApplied = true; }
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        float progress = (float)Math.Clamp(_elapsed / Duration, 0, 1);
        if (_fact.Kind is BattleBarrierPresentationKind.Created or BattleBarrierPresentationKind.Expired)
            _stage.SetBarrierPresentation(_fact, progress);
        if (_pose != null)
        {
            _pose.Restore();
            var pose = progress < .10f ? BattleUnitAttackPose.Raise : progress < .25f ? BattleUnitAttackPose.Backswing
                : progress < .4f ? BattleUnitAttackPose.Swing : progress < .65f ? BattleUnitAttackPose.Contact
                : progress < .79f ? BattleUnitAttackPose.FollowThrough : progress < .87f ? BattleUnitAttackPose.Retract
                : progress < .95f ? BattleUnitAttackPose.Recover : BattleUnitAttackPose.ReturnGuard;
            if (_frames != null) _stage.SetPresentationAttackFrame(_caster, _frames, pose, _pose.Scale);
        }
        ImpactApplied |= progress >= .35f;
        Stage = progress < .15f ? BattleActionPresentationStage.Anticipation
            : progress < .7f ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Recovery;
        if (progress >= 1) Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None;
        _pose?.Restore();
        if (_caster != null && _fact.UnitAfter != null)
        { _stage.SetPresentationPose(_caster, _fact.UnitAfter); _stage.SetPresentationHealth(_caster, _fact.UnitAfter); }
        _stage.CompleteBarrierPresentation(_fact);
    }
}
