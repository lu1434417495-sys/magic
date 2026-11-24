using System;
using System.Collections.Generic;
using Godot;

/// <summary>Consumes the committed hop sequence without targeting, damage or RNG access.</summary>
internal sealed class BattleChainPresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class TokenVisual
    {
        internal Node2D Token;
        internal Sprite2D Body;
        internal Color Color;
        internal Color BodyColor;
        internal Vector2 BodyPosition;
        internal BattleActionUnitSnapshot Snapshot;
        internal Vector2 Recoil;
        internal double ImpactAt = -1;
        internal bool Died;
        internal bool Damaged;
    }

    private sealed record EffectTrack(BattleLightningEffect Effect, double Start, double Duration, double Travel = 0);
    private sealed record CaptionTrack(Label Label, Vector2 Position, double Start);
    private readonly IBattlePresentationStage _stage;
    private readonly BattleChainPresentation _fact;
    private readonly Dictionary<StringName, TokenVisual> _tokens = new();
    private readonly List<EffectTrack> _effects = new();
    private readonly List<CaptionTrack> _captions = new();
    private readonly List<TokenVisual> _impacts = new();
    private readonly double _endAt;
    private readonly TokenVisual _source;
    private readonly BattleUnitAttackFrames _castFrames;
    private readonly BattleFacing _castFacing;
    private Texture2D _standingTexture;
    private Vector2 _standingScale, _standingPosition, _leftFoot, _rightFoot;
    private BattleLightningEffect _charge, _chargeGlow;
    private BattlePresentationResources _resources;
    private readonly BattlePresentationShake _shakeFeedback;
    private CanvasItemMaterial _additive;
    private double _elapsed;
    private double _wallElapsed;
    private readonly BattlePresentationHitStop _hitStop = new();
    private bool _posing;
    private bool _tailStarted;
    private bool _preludeApplied;
    private bool _cleaned;
    private bool _disposed;
    private int _nextNodeId;
    private readonly BattleSpellVisualProfile _profile;
    private double ChargeDuration => _profile.ChargeSeconds;
    private double FlightDuration => 0.04 * _profile.FlightTimeScale;
    private double RecoveryDuration => _profile.RecoverySeconds;
    private double FirstHitStop => _profile.ImpactHoldSeconds;

    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied => AppliedHopCount > 0;
    internal int CurrentHopIndex { get; private set; } = -1;
    internal int AppliedHopCount { get; private set; }
    internal bool UsesCastPoses => _castFrames != null;
    internal double DurationSeconds => _endAt + (_fact.Hops.Count > 0 && !_fact.Hops[0].Blocked ? FirstHitStop : 0);
    internal BattleFacing CastFacing => _castFacing;
    internal Vector2? FirstArcOrigin { get; private set; }

    internal BattleChainPresentationPlayer(IBattlePresentationStage stage, BattleChainPresentation fact,
        BattleSpellVisualProfile profile = null, BattlePresentationPlaybackOptions playback = null)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile ?? BattleAnimationProfiles.Production.Resolve(fact?.AnimationProfileId, BattleAnimationTemplateKind.Chain);
        _profile.Validate();
        if (_profile.Template != BattleAnimationTemplateKind.Chain) throw new ArgumentException("Animation template does not match the facts.", nameof(profile));
        _shakeFeedback = new(stage);
        if (fact?.Style != BattleChainPresentationStyle.Lightning || fact.SourceBefore == null) return;
        if (fact.Participants != null)
            foreach (var unit in fact.Participants.UnitsBefore) RegisterToken(unit);
        RegisterToken(fact.SourceBefore);
        foreach (var hop in fact.Hops)
        {
            RegisterToken(hop.Origin);
            RegisterToken(hop.TargetBefore);
        }
        if (!_tokens.TryGetValue(fact.SourceBefore.UnitId, out _source)) return;
        var caster = fact.SourceBefore;
        Vector2I direction = fact.Hops.Count > 0
            ? fact.Hops[0].TargetCoord * 2 - (caster.Anchor * 2 + caster.Footprint - Vector2I.One)
            : Vector2I.Zero;
        _castFacing = BattleFacingRules.FaceVector(direction, caster.Facing);
        BattleUnitAttackFrames frames = _stage.ResolvePresentationAttackFrames(caster, _castFacing);
        if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true) _castFrames = frames;
        _resources = new(_stage, _profile, playback, "ChainLightning");
        _additive = _resources.AdditiveMaterial;
        _endAt = fact.Hops.Count == 0 ? ChargeDuration + 0.15
            : ImpactTime(fact.Hops.Count - 1) + RecoveryDuration;
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        UpdateCastPose();
        _charge = AddEffect(BattleLightningEffectKind.Charge, CastFocus(),
            _source.Token.ZIndex + 1, 0, ChargeDuration + 0.03);
        _chargeGlow = AddEffect(BattleLightningEffectKind.ChargeGlow, CastFocus(),
            _source.Token.ZIndex + 1, 0, ChargeDuration + 0.03, additive: true);
        PlaySound(BattleAnimationSound.Charge, -14);
    }

    public void Advance(double delta)
    {
        if (!IsPlaying) return;
        // A long rendering frame cannot consume a whole hop without showing its impact.
        double step = Math.Clamp(delta, 0, 0.025);
        _wallElapsed += step;
        double next = _elapsed + _hitStop.Consume(step);
        // Land exactly on the first bright contact, then hold only this one beat.
        if (AppliedHopCount == 0 && _fact.Hops.Count > 0 && !_fact.Hops[0].Blocked
            && next >= ImpactTime(0)) next = ImpactTime(0);
        _elapsed = next;
        UpdateCastPose();
        if (!_preludeApplied && _elapsed >= ChargeDuration)
        {
            _preludeApplied = true;
            ApplyParticipants(BattlePresentationCheckpointKind.Prelude);
        }
        // Commit any due contact before departure so a killed conductor can keep fading.
        if (AppliedHopCount <= CurrentHopIndex && _elapsed >= ImpactTime(AppliedHopCount))
            ApplyImpact(AppliedHopCount);
        int nextHop = CurrentHopIndex + 1;
        if (nextHop < _fact.Hops.Count && _elapsed >= StartTime(nextHop))
            BeginHop(nextHop);
        if (!_tailStarted && (_fact.Hops.Count == 0 ? _elapsed >= ChargeDuration
            : AppliedHopCount == _fact.Hops.Count))
        {
            _tailStarted = true;
            PlaySound(_fact.Hops.Count == 0 ? BattleAnimationSound.Fizzle : BattleAnimationSound.Tail, -18);
        }
        UpdateCastPose();
        UpdateVisuals();
        UpdateShake();
        if (_elapsed < _endAt) return;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        Cleanup();
    }

    private void RegisterToken(BattleActionUnitSnapshot snapshot)
    {
        if (snapshot == null || _tokens.ContainsKey(snapshot.UnitId)) return;
        var token = _stage.PreparePresentationToken(snapshot);
        if (token == null) return;
        var body = token.TokenBody();
        _tokens.Add(snapshot.UnitId, new TokenVisual
        {
            Token = token, Body = body, Color = token.Modulate,
            BodyColor = body?.SelfModulate ?? Colors.White,
            BodyPosition = body?.Position ?? Vector2.Zero,
            Snapshot = snapshot,
        });
    }

    private void UpdateCastPose()
    {
        if (_source?.Body == null || !GodotObject.IsInstanceValid(_source.Body)) return;
        bool casting = _elapsed < ChargeDuration + 0.17 && _source.Snapshot.IsAlive && !_source.Damaged;
        if (!casting || _castFrames == null) { RestoreCastPose(); return; }
        if (!_posing)
        {
            _stage.SetPresentationAttackFacing(_source.Token, _source.Snapshot, _castFacing);
            _standingTexture = _source.Body.Texture;
            _standingScale = _source.Body.Scale;
            _standingPosition = _source.Body.Position;
            if (_source.Token.TokenDecoration() is { } decoration)
            {
                _leftFoot = decoration.LeftFootContact; _rightFoot = decoration.RightFootContact;
            }
            _source.BodyPosition = _standingPosition;
            _posing = true;
        }
        double release = _elapsed - ChargeDuration;
        double preparation = _elapsed / ChargeDuration * 0.22;
        BattleUnitAttackPose pose = preparation < 0.03 ? BattleUnitAttackPose.Guard
            : preparation < 0.075 ? BattleUnitAttackPose.Raise
            : preparation < 0.17 ? BattleUnitAttackPose.Backswing
            : preparation < 0.205 ? BattleUnitAttackPose.Swing
            : release < 0.05 ? BattleUnitAttackPose.Contact
            : release < 0.09 ? BattleUnitAttackPose.FollowThrough
            : release < 0.13 ? BattleUnitAttackPose.Retract : BattleUnitAttackPose.Recover;
        if (_fact.Hops.Count == 0 && release >= 0) pose = BattleUnitAttackPose.Recover;
        _stage.SetPresentationAttackFrame(_source.Token, _castFrames, pose, _standingScale);
        if (_elapsed < ChargeDuration)
        {
            if (GodotObject.IsInstanceValid(_charge)) _charge.Position = CastFocus();
            if (GodotObject.IsInstanceValid(_chargeGlow)) _chargeGlow.Position = CastFocus();
        }
    }

    private Vector2 CastFocus() => _castFrames != null && _stage.PresentationCastPoint(_source.Token) is { } point
        ? point : BodyCenter(_source.Snapshot);

    private void RestoreCastPose()
    {
        if (!_posing) return;
        _posing = false;
        if (_source?.Body == null || !GodotObject.IsInstanceValid(_source.Body)) return;
        _source.Body.Texture = _standingTexture;
        _source.Body.Scale = _standingScale;
        _source.Body.Position = _standingPosition;
        if (_source.Token.TokenDecoration() is { } decoration)
        {
            decoration.LeftFootContact = _leftFoot; decoration.RightFootContact = _rightFoot;
            decoration.QueueRedraw();
        }
        _stage.SetPresentationPose(_source.Token, _source.Snapshot);
        _source.BodyPosition = _source.Body.Position;
    }

    private void BeginHop(int index)
    {
        CurrentHopIndex = index;
        var hop = _fact.Hops[index];
        ApplyParticipants(BattlePresentationCheckpointKind.BeforeContact, index);
        SetBeforeHop(hop.Origin);
        SetBeforeHop(hop.TargetBefore);
        UpdateCastPose();
        Vector2 from = index == 0 ? CastFocus() : BodyCenter(hop.Origin);
        if (index == 0) FirstArcOrigin = from;
        Vector2 to = BodyCenter(hop.TargetBefore);
        Vector2 endCoord = hop.TargetCoord;
        if (hop.Blocked && hop.BlockedCoord is Vector2 blocked)
        {
            Vector2 ray = (Vector2)hop.TargetCoord - hop.OriginCoord;
            float blockedT = ray.LengthSquared() < 0.001f ? 0.5f
                : Math.Clamp((blocked - hop.OriginCoord).Dot(ray) / ray.LengthSquared(), 0, 1);
            // Keep the cast ray's elevation at the actual barrier intersection.
            to = from.Lerp(to, blockedT);
            endCoord = blocked;
        }
        AddArc(from, to, hop.OriginCoord, endCoord, index);
        if (hop.OriginWasConductive)
            AddEffect(BattleLightningEffectKind.Discharge, from, Depth(hop.Origin) + 1,
                StartTime(index), FlightDuration, index + 5);
        PlaySound(BattleAnimationSound.Arc, index == 0 ? -11 : -13, 1 + Math.Min(0.12f, index * 0.018f));
    }

    private void SetBeforeHop(BattleActionUnitSnapshot snapshot)
    {
        if (snapshot == null || !_tokens.TryGetValue(snapshot.UnitId, out var visual)) return;
        if (visual == _source) RestoreCastPose();
        if (visual.Body != null) visual.Body.Position = visual.BodyPosition;
        _stage.SetPresentationPose(visual.Token, snapshot);
        _stage.SetPresentationHealth(visual.Token, snapshot);
        if (visual.Body != null) visual.BodyPosition = visual.Body.Position;
        visual.Snapshot = snapshot;
        // A killed conductor still supplies the captured next-hop origin while fading out.
        if (!visual.Died) visual.Token.Visible = snapshot.IsAlive;
    }

    private void ApplyImpact(int index)
    {
        var hop = _fact.Hops[index];
        AppliedHopCount++;
        double at = ImpactTime(index);
        ApplyParticipants(BattlePresentationCheckpointKind.Contact, index,
            hop.Blocked ? default : hop.TargetBefore.UnitId);
        if (hop.Blocked)
        {
            Vector2 from = index == 0 ? FirstArcOrigin ?? BodyCenter(hop.Origin) : BodyCenter(hop.Origin);
            Vector2 to = BodyCenter(hop.TargetBefore);
            Vector2 ray = (Vector2)hop.TargetCoord - hop.OriginCoord;
            Vector2 coord = hop.BlockedCoord ?? (Vector2)hop.TargetCoord;
            float t = ray.LengthSquared() < 0.001f ? 0.5f
                : Math.Clamp((coord - hop.OriginCoord).Dot(ray) / ray.LengthSquared(), 0, 1);
            Vector2 contact = from.Lerp(to, t);
            _stage.PresentBarrierContact(hop.BarrierContact, contact);
            AddEffect(BattleLightningEffectKind.Blocked, contact, _stage.PresentationDepth(coord) + 1,
                at, RecoveryDuration, index, true);
            AddCaption("阻断", contact, _stage.PresentationDepth(coord) + 2, at, true);
            PlaySound(BattleAnimationSound.Blocked, -15);
            return;
        }
        if (!_tokens.TryGetValue(hop.TargetBefore.UnitId, out var target)) return;
        var after = hop.TargetAtImpact ?? hop.TargetBefore;
        if (target == _source) RestoreCastPose();
        if (target.Body != null) target.Body.Position = target.BodyPosition;
        _stage.SetPresentationPose(target.Token, after);
        _stage.SetPresentationHealth(target.Token, after);
        if (target.Body != null) target.BodyPosition = target.Body.Position;
        target.Snapshot = after;
        if (target.ImpactAt < 0) _impacts.Add(target);
        target.ImpactAt = at;
        target.Died = !after.IsAlive;
        target.Damaged = hop.Damage > 0;
        Vector2 point = BodyCenter(after);
        Vector2 incoming = point - (index == 0 ? FirstArcOrigin ?? BodyCenter(hop.Origin) : BodyCenter(hop.Origin));
        target.Recoil = incoming.Normalized() * _stage.PresentationTileWidth * (target.Damaged ? 0.035f : 0);
        if (index == 0)
        {
            _hitStop.Hold(FirstHitStop);
            _shakeFeedback.Start(_wallElapsed, _stage.PresentationTileWidth * 0.009f * _profile.ShakeScale,
                BattlePresentationShake.ChainImpact);
        }
        AddEffect(BattleLightningEffectKind.Impact, point, target.Token.ZIndex + 1,
            at, 0.18, index, hop.ShieldAbsorbed > 0);
        AddEffect(BattleLightningEffectKind.Glow, point, target.Token.ZIndex + 1,
            at, 0.12, index + 11, additive: true);
        Vector2 ground = _stage.PresentationPosition(after) + _stage.PresentationGroundBias;
        AddEffect(BattleLightningEffectKind.GroundGlow, ground, target.Token.ZIndex - 1,
            at, 0.14, index, additive: true, basis: GroundBasis(after));
        if (hop.ShockApplied)
            AddEffect(BattleLightningEffectKind.Shock, point, target.Token.ZIndex + 1,
                at, RecoveryDuration, index + 2);
        string caption = hop.Damage > 0 ? $"−{hop.Damage}" : hop.ShieldAbsorbed > 0
            ? $"护盾 −{hop.ShieldAbsorbed}" : "0";
        var details = new List<string>();
        if (hop.Damage > 0 && hop.ShieldAbsorbed > 0) details.Add($"护盾 −{hop.ShieldAbsorbed}");
        if (hop.SaveSucceeded) details.Add("豁免");
        if (hop.ShockApplied) details.Add("感电");
        // 短暂飘字允许覆盖邻格人物；不为此增加跨单位避让。
        var label = AddTemporary(BattleDamageCaption.Create($"ChainLightningCaption_{_nextNodeId++}",
            caption, _stage.PresentationCaptionAnchor(target.Token), string.Join("  ", details), hop.DamagePresentation));
        _captions.Add(new(label, Vector2.Zero, at));
        PlaySound(BattleAnimationSound.Impact, index == 0 ? -12 : -15, 1 + Math.Min(0.08f, index * 0.012f));
    }

    private void UpdateVisuals()
    {
        bool contactBeat = AppliedHopCount > 0 && _elapsed - ImpactTime(AppliedHopCount - 1) < 0.035;
        Stage = _elapsed < ChargeDuration ? BattleActionPresentationStage.Anticipation
            : contactBeat ? BattleActionPresentationStage.Impact
            : AppliedHopCount >= _fact.Hops.Count ? BattleActionPresentationStage.Recovery
            : BattleActionPresentationStage.Strike;
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            var effect = _effects[i];
            if (_elapsed >= effect.Start + effect.Duration)
            {
                if (effect.Effect == _charge) _charge = null;
                if (effect.Effect == _chargeGlow) _chargeGlow = null;
                FreeTemporary(effect.Effect);
                _effects.RemoveAt(i);
                continue;
            }
            float progress = (float)Math.Clamp((_elapsed - effect.Start) / effect.Duration, 0, 1);
            float reveal = effect.Travel > 0 ? (float)Math.Clamp((_elapsed - effect.Start) / effect.Travel, 0, 1) : 1;
            effect.Effect.Seek(progress, reveal);
        }
        for (int i = _captions.Count - 1; i >= 0; i--)
        {
            var caption = _captions[i];
            float age = (float)Math.Clamp((_elapsed - caption.Start) / RecoveryDuration, 0, 1);
            if (age >= 1)
            {
                FreeTemporary(caption.Label);
                _captions.RemoveAt(i);
                continue;
            }
            if (caption.Label is BattleDamageCaption damage) damage.Seek(age);
            else
            {
                caption.Label.Position = caption.Position + new Vector2(-125, -52 - age * 28);
                caption.Label.Modulate = new Color(1, 1, 1, 1 - Math.Max(0, (age - 0.58f) / 0.42f));
            }
        }
        _resources.ReapAudio();
        for (int i = _impacts.Count - 1; i >= 0; i--)
        {
            var visual = _impacts[i];
            float age = (float)Math.Clamp((_elapsed - visual.ImpactAt) / RecoveryDuration, 0, 1);
            if (visual.Body != null && GodotObject.IsInstanceValid(visual.Body) && !(visual == _source && _posing))
            {
                float flash = Math.Max(0, 1 - age * 4);
                visual.Body.SelfModulate = visual.Damaged
                    ? visual.BodyColor.Lerp(new Color(1.65f, 1.95f, 2.15f), flash * 0.70f) : visual.BodyColor;
                float recoil = MathF.Exp(-age * 7) * MathF.Cos(age * MathF.PI * 5);
                visual.Body.Position = visual.BodyPosition + visual.Recoil * recoil;
            }
            if (visual.Died)
                visual.Token.Modulate = visual.Color with { A = visual.Color.A * (1 - age) };
            if (age >= 1)
            {
                if (visual.Died) visual.Token.Visible = false;
                visual.ImpactAt = -1;
                _impacts.RemoveAt(i);
            }
        }
    }

    private Transform2D GroundBasis(BattleActionUnitSnapshot unit)
    {
        Vector2 origin = _stage.PresentationGroundPosition(unit.Anchor, unit.Height);
        return new Transform2D(_stage.PresentationGroundPosition(unit.Anchor + Vector2I.Right, unit.Height) - origin,
            _stage.PresentationGroundPosition(unit.Anchor + Vector2I.Down, unit.Height) - origin, Vector2.Zero);
    }

    private void UpdateShake() => _shakeFeedback.Update(_wallElapsed);

    private void AddArc(Vector2 from, Vector2 to, Vector2 originCoord, Vector2 endCoord, int hopIndex)
    {
        // Split visual geometry across the board's existing diagonal depth bands.
        // This is interpolation of the recorded ray, never a new gameplay path query.
        int pieces = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(endCoord.X - originCoord.X),
            Math.Abs(endCoord.Y - originCoord.Y)) * 2));
        for (int part = 0; part < pieces; part++)
        {
            float start = (float)part / pieces;
            float end = (float)(part + 1) / pieces;
            var effect = AddTemporary(new BattleLightningEffect
            {
                Name = $"ChainLightningArc_{hopIndex}_{part}",
                ZIndex = _stage.PresentationDepth(originCoord.Lerp(endCoord, (start + end) * 0.5f)) + 1,
                SelfModulate = _profile.EffectTint,
            });
            effect.ConfigureArc(from, to, _stage.PresentationTileWidth * _profile.EffectScale, hopIndex + 1, start, end);
            _effects.Add(new(effect, StartTime(hopIndex), FlightDuration + 0.15, FlightDuration));
        }
    }

    private BattleLightningEffect AddEffect(BattleLightningEffectKind kind, Vector2 position, int depth,
        double start, double duration, int seed = 0, bool shield = false, bool additive = false, Transform2D? basis = null)
    {
        var effect = AddTemporary(new BattleLightningEffect
        {
            Name = $"ChainLightning{kind}_{_nextNodeId++}", Position = position, ZIndex = depth,
            Material = additive ? _additive : null,
            SelfModulate = _profile.EffectTint,
        });
        effect.Configure(kind, _stage.PresentationTileWidth * _profile.EffectScale, seed, shield, basis);
        _effects.Add(new(effect, start, duration));
        return effect;
    }

    private void AddCaption(string text, Vector2 position, int depth, double at, bool shield)
    {
        var label = AddTemporary(new Label
        {
            Name = $"ChainLightningCaption_{_nextNodeId++}", Text = text, Size = new Vector2(250, 70),
            HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = depth,
        });
        label.AddThemeFontSizeOverride("font_size", 23);
        label.AddThemeColorOverride("font_color", shield ? new Color(0.55f, 0.86f, 1) : new Color(0.93f, 0.97f, 1));
        label.AddThemeColorOverride("font_outline_color", new Color(0.025f, 0.05f, 0.12f));
        label.AddThemeConstantOverride("outline_size", 5);
        _captions.Add(new(label, position, at));
    }

    private Vector2 BodyCenter(BattleActionUnitSnapshot unit)
    {
        if (unit == null) return Vector2.Zero;
        Vector2 center = _stage.PresentationGroundBias;
        if (_tokens.TryGetValue(unit.UnitId, out var visual))
        {
            center = _stage.PresentationBodyCenter(visual.Token);
            if (visual.Body != null) center += visual.BodyPosition - visual.Body.Position;
        }
        return _stage.PresentationPosition(unit) + center;
    }

    private int Depth(BattleActionUnitSnapshot unit) => _tokens.TryGetValue(unit.UnitId, out var visual)
        ? visual.Token.ZIndex : _stage.PresentationDepth(unit.Anchor);

    // Accelerate into the chain, then keep every remaining real hop at a readable beat.
    private double StartTime(int index) => ChargeDuration + ((index > 0 ? 0.11 : 0)
        + (index > 1 ? 0.095 : 0) + Math.Max(0, index - 2) * 0.08) * _profile.FlightTimeScale;
    private double ImpactTime(int index) => StartTime(index) + FlightDuration;

    private T AddTemporary<T>(T node) where T : Node => _resources.Add(node);

    private void PlaySound(BattleAnimationSound cue, float volume, float pitch = 1) => _resources.Play(cue, volume, pitch);

    private void FreeTemporary(Node node) => _resources.Free(node);

    private void Cleanup()
    {
        if (_cleaned) return;
        _cleaned = true;
        RestoreCastPose();
        _shakeFeedback.Dispose();
        foreach (var visual in _tokens.Values)
        {
            if (GodotObject.IsInstanceValid(visual.Token)) visual.Token.Modulate = visual.Color;
            if (visual.Body != null && GodotObject.IsInstanceValid(visual.Body))
            {
                visual.Body.Position = visual.BodyPosition;
                visual.Body.SelfModulate = visual.BodyColor;
            }
        }
        if (_fact != null)
        {
            foreach (var unit in _fact.UnitsAfter) RestoreFinal(unit);
            RestoreFinal(_fact.SourceAfter);
            ApplyParticipants(BattlePresentationCheckpointKind.Terminal, final: true);
        }
        _resources?.Dispose();
        _effects.Clear();
        _captions.Clear();
        _impacts.Clear();
        _charge = _chargeGlow = null;
        _additive = null;
        _resources = null;
    }

    private void RestoreFinal(BattleActionUnitSnapshot unit)
    {
        if (unit == null || !_tokens.TryGetValue(unit.UnitId, out var visual)
            || !GodotObject.IsInstanceValid(visual.Token)) return;
        _stage.SetPresentationPose(visual.Token, unit);
        _stage.SetPresentationHealth(visual.Token, unit);
        visual.Token.Visible = unit.IsAlive;
    }

    private void ApplyParticipants(BattlePresentationCheckpointKind kind, int index = 0,
        StringName contactTarget = default, bool final = false)
    {
        if (_fact.Participants == null) return;
        foreach (var unit in _fact.Participants.At(kind, index))
        {
            if (unit.UnitId == contactTarget) continue;
            RegisterToken(unit);
            if (!_tokens.TryGetValue(unit.UnitId, out var visual)) continue;
            if (visual == _source) RestoreCastPose();
            if (visual.Body != null) visual.Body.Position = visual.BodyPosition;
            _stage.SetPresentationPose(visual.Token, unit);
            _stage.SetPresentationHealth(visual.Token, unit);
            if (visual.Body != null) visual.BodyPosition = visual.Body.Position;
            visual.Snapshot = unit;
            // A later reaction may revive a previous conductor. Retire its old fade
            // before UpdateVisuals gets another chance to hide that living token.
            if (unit.IsAlive && visual.Died)
            {
                visual.Died = false;
                visual.ImpactAt = -1;
                _impacts.Remove(visual);
                visual.Token.Modulate = visual.Color;
            }
            if (final || unit.IsAlive || !visual.Died) visual.Token.Visible = unit.IsAlive;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        Cleanup();
    }
}
