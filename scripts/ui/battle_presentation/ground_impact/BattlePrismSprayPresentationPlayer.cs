using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Projects one committed prism-spray contact. The fan is drawn only on the
// frozen allowed cells and marked decoration requires the committed snapshot.
internal sealed class BattlePrismSprayPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattlePrismSprayEffect> _ground = new();
    private readonly List<BattlePrismSprayEffect> _barriers = new();
    private readonly List<BattlePrismSprayEffect> _marks = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattlePrismSprayEffect _caster;
    private readonly Vector2 _flow;
    private readonly double _releaseAt, _contactAt, _endAt;
    private NativeLeaseScope _shaderLease;
    private Shader _shader;
    private double _elapsed;
    private bool _released, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal BattleFacing CastFacing { get; }
    internal bool UsesAttackPoses => _frames != null;
    internal bool UsesPrismShader => _shader != null;
    internal int GroundEffectCount => _ground.Count;
    internal int MarkEffectCount => _marks.Count;
    internal int AppliedUnitCount { get; private set; }
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();

    internal BattlePrismSprayPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile; profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.PrismSpray
            || profile.Template != BattleAnimationTemplateKind.PrismSpray)
            throw new ArgumentException("Prism spray requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "PrismSpray");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Prism spray caster has no presentation token.");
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
        _flow = (targetGround - sourceGround).Normalized();
        if (_flow == Vector2.Zero) _flow = Vector2.Right;
        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .31 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .22;
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released && fact.AllowedCells.Count > 0)
        {
            _shaderLease = new NativeLeaseScope(nameof(BattlePrismSprayPresentationPlayer), LifetimeDomain.SceneTree);
            _shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_prism_spray.gdshader");
        }
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                _ground.Add(AddEffect(BattlePrismSprayEffectKind.Cell, ground,
                    stage.PresentationDepth(cell.Coord) + 2, cell.Coord.X * 97 + cell.Coord.Y * 157,
                    width, $"PrismSprayCell{cell.Coord.X}_{cell.Coord.Y}", CreateMaterial(cell.Coord)));
                _visualCells.Add(cell.Coord);
            }
            var seen = new HashSet<(StringName, Vector2)>();
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (!seen.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barriers.Add(AddEffect(BattlePrismSprayEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 101 + contact.TargetCoord.Y * 137, width,
                    $"PrismSprayBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
            foreach (BattleGroundImpactTarget result in fact.Targets)
            {
                bool marked = result.AppliedStatusIds.Contains((StringName)"marked")
                    && result.TargetAtImpact.IsAlive
                    && result.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == "marked") == true;
                if (!marked || !_units.TryGetValue(result.TargetBefore.UnitId, out UnitVisual unit)) continue;
                _marks.Add(AddEffect(BattlePrismSprayEffectKind.Mark,
                    unit.Token.Position + stage.PresentationBodyCenter(unit.Token) * new Vector2(1, .72f),
                    unit.Token.ZIndex + 3, result.TargetBefore.Anchor.X * 211 + result.TargetBefore.Anchor.Y * 337, width * .72f,
                    $"PrismSprayMark{result.TargetBefore.UnitId}"));
            }
        }
        _caster = AddEffect(BattlePrismSprayEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 1103, stage.PresentationTileWidth * profile.EffectScale,
            "PrismSprayCaster");
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -7, 1.13f);
        UpdateVisuals();
    }

    private ShaderMaterial CreateMaterial(Vector2I coord) => _shaderLease.Own(
        new ShaderMaterial { Shader = _shader }, $"prism spray {coord.X},{coord.Y}");

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        Node2D token = _stage.PreparePresentationToken(snapshot);
        if (token == null) return;
        _units.Add(snapshot.UnitId, new UnitVisual { Token = token, Before = snapshot,
            Impact = snapshot, After = snapshot, Pose = new(token, _stage.PresentationGroundBias),
            Color = token.Modulate });
    }

    private BattlePrismSprayEffect AddEffect(BattlePrismSprayEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial material = null)
    {
        var effect = _resources.Add(new BattlePrismSprayEffect { Name = name, Position = position,
            ZIndex = depth, Material = kind == BattlePrismSprayEffectKind.Caster
                ? _resources.AdditiveMaterial : null });
        effect.Configure(kind, width, _stage.PresentationTileWidth, _profile.EffectTint,
            seed, _flow, position, material);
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
                -6, 1.18f);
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
                && (result.Damage > 0 || result.ShieldAbsorbed > 0 || result.AppliedStatusIds.Count > 0);
            if (struck)
            {
                float beat = MathF.Sin(Math.Min(1, recovery * 3.4f) * MathF.PI);
                unit.Pose.LeanAroundFeet(new Vector2(_flow.X * .08f, 1).Normalized(), beat * .019f,
                    beat * .006f, _stage.PresentationTileWidth, _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(1.16f, 1.12f, 1.22f), beat * .43f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color, Math.Clamp(recovery * 1.28f, 0, 1));
            }
        }
        foreach (BattleDamageCaption caption in _barrierCaptions) caption.Seek(recovery);
        _shake.Update(_elapsed); _resources.ReapAudio();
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
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .36 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .78 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .09 ? BattleUnitAttackPose.Contact
            : afterRelease < .24 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .46 ? BattleUnitAttackPose.Retract : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null) _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_flow.X, -1).Normalized(), -.062f * cast,
                .014f * cast, _stage.PresentationTileWidth, _stage.PresentationBodyCenter(_source.Token));
        }
        _caster.Position = _stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        float gather = Progress(0, _releaseAt), travel = Progress(_releaseAt, _contactAt);
        float impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _caster.Seek((float)_elapsed, gather, _released && _fact.Released, travel, ImpactApplied, impact, fade);
        foreach (BattlePrismSprayEffect effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
        foreach (BattlePrismSprayEffect effect in _barriers)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
        foreach (BattlePrismSprayEffect effect in _marks)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
    }

    private void ApplyImpact()
    {
        foreach (BattleBarrierPresentation contact in _fact.BarrierInteractions) _stage.PresentBarrierContact(contact);
        ImpactApplied = true;
        foreach (UnitVisual unit in _units.Values)
        {
            unit.Pose.Restore(); _stage.SetPresentationPose(unit.Token, unit.Impact);
            _stage.SetPresentationHealth(unit.Token, unit.Impact);
            unit.Token.Visible = unit.Impact.IsAlive || unit.Before.IsAlive; unit.Pose.Capture();
        }
        foreach (BattleGroundImpactTarget hit in _fact.Targets)
        {
            if (!_units.TryGetValue(hit.TargetBefore.UnitId, out UnitVisual unit)) continue;
            AppliedUnitCount++;
            bool missed = hit.HasAttackRoll && !hit.Hit;
            string label = missed ? "未命中" : hit.Damage > 0 ? $"−{hit.Damage}"
                : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}" : hit.Immune ? "免疫" : "抵消";
            var details = new List<string>();
            if (!missed && hit.Critical) details.Add("暴击");
            if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
            if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "敏捷豁免成功·半伤" : "敏捷豁免成功");
            bool marked = !missed && hit.AppliedStatusIds.Contains((StringName)"marked")
                && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(status => status.StatusId == "marked") == true;
            if (marked) details.Add(BattleStatusSemanticTable.GetDisplayLabel((StringName)"marked"));
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"PrismSprayResult{unit.Before.UnitId}",
                label, _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details), hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing); _source.Pose.Capture();
        foreach (BattleGroundBarrierContact barrier in _fact.BarrierContacts.DistinctBy(c => c.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create(
                $"PrismSprayBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                    - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -5, 1.16f);
        if (!blocked) _shake.Start(_elapsed, _stage.PresentationTileWidth * .006f * _profile.ShakeScale,
            new BattlePresentationShake.Wave(.11, 181, 149, .22f, .86f, .33f));
    }

    private float Progress(double start, double end) =>
        (float)Math.Clamp((_elapsed - start) / Math.Max(.001, end - start), 0, 1);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None;
        _shake.Dispose(); _resources.Dispose(); _shader = null; _shaderLease?.Dispose(); _shaderLease = null;
        foreach (UnitVisual unit in _units.Values)
        {
            if (!GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Pose.Restore(); unit.Token.Modulate = unit.Color;
            _stage.SetPresentationPose(unit.Token, unit.After); _stage.SetPresentationHealth(unit.Token, unit.After);
            unit.Token.Visible = unit.After.IsAlive;
        }
    }
}
