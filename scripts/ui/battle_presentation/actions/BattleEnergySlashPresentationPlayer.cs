using System;
using Godot;

internal sealed class BattleEnergySlashPresentationPlayer : IBattleActionPresentationPlayer
{
    private readonly IBattlePresentationStage _stage;
    private readonly BattleEnergySlashPresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationShake _shake;
    private readonly Node2D _source, _target;
    private readonly BattlePresentationBodyPose _sourcePose, _targetPose;
    private readonly BattleUnitAttackFrames _frames;
    private readonly Color _targetModulate;
    private readonly BattleEnergySlashEffect _effect;
    private readonly Vector2 _contact, _direction;
    private Vector2 _release;
    private readonly double _releaseAt, _contactAt, _endAt;
    private BattleDamageCaption _caption;
    private double _elapsed;
    private bool _released, _disposed;
    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    internal double DurationSeconds => _endAt;
    internal Vector2 ReleasePoint => _release;

    internal BattleEnergySlashPresentationPlayer(IBattlePresentationStage stage, BattleEnergySlashPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile;
        _resources = new(stage, profile, options, "EnergySlash"); _shake = new(stage);
        _source = stage.PreparePresentationToken(fact.SourceBefore);
        _target = stage.PreparePresentationToken(fact.TargetBefore);
        if (_source == null || _target == null) return;
        _participants = new(stage, fact.Participants);
        _participants.Apply(BattlePresentationCheckpointKind.Prelude);
        stage.SetPresentationAttackFacing(_source, fact.SourceBefore, fact.AttackFacing);
        _sourcePose = new(_source, stage.PresentationGroundBias);
        _targetPose = new(_target, stage.PresentationGroundBias);
        _targetModulate = _target.Modulate;
        _frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, fact.AttackFacing);
        Vector2 aim = _target.Position + stage.PresentationBodyCenter(_target);
        Vector2 origin = _source.Position + stage.PresentationBodyCenter(_source);
        _direction = (aim - origin).Normalized();
        Vector2 normal = _direction.Orthogonal();
        _contact = fact.Blocked && fact.BlockedCoord is { } coord
            ? stage.PresentationGroundPosition(coord, fact.BlockedHeight) + stage.PresentationBodyCenter(_target)
            : aim + (!fact.Hit ? normal * stage.PresentationTileWidth * 0.35f : Vector2.Zero);
        _release = origin;
        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + Math.Clamp(origin.DistanceTo(_contact) / stage.PresentationTileWidth * 0.065, 0.10, 0.25)
            * profile.FlightTimeScale;
        _endAt = _contactAt + profile.RecoverySeconds;
        _effect = _resources.Add(new BattleEnergySlashEffect { Name = "EnergySlashEffect",
            ZIndex = Math.Max(_source.ZIndex, _target.ZIndex) + 2 });
        ConfigureEffect(_release, _contact);
        IsPlaying = true; Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -18, 1.35f);
        UpdatePose();
        _effect.Seek(BattleEnergySlashEffect.Phase.Charge, 0);
    }

    private void ConfigureEffect(Vector2 from, Vector2 to) =>
        _effect.Configure(from, to, _stage.PresentationTileWidth * _profile.EffectScale,
            _profile.EffectTint, _fact.Blocked || _fact.ShieldAbsorbed > 0, _fact.CriticalHit);

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, 0.04);
        UpdatePose();
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            var blade = BladeSegment();
            _release = blade.Base.Lerp(blade.Tip, 0.78f);
            ConfigureEffect(_release, _contact);
            _resources.Play(BattleAnimationSound.Flight, -12, 1.35f);
        }
        if (!ImpactApplied && _elapsed >= _contactAt) Contact();
        Stage = !_released ? BattleActionPresentationStage.Anticipation : !ImpactApplied
            ? BattleActionPresentationStage.Strike : _elapsed < _contactAt + 0.10
            ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Recovery;
        if (!_released) _effect.Seek(BattleEnergySlashEffect.Phase.Charge, Progress(0, _releaseAt));
        else if (!ImpactApplied) _effect.Seek(BattleEnergySlashEffect.Phase.Flight, Progress(_releaseAt, _contactAt));
        else
        {
            float progress = Progress(_contactAt, _endAt);
            double hold = _fact.Hit || _fact.Blocked ? _profile.ImpactHoldSeconds * (_fact.CriticalHit ? 1.5 : 1) : 0;
            double effectTime = BattlePresentationHitStop.EffectTime(_elapsed, _contactAt, hold);
            float effectProgress = (float)Math.Clamp((effectTime - _contactAt) / Math.Max(0.1, _profile.RecoverySeconds - hold), 0, 1);
            _effect.Seek(_fact.Hit || _fact.Blocked ? BattleEnergySlashEffect.Phase.Impact : BattleEnergySlashEffect.Phase.Miss, effectProgress);
            _caption?.Seek(progress);
            _targetPose.Restore();
            if (!_fact.Blocked && _fact.Hit)
            {
                float recoil = MathF.Sin(Math.Min(1, effectProgress * 2.5f) * MathF.PI);
                if (_fact.Damage > 0)
                    _targetPose.LeanAroundFeet(_direction, recoil * (_fact.CriticalHit ? 0.07f : 0.045f), 0,
                        _stage.PresentationTileWidth, _stage.PresentationBodyCenter(_target));
                BattlePresentationHitFeedback.Flash(_targetPose, new Color(1.6f, 1.4f, 1.05f), recoil * 0.65f);
                if (!_fact.TargetAtImpact.IsAlive) BattlePresentationHitFeedback.Fade(_target, _targetModulate, progress);
            }
        }
        _shake.Update(_elapsed); _resources.ReapAudio();
        if (_elapsed >= _endAt) Dispose();
    }

    private void UpdatePose()
    {
        _sourcePose.Restore();
        BattleUnitAttackPose pose;
        if (_elapsed < _releaseAt)
        {
            float t = Progress(0, _releaseAt);
            pose = t < 0.25f ? BattleUnitAttackPose.Raise : t < 0.68f
                ? BattleUnitAttackPose.Backswing : BattleUnitAttackPose.Swing;
        }
        else
        {
            double time = _elapsed - _releaseAt;
            pose = time < 0.075 ? BattleUnitAttackPose.Contact : time < 0.16 ? BattleUnitAttackPose.FollowThrough
                : time < 0.25 ? BattleUnitAttackPose.Retract : time < 0.36 ? BattleUnitAttackPose.Recover
                : BattleUnitAttackPose.ReturnGuard;
        }
        if (_frames != null) _stage.SetPresentationAttackFrame(_source, _frames, pose, _sourcePose.Scale);
        var blade = BladeSegment(); _effect.SetBlade(blade.Base, blade.Tip);
    }

    private (Vector2 Base, Vector2 Tip) BladeSegment()
    {
        if (_source.TokenBody() is { Texture: BattleUnitSpriteTexture art } body && art.BladeTipPoint != Vector2.Zero)
        {
            Transform2D transform = _source.Transform * body.Transform;
            return (transform * (art.BladeBasePoint - art.GetSize() * 0.5f),
                transform * (art.BladeTipPoint - art.GetSize() * 0.5f));
        }
        // Unauthored appearances retain their own attack artwork and a short hand glow.
        Vector2 hand = _source.Position + _stage.PresentationBodyCenter(_source);
        return (hand, hand + _direction * _stage.PresentationTileWidth * 0.22f);
    }

    private void Contact()
    {
        foreach (var contact in _fact.BarrierInteractions) _stage.PresentBarrierContact(contact, _contact);
        ImpactApplied = true;
        _stage.SetPresentationHealth(_target, _fact.TargetAtImpact);
        _participants.Apply(BattlePresentationCheckpointKind.Contact,
            fadingTarget: _fact.TargetBefore.UnitId, attackSource: _fact.SourceBefore.UnitId, attackFacing: _fact.AttackFacing);
        _targetPose.Capture();
        // Participant projection refreshes facing art. Keep this action's authored
        // follow-through in the same frame instead of flashing the idle sprite.
        UpdatePose();
        string details = _fact.CriticalHit && _fact.Hit ? "暴击" : "";
        if (_fact.Damage > 0 && _fact.ShieldAbsorbed > 0) details += $"  护盾 −{_fact.ShieldAbsorbed}";
        string text = _fact.Blocked ? "阻挡" : !_fact.Hit ? "未命中" : _fact.Damage > 0 ? $"−{_fact.Damage}"
            : _fact.ShieldAbsorbed > 0 ? $"护盾 −{_fact.ShieldAbsorbed}" : "抵消";
        _caption = _resources.Add(BattleDamageCaption.Create("EnergySlashResult", text,
            _fact.Blocked ? _contact : _stage.PresentationCaptionAnchor(_target), details.Trim(), _fact.DamagePresentation));
        _resources.Play(_fact.Blocked || _fact.ShieldAbsorbed > 0 ? BattleAnimationSound.Blocked
            : _fact.Hit ? BattleAnimationSound.Impact : BattleAnimationSound.Fizzle, -12, 1.15f);
        if (!_fact.Hit && !_fact.Blocked)
            ConfigureEffect(_contact, _contact + _direction * _stage.PresentationTileWidth * 0.7f);
        if (_fact.Hit && _fact.Damage > 0)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * (_fact.CriticalHit ? 0.012f : 0.004f) * _profile.ShakeScale,
                BattlePresentationShake.ChainImpact);
    }

    private float Progress(double start, double end) => (float)Math.Clamp((_elapsed - start) / Math.Max(0.001, end - start), 0, 1);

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
