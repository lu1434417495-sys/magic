using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Erupts only on committed cells, then applies the frozen unit and barrier
// snapshots once. The presentation never infers stagger or recomputes damage.
internal sealed class BattleInfernoPillarPresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class UnitVisual
    {
        internal Node2D Token; internal BattlePresentationBodyPose Pose; internal Color Color;
        internal BattleActionUnitSnapshot Before, Impact, After;
        internal BattleGroundImpactTarget Result; internal BattleDamageCaption Caption;
    }

    private readonly IBattlePresentationStage _stage;
    private readonly BattleGroundImpactPresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationShake _shake;
    private readonly Dictionary<StringName, UnitVisual> _units = new();
    private readonly List<BattleInfernoPillarEffect> _pillars = new(), _barriers = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleInfernoPillarEffect _caster;
    private readonly Vector2 _direction;
    private readonly double _releaseAt, _contactAt, _endAt;
    private NativeLeaseScope _shaderLease;
    private Shader _shader;
    private double _elapsed;
    private bool _released, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal BattleFacing CastFacing { get; }
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();
    internal int AppliedUnitCount { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesAttackPoses => _frames != null;

    internal BattleInfernoPillarPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile; profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.InfernoPillar
            || profile.Template != BattleAnimationTemplateKind.InfernoPillar)
            throw new ArgumentException("Inferno pillar requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "InfernoPillar"); _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (var before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Inferno pillar caster has no presentation token.");
        foreach (var after in fact.UnitsAfter) if (_units.TryGetValue(after.UnitId, out var unit)) unit.After = after;
        foreach (var impact in fact.UnitsAtImpact ?? fact.UnitsAfter) if (_units.TryGetValue(impact.UnitId, out var unit)) unit.Impact = impact;
        foreach (var result in fact.Targets) if (_units.TryGetValue(result.TargetBefore.UnitId, out var unit)) unit.Result = result;
        _source.After = fact.SourceAfter;

        Vector2I castVector = fact.TargetCoord * 2 - (fact.SourceBefore.Anchor * 2 + fact.SourceBefore.Footprint - Vector2I.One);
        CastFacing = BattleFacingRules.FaceVector(castVector, fact.SourceBefore.Facing);
        stage.SetPresentationAttackFacing(_source.Token, fact.SourceBefore, CastFacing);
        _source.Pose.Capture(); _frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);
        Vector2 sourceCenter = new(fact.SourceBefore.Anchor.X + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        Vector2 target = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        _direction = (target - stage.PresentationGroundPosition(sourceCenter, fact.SourceBefore.Height)).Normalized();
        if (_direction == Vector2.Zero) _direction = Vector2.Right;
        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .34 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds : _releaseAt + .24;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released && fact.AllowedCells.Count > 0)
        {
            _shaderLease = new NativeLeaseScope(nameof(BattleInfernoPillarPresentationPlayer), LifetimeDomain.SceneTree);
            _shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>("res://assets/shaders/battle_inferno_pillar.gdshader");
        }
        if (fact.Released)
        {
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(c =>
                MathF.Abs((stage.PresentationGroundPosition(c.Coord, c.Height) - target).Dot(_direction)));
            foreach (var cell in fact.AllowedCells)
            {
                Vector2 point = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float delay = maxDistance <= .01f ? 0 : MathF.Abs((point - target).Dot(_direction)) / maxDistance * .28f;
                _pillars.Add(AddEffect(BattleInfernoPillarEffectKind.Pillar, point,
                    stage.PresentationDepth(cell.Coord) + 3, cell.Coord.X * 107 + cell.Coord.Y * 173,
                    width, $"InfernoPillarCell{cell.Coord.X}_{cell.Coord.Y}", delay, CreateMaterial(cell.Coord)));
                _visualCells.Add(cell.Coord);
            }
            var seen = new HashSet<(StringName, Vector2)>();
            foreach (var contact in fact.BarrierContacts)
                if (seen.Add((contact.BarrierId, contact.ContactCoord)))
                    _barriers.Add(AddEffect(BattleInfernoPillarEffectKind.Barrier,
                        stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                        stage.PresentationDepth(contact.ContactCoord) + 5,
                        contact.TargetCoord.X * 109 + contact.TargetCoord.Y * 179, width,
                        $"InfernoPillarBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
        }
        _caster = AddEffect(BattleInfernoPillarEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token) ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 5, 1093, stage.PresentationTileWidth * profile.EffectScale, "InfernoPillarCaster");
        IsPlaying = true; Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -5, .86f); UpdateVisuals();
    }

    private ShaderMaterial CreateMaterial(Vector2I coord) => _shaderLease.Own(
        new ShaderMaterial { Shader = _shader }, $"inferno pillar {coord.X},{coord.Y}");

    private BattleInfernoPillarEffect AddEffect(BattleInfernoPillarEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0, ShaderMaterial material = null)
    {
        var effect = _resources.Add(new BattleInfernoPillarEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleInfernoPillarEffectKind.Caster ? _resources.AdditiveMaterial : null
        });
        effect.Configure(kind, width, _profile.EffectTint, seed, delay, material); return effect;
    }

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        Node2D token = _stage.PreparePresentationToken(snapshot); if (token == null) return;
        _units.Add(snapshot.UnitId, new UnitVisual
        {
            Token = token,
            Before = snapshot,
            Impact = snapshot,
            After = snapshot,
            Pose = new(token, _stage.PresentationGroundBias),
            Color = token.Modulate
        });
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        if (!_released && _elapsed >= _releaseAt)
        { _released = true; _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle, -4, .92f); }
        if (_fact.Released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        UpdateVisuals();
        float p = Progress(_contactAt, _endAt);
        foreach (var unit in _units.Values)
        {
            if (!ImpactApplied || !GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Caption?.Seek(p); if (unit == _source) continue; unit.Pose.Restore();
            bool struck = unit.Result is { } r && (!r.HasAttackRoll || r.Hit)
                && (r.Damage > 0 || r.ShieldAbsorbed > 0 || r.AppliedStatusIds.Count > 0);
            if (struck)
            {
                float recoil = MathF.Sin(Math.Min(1, p * 3.2f) * MathF.PI);
                unit.Pose.LeanAroundFeet(new Vector2(_direction.X * .18f, 1).Normalized(), recoil * .045f,
                    recoil * .014f, _stage.PresentationTileWidth, _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(1.28f, .42f, .07f), recoil * .58f);
            }
            if (!unit.Impact.IsAlive) { unit.Token.Visible = true; BattlePresentationHitFeedback.Fade(unit.Token, unit.Color, Math.Clamp(p * 1.3f, 0, 1)); }
        }
        foreach (var caption in _barrierCaptions) caption.Seek(p);
        _shake.Update(_elapsed); _resources.ReapAudio();
        Stage = _elapsed < _releaseAt ? BattleActionPresentationStage.Anticipation
            : _elapsed < _contactAt ? BattleActionPresentationStage.Strike
            : _elapsed < _contactAt + _profile.ImpactHoldSeconds ? BattleActionPresentationStage.Impact
            : BattleActionPresentationStage.Recovery;
        if (_elapsed >= _endAt) Dispose();
    }

    private void UpdateVisuals()
    {
        _source.Pose.Restore(); double after = _elapsed - _releaseAt;
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .24 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .66 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing : after < .12 ? BattleUnitAttackPose.Contact
            : after < .32 ? BattleUnitAttackPose.FollowThrough : after < .52 ? BattleUnitAttackPose.Retract
            : after < .72 ? BattleUnitAttackPose.Recover : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null) _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_direction.X, -1).Normalized(), -.075f * cast,
                .023f * cast, _stage.PresentationTileWidth, _stage.PresentationBodyCenter(_source.Token));
        }
        _caster.Position = _stage.PresentationCastPoint(_source.Token) ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        float gather = Progress(0, _releaseAt), surge = Progress(_releaseAt, _contactAt), impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt) : Progress(_releaseAt, _endAt);
        _caster.Seek((float)_elapsed, gather, _released && _fact.Released, surge, ImpactApplied, impact, fade);
        foreach (var effect in _pillars) effect.Seek((float)_elapsed, gather, _released, surge, ImpactApplied, impact, fade);
        foreach (var effect in _barriers) effect.Seek((float)_elapsed, gather, _released, surge, ImpactApplied, impact, fade);
    }

    private void ApplyImpact()
    {
        foreach (var contact in _fact.BarrierInteractions) _stage.PresentBarrierContact(contact);
        ImpactApplied = true;
        foreach (var unit in _units.Values)
        {
            unit.Pose.Restore(); _stage.SetPresentationPose(unit.Token, unit.Impact); _stage.SetPresentationHealth(unit.Token, unit.Impact);
            unit.Token.Visible = unit.Impact.IsAlive || unit.Before.IsAlive; unit.Pose.Capture();
        }
        foreach (var hit in _fact.Targets)
        {
            if (!_units.TryGetValue(hit.TargetBefore.UnitId, out var unit)) continue; AppliedUnitCount++;
            bool missed = hit.HasAttackRoll && !hit.Hit;
            bool status = !missed && unit.Impact.IsAlive && hit.AppliedStatusIds.Any(id => unit.Impact.StatusVisuals?.Any(v => v.StatusId == id) == true);
            string label = missed ? "未命中" : hit.Damage > 0 ? $"−{hit.Damage}" : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
                : status ? "生效" : hit.Immune ? "免疫" : "抵消";
            var details = new List<string>();
            if (!missed && hit.Critical) details.Add("暴击");
            if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
            if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
            if (!missed && unit.Impact.IsAlive) foreach (StringName id in hit.AppliedStatusIds.Distinct())
                    if (unit.Impact.StatusVisuals?.Any(v => v.StatusId == id) == true) details.Add(BattleStatusSemanticTable.GetDisplayLabel(id));
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"InfernoPillarResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details), hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing); _source.Pose.Capture();
        foreach (var barrier in _fact.BarrierContacts.DistinctBy(c => c.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create($"InfernoPillarBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height) - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -3, blocked ? .82f : .88f);
        if (!blocked) _shake.Start(_elapsed, _stage.PresentationTileWidth * .020f * _profile.ShakeScale,
            new BattlePresentationShake.Wave(.18, 199, 167, .15f, .9f, .62f));
    }

    private float Progress(double start, double end) => (float)Math.Clamp((_elapsed - start) / Math.Max(.001, end - start), 0, 1);

    public void Dispose()
    {
        if (_disposed) return; _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None; _shake.Dispose();
        foreach (var effect in _pillars) effect.DetachMaterial();
        _resources.Dispose(); _shader = null; _shaderLease?.Dispose(); _shaderLease = null;
        foreach (var unit in _units.Values) if (GodotObject.IsInstanceValid(unit.Token))
            {
                unit.Pose.Restore(); unit.Token.Modulate = unit.Color; _stage.SetPresentationPose(unit.Token, unit.After);
                _stage.SetPresentationHealth(unit.Token, unit.After); unit.Token.Visible = unit.After.IsAlive;
            }
    }
}
