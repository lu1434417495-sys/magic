using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The mist consumes detached ground-impact facts. It never derives range,
// saves, damage, statuses, persistence, or barrier clipping.
internal sealed class BattleGraveMistPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleGraveMistEffect> _ground = new();
    private readonly List<BattleGraveMistEffect> _targetClimbs = new();
    private readonly List<BattleGraveMistEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleGraveMistEffect _casterEffect;
    private readonly Vector2 _castDirection;
    private readonly double _releaseAt, _contactAt, _endAt;
    private NativeLeaseScope _mistLease;
    private Shader _mistShader;
    private double _elapsed;
    private bool _released, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesAttackPoses => _frames != null;
    internal bool UsesMistShader => _mistShader != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }
    internal int GroundEffectCount => _ground.Count;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();

    internal BattleGraveMistPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.GraveMist
            || profile.Template != BattleAnimationTemplateKind.GraveMist)
            throw new ArgumentException("Grave mist requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "GraveMist");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Grave mist caster has no presentation token.");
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

        Vector2 sourceCenter = new(fact.SourceBefore.Anchor.X
            + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        Vector2 sourceGround = stage.PresentationGroundPosition(sourceCenter, fact.SourceBefore.Height);
        Vector2 targetGround = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        _castDirection = (targetGround - sourceGround).Normalized();
        if (_castDirection == Vector2.Zero) _castDirection = Vector2.Right;

        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .44 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.14f);
        if (fact.Released && fact.AllowedCells.Count > 0)
        {
            _mistLease = new NativeLeaseScope(nameof(BattleGraveMistPresentationPlayer),
                LifetimeDomain.SceneTree);
            _mistShader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_grave_mist.gdshader");
        }
        if (fact.Released)
        {
            Vector2 targetCenter = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 radial = targetCenter - position;
                Vector2 inward = radial.LengthSquared() > .0001f ? radial.Normalized() : _castDirection;
                Vector2 fieldOffset = (position - targetCenter) / Math.Max(width, 1);
                float centerStrength = 1 - Math.Clamp(radial.Length() / Math.Max(width * 2.4f, 1), 0, 1);
                _ground.Add(AddEffect(BattleGraveMistEffectKind.Cell,
                    position,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"GraveMistCell{cell.Coord.X}_{cell.Coord.Y}", CreateMistMaterial(cell.Coord),
                    inward, fieldOffset, centerStrength));
                _visualCells.Add(cell.Coord);
            }

            foreach (BattleGroundImpactTarget hit in fact.Targets)
            {
                bool affected = (!hit.HasAttackRoll || hit.Hit)
                    && (hit.Damage > 0 || hit.ShieldAbsorbed > 0 || hit.AppliedStatusIds.Count > 0);
                if (!affected) continue;
                Vector2 coord = new(hit.TargetBefore.Anchor.X
                    + (hit.TargetBefore.Footprint.X - 1) * .5f,
                    hit.TargetBefore.Anchor.Y + (hit.TargetBefore.Footprint.Y - 1) * .5f);
                _targetClimbs.Add(AddEffect(BattleGraveMistEffectKind.TargetClimb,
                    stage.PresentationGroundPosition(coord, hit.TargetBefore.Height),
                    stage.PresentationDepth(coord) + 4,
                    hit.TargetBefore.Anchor.X * 113 + hit.TargetBefore.Anchor.Y * 199,
                    stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.08f),
                    $"GraveMistTargetClimb{hit.TargetBefore.UnitId}"));
            }
            var seenBarriers = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barrierEffects.Add(AddEffect(BattleGraveMistEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"GraveMistBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleGraveMistEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "GraveMistCaster");
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -7, .82f);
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

    private ShaderMaterial CreateMistMaterial(Vector2I coord) => _mistLease.Own(
        new ShaderMaterial { Shader = _mistShader }, $"grave mist volume {coord.X},{coord.Y}");

    private BattleGraveMistEffect AddEffect(BattleGraveMistEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial mistMaterial = null,
        Vector2? inwardDirection = null, Vector2? fieldOffset = null, float centerStrength = 0)
    {
        var effect = _resources.Add(new BattleGraveMistEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleGraveMistEffectKind.Caster ? _resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, _stage.PresentationTileWidth, _profile.EffectTint,
            seed, _castDirection, position, mistMaterial, inwardDirection, fieldOffset,
            centerStrength);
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
                -7, .78f);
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
                && (result.Damage > 0 || result.ShieldAbsorbed > 0
                    || result.AppliedStatusIds.Count > 0);
            if (struck)
            {
                float recoil = MathF.Sin(Math.Min(1, recovery * 3.0f) * MathF.PI);
                unit.Pose.LeanAroundFeet(new Vector2(_castDirection.X * .07f, 1).Normalized(),
                    recoil * .021f, recoil * .008f, _stage.PresentationTileWidth,
                    _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose,
                    new Color(.36f, .96f, .76f), recoil * .35f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color,
                    Math.Clamp(recovery * 1.24f, 0, 1));
            }
        }
        foreach (BattleDamageCaption caption in _barrierCaptions) caption.Seek(recovery);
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
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .26 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .69 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .11 ? BattleUnitAttackPose.Contact
            : afterRelease < .30 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .51 ? BattleUnitAttackPose.Retract
            : afterRelease < .72 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X, -1).Normalized(),
                -.065f * cast, .019f * cast, _stage.PresentationTileWidth,
                _stage.PresentationBodyCenter(_source.Token));
        }
        _casterEffect.Position = _stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        float gather = Progress(0, _releaseAt);
        float travel = Progress(_releaseAt, _contactAt);
        float impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released
            ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _casterEffect.Seek((float)_elapsed, gather, _released && _fact.Released,
            travel, ImpactApplied, impact, fade);
        foreach (BattleGraveMistEffect effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
        foreach (BattleGraveMistEffect effect in _targetClimbs)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
        foreach (BattleGraveMistEffect effect in _barrierEffects)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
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
            bool frailtyVisible = !missed
                && hit.AppliedStatusIds.Contains((StringName)"hex_of_frailty")
                && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(status =>
                    status.StatusId == "hex_of_frailty") == true;
            if (frailtyVisible) details.Add("衰弱咒");
            unit.Caption = _resources.Add(BattleDamageCaption.Create(
                $"GraveMistResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (BattleGroundBarrierContact barrier in _fact.BarrierContacts
            .DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create(
                $"GraveMistBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                    - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact,
            -6, .80f);
        if (!blocked)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * .007f * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.14, 142, 117, .24f, .92f, .38f));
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
        _mistShader = null;
        _mistLease?.Dispose();
        _mistLease = null;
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
