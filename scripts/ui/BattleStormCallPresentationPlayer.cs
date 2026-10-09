using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Decorative lightning branches share one committed ground contact. This player never
// derives range, saves, damage, status application, or barrier clipping.
internal sealed class BattleStormCallPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleStormCallEffect> _ground = new();
    private readonly List<BattleStormCallRangeMarker> _rangeMarkers = new();
    private readonly List<BattleStormCallEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleStormCallEffect _casterEffect;
    private readonly BattleStormCallEffect _trunkEffect;
    private NativeLeaseScope _cloudLease;
    private ShaderMaterial _cloudMaterial;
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

    internal BattleStormCallPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.StormCall
            || profile.Template != BattleAnimationTemplateKind.StormCall)
            throw new ArgumentException("Storm call requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "StormCall");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (var before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Storm call caster has no presentation token.");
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
        _contactAt = _releaseAt + .54 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.15f);
        if (fact.Released)
        {
            BattleGroundImpactCell focusCell = fact.AllowedCells
                .OrderBy(cell => (cell.Coord - fact.TargetCoord).LengthSquared())
                .ThenBy(cell => cell.Coord.Y).ThenBy(cell => cell.Coord.X).FirstOrDefault();
            Vector2 focusGround = focusCell == null ? targetGround
                : stage.PresentationGroundPosition(focusCell.Coord, focusCell.Height);
            Vector2[] groundPoints = fact.AllowedCells.Select(cell =>
                stage.PresentationGroundPosition(cell.Coord, cell.Height)).ToArray();
            float left = groundPoints.Length > 0 ? groundPoints.Min(point => point.X) : targetGround.X;
            float right = groundPoints.Length > 0 ? groundPoints.Max(point => point.X) : targetGround.X;
            float top = groundPoints.Length > 0 ? groundPoints.Min(point => point.Y) : targetGround.Y;
            Vector2 cloudCenter = new((left + right) * .5f, top - width * 1.36f);
            if (groundPoints.Length > 0)
            {
                _cloudLease = new NativeLeaseScope(nameof(BattleStormCallPresentationPlayer), LifetimeDomain.SceneTree);
                _cloudMaterial = _cloudLease.Own(new ShaderMaterial
                {
                    Shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                        "res://assets/shaders/battle_storm_cloud.gdshader"),
                }, "storm cloud volume");
                _cloudMaterial.SetShaderParameter("tear_direction", _castDirection);
                var cloud = _resources.Add(new BattleStormCloudEffect
                {
                    Name = "StormCallCloud", Position = cloudCenter, Material = _cloudMaterial,
                    ZIndex = fact.AllowedCells.Max(cell => stage.PresentationDepth(cell.Coord)) + 5,
                });
                cloud.Configure(new Vector2(Math.Max(width * 2.5f, right - left + width * 1.5f), width * 1.65f));

                Vector2 trunkGround = focusGround;
                Vector2 trunkCloud = new(trunkGround.X + _castDirection.X * width * .08f,
                    cloudCenter.Y + width * .14f);
                _trunkEffect = AddEffect(BattleStormCallEffectKind.Trunk,
                    trunkGround, stage.PresentationDepth(focusCell.Coord) + 4,
                    1423, width * 1.08f, "StormCallTrunk", trunkCloud - trunkGround);

                var allowedCoords = fact.AllowedCells.Select(cell => cell.Coord).ToHashSet();
                foreach (BattleGroundImpactCell cell in fact.AllowedCells)
                {
                    bool boundary = !allowedCoords.Contains(cell.Coord + Vector2I.Left)
                        || !allowedCoords.Contains(cell.Coord + Vector2I.Right)
                        || !allowedCoords.Contains(cell.Coord + Vector2I.Up)
                        || !allowedCoords.Contains(cell.Coord + Vector2I.Down);
                    if (!boundary) continue;
                    var marker = _resources.Add(new BattleStormCallRangeMarker
                    {
                        Name = $"StormCallRange{cell.Coord.X}_{cell.Coord.Y}",
                        Position = stage.PresentationGroundPosition(cell.Coord, cell.Height),
                        ZIndex = stage.PresentationDepth(cell.Coord) - 1,
                    });
                    marker.Configure(stage.PresentationTileSize);
                    _rangeMarkers.Add(marker);
                }
            }
            foreach (var cell in fact.AllowedCells)
            {
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                bool affectedTarget = fact.Targets.Any(target =>
                    target.TargetBefore.Anchor == cell.Coord);
                Vector2 branchJunction = focusGround.Lerp(
                    new Vector2(focusGround.X, cloudCenter.Y + width * .18f), .58f);
                _ground.Add(AddEffect(BattleStormCallEffectKind.Cell,
                    ground,
                    stage.PresentationDepth(cell.Coord) + 3,
                    cell.Coord.X * 73 + cell.Coord.Y * 131, width,
                    $"StormCallCell{cell.Coord.X}_{cell.Coord.Y}", branchJunction - ground,
                    affectedTarget ? .78f : 0f));
                _visualCells.Add(cell.Coord);
            }
            var seenBarriers = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (var contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barrierEffects.Add(AddEffect(BattleStormCallEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113, width,
                    $"StormCallBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleStormCallEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 917, stage.PresentationTileWidth * profile.EffectScale,
            "StormCallCaster");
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

    private BattleStormCallEffect AddEffect(BattleStormCallEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, Vector2? cloudOrigin = null, float intensity = 1)
    {
        var effect = _resources.Add(new BattleStormCallEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = _resources.AdditiveMaterial,
        });
        effect.Configure(kind, width, _profile.EffectTint, seed, _castDirection, cloudOrigin, intensity);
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
        float descent = Progress(_releaseAt, _contactAt);
        float impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        if (_cloudMaterial != null)
        {
            float secondsAfterContact = (float)Math.Max(0, _elapsed - _contactAt);
            float discharge = ImpactApplied
                ? MathF.Exp(-secondsAfterContact * 15) + .4f * MathF.Exp(-MathF.Pow((secondsAfterContact - .12f) / .032f, 2))
                : .08f * descent * (.5f + .5f * MathF.Sin((float)_elapsed * 38));
            _cloudMaterial.SetShaderParameter("elapsed", (float)_elapsed);
            _cloudMaterial.SetShaderParameter("formation", Math.Min(1, gather * 1.5f));
            _cloudMaterial.SetShaderParameter("dissipation", fade);
            _cloudMaterial.SetShaderParameter("discharge", Math.Min(1, discharge));
        }
        _casterEffect.Seek((float)_elapsed, gather, _released && _fact.Released,
            descent, ImpactApplied, impact, fade);
        _trunkEffect?.Seek((float)_elapsed, gather, _released, descent,
            ImpactApplied, impact, fade);
        foreach (var marker in _rangeMarkers) marker.Seek(gather, ImpactApplied, fade);
        foreach (var effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, descent, ImpactApplied, impact, fade);
        foreach (var effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, _released, descent, ImpactApplied, impact, fade);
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
            bool shockVisible = !missed && hit.AppliedStatusIds.Contains((StringName)"shocked")
                && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(status => status.StatusId == "shocked") == true;
            if (shockVisible) details.Add("感电");
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"StormCallResult{unit.Before.UnitId}",
                label, _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (var barrier in _fact.BarrierContacts.DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create($"StormCallBarrier{barrier.BarrierId}",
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
        _resources.Dispose();
        _cloudMaterial = null;
        _cloudLease?.Dispose(); _cloudLease = null;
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
