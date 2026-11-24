using System;
using System.Collections.Generic;
using Godot;

internal enum BattleFireballPresentationStage { None, Charge, Flight, Compression, Burst, Embers }

internal sealed class BattleFireballPresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class TokenVisual
    {
        internal Node2D Token;
        internal Sprite2D Body;
        internal BattleUnitTokenDecoration Decoration;
        internal Texture2D BodyTexture;
        internal Color Color;
        internal Color BodyColor;
        internal Vector2 BodyPosition;
        internal Vector2 BodyScale;
        internal Vector2 LeftFootContact;
        internal Vector2 RightFootContact;
        internal BattleActionUnitSnapshot Before;
        internal Vector2 Knock;
        internal bool Impact;
        internal bool Died;
        internal bool Damaged;
    }
    // Effect tracks run on the effect clock, which the hit stop freezes; captions use real time.
    private sealed record EffectTrack(BattleFireballEffect Effect, double Start, double Duration,
        Func<float, float> Opacity);
    private sealed record CaptionTrack(Label Label, Vector2 Position, double Start);

    private readonly BattleSpellVisualProfile _profile;
    private double ChargeDuration => _profile.ChargeSeconds;
    private const double CompressionDuration = 0.04;
    // The whole board holds the brightest frame for a beat; results are already applied.
    private double HitStopDuration => _profile.ImpactHoldSeconds;
    private const double FizzleDuration = 0.16;
    private const double UnitRecoveryDuration = 0.44;
    // Keep the result readable after the flames fade.
    private double RecoveryDuration => _profile.RecoverySeconds;
    private const float CoreWidth = 0.46f;

    private readonly IBattlePresentationStage _stage;
    private readonly BattleGroundImpactPresentation _fact;
    private readonly Dictionary<StringName, TokenVisual> _tokens = new();
    private readonly List<EffectTrack> _effects = new();
    private readonly List<CaptionTrack> _captions = new();
    private readonly Texture2D _atlas;
    private readonly TokenVisual _source;
    private readonly BattleUnitAttackFrames _castFrames;
    private readonly BattleFacing _attackFacing;
    private readonly bool _turned;
    private readonly Vector2 _to;
    private readonly Vector2 _direction;
    private readonly Vector2 _endCoord;
    private readonly Vector2 _shadowFrom;
    private readonly Vector2 _shadowTo;
    private readonly Transform2D _groundBasis;
    private readonly double _flightDuration;
    private readonly double _contactAt;
    private readonly double _hitStop;
    private readonly double _endAt;
    private readonly bool _centerAllowed;
    private readonly bool _released;
    private readonly int _areaRadius;
    private readonly int _sparkDepth;
    private BattlePresentationResources _resources;
    private readonly BattlePresentationShake _shakeFeedback;
    private CanvasItemMaterial _additive;
    private BattleFireballEffect _core;
    private BattleFireballEffect _trail;
    private BattleFireballEffect _trailGlow;
    private BattleFireballEffect _chargeGlow;
    private BattleFireballEffect _shadow;
    private BattleFireballEffect _groundLight;
    private BattleFireballEffect _landingLight;
    private BattleFireballSparks _sparks;
    private Vector2 _from;
    private Vector2 _fallbackFocus;
    private float _arc;
    private double _elapsed;
    private double _unitContactAt;
    private double _nextSparkAt;
    private uint _random;
    private bool _launched;
    private bool _compressed;
    private bool _posing;
    private bool _cleaned;
    private bool _disposed;
    private int _nextNodeId;

    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    internal bool ContactStateApplied { get; private set; }
    internal BattleFireballPresentationStage FireballStage { get; private set; }
    internal int AppliedUnitCount { get; private set; }
    internal Vector2 ProjectilePosition => _core?.Position ?? _to;
    internal double ContactTime => _contactAt;
    internal double DurationSeconds => _endAt;
    internal bool UsesCastPoses => _castFrames != null;
    internal BattleFacing CastFacing => _attackFacing;

    internal BattleFireballPresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile = null, BattlePresentationPlaybackOptions playback = null)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile ?? BattleAnimationProfiles.Production.Resolve(fact?.AnimationProfileId, BattleAnimationTemplateKind.ProjectileBurst);
        _profile.Validate();
        if (_profile.Template != BattleAnimationTemplateKind.ProjectileBurst) throw new ArgumentException("Animation template does not match the facts.", nameof(profile));
        _shakeFeedback = new(stage);
        if (fact?.Style != BattleGroundPresentationStyle.Fireball || fact.SourceBefore == null) return;
        _atlas = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(_profile.Assets.Atlas);
        RegisterToken(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot unit in fact.UnitsBefore) RegisterToken(unit);
        if (!_tokens.TryGetValue(fact.SourceBefore.UnitId, out _source)) return;
        _released = fact.Outcome == BattleGroundImpactOutcome.Released;
        _random = ((uint)fact.TargetCoord.X * 73856093u ^ (uint)fact.TargetCoord.Y * 19349663u
            ^ (uint)fact.SourceBefore.Anchor.X * 83492791u ^ (uint)fact.SourceBefore.Anchor.Y * 2654435761u) | 1u;
        foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            _centerAllowed |= cell.Coord == fact.TargetCoord;
        foreach (BattleGroundImpactCell cell in fact.RawCells)
            _areaRadius = Math.Max(_areaRadius, Math.Abs(cell.Coord.X - fact.TargetCoord.X)
                + Math.Abs(cell.Coord.Y - fact.TargetCoord.Y));
        _areaRadius = Math.Min(2, _areaRadius);
        _groundBasis = GroundBasis(fact.TargetCoord, fact.TargetHeight);

        // Face the landing point for the cast; the defence marker keeps the real facing.
        BattleActionUnitSnapshot caster = fact.SourceBefore;
        Vector2I toTarget = fact.TargetCoord * 2 - (caster.Anchor * 2 + caster.Footprint - Vector2I.One);
        _attackFacing = BattleFacingRules.FaceVector(toTarget, caster.Facing);
        if (_attackFacing != caster.Facing)
        {
            _stage.SetPresentationAttackFacing(_source.Token, caster, _attackFacing);
            _turned = true;
            CaptureBody(_source);
        }
        // Only authored spell foci drive the cast; a bow or blade pose would lie about it.
        BattleUnitAttackFrames frames = _stage.ResolvePresentationAttackFrames(caster, _attackFacing);
        if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true) _castFrames = frames;

        Vector2 destination = _stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        _endCoord = fact.TargetCoord;
        Vector2 sourceCenter = BodyCenter(caster);
        _direction = (destination - sourceCenter).Normalized();
        if (_direction.LengthSquared() < 0.001f) _direction = Vector2.Down;
        _fallbackFocus = sourceCenter + _direction * _stage.PresentationTileWidth * 0.10f;
        _from = _fallbackFocus;
        _to = destination - new Vector2(0, _stage.PresentationTileWidth * 0.025f);
        _shadowFrom = _source.Token.Position + _stage.PresentationGroundBias;
        _shadowTo = destination;
        if (!_centerAllowed)
        {
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (contact.TargetCoord != fact.TargetCoord) continue;
                _endCoord = contact.ContactCoord;
                _to = _shadowTo = _stage.PresentationGroundPosition(contact.ContactCoord, contact.Height);
                break;
            }
        }
        _flightDuration = Math.Clamp(_from.DistanceTo(_to) / Math.Max(1, _stage.PresentationTileWidth) * 0.05 + 0.14,
            0.20, 0.36);
        if (caster.Anchor == fact.TargetCoord) _flightDuration = 0.18;
        _flightDuration *= _profile.FlightTimeScale;
        _contactAt = ChargeDuration + _flightDuration + CompressionDuration;
        _hitStop = _released && fact.AllowedCells.Count > 0 ? HitStopDuration : 0;
        _endAt = _released ? _contactAt + _hitStop + RecoveryDuration : ChargeDuration + FizzleDuration;
        _sparkDepth = Math.Max(_source.Token.ZIndex, _stage.PresentationDepth(fact.TargetCoord)) + 2;

        _resources = new(_stage, _profile, playback, "Fireball");
        _additive = _resources.AdditiveMaterial;
        _sparks = AddTemporary(new BattleFireballSparks
        {
            Name = $"FireballSparks_{_nextNodeId++}", ZIndex = _sparkDepth, Material = _additive,
            SelfModulate = _profile.EffectTint,
        });
        // Trails precede the core so an equal y-sort keeps the fireball drawn over its wake.
        float tile = _stage.PresentationTileWidth;
        _trailGlow = CreateEffect(BattleFireballEffectKind.Trail, _from, _source.Token.ZIndex + 1, tile * 0.30f,
            tint: new Color(1, 0.5f, 0.12f, 0.55f), additive: true);
        _trail = CreateEffect(BattleFireballEffectKind.Trail, _from, _source.Token.ZIndex + 1, tile * 0.13f,
            tint: new Color(1, 0.72f, 0.28f, 0.85f));
        _chargeGlow = CreateEffect(BattleFireballEffectKind.Glow, _from, _source.Token.ZIndex + 1, 1,
            tint: new Color(1, 0.62f, 0.2f), additive: true);
        _chargeGlow.Seek(0, 0);
        _core = CreateEffect(BattleFireballEffectKind.Core, _from, _source.Token.ZIndex + 1,
            tile * CoreWidth * (1 + 0.06f * _areaRadius));
        _core.Scale = Vector2.One * 0.18f;
        _core.Seek(0, 0);
        PlaySound(BattleAnimationSound.Charge, -14);
        IsPlaying = true;
        SetStage(BattleFireballPresentationStage.Charge);
        UpdateSourcePose();
    }

    public void Advance(double delta)
    {
        if (!IsPlaying) return;
        // A visible compression frame and a separate impact frame survive a slow render.
        _elapsed += Math.Clamp(delta, 0, 0.025);
        UpdateSourcePose();
        if (!_launched && _elapsed >= ChargeDuration) Launch();
        if (_released && !_compressed && _elapsed >= ChargeDuration + _flightDuration)
            _compressed = true;
        if (_released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        // Contact may have re-posed the caster; hold the authored pose for this frame.
        UpdateSourcePose();
        UpdateCharge();
        UpdateFlight();
        UpdateTransientEffects();
        UpdateShake();
        if (_elapsed < _endAt) return;
        IsPlaying = false;
        SetStage(BattleFireballPresentationStage.None);
        Cleanup();
    }

    // The effect clock stops for the hit stop right after contact.
    private double EffectTime => BattlePresentationHitStop.EffectTime(_elapsed, _contactAt, _hitStop);

    private void RegisterToken(BattleActionUnitSnapshot unit)
    {
        if (unit == null || _tokens.ContainsKey(unit.UnitId)) return;
        Node2D token = _stage.PreparePresentationToken(unit);
        if (token == null) return;
        var visual = new TokenVisual { Token = token, Body = token.TokenBody(),
            Decoration = token.TokenDecoration(), Color = token.Modulate, Before = unit };
        visual.BodyColor = visual.Body?.SelfModulate ?? Colors.White;
        CaptureBody(visual);
        _tokens.Add(unit.UnitId, visual);
    }

    private static void CaptureBody(TokenVisual visual)
    {
        visual.BodyTexture = visual.Body?.Texture;
        visual.BodyPosition = visual.Body?.Position ?? Vector2.Zero;
        visual.BodyScale = visual.Body?.Scale ?? Vector2.One;
        if (visual.Decoration == null || !GodotObject.IsInstanceValid(visual.Decoration)) return;
        visual.LeftFootContact = visual.Decoration.LeftFootContact;
        visual.RightFootContact = visual.Decoration.RightFootContact;
    }

    private static void RestoreStanding(TokenVisual visual)
    {
        if (visual.Body == null || !GodotObject.IsInstanceValid(visual.Body)) return;
        // Facing metadata is unchanged by a pose, so restore the standing art explicitly.
        visual.Body.Texture = visual.BodyTexture;
        visual.Body.Position = visual.BodyPosition;
        visual.Body.Scale = visual.BodyScale;
        if (visual.Decoration == null || !GodotObject.IsInstanceValid(visual.Decoration)) return;
        visual.Decoration.LeftFootContact = visual.LeftFootContact;
        visual.Decoration.RightFootContact = visual.RightFootContact;
        visual.Decoration.QueueRedraw();
    }

    // Raise and draw back while the fire gathers, thrust on release, then settle before the
    // blast lands. A fizzled cast only lowers the staff again.
    private BattleUnitAttackPose? CastPose(double t)
    {
        double preparation = t / ChargeDuration * 0.26;
        if (!_released)
            return preparation < 0.03 ? BattleUnitAttackPose.Guard : preparation < 0.08 ? BattleUnitAttackPose.Raise
                : t < ChargeDuration ? BattleUnitAttackPose.Backswing
                : t < ChargeDuration + 0.08 ? BattleUnitAttackPose.Recover : null;
        if (preparation < 0.03) return BattleUnitAttackPose.Guard;
        if (preparation < 0.08) return BattleUnitAttackPose.Raise;
        if (preparation < 0.20) return BattleUnitAttackPose.Backswing;
        if (preparation < 0.25) return BattleUnitAttackPose.Swing;
        double release = t - ChargeDuration;
        return release < 0.06 ? BattleUnitAttackPose.Contact : release < 0.12 ? BattleUnitAttackPose.FollowThrough
            : release < 0.16 ? BattleUnitAttackPose.Retract : release < 0.20 ? BattleUnitAttackPose.Recover : null;
    }

    private void UpdateSourcePose()
    {
        TokenVisual source = _source;
        if (source?.Body == null || !GodotObject.IsInstanceValid(source.Body)) return;
        if (source.Died)
        {
            if (_posing) RestoreStanding(source);
            _posing = false;
            return;
        }
        float tile = _stage.PresentationTileWidth;
        // An uncontrolled cast wavers while it gathers.
        Vector2 unstable = _fact.BacklashTriggered && !_launched
            ? new Vector2(MathF.Sin((float)_elapsed * 100) * tile * 0.010f, 0) : Vector2.Zero;
        if (_castFrames != null)
        {
            if (CastPose(_elapsed) is { } pose)
            {
                _stage.SetPresentationAttackFrame(source.Token, _castFrames, pose, source.BodyScale);
                source.Body.Position += unstable;
                _posing = true;
            }
            else if (_posing)
            {
                RestoreStanding(source);
                _posing = false;
            }
        }
        else if (!source.Impact)
        {
            float lean = _elapsed < ChargeDuration ? -(float)(_elapsed / ChargeDuration) * 0.025f
                : _elapsed < ChargeDuration + 0.13 ? MathF.Sin((float)((_elapsed - ChargeDuration) / 0.13) * MathF.PI) * 0.028f : 0;
            source.Body.Position = source.BodyPosition + _direction * (tile * lean) + unstable;
        }
    }

    // The staff crystal in the current pose, or a point in front of the body.
    private Vector2 CastFocus() =>
        _castFrames != null && _stage.PresentationCastPoint(_source.Token) is { } point ? point : _fallbackFocus;

    private void Launch()
    {
        _launched = true;
        if (!_released)
        {
            PlaySound(BattleAnimationSound.Fizzle, -14);
            ApplyContactUnitStates(ChargeDuration);
            // The gathered fire gutters out as a few falling sparks.
            for (int i = 0; i < 6; i++)
                EmitSpark(_core?.Position ?? _from, RandomUnit() * _stage.PresentationTileWidth * 0.6f
                    + new Vector2(0, -_stage.PresentationTileWidth * 0.4f), ChargeDuration, 0.22f, 0.009f, 4.5f);
            return;
        }
        PlaySound(BattleAnimationSound.Flight, -13);
        _from = CastFocus();
        float tile = _stage.PresentationTileWidth;
        float distance = _from.DistanceTo(_to);
        _arc = _fact.SourceBefore.Anchor == _fact.TargetCoord ? tile * 0.04f
            : Math.Clamp(distance * 0.16f, tile * 0.10f, tile * 0.45f);
        int depth = _core?.ZIndex ?? _source.Token.ZIndex + 1;
        Transform2D basis = _groundBasis;
        _shadow = CreateEffect(BattleFireballEffectKind.Shadow, _shadowFrom, depth - 1, 0.22f, basis,
            tint: new Color(0.10f, 0.06f, 0.04f));
        _groundLight = CreateEffect(BattleFireballEffectKind.GroundGlow, _shadowFrom, depth - 1, 0.36f, basis,
            tint: new Color(1, 0.55f, 0.16f), additive: true);
        _landingLight = CreateEffect(BattleFireballEffectKind.GroundGlow, _shadowTo,
            _stage.PresentationDepth(_endCoord) - 1, 0.3f, basis, tint: new Color(1, 0.5f, 0.12f), additive: true);
        foreach (BattleFireballEffect light in new[] { _shadow, _groundLight, _landingLight }) light.Seek(0, 0);
        _nextSparkAt = ChargeDuration;
    }

    private void UpdateCharge()
    {
        if (_core == null) return;
        float tile = _stage.PresentationTileWidth;
        if (!_released)
        {
            float progress = (float)Math.Clamp(_elapsed / ChargeDuration, 0, 1);
            float fade = _elapsed < ChargeDuration ? progress : (float)Math.Clamp((_endAt - _elapsed) / FizzleDuration, 0, 1);
            if (_elapsed < ChargeDuration) _core.Position = CastFocus();
            _core.Scale = Vector2.One * (0.15f + 0.60f * fade);
            _core.Seek(progress, fade);
            _chargeGlow?.Seek(0, fade * 0.5f);
            if (_chargeGlow != null) { _chargeGlow.Position = _core.Position; _chargeGlow.Scale = Vector2.One * tile * (0.18f + 0.22f * fade); }
            EmitChargeSparks();
            SetStage(BattleFireballPresentationStage.Charge);
            return;
        }
        if (_launched) return;
        float p = (float)(_elapsed / ChargeDuration);
        _core.Position = CastFocus();
        _core.Scale = Vector2.One * (0.18f + 0.72f * p);
        _core.Seek((float)(_elapsed * 2.2 % 1), Math.Min(1, p * 2));
        if (_chargeGlow != null)
        {
            _chargeGlow.Position = _core.Position;
            _chargeGlow.Scale = Vector2.One * tile * (0.18f + 0.30f * p);
            _chargeGlow.Seek(0, 0.55f * p);
        }
        EmitChargeSparks();
        SetStage(BattleFireballPresentationStage.Charge);
    }

    private void EmitChargeSparks()
    {
        // Loose motes are drawn in towards the gathering core.
        if (_elapsed > ChargeDuration - 0.06) return;
        float tile = _stage.PresentationTileWidth;
        while (_nextSparkAt <= _elapsed)
        {
            if (_nextSparkAt >= 0.02)
                for (int i = 0; i < 2; i++)
                {
                    Vector2 offset = RandomDirection() * tile * (0.28f + 0.14f * RandomFloat());
                    const float life = 0.14f;
                    EmitSpark(_core.Position + offset, -offset / life * 0.9f, _nextSparkAt, life, 0.008f, 0);
                }
            _nextSparkAt += 0.02;
        }
    }

    private void UpdateFlight()
    {
        if (!_released || !_launched || ImpactApplied || _core == null) return;
        float tile = _stage.PresentationTileWidth;
        if (_chargeGlow != null) { FreeTemporary(_chargeGlow); _chargeGlow = null; }
        float p = (float)Math.Clamp((_elapsed - ChargeDuration) / _flightDuration, 0, 1);
        Vector2 ground = _shadowFrom.Lerp(_shadowTo, p);
        if (!_compressed)
        {
            Vector2 at = FlightPosition(p);
            Vector2 velocity = FlightPosition(Math.Min(1, p + 0.02f)) - FlightPosition(Math.Max(0, p - 0.02f));
            _core.Position = at;
            _core.ZIndex = _stage.PresentationDepth(((Vector2)_fact.SourceBefore.Anchor).Lerp(_endCoord, p)) + 1;
            _core.Rotation = velocity.LengthSquared() > 0.01f ? velocity.Angle() : 0;
            _core.Scale = new Vector2(1.12f, 0.90f);
            _core.Seek((float)(_elapsed * 2.8 % 1), 1);
            var points = new Vector2[10];
            for (int i = 0; i < points.Length; i++)
                points[i] = FlightPosition(Math.Max(0, p - i * 0.035f)) - at;
            foreach (BattleFireballEffect trail in new[] { _trailGlow, _trail })
            {
                trail.Position = at;
                trail.ZIndex = _core.ZIndex;
                trail.SetTrail(points, Math.Min(1, p * 6));
            }
            // Height above the ground track tells the eye the ball is airborne.
            float height = Math.Clamp((ground.Y - at.Y) / (tile * 0.9f), 0, 1);
            float appear = Math.Min(1, p / 0.25f);
            _shadow.Position = _groundLight.Position = ground;
            _shadow.ZIndex = _groundLight.ZIndex = _stage.PresentationDepth(
                ((Vector2)_fact.SourceBefore.Anchor).Lerp(_endCoord, p)) - 1;
            _shadow.Scale = _groundLight.Scale = Vector2.One * (1 + 0.45f * height);
            _shadow.Seek(0, 0.62f * (1 - 0.5f * height) * appear);
            _groundLight.Seek(0, 0.40f * (1 - height) * appear);
            _landingLight.Scale = Vector2.One * (1 + Math.Max(0, p - 0.5f) * 2);
            _landingLight.Seek(0, 0.38f * Math.Max(0, (p - 0.45f) / 0.55f));
            while (_nextSparkAt <= _elapsed)
            {
                Vector2 back = velocity.LengthSquared() > 0.01f ? -velocity.Normalized() : Vector2.Zero;
                EmitSpark(FlightPosition(Math.Clamp((float)((_nextSparkAt - ChargeDuration) / _flightDuration), 0, 1)),
                    back * tile * 0.7f + RandomUnit() * tile * 0.45f + new Vector2(0, -tile * 0.25f),
                    _nextSparkAt, 0.22f + 0.1f * RandomFloat(), 0.011f, 3.5f);
                _nextSparkAt += 0.018;
            }
            SetStage(BattleFireballPresentationStage.Flight);
        }
        else
        {
            float c = (float)Math.Clamp((_elapsed - ChargeDuration - _flightDuration) / CompressionDuration, 0, 1);
            _core.Position = _to;
            _core.Rotation = 0;
            _core.Scale = new Vector2(1 + c * 0.28f, 1 - c * 0.62f);
            _core.Seek(0.10f + c * 0.4f, 1);
            foreach (BattleFireballEffect trail in new[] { _trailGlow, _trail })
                trail.SetTrail(Array.Empty<Vector2>(), 0);
            _shadow.Seek(0, 0);
            _groundLight.Position = _shadowTo;
            _groundLight.Seek(0, 0.34f);
            _landingLight.Seek(0, 0.45f);
            SetStage(BattleFireballPresentationStage.Compression);
        }
    }

    private Vector2 FlightPosition(float progress) =>
        _from.Lerp(_to, progress) - new Vector2(0, MathF.Sin(progress * MathF.PI) * _arc);

    private void ApplyImpact()
    {
        foreach (var contact in _fact.BarrierInteractions) _stage.PresentBarrierContact(contact);
        ImpactApplied = true;
        ApplyContactUnitStates(_contactAt);
        foreach (BattleFireballEffect flight in new[] { _core, _trail, _trailGlow, _shadow, _groundLight, _landingLight, _chargeGlow })
            if (flight != null) FreeTemporary(flight);
        _core = _trail = _trailGlow = _shadow = _groundLight = _landingLight = _chargeGlow = null;
        float tile = _stage.PresentationTileWidth;
        int r = _areaRadius;
        Vector2 center = _stage.PresentationGroundPosition(_fact.TargetCoord, _fact.TargetHeight);
        int centerDepth = _stage.PresentationDepth(_fact.TargetCoord);
        if (_centerAllowed) AddCenterBlast(center, centerDepth, tile, r);
        foreach (BattleGroundImpactCell cell in _fact.AllowedCells) AddCellFire(cell, tile);
        var barriers = new Dictionary<(StringName, StringName), BattleGroundBarrierContact>();
        foreach (BattleGroundBarrierContact contact in _fact.BarrierContacts)
        {
            var key = (contact.BarrierId, contact.LayerId);
            if (!barriers.ContainsKey(key) || contact.TargetCoord == _fact.TargetCoord)
                barriers[key] = contact;
        }
        foreach (BattleGroundBarrierContact contact in barriers.Values)
        {
            Vector2 point = _stage.PresentationGroundPosition(contact.ContactCoord, contact.Height);
            AddEffect(BattleFireballEffectKind.Blocked, point, _stage.PresentationDepth(contact.ContactCoord) + 1,
                tile * 0.8f, 0.23);
            AddCaption("阻断", point, new Color(0.65f, 0.87f, 1));
        }
        if (!_centerAllowed)
        {
            // The body of the ball spends itself at the recorded barrier contact.
            int depth = _stage.PresentationDepth(_endCoord) + 1;
            AddEffect(BattleFireballEffectKind.Glow, _to - new Vector2(0, tile * 0.12f), depth, tile * 0.40f, 0.18,
                tint: new Color(1, 0.7f, 0.35f), additive: true, opacity: Fade);
            for (int i = 0; i < 2; i++)
                AddEffect(BattleFireballEffectKind.Puff, _to - new Vector2(0, tile * 0.10f), depth, tile * 0.26f, 0.40,
                    seed: i + 3, axis: new Vector2((i - 0.5f) * tile * 0.3f, 0), rise: tile * 0.3f);
            EmitBurstSparks(_to - new Vector2(0, tile * 0.10f), 6, tile, 0.7f);
        }
        // Aggregated contact state was applied once above, including reaction participants.
        // Direct target facts only supply this fireball's own feedback and target count.
        foreach (BattleGroundImpactTarget result in _fact.Targets)
        {
            if (!_tokens.TryGetValue(result.TargetBefore.UnitId, out TokenVisual visual)) continue;
            BattleActionUnitSnapshot after = result.TargetAtImpact ?? result.TargetBefore;
            AppliedUnitCount++;
            Vector2 point = BodyCenter(after);
            if (result.ShieldAbsorbed > 0)
                AddEffect(BattleFireballEffectKind.Shield, point, visual.Token.ZIndex + 1, tile * 0.85f, 0.25);
            if (result.BurningApplied)
                AddEffect(BattleFireballEffectKind.Cling, _stage.PresentationPosition(after) + _stage.PresentationGroundBias,
                    visual.Token.ZIndex + 1, tile * 0.30f, 0.60, start: _contactAt + 0.05,
                    seed: Math.Abs(after.Anchor.X * 31 + after.Anchor.Y * 17), rise: tile * 0.55f);
            string text = result.Damage > 0 ? $"−{result.Damage}" : result.Immune ? "免疫"
                : result.ShieldAbsorbed > 0 ? $"护盾 −{result.ShieldAbsorbed}" : "0";
            Vector2 captionAnchor = UnitCaptionAnchor(after);
            var details = new List<string>();
            if (result.Damage > 0 && result.ShieldAbsorbed > 0) details.Add($"护盾 −{result.ShieldAbsorbed}");
            if (result.DamageSaveSucceeded) details.Add("减伤");
            if (result.BurningApplied) details.Add("灼烧");
            // 表现约定：伤害飘字短暂显示，允许遮挡邻格人物，不视为 BUG。
            // 保持在所属目标血条上方即可，无需为此增加跨单位避让。
            var damageCaption = AddTemporary(BattleDamageCaption.Create($"FireballDamage_{after.UnitId}",
                text, captionAnchor, string.Join("  ", details), result.DamagePresentation));
            _captions.Add(new(damageCaption, captionAnchor, _contactAt));
        }
        if (_fact.MpRefund > 0)
            AddCaption($"法力 +{_fact.MpRefund}", UnitCaptionAnchor(_fact.SourceAfter),
                new Color(0.53f, 0.81f, 1));
        if (_fact.AllowedCells.Count > 0)
        {
            _shakeFeedback.Start(_contactAt, tile * (0.010f + 0.006f * r) * _profile.ShakeScale,
                BattlePresentationShake.ProjectileImpact);
        }
        PlaySound(_fact.AllowedCells.Count > 0 ? BattleAnimationSound.Burst : BattleAnimationSound.Fizzle, -11);
    }

    private void AddCenterBlast(Vector2 center, int depth, float tile, int r)
    {
        Transform2D basis = _groundBasis;
        // Contact is the brightest frame: a white-hot flash over the ground and in the air.
        AddEffect(BattleFireballEffectKind.GroundGlow, center, depth - 1, 0.7f + 0.3f * r, 0.30, basis,
            tint: new Color(1, 0.62f, 0.2f), additive: true, opacity: p => 0.8f * MathF.Pow(1 - p, 1.5f));
        bool clipped = r == 0 || _fact.BlockedCells.Count > 0;
        AddEffect(BattleFireballEffectKind.Ring, center, depth - 1, clipped ? 1.0f : 1.32f, 0.32, basis, seed: 11);
        // The airborne fireball sits at body height; the ground ring carries the footprint.
        AddEffect(BattleFireballEffectKind.Burst, center - new Vector2(0, tile * 0.26f), depth + 1,
            tile * (0.85f + 0.15f * r), 0.34, seed: 5, rise: tile * 0.14f);
        AddEffect(BattleFireballEffectKind.Glow, center - new Vector2(0, tile * 0.26f), depth + 1,
            tile * (0.5f + 0.1f * r), 0.18, tint: new Color(1, 0.88f, 0.6f, 0.85f), additive: true, opacity: Fade);
        // A short billowing column gives the blast volume, then cools into smoke.
        int puffs = 3 + 2 * r;
        for (int i = 0; i < puffs; i++)
        {
            float side = (RandomFloat() - 0.5f) * tile * 0.36f;
            AddEffect(BattleFireballEffectKind.Puff,
                center + new Vector2(side, -tile * (0.16f + 0.05f * RandomFloat())), depth + 1,
                tile * (0.34f + 0.08f * r) * (0.85f + 0.3f * RandomFloat()), 0.45 + 0.08 * RandomFloat(),
                start: _contactAt + 0.02 + i * 0.02, seed: 20 + i,
                axis: new Vector2(side * 0.5f, 0), rise: tile * (0.55f + 0.25f * RandomFloat() + 0.1f * r));
        }
        EmitBurstSparks(center - new Vector2(0, tile * 0.16f), 12 + 7 * r, tile, 1);
    }

    private void AddCellFire(BattleGroundImpactCell cell, float tile)
    {
        Vector2I offset = cell.Coord - _fact.TargetCoord;
        int ring = Math.Abs(offset.X) + Math.Abs(offset.Y);
        Vector2 point = _stage.PresentationGroundPosition(cell.Coord, cell.Height);
        int depth = _stage.PresentationDepth(cell.Coord);
        Transform2D basis = GroundBasis(cell.Coord, cell.Height);
        // Every allowed tile lights on the shared contact beat, like the unit results.
        double scorchStart = _contactAt + 0.10;
        AddEffect(BattleFireballEffectKind.Scorch, point, depth - 1, 1, RecoveryDuration - 0.10,
            basis, start: scorchStart, seed: Math.Abs(cell.Coord.X * 13 + cell.Coord.Y * 7),
            opacity: p => Math.Min(1, p / 0.2f) * (1 - Math.Clamp((p - 0.65f) / 0.35f, 0, 1)));
        AddEffect(BattleFireballEffectKind.GroundFlame, point, depth - 1, 1, 0.30, basis);
        if (ring == 0) return;
        // Then the flames roll outward along the arms: a visual spread only.
        double start = _contactAt + ring * 0.03;
        Vector2 axis = ((Vector2)offset).Normalized();
        axis = Math.Abs(axis.X) >= Math.Abs(axis.Y) ? new Vector2(Math.Sign(axis.X), 0) : new Vector2(0, Math.Sign(axis.Y));
        bool tip = ring >= 2;
        AddEffect(BattleFireballEffectKind.Jet, point, depth - 1, tip ? 0.85f : 0.95f, 0.34, basis, start: start,
            seed: 40 + ring, axis: axis, thickness: tip ? 0.36f : 0.50f, tint: new Color(1, 0.92f, 0.82f));
        Vector2 outward = basis.BasisXform(axis).Normalized();
        for (int i = 0; i < 2; i++)
        {
            float side = (i - 0.5f) * tile * 0.30f;
            AddEffect(BattleFireballEffectKind.Puff, point + new Vector2(side, -tile * 0.06f), depth + 1,
                tile * (tip ? 0.20f : 0.26f), 0.34, start: start + 0.02 * i, seed: 60 + ring * 3 + i,
                axis: outward * tile * 0.10f, rise: tile * 0.32f);
        }
        for (int i = 0; i < 3; i++)
            EmitSpark(point - new Vector2(0, tile * 0.10f),
                (outward * (1.2f + RandomFloat()) + RandomUnit() * 0.6f) * tile + new Vector2(0, -tile * (0.9f + RandomFloat())),
                start, 0.34f + 0.16f * RandomFloat(), 0.011f, 5.5f);
    }

    private void EmitBurstSparks(Vector2 origin, int count, float tile, float strength)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 ray = RandomDirection();
            float speed = tile * (1.4f + 1.6f * RandomFloat()) * strength;
            // Radial on the ground plane, thrown upwards, then pulled back down.
            var velocity = new Vector2(ray.X * speed, ray.Y * speed * 0.5f - tile * (0.8f + 1.2f * RandomFloat()) * strength);
            EmitSpark(origin + new Vector2(ray.X, ray.Y * 0.5f) * tile * 0.18f, velocity,
                _contactAt + 0.03 * RandomFloat(), 0.35f + 0.25f * RandomFloat(), 0.010f + 0.006f * RandomFloat(), 5.5f);
        }
    }

    private void EmitSpark(Vector2 origin, Vector2 velocity, double born, float life, float width, float gravity)
    {
        float tile = _stage.PresentationTileWidth;
        _sparks?.Emit(origin, velocity, born, life, Math.Max(1, tile * width), tile * gravity);
    }

    private void ApplyContactUnitStates(double contactAt)
    {
        if (ContactStateApplied) return;
        ContactStateApplied = true;
        _unitContactAt = contactAt;
        var directTargets = new HashSet<StringName>();
        foreach (BattleGroundImpactTarget result in _fact.Targets)
            directTargets.Add(result.TargetBefore.UnitId);
        float tile = _stage.PresentationTileWidth;
        Vector2 blast = _to - new Vector2(0, tile * 0.2f);
        foreach (BattleActionUnitSnapshot unit in _fact.UnitsAtImpact ?? Array.Empty<BattleActionUnitSnapshot>())
        {
            if (!_tokens.TryGetValue(unit.UnitId, out TokenVisual visual)) continue;
            // Re-pose from the standing drawing; the next pose update resumes any cast frame.
            if (visual == _source && _posing) RestoreStanding(visual);
            if (visual.Body != null) visual.Body.Position = visual.BodyPosition;
            _stage.SetPresentationPose(visual.Token, unit);
            _stage.SetPresentationHealth(visual.Token, unit);
            // The caster keeps facing the blast until the action ends.
            if (visual == _source && _turned)
                _stage.SetPresentationAttackFacing(visual.Token, unit, _attackFacing);
            if (visual.Body != null) visual.BodyPosition = visual.Body.Position;
            bool changed = visual.Before.Hp != unit.Hp || visual.Before.Shield != unit.Shield
                || visual.Before.IsAlive != unit.IsAlive;
            visual.Impact = changed || directTargets.Contains(unit.UnitId);
            visual.Died = !unit.IsAlive;
            visual.Damaged = unit.Hp < visual.Before.Hp;
            if (_released && (visual.Damaged || unit.Shield < visual.Before.Shield))
            {
                // Recoil away from the blast; a unit standing on it is lifted instead.
                Vector2 away = BodyCenter(unit) - blast;
                Vector2 direction = away.Length() > tile * 0.2f ? away.Normalized() : new Vector2(0, -0.6f);
                visual.Knock = direction * tile * (visual.Damaged ? 0.055f : 0.03f);
            }
            // Preserve newly killed units for a visible contact frame before fading.
            if (unit.IsAlive || visual.Before.IsAlive) visual.Token.Visible = true;
            if (!changed || directTargets.Contains(unit.UnitId)) continue;
            Vector2 point = BodyCenter(unit);
            if (unit.Shield < visual.Before.Shield)
                AddEffect(BattleFireballEffectKind.Shield, point, visual.Token.ZIndex + 1,
                    tile * 0.85f, _released ? 0.25 : 0.15, start: contactAt);
            AddCaption("反应", UnitCaptionAnchor(unit), new Color(0.82f, 0.86f, 0.90f), contactAt);
        }
    }

    private void UpdateTransientEffects()
    {
        double fx = EffectTime;
        if (ImpactApplied)
            SetStage(_elapsed < _contactAt + _hitStop + 0.16 ? BattleFireballPresentationStage.Burst
                : BattleFireballPresentationStage.Embers);
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            EffectTrack effect = _effects[i];
            double local = fx - effect.Start;
            if (local < 0) { effect.Effect.Visible = false; continue; }
            float p = (float)Math.Clamp(local / effect.Duration, 0, 1);
            if (p >= 1) { _effects.RemoveAt(i); FreeTemporary(effect.Effect); continue; }
            effect.Effect.Visible = true;
            effect.Effect.Seek(p, effect.Opacity?.Invoke(p) ?? 1);
        }
        _sparks?.Seek(fx);
        for (int i = _captions.Count - 1; i >= 0; i--)
        {
            CaptionTrack caption = _captions[i];
            float p = (float)Math.Clamp((_elapsed - caption.Start) / Math.Max(0.01, _endAt - caption.Start), 0, 1);
            if (p >= 1) { _captions.RemoveAt(i); FreeTemporary(caption.Label); continue; }
            if (caption.Label is BattleDamageCaption damage) damage.Seek(p);
            else
            {
                float rise = 10 * (1 - (1 - p) * (1 - p));
                caption.Label.Position = caption.Position + new Vector2(-155, -63 - rise);
                caption.Label.Modulate = new Color(1, 1, 1, 1 - Math.Max(0, (p - 0.78f) / 0.22f));
            }
        }
        _resources.ReapAudio();
        if (!ContactStateApplied) return;
        // The hit stop holds the flash and recoil at their peak before they relax.
        float age = (float)Math.Clamp((fx - _unitContactAt) / (_released ? UnitRecoveryDuration : 0.16), 0, 1);
        float settle = 1 - SmoothStep(Math.Min(1, age / 0.64f));
        foreach (TokenVisual visual in _tokens.Values)
        {
            if (!visual.Impact) continue;
            if (visual.Body != null && GodotObject.IsInstanceValid(visual.Body) && !(visual == _source && _posing))
            {
                visual.Body.SelfModulate = visual.Damaged ? visual.BodyColor.Lerp(new Color(1.9f, 1.55f, 1.08f),
                    Math.Max(0, 1 - age * 4.5f) * 0.72f) : visual.BodyColor;
                visual.Body.Position = visual.BodyPosition + visual.Knock * settle;
            }
            if (visual.Died) visual.Token.Modulate = visual.Color with { A = visual.Color.A * (1 - age) };
        }
    }

    private void UpdateShake() => _shakeFeedback.Update(_elapsed);

    private Transform2D GroundBasis(Vector2I coord, int height)
    {
        Vector2 origin = _stage.PresentationGroundPosition(coord, height);
        return new Transform2D(_stage.PresentationGroundPosition(coord + Vector2I.Right, height) - origin,
            _stage.PresentationGroundPosition(coord + Vector2I.Down, height) - origin, Vector2.Zero);
    }

    private Vector2 BodyCenter(BattleActionUnitSnapshot unit)
    {
        if (_tokens.TryGetValue(unit.UnitId, out TokenVisual visual))
        {
            Vector2 bodyCenter = _stage.PresentationBodyCenter(visual.Token);
            if (visual.Body != null) bodyCenter += visual.BodyPosition - visual.Body.Position;
            return _stage.PresentationPosition(unit) + bodyCenter;
        }
        return _stage.PresentationPosition(unit) + _stage.PresentationGroundBias;
    }

    private Vector2 UnitCaptionAnchor(BattleActionUnitSnapshot unit)
    {
        if (unit != null && _tokens.TryGetValue(unit.UnitId, out TokenVisual visual))
            return _stage.PresentationCaptionAnchor(visual.Token);
        return _stage.PresentationPosition(unit) + new Vector2(0, -_stage.PresentationTileWidth);
    }

    private BattleFireballEffect CreateEffect(BattleFireballEffectKind kind, Vector2 position, int depth,
        float width, Transform2D? basis = null, int seed = 0, Vector2? axis = null, float rise = 0,
        float thickness = 0.5f, Color? tint = null, bool additive = false)
    {
        var effect = AddTemporary(new BattleFireballEffect
        {
            Name = $"Fireball{kind}_{_nextNodeId++}", Position = position, ZIndex = depth,
            Material = additive ? _additive : null,
            SelfModulate = _profile.EffectTint,
        });
        // Cell coverage and ground anchors still come exclusively from the recorded fact.
        if (kind is not (BattleFireballEffectKind.GroundFlame or BattleFireballEffectKind.Scorch
            or BattleFireballEffectKind.GroundGlow or BattleFireballEffectKind.Shadow))
            width *= _profile.EffectScale;
        effect.Configure(kind, _atlas, width, basis ?? _groundBasis, seed, axis, rise, thickness, tint);
        return effect;
    }

    private void AddEffect(BattleFireballEffectKind kind, Vector2 position, int depth, float width,
        double duration, Transform2D? basis = null, double? start = null, int seed = 0, Vector2? axis = null,
        float rise = 0, float thickness = 0.5f, Color? tint = null, bool additive = false,
        Func<float, float> opacity = null)
    {
        BattleFireballEffect effect = CreateEffect(kind, position, depth, width, basis, seed, axis, rise, thickness,
            tint, additive);
        effect.Visible = false;
        _effects.Add(new(effect, start ?? _contactAt, duration, opacity));
    }

    private Label AddCaption(string text, Vector2 position, Color color, double? start = null)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var label = AddTemporary(new Label { Name = $"FireballCaption_{_nextNodeId++}", Text = text,
            Size = new Vector2(310, 32), HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore, ZAsRelative = false, ZIndex = 4094 });
        label.AddThemeFontSizeOverride("font_size", 22);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", new Color(0.025f, 0.018f, 0.015f));
        label.AddThemeConstantOverride("outline_size", 5);
        _captions.Add(new(label, position, start ?? _contactAt));
        return label;
    }

    private T AddTemporary<T>(T node) where T : Node => _resources.Add(node);

    private void PlaySound(BattleAnimationSound cue, float volume, float pitch = 1) => _resources.Play(cue, volume, pitch);

    private void SetStage(BattleFireballPresentationStage stage)
    {
        FireballStage = stage;
        Stage = stage switch
        {
            BattleFireballPresentationStage.Charge => BattleActionPresentationStage.Anticipation,
            BattleFireballPresentationStage.Flight => BattleActionPresentationStage.Strike,
            BattleFireballPresentationStage.Compression => BattleActionPresentationStage.Arrival,
            BattleFireballPresentationStage.Burst => BattleActionPresentationStage.Impact,
            BattleFireballPresentationStage.Embers => BattleActionPresentationStage.Recovery,
            _ => BattleActionPresentationStage.None,
        };
    }

    // Presentation-only noise from the fact's coordinates; the battle RNG is never touched.
    private float RandomFloat()
    {
        _random ^= _random << 13;
        _random ^= _random >> 17;
        _random ^= _random << 5;
        return (_random >> 8) / 16777216f;
    }

    private Vector2 RandomDirection() => Vector2.Right.Rotated(RandomFloat() * Mathf.Tau);
    private Vector2 RandomUnit() => RandomDirection() * RandomFloat();
    private static float Fade(float p) => 1 - p;
    private static float SmoothStep(float t) => t * t * (3 - 2 * t);

    private void FreeTemporary(Node node) => _resources.Free(node);

    private void Cleanup()
    {
        if (_cleaned) return;
        _cleaned = true;
        _shakeFeedback.Dispose();
        foreach (TokenVisual visual in _tokens.Values)
        {
            if (GodotObject.IsInstanceValid(visual.Token)) visual.Token.Modulate = visual.Color;
            if (visual == _source && _castFrames != null) RestoreStanding(visual);
            if (visual.Body != null && GodotObject.IsInstanceValid(visual.Body))
            {
                visual.Body.Position = visual.BodyPosition;
                visual.Body.Scale = visual.BodyScale;
                visual.Body.SelfModulate = visual.BodyColor;
            }
        }
        if (_fact != null)
        {
            foreach (BattleActionUnitSnapshot unit in _fact.UnitsAfter) RestoreFinal(unit);
            RestoreFinal(_fact.SourceAfter);
        }
        _resources?.Dispose();
        _core = _trail = _trailGlow = _shadow = _groundLight = _landingLight = _chargeGlow = null;
        _sparks = null;
        _effects.Clear(); _captions.Clear();
        _additive = null;
        _resources = null;
    }

    private void RestoreFinal(BattleActionUnitSnapshot unit)
    {
        if (unit == null || !_tokens.TryGetValue(unit.UnitId, out TokenVisual visual)
            || !GodotObject.IsInstanceValid(visual.Token)) return;
        _stage.SetPresentationPose(visual.Token, unit);
        _stage.SetPresentationHealth(visual.Token, unit);
        visual.Token.Visible = unit.IsAlive;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsPlaying = false;
        SetStage(BattleFireballPresentationStage.None);
        Cleanup();
    }
}
