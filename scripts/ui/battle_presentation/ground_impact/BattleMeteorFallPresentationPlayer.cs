using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// One committed ground settlement drives one decorative comet and the residual
// fire patches for committed allowed cells. No targeting, save or status is recomputed here.
internal sealed class BattleMeteorFallPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleMeteorFallEffect> _ground = new();
    private readonly List<BattleMeteorFallEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleMeteorFallEffect _focus;
    private readonly BattleMeteorFallEffect _meteor;
    private readonly Vector2 _castDirection, _fallDirection, _impactPosition;
    private readonly double _releaseAt, _contactAt, _endAt;
    private double _elapsed;
    private bool _released, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesCastPoses => _frames != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }
    internal int MeteorCount => _meteor == null ? 0 : 1;
    internal int GroundEffectCount => _ground.Count;
    internal Vector2 MeteorImpactPosition => _impactPosition;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();

    internal BattleMeteorFallPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.MeteorFall
            || profile.Template != BattleAnimationTemplateKind.MeteorFall)
            throw new ArgumentException("Meteor fall requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "MeteorFall");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (var before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Meteor fall caster has no presentation token.");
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
        if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true) _frames = frames;

        Vector2 sourceCellCenter = new(fact.SourceBefore.Anchor.X + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        Vector2 sourceGround = stage.PresentationGroundPosition(sourceCellCenter, fact.SourceBefore.Height);
        _impactPosition = ResolveImpactPosition(stage, fact, sourceCellCenter);
        _castDirection = (_impactPosition - sourceGround).Normalized();
        if (_castDirection == Vector2.Zero) _castDirection = Vector2.Right;
        float slant = Math.Abs(_castDirection.X) > .12f ? Math.Sign(_castDirection.X)
            : Math.Sign(BattleFacingRules.Direction(CastFacing).X);
        if (slant == 0) slant = CastFacing is BattleFacing.North or BattleFacing.West ? -1 : 1;
        _fallDirection = new Vector2(slant * .31f, 1).Normalized();

        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .76 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .25;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.35f);
        if (fact.Released)
        {
            foreach (var cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleMeteorFallEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 73 + cell.Coord.Y * 131, width));
                _visualCells.Add(cell.Coord);
            }
            var seen = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (var contact in fact.BarrierContacts)
            {
                if (!seen.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barrierEffects.Add(AddEffect(BattleMeteorFallEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113, width));
            }
            _meteor = AddEffect(BattleMeteorFallEffectKind.Meteor, _impactPosition,
                stage.PresentationDepth(fact.TargetCoord) + 8, 1709, width,
                stage.PresentationTileWidth * (5.0f + Math.Max(0, fact.TargetHeight - fact.SourceBefore.Height) * .35f));
        }
        _focus = AddEffect(BattleMeteorFallEffectKind.Focus, CastPoint(),
            _source.Token.ZIndex + 5, 917, stage.PresentationTileWidth * profile.EffectScale);
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -3);
        UpdateVisuals();
    }

    private static Vector2 ResolveImpactPosition(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, Vector2 sourceCellCenter)
    {
        BattleGroundImpactCell target = fact.AllowedCells.FirstOrDefault(cell => cell.Coord == fact.TargetCoord);
        if (target != null) return stage.PresentationGroundPosition(target.Coord, target.Height);
        BattleGroundBarrierContact barrier = fact.BarrierContacts
            .OrderBy(contact => contact.ContactCoord.DistanceSquaredTo(sourceCellCenter)).FirstOrDefault();
        if (barrier != null) return stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height);
        BattleGroundImpactCell nearest = fact.AllowedCells
            .OrderBy(cell => cell.Coord.DistanceSquaredTo(fact.TargetCoord)).FirstOrDefault();
        return nearest != null ? stage.PresentationGroundPosition(nearest.Coord, nearest.Height)
            : stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
    }

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        Node2D token = _stage.PreparePresentationToken(snapshot);
        if (token != null)
            _units.Add(snapshot.UnitId, new UnitVisual { Token = token, Before = snapshot,
                Impact = snapshot, After = snapshot,
                Pose = new(token, _stage.PresentationGroundBias), Color = token.Modulate });
    }

    private BattleMeteorFallEffect AddEffect(BattleMeteorFallEffectKind kind, Vector2 position,
        int depth, int seed, float width, float startHeight = 0)
    {
        var effect = _resources.Add(new BattleMeteorFallEffect
        {
            Name = $"MeteorFall{kind}{seed}", Position = position, ZIndex = depth,
            Material = _resources.AdditiveMaterial,
        });
        effect.Configure(kind, width, _profile.EffectTint, seed, _fallDirection, startHeight);
        return effect;
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle, -3);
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
            if (unit.Result?.Damage > 0 || unit.Result?.ShieldAbsorbed > 0)
            {
                float recoil = MathF.Sin(Math.Min(1, p * 3.5f) * MathF.PI);
                unit.Pose.LeanAroundFeet(_fallDirection, recoil * .048f, recoil * .024f,
                    _stage.PresentationTileWidth, _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(1.62f, .77f, .30f),
                    MathF.Exp(-p * 9) * .72f);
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
        double contactOffset = _elapsed - _contactAt;
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .38 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Backswing
            : contactOffset < -.28 ? BattleUnitAttackPose.Swing
            : contactOffset < .10 ? BattleUnitAttackPose.Contact
            : contactOffset < .28 ? BattleUnitAttackPose.FollowThrough
            : contactOffset < .45 ? BattleUnitAttackPose.Retract
            : contactOffset < .62 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float invoke = Progress(0, _releaseAt) * (1 - Progress(_contactAt + .12, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X, -1).Normalized(),
                -.07f * invoke, .025f * invoke, _stage.PresentationTileWidth,
                _stage.PresentationBodyCenter(_source.Token));
        }
        BattlePresentationHitFeedback.Flash(_source.Pose, new Color(1.45f, .70f, .27f),
            _elapsed < _releaseAt ? Progress(0, _releaseAt) * .30f
            : Math.Max(0, 1 - (float)(_elapsed - _releaseAt) / .32f) * .34f);
        _focus.Position = CastPoint();
        float gather = Progress(0, _releaseAt);
        float flight = Progress(_releaseAt, _contactAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _focus.Seek((float)_elapsed, gather, _released, flight, ImpactApplied, fade);
        _meteor?.Seek((float)_elapsed, gather, _released, flight, ImpactApplied, fade);
        foreach (var effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, flight, ImpactApplied, fade);
        foreach (var effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, _released, flight, ImpactApplied, fade);
    }

    private Vector2 CastPoint()
    {
        Vector2? authored = _stage.PresentationCastPoint(_source.Token);
        if (authored is Vector2 cast) return cast;
        Vector2 center = _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        return center + new Vector2(_castDirection.X * .08f, -.23f) * _stage.PresentationTileWidth;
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
            string label = hit.Damage > 0 ? $"−{hit.Damage}"
                : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
                : hit.Immune ? "免疫" : "抵消";
            var details = new List<string>();
            if (hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
            if (hit.DamageSaveSucceeded) details.Add("豁免成功·半伤");
            bool marked = hit.AppliedStatusIds.Contains((StringName)"marked") && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(status => status.StatusId == "marked") == true;
            if (marked) details.Add("标记");
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"MeteorFallResult{unit.Before.UnitId}",
                label, _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (var barrier in _fact.BarrierContacts.DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create($"MeteorFallBarrier{barrier.BarrierId}",
                "阻断", _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                - new Vector2(0, _stage.PresentationTileWidth * .18f))));
        bool fullyBlocked = _fact.AllowedCells.Count == 0;
        _resources.Play(fullyBlocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -2);
        _shake.Start(_elapsed, _stage.PresentationTileWidth * (fullyBlocked ? .010f : .025f) * _profile.ShakeScale,
            new BattlePresentationShake.Wave(.24, 162, 127, .3f, 1.2f, .55f));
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
