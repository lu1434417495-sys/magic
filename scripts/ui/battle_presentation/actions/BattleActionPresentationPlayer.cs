using System;
using System.Collections.Generic;
using Godot;

internal enum BattleActionPresentationStage
{
    None, Anticipation, Departure, Arrival, Strike, Impact, Recovery,
}

/// <summary>Plays committed facts only. Never issues a command or advances battle time.</summary>
internal sealed class BattleActionPresentationPlayer : IBattleActionPresentationPlayer
{
    private readonly IBattlePresentationStage _stage;
    private readonly BattleBlinkStrikePresentation _fact;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly List<Node> _temporaryNodes = new();
    private readonly Dictionary<BattleShadowStrikeEffectKind, BattleShadowStrikeEffect> _effects = new();
    private readonly Node2D _source;
    private readonly Node2D _target;
    private readonly Sprite2D _body;
    private readonly Sprite2D _targetBody;
    private readonly Material _originalMaterial;
    private readonly Color _bodyColor;
    private readonly Color _targetColor;
    private readonly CanvasItem _sourceDecoration;
    private readonly CanvasItem _sourceHealth;
    private readonly CanvasItem _sourceGlyph;
    private readonly Color _decorationColor;
    private readonly Color _healthColor;
    private readonly Color _glyphColor;
    private NativeLeaseScope _lease;
    private ShaderMaterial _dissolve;
    private Sprite2D _ghost;
    private BattleDamageCaption _damageLabel;
    private Vector2 _bodyPosition;
    private Vector2 _bodyScale;
    private Vector2 _targetBodyPosition;
    private Vector2 _contactOffset;
    private readonly Vector2 _origin;
    private readonly Vector2 _landing;
    private readonly Vector2 _targetPosition;
    private readonly Vector2 _direction;
    private readonly BattleActionUnitSnapshot _landedSource;
    private readonly bool _travels;
    private readonly double _arrivalAt;
    private readonly double _strikeAt;
    private readonly double _impactAt;
    private readonly double _endAt;
    private double _elapsed;
    private readonly BattleBarrierPassagePlayback _barrierPassages;
    private bool _departed;
    private bool _arrived;
    private bool _struck;
    private bool _disposed;
    private bool _visualsCleaned;
    private bool _preludeApplied;

    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    public double DurationSeconds => _source != null && _target != null ? _endAt + _barrierPassages.DurationSeconds : 0;

    internal BattleActionPresentationPlayer(IBattlePresentationStage stage, BattleBlinkStrikePresentation fact)
    {
        _stage = stage;
        _fact = fact;
        _barrierPassages = new(stage, fact);
        if (fact?.Style != BattleBlinkStrikePresentationStyle.ShadowBlink
            || fact.SourceBefore == null || fact.TargetBefore == null) return;
        _source = stage.PreparePresentationToken(fact.SourceBefore);
        _target = stage.PreparePresentationToken(fact.TargetBefore);
        if (_source == null || _target == null) return;
        _participants = new BattlePresentationParticipantPlayer(stage, fact.Participants);
        _body = _source.TokenBody();
        _targetBody = _target.TokenBody();
        _bodyColor = _body?.SelfModulate ?? Colors.White;
        _targetColor = _targetBody?.SelfModulate ?? Colors.White;
        _originalMaterial = _body?.Material;
        _sourceDecoration = _source.TokenDecoration();
        _sourceHealth = _source.TokenHealthBar();
        _sourceGlyph = _source.TokenGlyph();
        _decorationColor = _sourceDecoration?.Modulate ?? Colors.White;
        _healthColor = _sourceHealth?.Modulate ?? Colors.White;
        _glyphColor = _sourceGlyph?.Modulate ?? Colors.White;
        _bodyPosition = _body?.Position ?? Vector2.Zero;
        _bodyScale = _body?.Scale ?? Vector2.One;
        _targetBodyPosition = _targetBody?.Position ?? Vector2.Zero;
        _contactOffset = stage.PresentationBodyCenter(_target);
        _origin = stage.PresentationPosition(fact.SourceBefore);
        _landedSource = fact.SourceBefore with
        {
            Anchor = fact.LandingCompleted ? fact.Destination : fact.Origin,
            Facing = fact.SourceBefore.FacingLocked ? fact.SourceBefore.Facing : fact.AttackFacing,
            Height = fact.LandingCompleted ? fact.DestinationHeight : fact.SourceBefore.Height,
            FootprintHeights = fact.LandingCompleted ? fact.DestinationFootprintHeights : fact.SourceBefore.FootprintHeights,
        };
        _landing = stage.PresentationPosition(_landedSource);
        _targetPosition = stage.PresentationPosition(fact.TargetAtImpact ?? fact.TargetBefore);
        Vector2 direction = _targetPosition - _landing;
        _direction = direction.LengthSquared() > 0.01f ? direction.Normalized() : Vector2.Right;
        _travels = fact.LandingCompleted && fact.Origin != fact.Destination;
        _arrivalAt = _travels ? 0.16 : 0.04;
        _strikeAt = _travels ? 0.23 : 0.08;
        _impactAt = _travels ? 0.37 : 0.20;
        _endAt = !fact.LandingCompleted ? 0.14 : !fact.AttackCompleted
            ? _strikeAt + 0.13 : _impactAt + (_travels ? 0.27 : 0.20);
        if (_body != null)
        {
            _lease = new NativeLeaseScope(nameof(BattleActionPresentationPlayer), LifetimeDomain.SceneTree);
            _dissolve = _lease.Own(new ShaderMaterial
            {
                Shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                    "res://assets/shaders/battle_shadow_dissolve.gdshader"),
            }, "shadow strike dissolve");
            _dissolve.SetShaderParameter("edge_color", new Color(0.37f, 0.25f, 0.47f));
            _dissolve.SetShaderParameter("seed", 0.37f);
            _body.Material = _dissolve;
            if (_travels)
            {
                _ghost = AddTemporary(new Sprite2D
                {
                    Name = "ShadowStrikeGhost", Texture = _body.Texture,
                    Centered = _body.Centered, Offset = _body.Offset,
                    RegionEnabled = _body.RegionEnabled, RegionRect = _body.RegionRect,
                    Position = _origin + _body.Position, Scale = _body.Scale,
                    FlipH = _body.FlipH, FlipV = _body.FlipV,
                    TextureFilter = _body.TextureFilter, ZIndex = _source.ZIndex,
                    SelfModulate = new Color(0.12f, 0.08f, 0.17f, 0),
                });
            }
        }
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        UpdatePose();
    }

    public void Advance(double delta)
    {
        if (!IsPlaying) return;
        // Preserve the impact beat even after a stalled frame.
        if (_elapsed + delta >= .04 && _barrierPassages.Advance(delta)) return;
        _elapsed += Math.Clamp(delta, 0, 0.04);
        UpdatePose();
        if (_elapsed < _endAt) return;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        CleanupVisuals();
        _stage.SetPresentationPose(_source, _fact.SourceAfter);
        _participants?.Apply(BattlePresentationCheckpointKind.Terminal);
    }

    private void UpdatePose()
    {
        if (!_preludeApplied && _elapsed >= 0.04)
        {
            _preludeApplied = true;
            _participants?.Apply(BattlePresentationCheckpointKind.Prelude);
        }
        if (!_fact.LandingCompleted)
        {
            Stage = BattleActionPresentationStage.Anticipation;
            return;
        }
        if (_travels && _elapsed >= 0.08 && !_departed)
        {
            _departed = true;
            AddEffect(BattleShadowStrikeEffectKind.Departure,
                _origin + _stage.PresentationGroundBias, _source.ZIndex);
            PlaySound("shadow_departure");
        }
        if (_elapsed >= _arrivalAt && !_arrived)
        {
            _arrived = true;
            _stage.SetPresentationPose(_source, _landedSource);
            _stage.SetPresentationAttackFacing(_source, _landedSource, _fact.AttackFacing);
            _bodyPosition = _body?.Position ?? Vector2.Zero;
            _bodyScale = _body?.Scale ?? Vector2.One;
            // Resolve the target's actual attack-time location, including landing reactions.
            _stage.SetPresentationPose(_target, _fact.TargetAtImpact ?? _fact.TargetBefore);
            _participants?.Apply(BattlePresentationCheckpointKind.Landing,
                attackSource: _fact.SourceBefore.UnitId, attackFacing: _fact.AttackFacing);
            _targetBodyPosition = _targetBody?.Position ?? Vector2.Zero;
            _contactOffset = _stage.PresentationBodyCenter(_target);
            if (_travels)
            {
                AddEffect(BattleShadowStrikeEffectKind.Arrival,
                    _landing + _stage.PresentationGroundBias, _source.ZIndex);
                PlaySound("shadow_arrival");
            }
        }
        if (_fact.AttackCompleted && _elapsed >= _strikeAt && !_struck)
        {
            _struck = true;
            AddEffect(BattleShadowStrikeEffectKind.Strike, ContactPoint(), _target.ZIndex + 1);
            PlaySound("shadow_strike");
        }
        if (_fact.AttackCompleted && _elapsed >= _impactAt && !ImpactApplied)
            ApplyImpact();

        Stage = _elapsed < (_travels ? 0.08 : _arrivalAt)
            ? BattleActionPresentationStage.Anticipation
            : _elapsed < _arrivalAt ? BattleActionPresentationStage.Departure
            : _elapsed < _strikeAt ? (_travels ? BattleActionPresentationStage.Arrival
                : BattleActionPresentationStage.Anticipation)
            : _fact.AttackCompleted && _elapsed < _impactAt ? BattleActionPresentationStage.Strike
            : ImpactApplied && _elapsed < _impactAt + 0.08 ? BattleActionPresentationStage.Impact
            : BattleActionPresentationStage.Recovery;

        float hidden = _travels && _elapsed >= 0.08 && _elapsed < _arrivalAt
            ? Progress(0.08, _arrivalAt) : _elapsed >= _arrivalAt && _elapsed < _strikeAt
                ? (_travels ? 1 - Progress(_arrivalAt, _strikeAt) : 0) : 0;
        _dissolve?.SetShaderParameter("dissolve_amount", hidden);
        SetAlpha(_sourceDecoration, _decorationColor, 1 - hidden);
        SetAlpha(_sourceHealth, _healthColor, 1 - hidden);
        SetAlpha(_sourceGlyph, _glyphColor, 1 - hidden);
        if (_body != null)
        {
            float anticipation = _elapsed < 0.08 ? MathF.Sin(Progress(0, 0.08) * MathF.PI) : 0;
            float lunge = _struck ? MathF.Sin(Progress(_strikeAt, _impactAt + 0.13) * MathF.PI) : 0;
            _body.Position = _bodyPosition + _direction * _stage.PresentationTileWidth
                * (lunge * 0.12f - anticipation * 0.015f);
            _body.Scale = _bodyScale * new Vector2(1 + anticipation * 0.025f, 1 - anticipation * 0.025f);
        }
        if (_ghost != null)
            _ghost.SelfModulate = new Color(0.12f, 0.08f, 0.17f,
                _departed ? 0.40f * (1 - Progress(0.08, _arrivalAt + 0.13)) : 0);
        SeekEffect(BattleShadowStrikeEffectKind.Departure, 0.08, _arrivalAt + 0.19);
        SeekEffect(BattleShadowStrikeEffectKind.Arrival, _arrivalAt, _strikeAt + 0.17);
        SeekEffect(BattleShadowStrikeEffectKind.Strike, _strikeAt, _impactAt + 0.055);
        SeekEffect(BattleShadowStrikeEffectKind.Impact, _impactAt, _endAt);
        if (ImpactApplied)
        {
            float recovery = Progress(_impactAt, _endAt);
            if (_targetBody != null)
            {
                float kick = MathF.Sin(Math.Min(1, recovery * 3) * MathF.PI);
                _targetBody.Position = _targetBodyPosition + _direction * (_fact.Hit && _fact.Damage > 0 ? kick * 3 : 0);
                _targetBody.SelfModulate = _fact.Hit && _fact.Damage > 0
                    ? _targetColor.Lerp(new Color(1.8f, 1.5f, 1.6f), kick * 0.65f) : _targetColor;
                if (_fact.TargetAtImpact?.IsAlive == false)
                    _targetBody.SelfModulate = _targetBody.SelfModulate with { A = 1 - recovery };
            }
            _damageLabel?.Seek(recovery);
        }
    }

    private void ApplyImpact()
    {
        ImpactApplied = true;
        _stage.SetPresentationHealth(_target, _fact.TargetAtImpact);
        _participants?.Apply(BattlePresentationCheckpointKind.Contact,
            fadingTarget: _fact.TargetBefore.UnitId,
            attackSource: _fact.SourceBefore.UnitId, attackFacing: _fact.AttackFacing);
        if (_fact.Hit && (_fact.Damage > 0 || _fact.ShieldAbsorbed > 0))
        {
            AddEffect(BattleShadowStrikeEffectKind.Impact, ContactPoint(), _target.ZIndex + 1);
            PlaySound(_fact.Damage == 0 && _fact.ShieldAbsorbed > 0 ? "shadow_shield"
                : _fact.RearBonusApplied ? "shadow_rear" : "shadow_impact");
        }
        string caption = !_fact.Hit ? "落空" : _fact.Damage == 0 && _fact.ShieldAbsorbed > 0
            ? $"护盾 −{_fact.ShieldAbsorbed}" : _fact.Damage == 0 ? "抵消" : $"−{_fact.Damage}";
        var details = new List<string>();
        if (_fact.Hit && _fact.CriticalHit) details.Add("暴击");
        if (_fact.Hit && _fact.RearBonusApplied) details.Add("背击");
        if (_fact.Hit && _fact.Damage > 0 && _fact.ShieldAbsorbed > 0)
            details.Add($"护盾 −{_fact.ShieldAbsorbed}");
        _damageLabel = AddTemporary(BattleDamageCaption.Create("ShadowStrikeDamage", caption,
            _stage.PresentationCaptionAnchor(_target), string.Join("  ", details), _fact.DamagePresentation));
    }

    private Vector2 ContactPoint() => _targetPosition + _contactOffset
        - _direction * _stage.PresentationTileWidth * 0.06f;

    private float Progress(double start, double end) => (float)Math.Clamp((_elapsed - start) / (end - start), 0, 1);

    private static void SetAlpha(CanvasItem item, Color baseline, float alpha)
    {
        if (item != null && GodotObject.IsInstanceValid(item))
            item.Modulate = new Color(baseline.R, baseline.G, baseline.B, baseline.A * alpha);
    }

    private T AddTemporary<T>(T node) where T : Node
    {
        _stage.AddPresentationNode(node);
        _temporaryNodes.Add(node);
        return node;
    }

    private void AddEffect(BattleShadowStrikeEffectKind kind, Vector2 position, int depth)
    {
        var effect = AddTemporary(new BattleShadowStrikeEffect
        {
            Name = "ShadowStrike" + kind, Position = position, ZIndex = depth,
        });
        effect.Configure(kind, _stage.PresentationTileWidth, _direction,
            _fact.RearBonusApplied, _fact.CriticalHit, _fact.Hit, _fact.Damage, _fact.ShieldAbsorbed);
        _effects[kind] = effect;
    }

    private void SeekEffect(BattleShadowStrikeEffectKind kind, double start, double end)
    {
        if (_effects.TryGetValue(kind, out var effect)) effect.Seek(Progress(start, end));
    }

    private void PlaySound(string name)
    {
        if (DisplayServer.GetName() == "headless") return;
        var player = AddTemporary(new AudioStreamPlayer
        {
            Name = "ShadowStrikeAudio", VolumeDb = -12,
            Stream = EngineAssetAccess.ResolveCodeAssetBorrowed<AudioStream>(
                $"res://assets/main/battle/effects/shadow_strike/{name}.wav"),
        });
        player.Play();
    }

    private void CleanupVisuals()
    {
        if (_visualsCleaned) return;
        _visualsCleaned = true;
        if (_body != null && GodotObject.IsInstanceValid(_body))
        {
            _body.Material = _originalMaterial;
            _body.Position = _bodyPosition;
            _body.Scale = _bodyScale;
            _body.SelfModulate = _bodyColor;
        }
        if (_targetBody != null && GodotObject.IsInstanceValid(_targetBody))
        {
            _targetBody.Position = _targetBodyPosition;
            _targetBody.SelfModulate = _targetColor;
        }
        SetAlpha(_sourceDecoration, _decorationColor, 1);
        SetAlpha(_sourceHealth, _healthColor, 1);
        SetAlpha(_sourceGlyph, _glyphColor, 1);
        if (_target != null && GodotObject.IsInstanceValid(_target) && ImpactApplied
            && _fact.TargetAtImpact?.IsAlive == false)
            _target.Visible = false;
        for (int index = _temporaryNodes.Count - 1; index >= 0; index--)
        {
            Node node = _temporaryNodes[index];
            if (!GodotObject.IsInstanceValid(node)) continue;
            if (node is AudioStreamPlayer audio) { audio.Stop(); audio.Stream = null; }
            node.GetParent()?.RemoveChild(node);
            node.Free();
        }
        _temporaryNodes.Clear();
        _effects.Clear();
        _ghost = null;
        _damageLabel = null;
        _dissolve = null;
        _lease?.Dispose();
        _lease = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        bool interrupted = IsPlaying;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        CleanupVisuals();
        if (interrupted)
        {
            _stage.SetPresentationPose(_source, _fact.SourceAfter);
            _stage.SetPresentationHealth(_source, _fact.SourceAfter);
            _stage.SetPresentationPose(_target, _fact.TargetAfter);
            _stage.SetPresentationHealth(_target, _fact.TargetAfter);
            if (_source != null && GodotObject.IsInstanceValid(_source)) _source.Visible = _fact.SourceAfter.IsAlive;
            if (_target != null && GodotObject.IsInstanceValid(_target)) _target.Visible = _fact.TargetAfter.IsAlive;
        }
        _participants?.Apply(BattlePresentationCheckpointKind.Terminal);
    }
}
