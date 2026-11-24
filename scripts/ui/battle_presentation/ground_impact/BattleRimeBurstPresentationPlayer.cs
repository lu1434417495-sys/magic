using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Ground fog consumes one committed ground contact. It never derives range,
// saves, damage, status application, or barrier clipping.
internal sealed class BattleRimeBurstPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleRimeBurstEffect> _ground = new();
    private readonly List<BattleRimeBurstEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleRimeBurstEffect _casterEffect;
    private readonly Vector2 _castDirection;
    private readonly double _releaseAt, _contactAt, _endAt;
    private NativeLeaseScope _fogLease;
    private Shader _fogShader;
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

    internal BattleRimeBurstPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.RimeBurst
            || profile.Template != BattleAnimationTemplateKind.RimeBurst)
            throw new ArgumentException("Rime burst requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "RimeBurst");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (var before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Rime burst caster has no presentation token.");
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
        _contactAt = _releaseAt + .30 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.16f);
        if (fact.Released)
        {
            _fogLease = new NativeLeaseScope(nameof(BattleRimeBurstPresentationPlayer), LifetimeDomain.SceneTree);
            _fogShader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_rime_burst.gdshader");
            foreach (var cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleRimeBurstEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 79 + cell.Coord.Y * 137, width,
                    $"RimeBurstCell{cell.Coord.X}_{cell.Coord.Y}", CreateFogMaterial(cell.Coord)));
                _visualCells.Add(cell.Coord);
            }
            var seenBarriers = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (var contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barrierEffects.Add(AddEffect(BattleRimeBurstEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 83 + contact.TargetCoord.Y * 127, width,
                    $"RimeBurstBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleRimeBurstEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 941, stage.PresentationTileWidth * profile.EffectScale,
            "RimeBurstCaster");
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -6);
        UpdateVisuals();
    }

    private ShaderMaterial CreateFogMaterial(Vector2I coord) => _fogLease.Own(new ShaderMaterial
    {
        Shader = _fogShader,
    }, $"rime fog {coord.X},{coord.Y}");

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

    private BattleRimeBurstEffect AddEffect(BattleRimeBurstEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial fogMaterial = null)
    {
        var effect = _resources.Add(new BattleRimeBurstEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleRimeBurstEffectKind.Caster ? _resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, _profile.EffectTint, seed, _castDirection, fogMaterial);
        return effect;
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle, -6);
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
                unit.Pose.LeanAroundFeet(new Vector2(_castDirection.X * .10f, 1).Normalized(),
                    recoil * .025f, recoil * .009f, _stage.PresentationTileWidth,
                    _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(.72f, 1.06f, 1.16f), recoil * .43f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color, Math.Clamp(p * 1.35f, 0, 1));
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
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .27 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .68 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .10 ? BattleUnitAttackPose.Contact
            : afterRelease < .28 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .46 ? BattleUnitAttackPose.Retract
            : afterRelease < .66 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X, -1).Normalized(),
                -.06f * cast, .018f * cast, _stage.PresentationTileWidth,
                _stage.PresentationBodyCenter(_source.Token));
        }
        _casterEffect.Position = _stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        float gather = Progress(0, _releaseAt);
        float surge = Progress(_releaseAt, _contactAt);
        float impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _casterEffect.Seek((float)_elapsed, gather, _released && _fact.Released,
            surge, ImpactApplied, impact, fade);
        foreach (var effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, surge, ImpactApplied, impact, fade);
        foreach (var effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, _released, surge, ImpactApplied, impact, fade);
    }

    private void ApplyImpact()
    {
        _stage.PresentTerrainFields(_fact.TerrainFieldsAfter);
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
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"RimeBurstResult{unit.Before.UnitId}",
                label, _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (var barrier in _fact.BarrierContacts.DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create($"RimeBurstBarrier{barrier.BarrierId}",
                "阻断", _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -5);
        if (!blocked)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * .009f * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.12, 158, 131, .22f, 1.0f, .40f));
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
        _fogShader = null;
        _fogLease?.Dispose(); _fogLease = null;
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
