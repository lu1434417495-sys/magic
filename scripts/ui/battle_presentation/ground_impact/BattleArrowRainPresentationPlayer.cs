using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A rain of decorative shafts shares one committed ground contact. This player
// never derives target rolls, damage, affected cells, or barrier clipping.
internal sealed class BattleArrowRainPresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class UnitVisual
    {
        internal Node2D Token;
        internal BattlePresentationBodyPose Pose;
        internal Color Color;
        internal BattleActionUnitSnapshot Before, Impact, After;
        internal BattleGroundImpactTarget Result;
        internal BattleDamageCaption Caption;
    }

    private readonly IBattlePresentationStage _stage;
    private readonly BattleGroundImpactPresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationShake _shake;
    private readonly Dictionary<StringName, UnitVisual> _units = new();
    private readonly List<BattleArrowRainEffect> _ground = new();
    private readonly List<BattleArrowRainEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleArrowRainEffect _launch;
    private readonly Vector2 _castDirection, _fallDirection;
    private readonly double _releaseAt, _contactAt, _endAt;
    private double _elapsed;
    private bool _released, _launchOriginFrozen, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesAttackPoses => _frames != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();

    internal BattleArrowRainPresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.ArrowRain
            || profile.Template != BattleAnimationTemplateKind.ArrowRain)
            throw new ArgumentException("Arrow rain requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "ArrowRain");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (var before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Arrow rain archer has no presentation token.");
        foreach (var after in fact.UnitsAfter)
            if (_units.TryGetValue(after.UnitId, out var unit)) unit.After = after;
        foreach (var impact in fact.UnitsAtImpact ?? fact.UnitsAfter)
            if (_units.TryGetValue(impact.UnitId, out var unit)) unit.Impact = impact;
        foreach (var result in fact.Targets)
            if (_units.TryGetValue(result.TargetBefore.UnitId, out var unit)) unit.Result = result;
        _source.After = fact.SourceAfter;

        Vector2I castVector = fact.TargetCoord * 2 - (fact.SourceBefore.Anchor * 2
            + fact.SourceBefore.Footprint - Vector2I.One);
        CastFacing = BattleFacingRules.FaceVector(castVector, fact.SourceBefore.Facing);
        stage.SetPresentationAttackFacing(_source.Token, fact.SourceBefore, CastFacing);
        _source.Pose.Capture();
        BattleUnitAttackFrames frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);
        if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.ProjectilePoint != Vector2.Zero) _frames = frames;

        Vector2 sourceCellCenter = new(fact.SourceBefore.Anchor.X + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        Vector2 sourceGround = stage.PresentationGroundPosition(sourceCellCenter, fact.SourceBefore.Height);
        Vector2 targetGround = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        _castDirection = (targetGround - sourceGround).Normalized();
        if (_castDirection == Vector2.Zero) _castDirection = Vector2.Right;
        float slant = Math.Abs(_castDirection.X) > .12f ? Math.Sign(_castDirection.X) : Math.Sign(_castDirection.Y);
        if (slant == 0) slant = 1;
        _fallDirection = new Vector2(slant * .28f, 1).Normalized();

        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .58 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.15f);
        if (fact.Released)
        {
            foreach (var cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleArrowRainEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 73 + cell.Coord.Y * 131, width,
                    $"ArrowRainCell{cell.Coord.X}_{cell.Coord.Y}"));
                _visualCells.Add(cell.Coord);
            }
            var seenBarriers = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (var contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barrierEffects.Add(AddEffect(BattleArrowRainEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 3,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113, width,
                    $"ArrowRainBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _launch = AddEffect(BattleArrowRainEffectKind.Launch, ProjectilePoint(), _source.Token.ZIndex + 3,
            917, stage.PresentationTileWidth * profile.EffectScale, "ArrowRainLaunch");
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -8);
        UpdateVisuals();
    }

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        Node2D token = _stage.PreparePresentationToken(snapshot);
        if (token != null)
            _units.Add(snapshot.UnitId, new UnitVisual { Token = token, Before = snapshot, Impact = snapshot,
                After = snapshot, Pose = new(token, _stage.PresentationGroundBias), Color = token.Modulate });
    }

    private BattleArrowRainEffect AddEffect(BattleArrowRainEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name)
    {
        var effect = _resources.Add(new BattleArrowRainEffect { Name = name, Position = position, ZIndex = depth });
        effect.Configure(kind, width, _profile.EffectTint, seed, _castDirection);
        return effect;
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle, -7);
        }
        if (_fact.Released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        UpdateVisuals();
        float p = Progress(_contactAt, _endAt);
        foreach (var unit in _units.Values)
        {
            if (!ImpactApplied || !GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Caption?.Seek(p);
            if (unit == _source) continue;
            unit.Pose.Restore();
            bool struck = unit.Result is { } result && (!result.HasAttackRoll || result.Hit)
                && (result.Damage > 0 || result.ShieldAbsorbed > 0 || result.AppliedStatusIds.Count > 0);
            if (struck)
            {
                float recoil = MathF.Sin(Math.Min(1, p * 3.2f) * MathF.PI);
                unit.Pose.LeanAroundFeet(_fallDirection, recoil * .035f, recoil * .018f,
                    _stage.PresentationTileWidth, _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(1.18f, .88f, .61f), recoil * .47f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color, Math.Clamp(p * 1.45f, 0, 1));
            }
        }
        foreach (var caption in _barrierCaptions) caption.Seek(p);
        _shake.Update(_elapsed);
        _resources.ReapAudio();
        Stage = _elapsed < _releaseAt ? BattleActionPresentationStage.Anticipation
            : _elapsed < _contactAt ? BattleActionPresentationStage.Strike
            : _elapsed < _contactAt + _profile.ImpactHoldSeconds ? BattleActionPresentationStage.Impact
            : BattleActionPresentationStage.Recovery;
        if (_elapsed >= _endAt) Dispose();
    }

    private void UpdateVisuals()
    {
        _source.Pose.Restore();
        double afterRelease = _elapsed - _releaseAt;
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .20 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .64 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .09 ? BattleUnitAttackPose.Contact
            : afterRelease < .22 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .38 ? BattleUnitAttackPose.Retract
            : afterRelease < .54 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float draw = Progress(0, _releaseAt) * (1 - Progress(_releaseAt, _releaseAt + .24));
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X, -1).Normalized(), -.055f * draw,
                .018f * draw, _stage.PresentationTileWidth, _stage.PresentationBodyCenter(_source.Token));
        }
        if (!_launchOriginFrozen)
        {
            // The first released sample is still the authored Contact frame. Freeze
            // its projectile socket so the airborne volley does not follow recovery.
            _launch.Position = ProjectilePoint();
            if (_released) _launchOriginFrozen = true;
        }
        float gather = Progress(0, _releaseAt);
        float flight = Progress(_releaseAt, _contactAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _launch.Seek((float)_elapsed, gather, _released && _fact.Released, flight, ImpactApplied, fade);
        foreach (var effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, flight, ImpactApplied, fade);
        foreach (var effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, _released, flight, ImpactApplied, fade);
    }

    private Vector2 ProjectilePoint()
    {
        if (_source.Token.TokenBody() is { Texture: BattleUnitSpriteTexture art } body
            && art.ProjectilePoint != Vector2.Zero)
            return _source.Token.Transform * (body.Transform * (art.ProjectilePoint - art.GetSize() * .5f));
        return _source.Token.Position + _stage.PresentationBodyCenter(_source.Token)
            + new Vector2(_castDirection.X, -1).Normalized() * _stage.PresentationTileWidth * .08f;
    }

    private void ApplyImpact()
    {
        foreach (var contact in _fact.BarrierInteractions) _stage.PresentBarrierContact(contact);
        ImpactApplied = true;
        foreach (var unit in _units.Values)
        {
            unit.Pose.Restore();
            _stage.SetPresentationPose(unit.Token, unit.Impact);
            _stage.SetPresentationHealth(unit.Token, unit.Impact);
            unit.Token.Visible = unit.Impact.IsAlive || unit.Before.IsAlive;
            unit.Pose.Capture();
        }
        // Preserve capture order and publish one result for each committed target.
        foreach (var hit in _fact.Targets)
        {
            if (!_units.TryGetValue(hit.TargetBefore.UnitId, out var unit)) continue;
            AppliedUnitCount++;
            bool missed = hit.HasAttackRoll && !hit.Hit;
            string label = missed ? "未命中"
                : hit.Damage > 0 ? $"−{hit.Damage}"
                : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
                : hit.Immune ? "免疫" : "抵消";
            var details = new List<string>();
            if (!missed && hit.Critical) details.Add("暴击");
            if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0)
                details.Add($"护盾 −{hit.ShieldAbsorbed}");
            if (hit.DamageSaveSucceeded) details.Add("豁免成功");
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"ArrowRainResult{unit.Before.UnitId}",
                label, _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (var barrier in _fact.BarrierContacts.DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create($"ArrowRainBarrier{barrier.BarrierId}",
                "阻断", _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                - new Vector2(0, _stage.PresentationTileWidth * .16f)
                - _castDirection * _stage.PresentationTileWidth * .6f)));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -7);
        if (!blocked)
        {
            bool critical = _fact.Targets.Any(target => target.HasAttackRoll && target.Hit && target.Critical);
            _shake.Start(_elapsed, _stage.PresentationTileWidth * (critical ? .016f : .011f) * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.12, 170, 137, .2f, 1.1f, .44f));
        }
    }

    private float Progress(double start, double end) =>
        (float)Math.Clamp((_elapsed - start) / Math.Max(.001, end - start), 0, 1);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        _shake.Dispose();
        _resources.Dispose();
        foreach (var unit in _units.Values)
        {
            if (!GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Pose.Restore();
            unit.Token.Modulate = unit.Color;
            _stage.SetPresentationPose(unit.Token, unit.After);
            _stage.SetPresentationHealth(unit.Token, unit.After);
            unit.Token.Visible = unit.After.IsAlive;
        }
    }
}
