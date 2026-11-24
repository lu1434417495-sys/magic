using System;
using System.Collections.Generic;
using Godot;
using static BattleHeavyBlowVisualProfile;

/// <summary>Replays committed windup lifecycle facts without owning the waiting clock.</summary>
internal sealed class BattleHeavyBlowPresentationPlayer : IBattleActionPresentationPlayer
{
    private readonly IBattlePresentationStage _stage;
    private readonly BattleWindupPresentation _fact;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationResources _resources;
    private readonly Node2D _source, _target;
    private readonly Sprite2D _body, _targetBody;
    private readonly Vector2 _bodyPosition, _bodyScale, _targetPosition;
    private readonly Color _bodyColor, _targetColor, _targetTokenColor;
    private readonly float _bodyRotation, _holdLean, _holdSqueeze;
    private readonly Vector2 _direction, _contact;
    private readonly double _endAt;
    private readonly bool _attacks;
    private BattleHeavyBlowEffect _preparation, _strike, _impact;
    private Label _caption;
    private double _elapsed;
    private bool _struck, _cleaned, _disposed;

    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    public double DurationSeconds => _endAt;

    internal BattleHeavyBlowPresentationPlayer(IBattlePresentationStage stage, BattleWindupPresentation fact)
    {
        _stage = stage; _fact = fact;
        _resources = new(stage);
        if (fact?.Style != BattleWindupPresentationStyle.HeavyWeapon || fact.SourceBefore == null) return;
        _attacks = fact.Kind == BattleWindupPresentationKind.Released && fact.AttackCompleted;
        // Start from the held pose actually on screen so neither release nor interruption snaps upright first.
        BattleWindupHoldPose hold = stage.GetWindupHoldPose(fact.SourceBefore.UnitId) ?? HoldPose(0);
        _holdLean = hold.Lean * LeanBackSign(_attacks ? fact.AttackFacing : fact.SourceBefore.Facing);
        _holdSqueeze = hold.Squeeze;
        if (_attacks) stage.CompleteWindupVisual(fact.SourceBefore.UnitId, fact.CastSequence);
        else stage.ClearWindupVisual(fact.SourceBefore.UnitId);
        _source = stage.PreparePresentationToken(fact.SourceBefore);
        if (_source == null) return;
        _endAt = _attacks ? BattleHeavyBlowVisualProfile.ReleaseSeconds : BattleHeavyBlowVisualProfile.PrepareSeconds;
        if (_attacks)
        {
            stage.SetPresentationAttackFacing(_source, fact.SourceBefore, fact.AttackFacing);
            _target = stage.PreparePresentationToken(fact.TargetBefore);
        }
        _participants = new BattlePresentationParticipantPlayer(stage, fact.Participants);
        _participants.Apply(BattlePresentationCheckpointKind.Prelude,
            preservePose: fact.SourceBefore.UnitId);
        if (_attacks) stage.SetPresentationAttackFacing(_source, fact.SourceBefore, fact.AttackFacing);
        _body = _source.TokenBody();
        _bodyPosition = _body?.Position ?? Vector2.Zero;
        _bodyScale = _body?.Scale ?? Vector2.One;
        _bodyColor = _body?.SelfModulate ?? Colors.White;
        _bodyRotation = _body?.Rotation ?? 0;
        _targetBody = _target?.TokenBody();
        _targetPosition = _targetBody?.Position ?? Vector2.Zero;
        _targetColor = _targetBody?.SelfModulate ?? Colors.White;
        _targetTokenColor = _target?.Modulate ?? Colors.White;
        Vector2 from = _source.Position + stage.PresentationBodyCenter(_source);
        Vector2 to = _target != null ? _target.Position + stage.PresentationBodyCenter(_target)
            : fact.TargetBefore != null ? stage.PresentationPosition(fact.TargetBefore) + stage.PresentationGroundBias
            : from + Vector2.Right * stage.PresentationTileWidth;
        _direction = to.DistanceSquaredTo(from) > 0.01f ? (to - from).Normalized() : Vector2.Right;
        _contact = to - _direction * stage.PresentationTileWidth * 0.06f;
        _preparation = AddEffect(fact.Kind == BattleWindupPresentationKind.Started
            ? BattleHeavyBlowEffectKind.Prepare : BattleHeavyBlowEffectKind.Interrupt,
            _source.Position + stage.PresentationGroundBias, _source.ZIndex + 1);
        if (fact.Kind == BattleWindupPresentationKind.Started) PlaySound("prepare", -13);
        else if (!_attacks)
        {
            PlaySound("interrupt", -15);
            if (fact.StopReason != BattleWindupStopReason.SourceDead)
                AddCaption(fact.Kind == BattleWindupPresentationKind.Released ? "蓄力落空" : "蓄力中断",
                    from, _source.ZIndex + 2);
        }
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        UpdateVisuals();
    }

    public void Advance(double delta)
    {
        if (!IsPlaying) return;
        // Keep at least one visible frame for contact even after a rendering stall.
        _elapsed += Math.Clamp(delta, 0, 0.04);
        if (_attacks && !_struck && _elapsed >= BattleHeavyBlowVisualProfile.StrikeSeconds)
        {
            _struck = true;
            _stage.ClearWindupVisual(_fact.SourceBefore.UnitId);
            _strike = AddEffect(BattleHeavyBlowEffectKind.Strike, _contact,
                (_target?.ZIndex ?? _source.ZIndex) + 1);
            PlaySound("swing", -11);
        }
        if (_attacks && !ImpactApplied && _elapsed >= BattleHeavyBlowVisualProfile.ImpactSeconds)
            ApplyImpact();
        UpdateVisuals();
        if (_elapsed < _endAt) return;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        Cleanup();
    }

    private void ApplyImpact()
    {
        ImpactApplied = true;
        var contactState = _fact.TargetAtImpact ?? _fact.TargetBefore;
        _participants?.Apply(BattlePresentationCheckpointKind.Contact,
            fadingTarget: _fact.TargetBefore?.UnitId ?? default,
            attackSource: _fact.SourceBefore.UnitId, attackFacing: _fact.AttackFacing);
        if (_target != null && contactState != null)
        {
            // The target stays at its pre-contact state until this exact animation beat.
            _stage.SetPresentationHealth(_target, contactState);
        }
        if (_fact.Hit && (_fact.Damage > 0 || _fact.ShieldAbsorbed > 0))
        {
            _impact = AddEffect(BattleHeavyBlowEffectKind.Impact, _contact,
                (_target?.ZIndex ?? _source.ZIndex) + 1);
            PlaySound(_fact.Damage == 0 && _fact.ShieldAbsorbed > 0 ? "shield" : "impact", -9);
            if (_fact.CriticalHit) PlaySound("critical", -15);
        }
        string text = !_fact.Hit ? "未命中" : _fact.Damage > 0 ? $"−{_fact.Damage}"
            : _fact.ShieldAbsorbed > 0 ? $"护盾 −{_fact.ShieldAbsorbed}" : _fact.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (_fact.Hit && _fact.CriticalHit) details.Add("重击");
        if (_fact.Damage > 0 && _fact.ShieldAbsorbed > 0) details.Add($"护盾 −{_fact.ShieldAbsorbed}");
        _caption = AddTemporary(BattleDamageCaption.Create("HeavyBlowCaption", text,
            _stage.PresentationCaptionAnchor(_target ?? _source), string.Join("  ", details), _fact.DamagePresentation));
    }

    private void UpdateVisuals()
    {
        float size = _stage.PresentationTileWidth;
        float p = (float)Math.Clamp(_elapsed / _endAt, 0, 1);
        _preparation?.Seek(Mathf.Min(1, (float)(_elapsed / PrepareSeconds)));
        float offset, squeeze, lean;
        if (!_attacks)
        {
            // Prepare settles exactly into the persistent held pose; interruption lets it go.
            float tension = _fact.Kind == BattleWindupPresentationKind.Started ? Smooth(p) : 1 - Smooth(p);
            offset = 0;
            squeeze = Mathf.Lerp(1, _holdSqueeze, tension);
            lean = _holdLean * tension;
            Stage = _fact.Kind == BattleWindupPresentationKind.Started
                ? BattleActionPresentationStage.Anticipation : BattleActionPresentationStage.Recovery;
        }
        else if (_elapsed < StrikeSeconds)
        {
            float pull = (float)(_elapsed / StrikeSeconds);
            offset = Mathf.Lerp(0, -0.038f, pull);
            squeeze = Mathf.Lerp(_holdSqueeze, _holdSqueeze - 0.006f, pull);
            lean = _holdLean * Mathf.Lerp(1, 1.25f, pull);
            Stage = BattleActionPresentationStage.Anticipation;
        }
        else if (_elapsed < ImpactSeconds)
        {
            float swing = (float)((_elapsed - StrikeSeconds) / (ImpactSeconds - StrikeSeconds));
            offset = Mathf.Lerp(-0.038f, 0.10f, swing * swing);
            squeeze = Mathf.Lerp(_holdSqueeze - 0.006f, 1.012f, swing);
            lean = _holdLean * 1.25f * (1 - swing);
            Stage = BattleActionPresentationStage.Strike;
        }
        else if (_elapsed < ContactEndSeconds && _fact.Hit && (_fact.Damage > 0 || _fact.ShieldAbsorbed > 0))
        {
            offset = 0.10f; squeeze = 1.012f; lean = 0;
            Stage = BattleActionPresentationStage.Impact;
        }
        else
        {
            double recoveryStart = _fact.Hit && (_fact.Damage > 0 || _fact.ShieldAbsorbed > 0)
                ? ContactEndSeconds : ImpactSeconds;
            float recovery = Smooth((float)Math.Clamp((_elapsed - recoveryStart) / (_endAt - recoveryStart), 0, 1));
            offset = 0.10f * (1 - recovery); squeeze = Mathf.Lerp(1.012f, 1, recovery); lean = 0;
            Stage = BattleActionPresentationStage.Recovery;
        }
        if (_body != null && GodotObject.IsInstanceValid(_body))
        {
            PoseBody(_body, _stage.PresentationGroundBias, _bodyPosition, _bodyScale, _bodyRotation,
                SqueezeScale(squeeze), lean - _direction.X * offset * 0.17f, _direction * size * offset);
        }
        if (_strike != null)
        {
            double slashTime = _elapsed;
            if (_fact.Hit && (_fact.Damage > 0 || _fact.ShieldAbsorbed > 0) && slashTime > ImpactSeconds)
                slashTime -= Math.Min(ContactHoldSeconds, slashTime - ImpactSeconds);
            _strike.Seek((float)((slashTime - StrikeSeconds) / 0.25));
        }
        if (_impact != null) _impact.Seek((float)((_elapsed - ImpactSeconds) / 0.24));
        if (ImpactApplied)
        {
            float age = (float)Math.Clamp((_elapsed - ImpactSeconds) / 0.35, 0, 1);
            if (_targetBody != null && GodotObject.IsInstanceValid(_targetBody))
            {
                float kick = _fact.Hit && _fact.Damage > 0 ? (1 - Smooth(age)) : 0;
                _targetBody.Position = _targetPosition + _direction * size * 0.026f * kick;
                _targetBody.SelfModulate = _targetColor.Lerp(new Color(1.4f, 1.28f, 1.08f),
                    _fact.Damage > 0 ? Mathf.Max(0, 1 - age * 4) * 0.55f : 0);
            }
            if (_fact.TargetDied && _target != null && GodotObject.IsInstanceValid(_target))
            {
                _target.Modulate = _targetTokenColor with { A = _targetTokenColor.A * (1 - age) };
                if (age >= 1) _target.Visible = false;
            }
        }
        if (_caption != null)
        {
            float age = _attacks ? (float)Math.Clamp((_elapsed - ImpactSeconds) / (_endAt - ImpactSeconds), 0, 1) : p;
            if (_caption is BattleDamageCaption damage) damage.Seek(age);
            else
            {
                Vector2 origin = _source.Position + _stage.PresentationBodyCenter(_source);
                _caption.Position = origin + new Vector2(-140, -50 - age * 20);
                _caption.Modulate = new Color(1, 1, 1, 1 - Mathf.Max(0, (age - 0.72f) / 0.28f));
            }
        }
    }

    private BattleHeavyBlowEffect AddEffect(BattleHeavyBlowEffectKind kind, Vector2 position, int depth)
    {
        var effect = AddTemporary(new BattleHeavyBlowEffect
        {
            Name = $"HeavyBlow{kind}", Position = position, ZIndex = depth,
        });
        effect.Configure(kind, _stage.PresentationTileWidth, _direction, _fact.Tier,
            _fact.Hit && _fact.Damage > 0, _fact.Hit && _fact.ShieldAbsorbed > 0, _fact.CriticalHit);
        return effect;
    }

    private void AddCaption(string text, Vector2 position, int depth)
    {
        _caption = AddTemporary(new Label
        {
            Name = "HeavyBlowCaption", Text = text, Position = position + new Vector2(-140, -50),
            Size = new(280, 40), HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = depth,
        });
        _caption.AddThemeFontSizeOverride("font_size", _fact.CriticalHit ? 24 : 20);
        _caption.AddThemeColorOverride("font_color", _fact.Damage > 0
            ? BattleHeavyBlowVisualProfile.Core : BattleHeavyBlowVisualProfile.Steel);
        _caption.AddThemeColorOverride("font_outline_color", new Color(0.09f, 0.06f, 0.035f));
        _caption.AddThemeConstantOverride("outline_size", 5);
    }

    private void PlaySound(string name, float volume)
    {
        if (DisplayServer.GetName() == "headless") return;
        var audio = AddTemporary(new AudioStreamPlayer
        {
            Name = $"HeavyBlowAudio_{name}", VolumeDb = volume,
            Stream = EngineAssetAccess.ResolveCodeAssetBorrowed<AudioStream>(
                $"res://assets/main/battle/effects/heavy_blow/{name}.wav"),
        });
        audio.Play();
    }

    private T AddTemporary<T>(T node) where T : Node => _resources.Add(node);

    private void Cleanup()
    {
        if (_cleaned) return;
        _cleaned = true;
        if (_attacks) _stage.ClearWindupVisual(_fact.SourceBefore.UnitId);
        if (_body != null && GodotObject.IsInstanceValid(_body))
        {
            _body.Position = _bodyPosition; _body.Scale = _bodyScale;
            _body.Rotation = _bodyRotation; _body.SelfModulate = _bodyColor;
        }
        if (_targetBody != null && GodotObject.IsInstanceValid(_targetBody))
        { _targetBody.Position = _targetPosition; _targetBody.SelfModulate = _targetColor; }
        if (_target != null && GodotObject.IsInstanceValid(_target)) _target.Modulate = _targetTokenColor;
        Restore(_source, _fact?.SourceAfter);
        Restore(_target, _fact?.TargetAfter);
        _resources.Dispose();
        _participants?.Apply(BattlePresentationCheckpointKind.Terminal);
    }

    private void Restore(Node2D token, BattleActionUnitSnapshot snapshot)
    {
        if (token == null || !GodotObject.IsInstanceValid(token) || snapshot == null) return;
        _stage.SetPresentationPose(token, snapshot);
        _stage.SetPresentationHealth(token, snapshot);
        token.Visible = snapshot.IsAlive;
    }

    private static float Smooth(float t) => t * t * (3 - 2 * t);
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None; Cleanup();
    }
}
