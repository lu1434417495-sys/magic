using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleRangedShotPresentationPlayer : IBattleActionPresentationPlayer
{
    private readonly IBattlePresentationStage _stage;
    private readonly BattleRangedShotPresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationShake _shake;
    private readonly Node2D _source, _target;
    private readonly BattlePresentationBodyPose _sourcePose, _targetPose;
    private readonly BattleUnitAttackFrames _frames;
    private readonly Color _targetModulate;
    private readonly BattleRangedShotEffect _effect;
    private readonly Vector2 _aim, _contact, _direction;
    private Vector2 _release;
    private readonly double _releaseAt, _contactAt, _endAt;
    private BattleDamageCaption _caption;
    private double _elapsed;
    private bool _released, _disposed;
    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    internal double DurationSeconds => _endAt;

    internal BattleDamageCaption TransferContactCaptionTo(BattlePresentationResources next)
    {
        var caption = _resources.TransferCaptionTo(_caption, next);
        _caption = null;
        return caption;
    }

    internal BattleRangedShotPresentationPlayer(IBattlePresentationStage stage, BattleRangedShotPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile;
        _resources = new(stage, profile, options, "RangedShot"); _shake = new(stage);
        _source = stage.PreparePresentationToken(fact.SourceBefore);
        _target = stage.PreparePresentationToken(fact.TargetBefore);
        if (_source == null || _target == null) return;
        _participants = new(stage, fact.Participants);
        _participants.Apply(BattlePresentationCheckpointKind.Prelude);
        stage.SetPresentationAttackFacing(_source, fact.SourceBefore, fact.AttackFacing);
        _sourcePose = new(_source, stage.PresentationGroundBias);
        _targetPose = new(_target, stage.PresentationGroundBias);
        _targetModulate = _target.Modulate;
        var frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, fact.AttackFacing);
        // Only artwork authored with a bow socket performs a draw/release animation.
        // Other appearances (including natural weapons) keep their own silhouette.
        _frames = fact.UsesArrow && frames?.Textures[(int)BattleUnitAttackPose.Contact].ProjectilePoint != Vector2.Zero ? frames : null;
        Vector2 targetOffset = stage.PresentationBodyCenter(_target);
        if (fact.ControlAttempt != BattleRangedShotControl.None)
            targetOffset = targetOffset.Lerp(stage.PresentationGroundBias, 0.87f);
        if (fact.ArmorBreakAttempt)
            targetOffset += Vector2.Up * stage.PresentationTileWidth * 0.12f;
        _aim = _target.Position + targetOffset;
        Vector2 origin = _source.Position + stage.PresentationBodyCenter(_source);
        _direction = (_aim - origin).Normalized();
        Vector2 normal = new(-_direction.Y, _direction.X);
        _contact = fact.Blocked && fact.BlockedCoord is { } coord
            ? stage.PresentationGroundPosition(coord, fact.BlockedHeight)
                + stage.PresentationBodyCenter(_target) + stage.PresentationGroundBias
            : _aim + (!fact.Hit ? normal * stage.PresentationTileWidth * 0.32f : Vector2.Zero);
        _release = origin;
        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + Math.Clamp(origin.DistanceTo(_contact) / stage.PresentationTileWidth * 0.07, 0.12, 0.42)
            * profile.FlightTimeScale;
        _endAt = _contactAt + profile.RecoverySeconds;
        _effect = _resources.Add(new BattleRangedShotEffect { Name = "RangedShotEffect", UsesArrow = fact.UsesArrow,
            ControlAttempt = fact.ControlAttempt, ControlApplied = fact.ControlApplied,
            ArmorBreakAttempt = fact.ArmorBreakAttempt, ArmorBreakPenalty = fact.ArmorBreakAtImpact?.ArmorClassPenalty ?? 0,
            ZIndex = Math.Max(_source.ZIndex, _target.ZIndex) + 2 });
        _effect.Configure(_release, _aim, stage.PresentationTileWidth * profile.EffectScale,
            profile.EffectTint, fact.Blocked || fact.ShieldAbsorbed > 0, fact.CriticalHit);
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -15);
        UpdatePose();
        _effect.Seek(BattleRangedShotEffect.Phase.Aim, 0);
    }

    public void Advance(double delta)
    {
        if (!IsPlaying) return;
        _elapsed += Math.Clamp(delta, 0, 0.04);
        UpdatePose();
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            if (_source.TokenBody() is { Texture: BattleUnitSpriteTexture art } body && art.ProjectilePoint != Vector2.Zero)
                _release = _source.Transform * (body.Transform * (art.ProjectilePoint - art.GetSize() * 0.5f));
            _effect.Configure(_release, _contact, _stage.PresentationTileWidth * _profile.EffectScale,
                _profile.EffectTint, _fact.Blocked || _fact.ShieldAbsorbed > 0, _fact.CriticalHit);
            _resources.Play(BattleAnimationSound.Flight, -10);
        }
        if (!ImpactApplied && _elapsed >= _contactAt) Contact();
        Stage = !_released ? BattleActionPresentationStage.Anticipation : !ImpactApplied
            ? BattleActionPresentationStage.Strike : _elapsed < _contactAt + 0.1
            ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Recovery;
        if (!_released) _effect.Seek(BattleRangedShotEffect.Phase.Aim, Progress(0, _releaseAt));
        else if (!ImpactApplied) _effect.Seek(BattleRangedShotEffect.Phase.Flight, Progress(_releaseAt, _contactAt));
        else
        {
            float progress = Progress(_contactAt, _endAt);
            double effectTime = BattlePresentationHitStop.EffectTime(_elapsed, _contactAt, _profile.ImpactHoldSeconds);
            _effect.Seek(_fact.Hit || _fact.Blocked ? BattleRangedShotEffect.Phase.Impact : BattleRangedShotEffect.Phase.Miss,
                (float)Math.Clamp((effectTime - _contactAt) / Math.Max(0.1, _profile.RecoverySeconds - _profile.ImpactHoldSeconds), 0, 1));
            _caption?.Seek(progress);
            _targetPose.Restore();
            if (!_fact.Blocked && _fact.Hit && (_fact.Damage > 0 || _fact.ControlApplied != BattleRangedShotControl.None
                || _fact.ArmorBreakAtImpact != null))
            {
                float recoil = MathF.Sin(Math.Min(1, progress * 3) * MathF.PI);
                float lean = _fact.ControlApplied == BattleRangedShotControl.Stagger
                    ? MathF.Sin(progress * MathF.PI * 3) * (1 - progress) * 0.14f
                    : recoil * (_fact.ArmorBreakAtImpact != null ? 0.055f : 0.035f);
                _targetPose.LeanAroundFeet(_direction, lean, 0, _stage.PresentationTileWidth,
                    _stage.PresentationBodyCenter(_target));
                BattlePresentationHitFeedback.Flash(_targetPose, new Color(1.5f, 1.4f, 1.05f), recoil * 0.6f);
                if (!_fact.TargetAtImpact.IsAlive) BattlePresentationHitFeedback.Fade(_target, _targetModulate, progress);
            }
        }
        _shake.Update(_elapsed);
        _resources.ReapAudio();
        if (_elapsed >= _endAt) Dispose();
    }

    private void UpdatePose()
    {
        _sourcePose.Restore();
        BattleUnitAttackPose pose;
        if (_elapsed < _releaseAt)
        {
            float t = Progress(0, _releaseAt);
            pose = t < 0.2f ? BattleUnitAttackPose.Raise : t < 0.48f
                ? BattleUnitAttackPose.Backswing : BattleUnitAttackPose.Swing;
        }
        else
        {
            double time = _elapsed - _releaseAt;
            pose = time < 0.075 ? BattleUnitAttackPose.Contact : time < 0.18 ? BattleUnitAttackPose.FollowThrough
                : time < 0.32 ? BattleUnitAttackPose.Retract : time < 0.43 ? BattleUnitAttackPose.Recover
                : BattleUnitAttackPose.ReturnGuard;
        }
        if (_frames != null) _stage.SetPresentationAttackFrame(_source, _frames, pose, _sourcePose.Scale);
    }

    private void Contact()
    {
        foreach (var contact in _fact.BarrierInteractions) _stage.PresentBarrierContact(contact, _contact);
        ImpactApplied = true;
        _stage.SetPresentationHealth(_target, _fact.TargetAtImpact);
        _participants.Apply(BattlePresentationCheckpointKind.Contact,
            fadingTarget: _fact.TargetBefore.UnitId, attackSource: _fact.SourceBefore.UnitId, attackFacing: _fact.AttackFacing);
        _targetPose.Capture();
        var details = new List<string>();
        if (_fact.CriticalHit && _fact.Hit) details.Add("暴击");
        if (_fact.Damage > 0 && _fact.ShieldAbsorbed > 0) details.Add($"护盾 −{_fact.ShieldAbsorbed}");
        if (_fact.ControlApplied != BattleRangedShotControl.None)
            details.Add($"{(_fact.ControlApplied == BattleRangedShotControl.Pin ? "钉足" : "踉跄")} {_fact.ControlDurationTu} TU");
        if (_fact.ArmorBreakAtImpact is { } armorBreak)
            details.Add($"破甲 AC −{armorBreak.ArmorClassPenalty} · {armorBreak.DurationTu} TU");
        string text = _fact.Blocked ? "阻挡" : !_fact.Hit ? "未命中" : _fact.Damage > 0 ? $"−{_fact.Damage}"
            : _fact.ShieldAbsorbed > 0 ? $"护盾 −{_fact.ShieldAbsorbed}" : "抵消";
        Vector2 captionAt = _fact.Blocked ? _contact : _stage.PresentationCaptionAnchor(_target);
        _caption = _resources.Add(BattleDamageCaption.Create("RangedShotResult", text, captionAt, string.Join("  ", details), _fact.DamagePresentation));
        _resources.Play(_fact.Blocked || _fact.ShieldAbsorbed > 0 ? BattleAnimationSound.Blocked
            : _fact.Hit ? BattleAnimationSound.Impact : BattleAnimationSound.Fizzle, -12);
        if (!_fact.Hit && !_fact.Blocked)
            _effect.Configure(_contact, _contact + _direction * _stage.PresentationTileWidth * 0.85f,
                _stage.PresentationTileWidth * _profile.EffectScale, _profile.EffectTint, false, false);
        if (_fact.Hit && _fact.CriticalHit && _fact.Damage > 0)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * 0.007f * _profile.ShakeScale,
                BattlePresentationShake.ChainImpact);
    }

    private float Progress(double start, double end) => (float)Math.Clamp((_elapsed - start) / (end - start), 0, 1);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None;
        _shake.Dispose(); _sourcePose?.Restore(); _targetPose?.Restore();
        if (GodotObject.IsInstanceValid(_target)) _target.Modulate = _targetModulate;
        _stage.SetPresentationPose(_source, _fact.SourceAfter); _stage.SetPresentationHealth(_source, _fact.SourceAfter);
        _stage.SetPresentationPose(_target, _fact.TargetAfter); _stage.SetPresentationHealth(_target, _fact.TargetAfter);
        if (GodotObject.IsInstanceValid(_source)) _source.Visible = _fact.SourceAfter.IsAlive;
        if (GodotObject.IsInstanceValid(_target)) _target.Visible = _fact.TargetAfter.IsAlive;
        _resources.Dispose(); _participants?.Apply(BattlePresentationCheckpointKind.Terminal);
    }
}
