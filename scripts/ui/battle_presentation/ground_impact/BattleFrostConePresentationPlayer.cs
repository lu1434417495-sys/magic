using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// One aggregate contact from detached ground facts; the fan of ice is visual only.
internal sealed class BattleFrostConePresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleFrostConeEffect> _ground = new();
    private readonly List<BattleFrostConeEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleFrostConeEffect _focus;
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
    internal int GroundEffectCount => _ground.Count;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();

    internal BattleFrostConePresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.FrostCone || profile.Template != BattleAnimationTemplateKind.FrostCone)
            throw new ArgumentException("Frost cone requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "FrostCone");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (var before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Frost cone caster has no presentation token.");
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
        var frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);
        if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true) _frames = frames;

        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .34 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .28;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1f);
        Vector2 sourceCellCenter = new(fact.SourceBefore.Anchor.X + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        Vector2 sourceGround = stage.PresentationGroundPosition(sourceCellCenter, fact.SourceBefore.Height);
        Vector2I forward = BattleFacingRules.Direction(CastFacing);
        Vector2 axis = stage.PresentationGroundPosition(sourceCellCenter + new Vector2(forward.X, forward.Y),
            fact.SourceBefore.Height) - sourceGround;
        float farthest = width;
        int farthestCenterStep = 0;
        foreach (var cell in fact.AllowedCells)
        {
            farthest = Math.Max(farthest,
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - sourceGround).Length());
            Vector2I offset = cell.Coord - fact.TargetCoord;
            int side = offset.X * forward.Y - offset.Y * forward.X;
            if (side == 0)
                farthestCenterStep = Math.Max(farthestCenterStep, offset.X * forward.X + offset.Y * forward.Y);
        }
        if (fact.Released)
        {
            foreach (var cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 flow = position - sourceGround;
                Vector2I offset = cell.Coord - fact.TargetCoord;
                int side = offset.X * forward.Y - offset.Y * forward.X;
                int step = offset.X * forward.X + offset.Y * forward.Y;
                var effect = AddEffect(BattleFrostConeEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 1, cell.Coord.X * 73 + cell.Coord.Y * 131,
                    axis, flow.Length() / farthest, width);
                effect.SetConeGeometry(side == 0, side == 0 && step == farthestCenterStep,
                    Math.Clamp((float)Math.Max(0, step) / Math.Max(1, farthestCenterStep), 0, 1),
                    Math.Sign(side));
                _ground.Add(effect);
                _visualCells.Add(cell.Coord);
            }
            foreach (var contact in fact.BarrierContacts)
            {
                Vector2 position = stage.PresentationGroundPosition(contact.ContactCoord, contact.Height);
                _barrierEffects.Add(AddEffect(BattleFrostConeEffectKind.Barrier, position,
                    stage.PresentationDepth(contact.ContactCoord) + 2,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113,
                    Vector2.Zero, 0, width));
            }
        }
        Vector2 focusPosition = stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token);
        _focus = AddEffect(BattleFrostConeEffectKind.Focus, focusPosition,
            _source.Token.ZIndex + 2, 917, axis, 0,
            stage.PresentationTileWidth * profile.EffectScale);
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

    private BattleFrostConeEffect AddEffect(BattleFrostConeEffectKind kind, Vector2 position,
        int depth, int seed, Vector2 direction, float distance, float width)
    {
        var effect = _resources.Add(new BattleFrostConeEffect
        {
            Name = $"FrostCone{kind}{seed}", Position = position, ZIndex = depth,
        });
        effect.Configure(kind, width, _profile.EffectTint, seed, direction, distance);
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
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(.83f, 1.37f, 1.75f),
                    MathF.Exp(-p * 10) * .68f);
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
        double contactOffset = _elapsed - _contactAt;
        var pose = _elapsed < _releaseAt * .4 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Backswing
            : contactOffset < -.16 ? BattleUnitAttackPose.Swing
            : contactOffset < .13 ? BattleUnitAttackPose.Contact
            : contactOffset < .29 ? BattleUnitAttackPose.FollowThrough
            : contactOffset < .44 ? BattleUnitAttackPose.Retract
            : contactOffset < .58 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null) _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        BattlePresentationHitFeedback.Flash(_source.Pose, new Color(.75f, 1.29f, 1.53f),
            _elapsed < _releaseAt ? Progress(0, _releaseAt) * .33f
            : Math.Max(0, 1 - (float)(_elapsed - _releaseAt) / .26f) * .38f);
        _focus.Position = _stage.PresentationCastPoint(_source.Token) ?? _focus.Position;
        float gather = Progress(0, _releaseAt);
        float flow = Progress(_releaseAt, _contactAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _focus.Seek((float)_elapsed, gather,
            _released && _fact.Released && _fact.AllowedCells.Count > 0, flow, ImpactApplied, fade);
        foreach (var effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, flow, ImpactApplied, fade);
        foreach (var effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, _released, flow, ImpactApplied, fade);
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
            if (unit.Result is not { } hit) continue;
            AppliedUnitCount++;
            string label = hit.Damage > 0 ? $"−{hit.Damage}"
                : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
                : hit.Immune ? "免疫" : "抵消";
            var details = new List<string>();
            if (hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
            if (hit.AppliedStatusIds.Contains((StringName)"slow") && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(s => s.StatusId == "slow") == true) details.Add("减速");
            if (hit.DamageSaveSucceeded) details.Add("豁免成功");
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"FrostConeResult{unit.Before.UnitId}",
                label, _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details), hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (var barrier in _fact.BarrierContacts.DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create($"FrostConeBarrier{barrier.BarrierId}",
                "阻断", _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        _resources.Play(_fact.AllowedCells.Count == 0 ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -3);
        _shake.Start(_elapsed, _stage.PresentationTileWidth * .018f * _profile.ShakeScale,
            new BattlePresentationShake.Wave(.12, 170, 137, .2f, 1.1f, .45f));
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
