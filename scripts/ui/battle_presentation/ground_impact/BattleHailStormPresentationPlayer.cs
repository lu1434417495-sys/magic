using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Decorative stones share one committed ground contact. This player never
// derives range, saves, damage, status application, or barrier clipping.
internal sealed class BattleHailStormPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleHailStormEffect> _ground = new();
    private readonly List<BattleHailStormEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleHailStormEffect _casterEffect;
    private readonly BattleHailStormCanopy _canopy;
    private NativeLeaseScope _canopyLease;
    private ShaderMaterial _canopyMaterial;
    private readonly Vector2 _castDirection;
    private readonly double _releaseAt, _contactAt, _endAt;
    private double _elapsed;
    private bool _released, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesAttackPoses => _frames != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }
    internal int GroundEffectCount => _ground.Count;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();

    internal BattleHailStormPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.HailStorm
            || profile.Template != BattleAnimationTemplateKind.HailStorm)
            throw new ArgumentException("Hail storm requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "HailStorm");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (var before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Hail storm caster has no presentation token.");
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
        _frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);

        Vector2 sourceCenter = new(fact.SourceBefore.Anchor.X + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        Vector2 sourceGround = stage.PresentationGroundPosition(sourceCenter, fact.SourceBefore.Height);
        Vector2 targetGround = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        _castDirection = (targetGround - sourceGround).Normalized();
        if (_castDirection == Vector2.Zero) _castDirection = Vector2.Right;

        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .62 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.15f);
        if (fact.Released)
        {
            foreach (var cell in fact.AllowedCells)
            {
                BattleHailStormEffect effect = AddEffect(BattleHailStormEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 3,
                    cell.Coord.X * 73 + cell.Coord.Y * 131, width,
                    $"HailStormCell{cell.Coord.X}_{cell.Coord.Y}");
                effect.ConfigureRainBand(cell.Coord - fact.TargetCoord);
                _ground.Add(effect);
                _visualCells.Add(cell.Coord);
            }
            if (fact.AllowedCells.Count > 0)
            {
                Vector2[] groundPoints = fact.AllowedCells.Select(cell =>
                    stage.PresentationGroundPosition(cell.Coord, cell.Height)).ToArray();
                Vector2 minimum = new(groundPoints.Min(point => point.X), groundPoints.Min(point => point.Y));
                Vector2 maximum = new(groundPoints.Max(point => point.X), groundPoints.Max(point => point.Y));
                _canopyLease = new NativeLeaseScope(nameof(BattleHailStormPresentationPlayer), LifetimeDomain.SceneTree);
                _canopyMaterial = _canopyLease.Own(new ShaderMaterial
                {
                    Shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                        "res://assets/shaders/battle_hail_cloud.gdshader"),
                }, "shared hail canopy");
                _canopy = _resources.Add(new BattleHailStormCanopy
                {
                    Name = "HailStormCanopy",
                    Position = new Vector2((minimum.X + maximum.X) * .5f,
                        minimum.Y - stage.PresentationTileWidth * 1.22f),
                    ZIndex = stage.PresentationDepth(fact.TargetCoord) + 5,
                    Material = _canopyMaterial,
                });
                _canopy.Configure(new Vector2(maximum.X - minimum.X + stage.PresentationTileWidth * .90f,
                    stage.PresentationTileWidth * 1.35f));
            }
            var seenBarriers = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (var contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barrierEffects.Add(AddEffect(BattleHailStormEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113, width,
                    $"HailStormBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleHailStormEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 917, stage.PresentationTileWidth * profile.EffectScale,
            "HailStormCaster");
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -5);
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

    private BattleHailStormEffect AddEffect(BattleHailStormEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name)
    {
        var effect = _resources.Add(new BattleHailStormEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleHailStormEffectKind.Caster ? _resources.AdditiveMaterial : null,
        });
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
            _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle, -5);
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
                float recoil = MathF.Sin(Math.Min(1, p * 3.4f) * MathF.PI);
                unit.Pose.LeanAroundFeet(new Vector2(_castDirection.X * .18f, 1).Normalized(),
                    recoil * .032f, recoil * .014f, _stage.PresentationTileWidth,
                    _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(.72f, 1.12f, 1.24f), recoil * .48f);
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
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .28 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .72 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .13 ? BattleUnitAttackPose.Contact
            : afterRelease < .32 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .50 ? BattleUnitAttackPose.Retract
            : afterRelease < .68 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X, -1).Normalized(),
                -.065f * cast, .022f * cast, _stage.PresentationTileWidth,
                _stage.PresentationBodyCenter(_source.Token));
        }
        _casterEffect.Position = _stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        float gather = Progress(0, _releaseAt);
        float fall = Progress(_releaseAt, _contactAt);
        float impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _casterEffect.Seek((float)_elapsed, gather, _released && _fact.Released,
            fall, ImpactApplied, impact, fade);
        if (_canopyMaterial != null)
        {
            _canopyMaterial.SetShaderParameter("elapsed", (float)_elapsed);
            _canopyMaterial.SetShaderParameter("formation", gather);
            _canopyMaterial.SetShaderParameter("fall", fall);
            _canopyMaterial.SetShaderParameter("contact", ImpactApplied ? impact : 0f);
            _canopyMaterial.SetShaderParameter("released", ImpactApplied);
        }
        foreach (var effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, fall, ImpactApplied, impact, fade);
        foreach (var effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, _released, fall, ImpactApplied, impact, fade);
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
            if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
            bool slowVisible = !missed && hit.AppliedStatusIds.Contains((StringName)"slow")
                && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(status => status.StatusId == "slow") == true;
            if (slowVisible) details.Add("减速");
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"HailStormResult{unit.Before.UnitId}",
                label, _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (var barrier in _fact.BarrierContacts.DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create($"HailStormBarrier{barrier.BarrierId}",
                "阻断", _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -4);
        if (!blocked)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * .014f * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.14, 172, 139, .2f, 1.1f, .48f));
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
        if (GodotObject.IsInstanceValid(_canopy)) _canopy.Material = null;
        _resources.Dispose();
        _canopyMaterial = null;
        _canopyLease?.Dispose();
        _canopyLease = null;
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

// One organic overhead mass, owned and seeked by the cast rather than tiled.
internal partial class BattleHailStormCanopy : Node2D
{
    private Vector2 _size;
    internal void Configure(Vector2 size)
    {
        _size = size;
        if (Material is ShaderMaterial material) material.SetShaderParameter("cloud_size", size);
        QueueRedraw();
    }
    public override void _Draw()
    {
        Vector2 half = _size * .5f;
        DrawPolygon(new[] { -half, new Vector2(half.X, -half.Y), half, new Vector2(-half.X, half.Y) },
            new[] { Colors.White }, new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down });
    }
}
