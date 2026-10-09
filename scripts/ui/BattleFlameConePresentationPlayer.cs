using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A single committed ground contact; the expanding fan is presentation only.
internal sealed class BattleFlameConePresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly Texture2D _atlas;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationShake _shake;
    private readonly Dictionary<StringName, UnitVisual> _units = new();
    private readonly List<BattleFlameConeEffect> _ground = new();
    private readonly List<BattleFlameConeEffect> _barrierEffects = new();
    private readonly List<BattleFlameConeEffect> _clings = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleFlameCastArt _flameArt;
    private readonly BattleFlameConeEffect _palms;
    private readonly BattleFlameConeEffect _throat;
    private readonly Vector2 _throatEnd;
    private readonly Vector2 _castDirection;
    private readonly double _releaseAt, _emitAt, _contactAt, _endAt;
    private double _elapsed;
    private bool _released, _emitted, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesCastPoses => _flameArt != null || _frames != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }
    internal int GroundEffectCount => _ground.Count;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();

    internal BattleFlameConePresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.FlameCone || profile.Template != BattleAnimationTemplateKind.FlameCone)
            throw new ArgumentException("Flame cone requires matching typed facts and profile.");
        _atlas = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(profile.Assets.Atlas);
        _resources = new(stage, profile, options, "FlameCone");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (var before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Flame cone caster has no presentation token.");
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
        _flameArt = BattleFlameCastArt.TryCreate(fact.SourceBefore, CastFacing, _source.Token);
        if (_flameArt == null)
        {
            var frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);
            if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true) _frames = frames;
        }

        _releaseAt = profile.ChargeSeconds;
        _emitAt = _releaseAt + .16 * profile.FlightTimeScale;
        _contactAt = _emitAt + .28 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .22;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1f);
        Vector2 sourceCellCenter = new(fact.SourceBefore.Anchor.X + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        Vector2 sourceGround = stage.PresentationGroundPosition(sourceCellCenter, fact.SourceBefore.Height);
        Vector2 targetGround = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        _castDirection = (targetGround - sourceGround).Normalized();
        float farthest = width;
        foreach (var cell in fact.AllowedCells)
            farthest = Math.Max(farthest,
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - sourceGround).Length());
        if (fact.Released)
        {
            foreach (var cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 flow = position - sourceGround;
                _ground.Add(AddEffect(BattleFlameConeEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 1, cell.Coord.X * 73 + cell.Coord.Y * 131,
                    _castDirection, flow.Length() / farthest, width));
                _visualCells.Add(cell.Coord);
            }
            var seenBarrierEffects = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (var contact in fact.BarrierContacts)
            {
                if (!seenBarrierEffects.Add((contact.BarrierId, contact.ContactCoord))) continue;
                Vector2 position = stage.PresentationGroundPosition(contact.ContactCoord, contact.Height);
                _barrierEffects.Add(AddEffect(BattleFlameConeEffectKind.Barrier, position,
                    stage.PresentationDepth(contact.ContactCoord) + 2,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113,
                    _castDirection, 0, width));
            }
        }
        Vector2 palmsPosition = PalmMidpoint();
        _palms = AddEffect(BattleFlameConeEffectKind.Palms, palmsPosition,
            _source.Token.ZIndex + 2, 917, _castDirection, 0,
            stage.PresentationTileWidth * profile.EffectScale);
        BattleGroundImpactCell firstCell = fact.AllowedCells.FirstOrDefault(cell => cell.Coord == fact.TargetCoord);
        BattleGroundBarrierContact firstBarrier = fact.BarrierContacts
            .OrderBy(contact => contact.ContactCoord.DistanceSquaredTo(sourceCellCenter)).FirstOrDefault();
        if (fact.Released && (firstCell != null || firstBarrier != null))
        {
            _throatEnd = firstCell != null
                ? stage.PresentationGroundPosition(firstCell.Coord, firstCell.Height)
                : stage.PresentationGroundPosition(firstBarrier.ContactCoord, firstBarrier.Height);
            _throat = AddEffect(BattleFlameConeEffectKind.Throat, palmsPosition,
                _source.Token.ZIndex + 1, 919, _castDirection, 0, stage.PresentationTileWidth);
        }
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -3);
        UpdateVisuals();
    }

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        var token = _stage.PreparePresentationToken(snapshot);
        if (token != null)
            _units.Add(snapshot.UnitId, new UnitVisual { Token = token, Before = snapshot, Impact = snapshot,
                After = snapshot, Pose = new(token, _stage.PresentationGroundBias), Color = token.Modulate });
    }

    private BattleFlameConeEffect AddEffect(BattleFlameConeEffectKind kind, Vector2 position,
        int depth, int seed, Vector2 direction, float distance, float width)
    {
        var effect = _resources.Add(new BattleFlameConeEffect
        {
            Name = $"FlameCone{kind}{seed}", Position = position, ZIndex = depth,
        });
        effect.Configure(kind, _atlas, width, _profile.EffectTint, seed, direction, distance);
        return effect;
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            if (!_fact.Released) _resources.Play(BattleAnimationSound.Fizzle, -4);
        }
        if (_fact.Released && !_emitted && _elapsed >= _emitAt)
        {
            _emitted = true;
            _resources.Play(BattleAnimationSound.Flight, -5);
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
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(1.45f, .89f, .56f),
                    MathF.Exp(-p * 11) * .67f);
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color, Math.Clamp(p * 1.5f, 0, 1));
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
        var pose = _elapsed < _releaseAt * .40 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Backswing
            : _elapsed < _emitAt ? BattleUnitAttackPose.Swing
            : _elapsed < _contactAt + .10 ? BattleUnitAttackPose.Contact
            : _elapsed < _contactAt + .22 ? BattleUnitAttackPose.FollowThrough
            : _elapsed < _contactAt + .34 ? BattleUnitAttackPose.Retract
            : _elapsed < _contactAt + .43 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        int artPose = pose is BattleUnitAttackPose.Raise or BattleUnitAttackPose.Backswing ? 0
            : pose is BattleUnitAttackPose.Swing or BattleUnitAttackPose.Contact or BattleUnitAttackPose.FollowThrough ? 1 : 2;
        if (_flameArt != null)
            _flameArt.SetPose(_source.Token, artPose, _source.Pose.Scale, _stage.PresentationGroundBias);
        else if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            // Unsupported appearances retain their own body and still visibly brace and thrust.
            float thrust = Progress(_releaseAt, _emitAt) * (1 - Progress(_contactAt + .10, _endAt));
            _source.Pose.LeanAroundFeet(_castDirection, .18f * thrust - .07f * Progress(0, _releaseAt),
                .055f * thrust, _stage.PresentationTileWidth,
                _stage.PresentationBodyCenter(_source.Token));
        }
        BattlePresentationHitFeedback.Flash(_source.Pose, new Color(1.28f, .82f, .43f),
            _elapsed < _releaseAt ? Progress(0, _releaseAt) * .22f
            : Math.Max(0, 1 - (float)(_elapsed - _releaseAt) / .35f) * .28f);
        Vector2 leftHand = Vector2.Zero, rightHand = Vector2.Zero;
        if (_flameArt?.TryGetHandPoints(_source.Token, artPose, out leftHand, out rightHand) != true)
        {
            Vector2 center = PalmMidpoint();
            Vector2 normal = new(-_castDirection.Y, _castDirection.X);
            leftHand = center - normal * _stage.PresentationTileWidth * .018f;
            rightHand = center + normal * _stage.PresentationTileWidth * .018f;
        }
        _palms.Position = (leftHand + rightHand) * .5f;
        _palms.SetHandOffsets(leftHand - _palms.Position, rightHand - _palms.Position);
        if (_throat != null)
        {
            _throat.Position = _palms.Position;
            _throat.SetSpan(_throatEnd - _throat.Position);
        }
        float gather = Progress(0, _releaseAt);
        float thrustProgress = Progress(_releaseAt, _emitAt);
        float flow = Progress(_emitAt, _contactAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _palms.Seek((float)_elapsed, gather, thrustProgress, _emitted, flow, ImpactApplied, fade);
        _throat?.Seek((float)_elapsed, gather, thrustProgress, _emitted, flow, ImpactApplied, fade);
        foreach (var effect in _ground)
            effect.Seek((float)_elapsed, gather, thrustProgress, _emitted, flow, ImpactApplied, fade);
        foreach (var effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, thrustProgress, _emitted, flow, ImpactApplied, fade);
        foreach (var effect in _clings)
            effect.Seek((float)_elapsed, gather, thrustProgress, _emitted, flow, ImpactApplied, fade);
    }

    private void ApplyImpact()
    {
        // All unit and barrier changes belong to one committed settlement edge.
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
        // Preserve the result order frozen by the runtime. The fan's travel never resettles targets.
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
            if (hit.BurningApplied) details.Add("灼烧");
            bool burningVisible = hit.BurningApplied && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(s => s.StatusId == "burning") == true;
            if (burningVisible)
            {
                Vector2 foot = _stage.PresentationPosition(unit.Impact) + _stage.PresentationGroundBias;
                _clings.Add(AddEffect(BattleFlameConeEffectKind.Cling, foot,
                    unit.Token.ZIndex + 1, unit.Impact.Anchor.X * 31 + unit.Impact.Anchor.Y * 17,
                    _castDirection, (float)_elapsed, _stage.PresentationTileWidth * .55f));
            }
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"FlameConeResult{unit.Before.UnitId}",
                label, _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details), hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        var captionedBarriers = new HashSet<StringName>();
        foreach (var barrier in _fact.BarrierContacts)
        {
            if (!captionedBarriers.Add(barrier.BarrierId)) continue;
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create($"FlameConeBarrier{barrier.BarrierId}",
                "阻断", _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        }
        _resources.Play(_fact.AllowedCells.Count == 0 ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -4);
        if (_fact.AllowedCells.Count > 0)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * .012f * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.11, 170, 137, .2f, 1.1f, .42f));
    }

    private float Progress(double start, double end) =>
        (float)Math.Clamp((_elapsed - start) / Math.Max(.001, end - start), 0, 1);

    private Vector2 PalmMidpoint()
    {
        Vector2 chest = _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        Vector2? authored = _stage.PresentationCastPoint(_source.Token);
        if (_flameArt != null && authored is Vector2 pairedHands) return pairedHands;
        // Generic mage art marks the staff tip. Blend toward that point only during
        // the thrust so the two generated palms stay near the hands, not the crystal.
        Vector2 midpoint = authored is Vector2 cast
            ? chest.Lerp(cast, .35f * Progress(_releaseAt, _emitAt)) : chest;
        return midpoint + _castDirection * _stage.PresentationTileWidth * .055f;
    }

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
        _flameArt?.Dispose();
    }
}
