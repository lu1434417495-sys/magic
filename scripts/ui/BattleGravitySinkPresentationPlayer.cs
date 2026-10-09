using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Gravity Sink consumes one committed ground-impact fact. It never derives
// range, saves, damage, status application, displacement, height or barriers.
internal sealed class BattleGravitySinkPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleGravitySinkEffect> _ground = new();
    private readonly List<BattleGravitySinkEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleGravitySinkEffect _casterEffect;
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

    internal BattleGravitySinkPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.GravitySink
            || profile.Template != BattleAnimationTemplateKind.GravitySink)
            throw new ArgumentException("Gravity Sink requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "GravitySink");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Gravity Sink caster has no presentation token.");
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

        Vector2 sourceCenter = new(fact.SourceBefore.Anchor.X + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        Vector2 sourceGround = stage.PresentationGroundPosition(sourceCenter, fact.SourceBefore.Height);
        Vector2 targetGround = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        _castDirection = (targetGround - sourceGround).Normalized();
        if (_castDirection == Vector2.Zero) _castDirection = Vector2.Right;

        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .58 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.2f);
        if (fact.Released)
        {
            var allowedCells = fact.AllowedCells.ToDictionary(cell => cell.Coord);
            var patches = BuildBasinPatches(fact.AllowedCells);
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                var patch = patches[cell.Coord];
                float CornerDepth(Vector2 point)
                {
                    float weight = Math.Clamp(1 - .65f * point.DistanceTo(patch.Center) / patch.Radius, .1f, 1);
                    return stage.PresentationTileSize.Y * (.22f + .54f * weight) * patch.DepthScale;
                }
                bool HasSameSurface(Vector2I neighbor) => allowedCells.TryGetValue(neighbor, out var adjacent)
                    && adjacent.Height == cell.Height;
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 sinkCenter = stage.PresentationGroundPosition(patch.Center, cell.Height);
                float depthWeight = 1 - .65f * ((Vector2)cell.Coord).DistanceTo(patch.Center) / patch.Radius;
                // Shared corner coordinates keep neighboring pieces joined as one basin.
                Vector2 coord = cell.Coord;
                var cornerDepths = new Vector4(
                    CornerDepth(coord + new Vector2(.5f, .5f)),
                    CornerDepth(coord + new Vector2(.5f, -.5f)),
                    CornerDepth(coord + new Vector2(-.5f, -.5f)),
                    CornerDepth(coord + new Vector2(-.5f, .5f)));
                int boundaryEdges = (HasSameSurface(cell.Coord + Vector2I.Right) ? 0 : 1)
                    | (HasSameSurface(cell.Coord + Vector2I.Up) ? 0 : 2)
                    | (HasSameSurface(cell.Coord + Vector2I.Left) ? 0 : 4)
                    | (HasSameSurface(cell.Coord + Vector2I.Down) ? 0 : 8);
                _ground.Add(AddEffect(BattleGravitySinkEffectKind.Cell,
                    ground,
                    stage.PresentationDepth(cell.Coord) + 3,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"GravitySinkCell{cell.Coord.X}_{cell.Coord.Y}", sinkCenter - ground,
                    depthWeight, cornerDepths, boundaryEdges));
                _visualCells.Add(cell.Coord);
            }
            var seenBarriers = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barrierEffects.Add(AddEffect(BattleGravitySinkEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 79 + contact.TargetCoord.Y * 127, width,
                    $"GravitySinkBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleGravitySinkEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 1201, stage.PresentationTileWidth * profile.EffectScale,
            "GravitySinkCaster");
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -5, .82f);
        UpdateVisuals();
    }

    // Presentation mesh components only: do not bridge a cliff or a clipped gap.
    private static Dictionary<Vector2I, (Vector2 Center, float Radius, float DepthScale)> BuildBasinPatches(
        IReadOnlyList<BattleGroundImpactCell> cells)
    {
        var byCoord = cells.ToDictionary(cell => cell.Coord);
        var remaining = byCoord.Keys.ToHashSet();
        var patches = new Dictionary<Vector2I, (Vector2, float, float)>();
        Vector2I[] directions = { Vector2I.Right, Vector2I.Down, Vector2I.Left, Vector2I.Up };
        while (remaining.Count > 0)
        {
            Vector2I first = remaining.First();
            remaining.Remove(first);
            var component = new List<Vector2I> { first };
            for (int index = 0; index < component.Count; index++)
                foreach (Vector2I direction in directions)
                {
                    Vector2I neighbor = component[index] + direction;
                    if (remaining.Contains(neighbor) && byCoord[neighbor].Height == byCoord[first].Height)
                    {
                        remaining.Remove(neighbor);
                        component.Add(neighbor);
                    }
                }
            Vector2 center = new(component.Average(coord => (float)coord.X),
                component.Average(coord => (float)coord.Y));
            float radius = Math.Max(1, component.Max(coord => ((Vector2)coord).DistanceTo(center)));
            int narrowSpan = Math.Min(component.Max(coord => coord.X) - component.Min(coord => coord.X) + 1,
                component.Max(coord => coord.Y) - component.Min(coord => coord.Y) + 1);
            float depthScale = Math.Clamp((narrowSpan - .5f) / 2.5f, .2f, 1);
            foreach (Vector2I coord in component) patches.Add(coord, (center, radius, depthScale));
        }
        return patches;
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

    private BattleGravitySinkEffect AddEffect(BattleGravitySinkEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, Vector2? sinkOffset = null, float depthWeight = 1,
        Vector4? cornerDepths = null, int boundaryEdges = 15)
    {
        var effect = _resources.Add(new BattleGravitySinkEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleGravitySinkEffectKind.Caster ? _resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, _profile.EffectTint, seed, _castDirection,
            sinkOffset, depthWeight, _stage.PresentationTileSize, cornerDepths, boundaryEdges,
            (_stage.PresentationDepth(Vector2I.One) - _stage.PresentationDepth(Vector2I.Zero)) / 2);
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
                -5, .72f);
        }
        if (_fact.Released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        UpdateVisuals();
        float progress = Progress(_contactAt, _endAt);
        foreach (UnitVisual unit in _units.Values)
        {
            if (!ImpactApplied || !GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Caption?.Seek(progress);
            if (unit == _source) continue;
            unit.Pose.Restore();
            bool struck = unit.Result is { } result && (!result.HasAttackRoll || result.Hit)
                && (result.Damage > 0 || result.ShieldAbsorbed > 0 || result.AppliedStatusIds.Count > 0);
            if (struck)
            {
                float recoil = MathF.Sin(Math.Min(1, progress * 3.2f) * MathF.PI);
                unit.Pose.LeanAroundFeet(Vector2.Down, 0, recoil * .12f,
                    _stage.PresentationTileWidth, _stage.PresentationBodyCenter(unit.Token));
                if (GodotObject.IsInstanceValid(unit.Pose.Body))
                    unit.Pose.Body.Position += Vector2.Down * (_stage.PresentationTileWidth * .10f * recoil);
                BattlePresentationHitFeedback.Flash(unit.Pose,
                    new Color(.83f, .61f, 1.18f), recoil * .52f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color,
                    Math.Clamp(progress * 1.45f, 0, 1));
            }
        }
        foreach (BattleDamageCaption caption in _barrierCaptions) caption.Seek(progress);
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
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .25 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .64 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .12 ? BattleUnitAttackPose.Contact
            : afterRelease < .30 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .48 ? BattleUnitAttackPose.Retract
            : afterRelease < .66 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X * .28f, 1).Normalized(),
                .055f * cast, .02f * cast, _stage.PresentationTileWidth,
                _stage.PresentationBodyCenter(_source.Token));
        }
        _casterEffect.Position = _stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        float gather = Progress(0, _releaseAt);
        float collapse = Progress(_releaseAt, _contactAt);
        float impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _casterEffect.Seek((float)_elapsed, gather, _released && _fact.Released,
            collapse, ImpactApplied, impact, fade);
        foreach (BattleGravitySinkEffect effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, collapse, ImpactApplied, impact, fade);
        foreach (BattleGravitySinkEffect effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, _released, collapse, ImpactApplied, impact, fade);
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
            // Keep participants in the same temporary depth band as the basin.
            // SetPresentationPose restores canonical sorting on completion/cancel.
            if (unit.Result != null)
                unit.Token.ZIndex += _stage.PresentationDepth(Vector2I.One)
                    - _stage.PresentationDepth(Vector2I.Zero);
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
            if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
            bool markedVisible = !missed && hit.AppliedStatusIds.Contains((StringName)"marked")
                && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(status => status.StatusId == "marked") == true;
            if (markedVisible) details.Add("标记");
            unit.Caption = _resources.Add(BattleDamageCaption.Create(
                $"GravitySinkResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (BattleGroundBarrierContact barrier in _fact.BarrierContacts
            .DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create(
                $"GravitySinkBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact,
            -3, blocked ? .74f : .68f);
        if (!blocked)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * .020f * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.20, 88, 112, .18f, 1.2f, 1.3f));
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
