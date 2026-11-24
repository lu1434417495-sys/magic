using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The plasma consumes detached ground-impact facts. It never derives range,
// saves, damage, statuses, persistence, or barrier clipping.
internal sealed class BattleBallLightningPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleBallLightningEffect> _ground = new();
    private readonly List<BattleBallLightningEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleBallLightningEffect _casterEffect;
    private readonly BattleBallLightningEffect _projectileEffect;
    private readonly Vector2 _castDirection;
    private readonly Vector2 _sourceGround, _targetGround;
    private Vector2 _projectileLaunchPoint;
    private bool _projectileLaunchCaptured;
    private readonly double _releaseAt, _contactAt, _endAt;
    private NativeLeaseScope _plasmaLease;
    private Shader _plasmaShader;
    private double _elapsed;
    private bool _released, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesAttackPoses => _frames != null;
    internal bool UsesPlasmaShader => _plasmaShader != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }
    internal int GroundEffectCount => _ground.Count;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();
    internal bool ProjectileLaunchCaptured => _projectileLaunchCaptured;
    internal Vector2 ProjectileLaunchPoint => _projectileLaunchPoint;

    internal BattleBallLightningPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.BallLightning
            || profile.Template != BattleAnimationTemplateKind.BallLightning)
            throw new ArgumentException("Ball lightning requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "BallLightning");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Ball lightning caster has no presentation token.");
        foreach (BattleActionUnitSnapshot after in fact.UnitsAfter)
            if (_units.TryGetValue(after.UnitId, out UnitVisual unit)) unit.After = after;
        foreach (BattleActionUnitSnapshot impact in fact.UnitsAtImpact ?? fact.UnitsAfter)
            if (_units.TryGetValue(impact.UnitId, out UnitVisual unit)) unit.Impact = impact;
        foreach (BattleGroundImpactTarget result in fact.Targets)
            if (_units.TryGetValue(result.TargetBefore.UnitId, out UnitVisual unit)) unit.Result = result;
        _source.After = fact.SourceAfter;

        Vector2I castVector = fact.TargetCoord * 2 - (fact.SourceBefore.Anchor * 2
            + fact.SourceBefore.Footprint - Vector2I.One);
        CastFacing = BattleFacingRules.FaceVector(castVector, fact.SourceBefore.Facing);
        stage.SetPresentationAttackFacing(_source.Token, fact.SourceBefore, CastFacing);
        _source.Pose.Capture();
        _frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);

        Vector2 sourceCenter = new(fact.SourceBefore.Anchor.X
            + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        _sourceGround = stage.PresentationGroundPosition(sourceCenter, fact.SourceBefore.Height);
        _targetGround = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        _castDirection = (_targetGround - _sourceGround).Normalized();
        if (_castDirection == Vector2.Zero) _castDirection = Vector2.Right;

        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .44 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.14f);
        if (fact.Released)
        {
            _plasmaLease = new NativeLeaseScope(nameof(BattleBallLightningPresentationPlayer),
                LifetimeDomain.SceneTree);
            _plasmaShader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_ball_lightning.gdshader");
        }
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                bool affectedTarget = fact.Targets.Any(target =>
                    cell.Coord.X >= target.TargetBefore.Anchor.X
                    && cell.Coord.Y >= target.TargetBefore.Anchor.Y
                    && cell.Coord.X < target.TargetBefore.Anchor.X + target.TargetBefore.Footprint.X
                    && cell.Coord.Y < target.TargetBefore.Anchor.Y + target.TargetBefore.Footprint.Y);
                float contactIntensity = affectedTarget ? 1f
                    : cell.Coord == fact.TargetCoord ? .34f : 0f;
                _ground.Add(AddEffect(BattleBallLightningEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"BallLightningCell{cell.Coord.X}_{cell.Coord.Y}",
                    intensity: contactIntensity));
                _visualCells.Add(cell.Coord);
            }
            var seenBarriers = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barrierEffects.Add(AddEffect(BattleBallLightningEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"BallLightningBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleBallLightningEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "BallLightningCaster");
        if (fact.Released)
            _projectileEffect = AddEffect(BattleBallLightningEffectKind.Projectile,
                _sourceGround - new Vector2(0, stage.PresentationTileWidth * .16f),
                stage.PresentationDepth(fact.TargetCoord) + 5, 1201,
                stage.PresentationTileWidth * Math.Max(1, profile.EffectScale),
                "BallLightningProjectile",
                CreatePlasmaMaterial("projectile"));
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -7, .82f);
        UpdateVisuals();
    }

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        Node2D token = _stage.PreparePresentationToken(snapshot);
        if (token != null)
            _units.Add(snapshot.UnitId, new UnitVisual
            {
                Token = token, Before = snapshot, Impact = snapshot, After = snapshot,
                Pose = new(token, _stage.PresentationGroundBias), Color = token.Modulate,
            });
    }

    private ShaderMaterial CreatePlasmaMaterial(string label) => _plasmaLease.Own(
        new ShaderMaterial { Shader = _plasmaShader }, $"ball lightning plasma {label}");

    private BattleBallLightningEffect AddEffect(BattleBallLightningEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial plasmaMaterial = null,
        float intensity = 1)
    {
        var effect = _resources.Add(new BattleBallLightningEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind is BattleBallLightningEffectKind.Caster
                or BattleBallLightningEffectKind.Projectile ? _resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, _stage.PresentationTileWidth, _profile.EffectTint,
            seed, _castDirection, position, plasmaMaterial, intensity);
        return effect;
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle,
                -7, .78f);
        }
        if (_fact.Released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        UpdateVisuals();
        float recovery = Progress(_contactAt, _endAt);
        foreach (UnitVisual unit in _units.Values)
        {
            if (!ImpactApplied || !GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Caption?.Seek(recovery);
            if (unit == _source) continue;
            unit.Pose.Restore();
            bool struck = unit.Result is { } result && (!result.HasAttackRoll || result.Hit)
                && (result.Damage > 0 || result.ShieldAbsorbed > 0
                    || result.AppliedStatusIds.Count > 0);
            if (struck)
            {
                float recoil = MathF.Sin(Math.Min(1, recovery * 3.0f) * MathF.PI);
                unit.Pose.LeanAroundFeet(new Vector2(_castDirection.X * .07f, 1).Normalized(),
                    recoil * .021f, recoil * .008f, _stage.PresentationTileWidth,
                    _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose,
                    new Color(.42f, .82f, 1.18f), recoil * .42f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color,
                    Math.Clamp(recovery * 1.24f, 0, 1));
            }
        }
        foreach (BattleDamageCaption caption in _barrierCaptions) caption.Seek(recovery);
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
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .26 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .69 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .11 ? BattleUnitAttackPose.Contact
            : afterRelease < .30 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .51 ? BattleUnitAttackPose.Retract
            : afterRelease < .72 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X, -1).Normalized(),
                -.065f * cast, .019f * cast, _stage.PresentationTileWidth,
                _stage.PresentationBodyCenter(_source.Token));
        }
        if (_fact.Released && _released && !_projectileLaunchCaptured)
        {
            _projectileLaunchPoint = _stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
            _projectileLaunchCaptured = true;
        }
        _casterEffect.Position = _stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        float gather = Progress(0, _releaseAt);
        float travel = Progress(_releaseAt, _contactAt);
        float impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released
            ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _casterEffect.Seek((float)_elapsed, gather, _released && _fact.Released,
            travel, ImpactApplied, impact, fade);
        if (_projectileEffect != null)
        {
            Vector2 endpoint = _targetGround
                - new Vector2(0, _stage.PresentationTileWidth * .16f);
            Vector2 launch = _projectileLaunchCaptured
                ? _projectileLaunchPoint : _projectileEffect.Position;
            float momentum = 1 - MathF.Pow(1 - travel, 1.72f);
            Vector2 tangent = new(-_castDirection.Y, _castDirection.X);
            float side = MathF.Sign(_castDirection.X == 0 ? _castDirection.Y : _castDirection.X);
            Vector2 control = launch.Lerp(endpoint, .46f)
                - new Vector2(0, _stage.PresentationTileWidth * .56f)
                + tangent * side * _stage.PresentationTileWidth * .17f;
            Vector2 first = launch.Lerp(control, momentum);
            Vector2 second = control.Lerp(endpoint, momentum);
            _projectileEffect.Position = first.Lerp(second, momentum);
            _projectileEffect.Seek((float)_elapsed, gather, _released, travel,
                ImpactApplied, impact, fade);
        }
        foreach (BattleBallLightningEffect effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
        foreach (BattleBallLightningEffect effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
    }

    private void ApplyImpact()
    {
        foreach (BattleBarrierPresentation contact in _fact.BarrierInteractions)
            _stage.PresentBarrierContact(contact);
        ImpactApplied = true;
        foreach (UnitVisual unit in _units.Values)
        {
            unit.Pose.Restore();
            _stage.SetPresentationPose(unit.Token, unit.Impact);
            _stage.SetPresentationHealth(unit.Token, unit.Impact);
            unit.Token.Visible = unit.Impact.IsAlive || unit.Before.IsAlive;
            unit.Pose.Capture();
        }
        foreach (BattleGroundImpactTarget hit in _fact.Targets)
        {
            if (!_units.TryGetValue(hit.TargetBefore.UnitId, out UnitVisual unit)) continue;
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
            if (hit.DamageSaveSucceeded)
                details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
            bool shockedVisible = !missed
                && hit.AppliedStatusIds.Contains((StringName)"shocked")
                && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(status =>
                    status.StatusId == "shocked") == true;
            if (shockedVisible) details.Add("感电");
            unit.Caption = _resources.Add(BattleDamageCaption.Create(
                $"BallLightningResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (BattleGroundBarrierContact barrier in _fact.BarrierContacts
            .DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create(
                $"BallLightningBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                    - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact,
            -6, .80f);
        if (!blocked)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * .007f * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.14, 142, 117, .24f, .92f, .38f));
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
        _plasmaShader = null;
        _plasmaLease?.Dispose();
        _plasmaLease = null;
        foreach (UnitVisual unit in _units.Values)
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
