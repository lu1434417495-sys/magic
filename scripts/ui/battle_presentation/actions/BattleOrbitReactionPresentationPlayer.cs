using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleOrbitReactionPresentationPlayer : IBattleActionPresentationPlayer
{
    private readonly IBattlePresentationStage _stage;
    private readonly BattleOrbitReactionPresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationShake _shake;
    private readonly Node2D _source, _target;
    private readonly BattlePresentationBodyPose _targetPose;
    private readonly Color _targetColor;
    private readonly BattleOrbitCounterEffect _effect;
    private readonly Vector2 _from, _to, _direction;
    private readonly double _contactAt;
    private double _elapsed;
    private bool _disposed;
    private BattleDamageCaption _caption;
    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    internal double DurationSeconds => _contactAt + _profile.ImpactHoldSeconds + _profile.RecoverySeconds;

    internal BattleOrbitReactionPresentationPlayer(IBattlePresentationStage stage, BattleOrbitReactionPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile;
        _resources = new(stage, profile, options, "OrbitReaction"); _participants = new(stage, fact.Participants); _shake = new(stage);
        _source = stage.PreparePresentationToken(fact.SourceBefore); _target = stage.PreparePresentationToken(fact.TargetBefore);
        _targetPose = new(_target, stage.PresentationGroundBias); _targetColor = _target.Modulate;
        _from = _source.Position + stage.PresentationBodyCenter(_source);
        Vector2 contact = _target.Position + stage.PresentationBodyCenter(_target);
        Vector2 direction = (contact - _from).Normalized();
        _direction = direction;
        _to = contact + (fact.Hit ? Vector2.Zero : new Vector2(-direction.Y, direction.X) * stage.PresentationTileWidth * 0.30f);
        _contactAt = Math.Clamp(_from.DistanceTo(contact) / stage.PresentationTileWidth * 0.024, 0.075, 0.14) * profile.FlightTimeScale;
        _effect = _resources.Add(new BattleOrbitCounterEffect { Name = "OrbitReactionProjectile", ZIndex = Math.Max(_source.ZIndex, _target.ZIndex) + 2 });
        _effect.Configure(_from, _to, stage.PresentationTileWidth * profile.EffectScale,
            profile.EffectTint, fact.Hit, fact.ShieldAbsorbed > 0);
        _stage.SetPresentationHealth(_source, fact.SourceBefore with { StatusVisuals = fact.SourceAfter.StatusVisuals });
        _effect.Seek(0, 0, false, 0);
        _resources.Play(BattleAnimationSound.Blocked, -14, 1.55f);
        _resources.Play(BattleAnimationSound.Flight, -9, 1.5f);
        IsPlaying = true; Stage = BattleActionPresentationStage.Strike;
    }

    public void Advance(double delta)
    {
        if (!IsPlaying) return;
        _elapsed += Math.Clamp(delta, 0, 0.04);
        if (!ImpactApplied && _elapsed >= _contactAt) Contact();
        float effectProgress = (float)Math.Clamp((BattlePresentationHitStop.EffectTime(_elapsed, _contactAt,
            _profile.ImpactHoldSeconds) - _contactAt) / _profile.RecoverySeconds, 0, 1);
        _effect.Seek((float)_elapsed, Progress(0, _contactAt), ImpactApplied, effectProgress);
        if (ImpactApplied)
        {
            float t = Progress(_contactAt, DurationSeconds);
            _caption?.Seek(t); _targetPose.Restore();
            if (_fact.Damage > 0 || _fact.ShieldAbsorbed > 0)
            {
                float recoil = MathF.Pow(1 - Math.Min(1, effectProgress * 2.3f), 2);
                _targetPose.LeanAroundFeet(_direction, recoil * 0.10f, recoil * 0.025f,
                    _stage.PresentationTileWidth, _stage.PresentationBodyCenter(_target));
                BattlePresentationHitFeedback.Flash(_targetPose, new Color(2.5f, 1.1f, 1), recoil * 0.85f);
            }
            if (!_fact.TargetAfter.IsAlive) BattlePresentationHitFeedback.Fade(_target, _targetColor, t, true);
        }
        Stage = !ImpactApplied ? BattleActionPresentationStage.Strike
            : _elapsed < _contactAt + 0.1 ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Recovery;
        _shake.Update(_elapsed); _resources.ReapAudio();
        if (_elapsed >= DurationSeconds) Dispose();
    }

    private void Contact()
    {
        ImpactApplied = true;
        _participants.Apply(BattlePresentationCheckpointKind.Contact, fadingTarget: _fact.TargetBefore.UnitId);
        _stage.SetPresentationHealth(_target, _fact.TargetAfter);
        string text = !_fact.Hit ? "落空" : _fact.Immune ? "免疫" : _fact.Damage > 0 ? $"−{_fact.Damage}"
            : _fact.ShieldAbsorbed > 0 ? $"护盾 −{_fact.ShieldAbsorbed}" : "抵消";
        string detail = _fact.Damage > 0 && _fact.ShieldAbsorbed > 0 ? $"力场反击 · 护盾 −{_fact.ShieldAbsorbed}" : "力场反击";
        _caption = _resources.Add(BattleDamageCaption.Create("OrbitReactionResult", text,
            _stage.PresentationCaptionAnchor(_target), detail, _fact.DamagePresentation));
        _caption.GetNode<Label>("Details").AddThemeColorOverride("font_color", _profile.EffectTint.Lerp(Colors.White, 0.35f));
        _resources.Play(!_fact.Hit ? BattleAnimationSound.Fizzle : _fact.ShieldAbsorbed > 0
            ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -9, 0.85f);
        if (_fact.Damage > 0 || _fact.ShieldAbsorbed > 0) _shake.Start(_elapsed, _stage.PresentationTileWidth * 0.019f * _profile.ShakeScale,
            BattlePresentationShake.ChainImpact);
    }

    private float Progress(double a, double b) => (float)Math.Clamp((_elapsed - a) / (b - a), 0, 1);
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None;
        _targetPose.Restore(); _target.Modulate = _targetColor; _resources.Dispose(); _shake.Dispose();
        foreach (var (token, unit) in new[] { (_source, _fact.SourceAfter), (_target, _fact.TargetAfter) })
        {
            _stage.SetPresentationPose(token, unit); _stage.SetPresentationHealth(token, unit); token.Visible = unit.IsAlive;
        }
        _participants.Apply(BattlePresentationCheckpointKind.Terminal);
    }
}
