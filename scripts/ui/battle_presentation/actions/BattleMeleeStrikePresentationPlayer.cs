using System;
using System.Collections.Generic;
using Godot;

// A short weapon attack with an optional, result-driven facing-lock application.
// Temporary attack artwork never changes the defensive ground marker or runtime facing.
internal sealed class BattleMeleeStrikePresentationPlayer : IBattleActionPresentationPlayer
{
    private readonly IBattlePresentationStage _stage;
    private readonly BattleMeleeStrikePresentation _fact;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly Node2D _source;
    private readonly Node2D _target;
    private readonly Sprite2D _body;
    private readonly Sprite2D _targetBody;
    private readonly Vector2 _bodyPosition;
    private readonly Color _targetColor;
    private readonly Vector2 _direction;
    private readonly BattlePresentationResources _resources;
    private BattleShadowStrikeEffect _blade;
    private BattleShadowStitchEffect _stitch;
    private BattleDamageCaption _caption;
    private double _elapsed;
    private bool _restored;
    private bool _disposed;
    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    public double DurationSeconds => _source != null && _target != null ? 0.44 : 0;

    internal BattleMeleeStrikePresentationPlayer(IBattlePresentationStage stage, BattleMeleeStrikePresentation fact)
    {
        _stage = stage;
        _fact = fact;
        _resources = new(stage);
        if (fact?.SourceBefore == null || fact.TargetBefore == null) return;
        _source = stage.PreparePresentationToken(fact.SourceBefore);
        _target = stage.PreparePresentationToken(fact.TargetBefore);
        if (_source == null || _target == null) return;
        _participants = new BattlePresentationParticipantPlayer(stage, fact.Participants);
        _participants.Apply(BattlePresentationCheckpointKind.Prelude);
        stage.SetPresentationAttackFacing(_source, fact.SourceBefore, fact.AttackFacing);
        _body = _source.TokenBody();
        _targetBody = _target.TokenBody();
        _bodyPosition = _body?.Position ?? Vector2.Zero;
        _targetColor = _targetBody?.SelfModulate ?? Colors.White;
        Vector2 delta = stage.PresentationPosition(fact.TargetBefore) - stage.PresentationPosition(fact.SourceBefore);
        _direction = delta.LengthSquared() > 0.01f ? delta.Normalized() : Vector2.Right;
        Stage = BattleActionPresentationStage.Anticipation;
        IsPlaying = true;
    }

    public void Advance(double delta)
    {
        if (!IsPlaying) return;
        _elapsed += Math.Clamp(delta, 0, 0.04);
        Stage = _elapsed < 0.08 ? BattleActionPresentationStage.Anticipation
            : _elapsed < 0.19 ? BattleActionPresentationStage.Strike
            : _elapsed < 0.27 ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Recovery;
        if (_elapsed >= 0.08 && _blade == null)
        {
            _blade = Add(new BattleShadowStrikeEffect { Name = "MeleeStrikeBlade", ZIndex = _target.ZIndex + 1 });
            _blade.Configure(BattleShadowStrikeEffectKind.Strike, _stage.PresentationTileWidth,
                _direction, false, _fact.CriticalHit, _fact.Hit, _fact.Damage, _fact.ShieldAbsorbed);
            PlaySound("shadow_strike");
        }
        if (_blade != null)
        {
            _blade.Position = _target.Position + _stage.PresentationBodyCenter(_target) - _direction * 5;
            _blade.Seek((float)Math.Clamp((_elapsed - 0.08) / 0.19, 0, 1));
        }
        if (_body != null && !_restored)
            _body.Position = _bodyPosition + _direction * _stage.PresentationTileWidth * 0.12f
                * MathF.Sin((float)Math.Clamp((_elapsed - 0.04) / 0.25, 0, 1) * MathF.PI);
        if (_elapsed >= 0.19 && !ImpactApplied) Impact();
        _stitch?.Seek((float)Math.Clamp((_elapsed - 0.19) / 0.25, 0, 1));
        if (_caption != null)
        {
            float t = (float)Math.Clamp((_elapsed - 0.19) / 0.25, 0, 1);
            _caption.Seek(t);
        }
        if (_elapsed >= 0.33) RestoreSource();
        if (_elapsed < 0.44) return;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        Dispose();
    }

    private void Impact()
    {
        ImpactApplied = true;
        BattleActionUnitSnapshot target = _fact.TargetAtImpact ?? _fact.TargetAfter;
        _stage.SetPresentationHealth(_target, target);
        _stage.SetPresentationFacingLock(_target, target.IsAlive && target.FacingLocked, target.Facing);
        _participants?.Apply(BattlePresentationCheckpointKind.Contact,
            fadingTarget: _fact.TargetBefore.UnitId,
            attackSource: _fact.SourceBefore.UnitId, attackFacing: _fact.AttackFacing);
        bool applied = _fact.Style == BattleMeleeStrikePresentationStyle.ShadowStitch
            && _fact.FacingLockApplied && target.IsAlive && target.FacingLocked;
        if (applied)
        {
            _stitch = new BattleShadowStitchEffect { Name = "ShadowStitchThreads", Position = _stage.PresentationGroundBias };
            _target.AddChild(_stitch);
            _resources.Track(_stitch);
            _stitch.Configure(target.Facing, _stage.PresentationTileWidth);
        }
        if (_targetBody != null && _fact.Hit && _fact.Damage > 0)
            _targetBody.SelfModulate = new Color(1.45f, 1.28f, 1.4f);
        if (_fact.Hit && (_fact.Damage > 0 || _fact.ShieldAbsorbed > 0))
            PlaySound(_fact.Damage == 0 ? "shadow_shield" : "shadow_impact");
        string text = !_fact.Hit ? "未命中" : _fact.Damage > 0 ? $"−{_fact.Damage}" : _fact.ShieldAbsorbed > 0
            ? $"护盾 −{_fact.ShieldAbsorbed}" : "0";
        var details = new List<string>();
        if (_fact.Hit && _fact.CriticalHit) details.Add("暴击");
        if (applied) details.Add("锁向");
        if (_fact.Hit && _fact.Damage > 0 && _fact.ShieldAbsorbed > 0)
            details.Add($"护盾 −{_fact.ShieldAbsorbed}");
        _caption = Add(BattleDamageCaption.Create("MeleeStrikeResult", text,
            _stage.PresentationCaptionAnchor(_target), string.Join("  ", details), _fact.DamagePresentation));
    }

    private T Add<T>(T node) where T : Node => _resources.Add(node);

    private void RestoreSource()
    {
        if (_restored) return;
        _restored = true;
        if (_body != null && GodotObject.IsInstanceValid(_body)) _body.Position = _bodyPosition;
        _stage.SetPresentationPose(_source, _fact.SourceAfter);
        _stage.SetPresentationHealth(_source, _fact.SourceAfter);
    }

    private void PlaySound(string name)
    {
        if (DisplayServer.GetName() == "headless") return;
        var sound = Add(new AudioStreamPlayer { Name = "MeleeStrikeAudio", VolumeDb = -14,
            Stream = EngineAssetAccess.ResolveCodeAssetBorrowed<AudioStream>(
                $"res://assets/main/battle/effects/shadow_strike/{name}.wav") });
        sound.Play();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        RestoreSource();
        if (_targetBody != null && GodotObject.IsInstanceValid(_targetBody)) _targetBody.SelfModulate = _targetColor;
        _stage.SetPresentationPose(_target, _fact.TargetAfter);
        _stage.SetPresentationHealth(_target, _fact.TargetAfter);
        if (_target != null && GodotObject.IsInstanceValid(_target)) _target.Visible = _fact.TargetAfter.IsAlive;
        _resources.Dispose();
        _participants?.Apply(BattlePresentationCheckpointKind.Terminal);
    }
}
