using System;
using Godot;

internal sealed class BattleOrbitFormationPresentationPlayer : IBattleActionPresentationPlayer
{
    private readonly IBattlePresentationStage _stage;
    private readonly BattleOrbitFormationPresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly Node2D _source;
    private readonly BattlePresentationBodyPose _pose;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleOrderedProjectileEffect _gather;
    private double _elapsed;
    private bool _disposed;
    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    internal double DurationSeconds => _profile.ChargeSeconds + 0.25 + _profile.RecoverySeconds;

    internal BattleOrbitFormationPresentationPlayer(IBattlePresentationStage stage, BattleOrbitFormationPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile; _resources = new(stage, profile, options, "OrbitFormation");
        _source = stage.PreparePresentationToken(fact.Before);
        _participants = new(stage, fact.Participants); _pose = new(_source, stage.PresentationGroundBias);
        var frames = stage.ResolvePresentationAttackFrames(fact.Before, fact.Before.Facing);
        if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true) _frames = frames;
        _gather = _resources.Add(new BattleOrderedProjectileEffect { Name = "OrbitFormationGather", ZIndex = _source.ZIndex + 1,
            Accent = profile.EffectTint.Lerp(Colors.White, 0.45f) });
        _resources.Play(BattleAnimationSound.Charge, -15, 0.8f);
        IsPlaying = true; Stage = BattleActionPresentationStage.Anticipation; UpdatePose();
    }

    public void Advance(double delta)
    {
        if (!IsPlaying) return;
        _elapsed += Math.Clamp(delta, 0, 0.04);
        if (!ImpactApplied && _elapsed >= _profile.ChargeSeconds)
        {
            ImpactApplied = true;
            _participants.Apply(BattlePresentationCheckpointKind.Contact);
            _stage.SetPresentationHealth(_source, _fact.After);
            _resources.Play(BattleAnimationSound.Blocked, -22, 1.4f);
        }
        UpdatePose(); _resources.ReapAudio();
        if (_elapsed >= DurationSeconds) Dispose();
    }

    private void UpdatePose()
    {
        _pose.Restore();
        if (_frames != null)
        {
            double t = _elapsed / _profile.ChargeSeconds;
            var pose = t < 0.2 ? BattleUnitAttackPose.Raise : t < 0.7 ? BattleUnitAttackPose.Backswing
                : t < 1 ? BattleUnitAttackPose.Swing : t < 1.4 ? BattleUnitAttackPose.Contact
                : t < 1.65 ? BattleUnitAttackPose.FollowThrough : t < 1.9 ? BattleUnitAttackPose.Retract : BattleUnitAttackPose.ReturnGuard;
            _stage.SetPresentationAttackFrame(_source, _frames, pose, _pose.Scale);
        }
        Vector2 point = _stage.PresentationCastPoint(_source) ?? _source.Position + _stage.PresentationBodyCenter(_source);
        _gather.Configure(point, point, _stage.PresentationTileWidth * _profile.EffectScale, _profile.EffectTint,
            count: _source.GetNodeOrNull<BattleOrbitVisual>("OrbitVisual")?.Count ?? 0);
        _gather.Visible = _elapsed < _profile.ChargeSeconds + 0.2;
        _gather.Seek(ImpactApplied ? BattleOrderedProjectileEffect.Phase.Fizzle : BattleOrderedProjectileEffect.Phase.Charge,
            (float)Math.Clamp(ImpactApplied ? (_elapsed - _profile.ChargeSeconds) / 0.2 : _elapsed / _profile.ChargeSeconds, 0, 1));
        if (ImpactApplied) _source.GetNodeOrNull<BattleOrbitVisual>("OrbitVisual")?.SetFormation(
            (float)Math.Clamp((_elapsed - _profile.ChargeSeconds) / 0.25, 0, 1));
        Stage = !ImpactApplied ? BattleActionPresentationStage.Anticipation
            : _elapsed < _profile.ChargeSeconds + 0.25 ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Recovery;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None;
        _pose.Restore(); _resources.Dispose();
        _stage.SetPresentationPose(_source, _fact.After); _stage.SetPresentationHealth(_source, _fact.After);
        _source.GetNodeOrNull<BattleOrbitVisual>("OrbitVisual")?.SetFormation(1);
        _participants.Apply(BattlePresentationCheckpointKind.Terminal);
    }
}
