using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Self-centered radial lightning consumes one committed ground contact. It
// never derives range, saves, damage, status application, or barrier clipping.
internal sealed class BattleTempestRingPresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class UnitVisual
    {
        internal Node2D Token;
        internal BattlePresentationBodyPose Pose;
        internal Color Color;
        internal BattleActionUnitSnapshot Before, Impact, After;
        internal BattleGroundImpactTarget Result;
        internal BattleDamageCaption Caption;
        internal BattleTempestRingEffect ShockedEffect;
    }

    private readonly IBattlePresentationStage _stage;
    private readonly BattleGroundImpactPresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationShake _shake;
    private readonly Dictionary<StringName, UnitVisual> _units = new();
    private readonly List<BattleTempestRingEffect> _ground = new();
    private readonly List<BattleTempestRingEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleTempestRingEffect _casterEffect;
    private readonly Vector2 _castDirection;
    private readonly Vector2 _sourceGround;
    private readonly int _maxRing;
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
    internal int ShockedPulseCount => _units.Values.Count(unit => unit.ShockedEffect != null);
    internal int GroundEffectCount => _ground.Count;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();
    internal IReadOnlyList<int> VisualCellRings => _ground.Select(effect => effect.RingIndex).ToArray();

    internal BattleTempestRingPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.TempestRing
            || profile.Template != BattleAnimationTemplateKind.TempestRing)
            throw new ArgumentException("Tempest ring requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "TempestRing");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Tempest ring caster has no presentation token.");
        foreach (BattleActionUnitSnapshot after in fact.UnitsAfter)
            if (_units.TryGetValue(after.UnitId, out UnitVisual unit)) unit.After = after;
        foreach (BattleActionUnitSnapshot impact in fact.UnitsAtImpact ?? fact.UnitsAfter)
            if (_units.TryGetValue(impact.UnitId, out UnitVisual unit)) unit.Impact = impact;
        foreach (BattleGroundImpactTarget result in fact.Targets)
            if (_units.TryGetValue(result.TargetBefore.UnitId, out UnitVisual unit)) unit.Result = result;
        _source.After = fact.SourceAfter;

        // Range zero deliberately retains the committed defensive facing. The
        // visual direction only selects the leading hand and does not aim at a
        // remote ground point.
        CastFacing = fact.SourceBefore.Facing;
        stage.SetPresentationAttackFacing(_source.Token, fact.SourceBefore, CastFacing);
        _source.Pose.Capture();
        _frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);

        Vector2 sourceCenter = UnitCenter(fact.SourceBefore);
        _sourceGround = stage.PresentationGroundPosition(sourceCenter, fact.SourceBefore.Height);
        Vector2I facingCell = BattleFacingRules.Direction(CastFacing);
        Vector2 facingGround = stage.PresentationGroundPosition(sourceCenter + (Vector2)facingCell,
            fact.SourceBefore.Height);
        _castDirection = (facingGround - _sourceGround).Normalized();
        if (_castDirection == Vector2.Zero) _castDirection = Vector2.Right;

        _maxRing = Math.Max(1, fact.RawCells.Count == 0 ? 1 : fact.RawCells.Max(cell =>
            Math.Max(Math.Abs(cell.Coord.X - fact.TargetCoord.X),
                Math.Abs(cell.Coord.Y - fact.TargetCoord.Y))));
        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .38 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.08f);
        if (fact.Released && fact.AllowedCells.Count > 0)
        {
            _plasmaLease = new NativeLeaseScope(nameof(BattleTempestRingPresentationPlayer),
                LifetimeDomain.SceneTree);
            _plasmaShader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_tempest_ring_plasma.gdshader");
        }
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 radial = (ground - _sourceGround).Normalized();
                if (radial == Vector2.Zero) radial = _castDirection;
                int ring = Math.Max(Math.Abs(cell.Coord.X - fact.TargetCoord.X),
                    Math.Abs(cell.Coord.Y - fact.TargetCoord.Y));
                _ground.Add(AddEffect(BattleTempestRingEffectKind.Cell, ground,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 139, width,
                    $"TempestRingCell{cell.Coord.X}_{cell.Coord.Y}", radial, ring,
                    CreatePlasmaMaterial(cell.Coord)));
                _visualCells.Add(cell.Coord);
            }
            var seenBarriers = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                Vector2 ground = stage.PresentationGroundPosition(contact.ContactCoord, contact.Height);
                Vector2 radial = (ground - _sourceGround).Normalized();
                if (radial == Vector2.Zero) radial = _castDirection;
                _barrierEffects.Add(AddEffect(BattleTempestRingEffectKind.Barrier, ground,
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 79 + contact.TargetCoord.Y * 127, width,
                    $"TempestRingBarrierArc{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}",
                    radial));
            }
        }
        _casterEffect = AddEffect(BattleTempestRingEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "TempestRingCaster", _castDirection);
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -5, .94f);
        UpdateVisuals();
    }

    private static Vector2 UnitCenter(BattleActionUnitSnapshot snapshot) =>
        new(snapshot.Anchor.X + (snapshot.Footprint.X - 1) * .5f,
            snapshot.Anchor.Y + (snapshot.Footprint.Y - 1) * .5f);

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        Node2D token = _stage.PreparePresentationToken(snapshot);
        if (token != null)
            _units.Add(snapshot.UnitId, new UnitVisual
            {
                Token = token,
                Before = snapshot,
                Impact = snapshot,
                After = snapshot,
                Pose = new BattlePresentationBodyPose(token, _stage.PresentationGroundBias),
                Color = token.Modulate,
            });
    }

    private ShaderMaterial CreatePlasmaMaterial(Vector2I coord) => _plasmaLease.Own(
        new ShaderMaterial { Shader = _plasmaShader },
        $"tempest ring plasma {coord.X},{coord.Y}");

    private BattleTempestRingEffect AddEffect(BattleTempestRingEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name,
        Vector2 radialDirection, int ring = 0, ShaderMaterial plasmaMaterial = null)
    {
        var effect = _resources.Add(new BattleTempestRingEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleTempestRingEffectKind.Cell ? null : _resources.AdditiveMaterial,
        });
        effect.Configure(kind, width, _profile.EffectTint, seed, radialDirection,
            ring, _maxRing, position - _sourceGround, plasmaMaterial, _stage.PresentationTileWidth);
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
                -5, 1.04f);
        }
        if (_fact.Released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        UpdateVisuals();
        float p = Progress(_contactAt, _endAt);
        foreach (UnitVisual unit in _units.Values)
        {
            if (!ImpactApplied || !GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Caption?.Seek(p);
            if (unit == _source) continue;
            unit.Pose.Restore();
            bool struck = unit.Result is { } result && (!result.HasAttackRoll || result.Hit)
                && (result.Damage > 0 || result.ShieldAbsorbed > 0
                    || result.AppliedStatusIds.Count > 0);
            if (struck)
            {
                Vector2 away = (GroundPosition(unit.Impact) - _sourceGround).Normalized();
                if (away == Vector2.Zero) away = _castDirection;
                float recoil = MathF.Sin(Math.Min(1, p * 3.5f) * MathF.PI);
                unit.Pose.LeanAroundFeet(new Vector2(away.X * .22f, 1).Normalized(),
                    recoil * .031f, recoil * .012f, _stage.PresentationTileWidth,
                    _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose,
                    new Color(.72f, 1.10f, 1.27f), recoil * .46f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color,
                    Math.Clamp(p * 1.45f, 0, 1));
            }
        }
        foreach (BattleDamageCaption caption in _barrierCaptions) caption.Seek(p);
        _shake.Update(_elapsed);
        _resources.ReapAudio();
        Stage = _elapsed < _releaseAt ? BattleActionPresentationStage.Anticipation
            : _elapsed < _contactAt ? BattleActionPresentationStage.Strike
            : _elapsed < _contactAt + _profile.ImpactHoldSeconds
                ? BattleActionPresentationStage.Impact
                : BattleActionPresentationStage.Recovery;
        if (_elapsed >= _endAt) Dispose();
    }

    private Vector2 GroundPosition(BattleActionUnitSnapshot snapshot) =>
        _stage.PresentationGroundPosition(UnitCenter(snapshot), snapshot.Height);

    private void UpdateVisuals()
    {
        _source.Pose.Restore();
        double afterRelease = _elapsed - _releaseAt;
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .24 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .67 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .09 ? BattleUnitAttackPose.Contact
            : afterRelease < .27 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .46 ? BattleUnitAttackPose.Retract
            : afterRelease < .66 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X, -1).Normalized(),
                -.058f * cast, .022f * cast, _stage.PresentationTileWidth,
                _stage.PresentationBodyCenter(_source.Token));
        }
        _casterEffect.Position = _stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        float gather = Progress(0, _releaseAt);
        float spread = Progress(_releaseAt, _contactAt);
        float impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released
            ? Progress(_contactAt + _profile.ImpactHoldSeconds + _profile.RecoverySeconds * .38f,
                _endAt)
            : Progress(_releaseAt, _endAt);
        _casterEffect.Seek((float)_elapsed, gather, _released && _fact.Released,
            spread, ImpactApplied, impact, fade);
        foreach (BattleTempestRingEffect effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, spread, ImpactApplied, impact, fade);
        foreach (BattleTempestRingEffect effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, _released, spread, ImpactApplied, impact, fade);
        foreach (UnitVisual unit in _units.Values)
        {
            if (unit.ShockedEffect == null) continue;
            unit.ShockedEffect.Position = unit.Token.Position
                + _stage.PresentationBodyCenter(unit.Token);
            unit.ShockedEffect.Seek((float)_elapsed, gather, _released, spread,
                ImpactApplied, impact, fade);
        }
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
            bool shockedVisible = !missed && hit.AppliedStatusIds.Contains((StringName)"shocked")
                && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(status => status.StatusId == "shocked") == true;
            if (shockedVisible)
            {
                details.Add("感电");
                Vector2 away = (GroundPosition(unit.Impact) - _sourceGround).Normalized();
                if (away == Vector2.Zero) away = _castDirection;
                unit.ShockedEffect = AddEffect(BattleTempestRingEffectKind.ShockedStatus,
                    unit.Token.Position + _stage.PresentationBodyCenter(unit.Token),
                    unit.Token.ZIndex + 5, 1201 + AppliedUnitCount * 53,
                    _stage.PresentationTileWidth * _profile.EffectScale,
                    $"TempestRingShocked{unit.Before.UnitId}", away);
            }
            unit.Caption = _resources.Add(BattleDamageCaption.Create(
                $"TempestRingResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (BattleGroundBarrierContact barrier in _fact.BarrierContacts
            .DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create(
                $"TempestRingBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                    - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact,
            -4, blocked ? .92f : 1.06f);
        if (!blocked)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * .012f * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.15, 181, 149, .35f, .92f, .48f));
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
