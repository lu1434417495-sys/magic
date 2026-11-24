using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// One sculpted construct anchors the selected cell; subordinate arcane waves
// keep the other committed cells readable without duplicating the full turret.
internal sealed class BattleArcaneTurretPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleArcaneTurretEffect> _ground = new();
    private readonly List<BattleArcaneTurretEffect> _barriers = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleArcaneTurretEffect _casterEffect;
    private readonly Vector2 _direction;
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
    internal bool UsesArcaneTurretShader => _shader != null;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();
    internal int GroundEffectCount => _ground.Count;
    internal int AppliedUnitCount { get; private set; }

    internal BattleArcaneTurretPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.ArcaneTurret
            || profile.Template != BattleAnimationTemplateKind.ArcaneTurret)
            throw new ArgumentException("Arcane turret requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "ArcaneTurret");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Arcane turret caster has no presentation token.");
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
        _direction = (targetGround - sourceGround).Normalized();
        if (_direction == Vector2.Zero) _direction = ResolveLineDirection(stage, fact, targetGround);

        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .52 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released)
        {
            _shaderLease = new NativeLeaseScope(nameof(BattleArcaneTurretPresentationPlayer), LifetimeDomain.SceneTree);
            _shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_arcane_turret.gdshader");
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(cell =>
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - targetGround).Length());
            foreach (var cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float delay = maxDistance <= .01f ? 0
                    : (position - targetGround).Length() / maxDistance * .22f;
                _ground.Add(AddEffect(BattleArcaneTurretEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 3,
                    cell.Coord.X * 149 + cell.Coord.Y * 211, width,
                    $"ArcaneTurretCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    CreateMaterial(cell.Coord), cell.Coord == fact.TargetCoord ? 1f : 0f));
                _visualCells.Add(cell.Coord);
            }
            var seen = new HashSet<(StringName, Vector2)>();
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (!seen.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barriers.Add(AddEffect(BattleArcaneTurretEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 151 + contact.TargetCoord.Y * 223, width,
                    $"ArcaneTurretBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleArcaneTurretEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 1201, stage.PresentationTileWidth * profile.EffectScale,
            "ArcaneTurretCaster");
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -7, .96f);
        UpdateVisuals();
    }

    private static Vector2 ResolveLineDirection(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, Vector2 targetGround)
    {
        Vector2 direction = fact.AllowedCells.Select(cell =>
            stage.PresentationGroundPosition(cell.Coord, cell.Height) - targetGround)
            .OrderByDescending(offset => offset.LengthSquared()).FirstOrDefault().Normalized();
        return direction == Vector2.Zero ? Vector2.Right : direction;
    }

    private ShaderMaterial CreateMaterial(Vector2I coord) => _shaderLease.Own(new ShaderMaterial
    {
        Shader = _shader,
    }, $"arcane turret {coord.X},{coord.Y}");

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        Node2D token = _stage.PreparePresentationToken(snapshot);
        if (token == null) return;
        _units.Add(snapshot.UnitId, new UnitVisual
        {
            Token = token, Before = snapshot, Impact = snapshot, After = snapshot,
            Pose = new(token, _stage.PresentationGroundBias), Color = token.Modulate,
        });
    }

    private BattleArcaneTurretEffect AddEffect(BattleArcaneTurretEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name, float delay = 0,
        ShaderMaterial material = null, float primaryWeight = 1)
    {
        var effect = _resources.Add(new BattleArcaneTurretEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleArcaneTurretEffectKind.Caster ? _resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, _profile.EffectTint, seed, _direction, delay, material, primaryWeight);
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
                -6, 1.12f);
        }
        if (_fact.Released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        UpdateVisuals();
        float recovery = Progress(_contactAt, _endAt);
        foreach (UnitVisual unit in _units.Values)
        {
            if (!ImpactApplied || !GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Caption?.Seek(recovery);
            if (unit != _source && IsStruck(unit))
            {
                unit.Pose.Restore();
                float recoil = MathF.Sin(Math.Min(1, recovery * 3.2f) * MathF.PI);
                unit.Pose.LeanAroundFeet(new Vector2(_direction.X * .08f, 1).Normalized(),
                    recoil * .030f, recoil * .010f, _stage.PresentationTileWidth,
                    _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose,
                    new Color(.78f, .52f, 1.30f), recoil * .48f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color,
                    Math.Clamp(recovery * 1.3f, 0, 1));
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

    private static bool IsStruck(UnitVisual unit) => unit.Result is { } result
        && (!result.HasAttackRoll || result.Hit)
        && (result.Damage > 0 || result.ShieldAbsorbed > 0 || result.AppliedStatusIds.Count > 0);

    private void UpdateVisuals()
    {
        _source.Pose.Restore();
        double afterRelease = _elapsed - _releaseAt;
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .26 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .66 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .16 ? BattleUnitAttackPose.Contact
            : afterRelease < .38 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .58 ? BattleUnitAttackPose.Retract
            : afterRelease < .78 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_direction.X, -1).Normalized(),
                -.052f * cast, .012f * cast, _stage.PresentationTileWidth,
                _stage.PresentationBodyCenter(_source.Token));
        }
        _casterEffect.Position = _stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        float gather = Progress(0, _releaseAt);
        float travel = Progress(_releaseAt, _contactAt);
        float impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _casterEffect.Seek((float)_elapsed, gather, _released && _fact.Released,
            travel, ImpactApplied, impact, fade);
        foreach (BattleArcaneTurretEffect effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
        foreach (BattleArcaneTurretEffect effect in _barriers)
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
            bool visibleStatus = !missed && unit.Impact.IsAlive
                && hit.AppliedStatusIds.Any(id =>
                    unit.Impact.StatusVisuals?.Any(value => value.StatusId == id) == true);
            string label = missed ? "未命中" : hit.Damage > 0 ? $"−{hit.Damage}"
                : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
                : visibleStatus ? "生效" : hit.Immune ? "免疫" : "抵消";
            var details = new List<string>();
            if (!missed && hit.Critical) details.Add("暴击");
            if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0)
                details.Add($"护盾 −{hit.ShieldAbsorbed}");
            if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
            if (!missed && unit.Impact.IsAlive)
                foreach (StringName status in hit.AppliedStatusIds.Distinct())
                    if (unit.Impact.StatusVisuals?.Any(value => value.StatusId == status) == true)
                        details.Add(BattleStatusSemanticTable.GetDisplayLabel(status));
            unit.Caption = _resources.Add(BattleDamageCaption.Create(
                $"ArcaneTurretResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (BattleGroundBarrierContact barrier in _fact.BarrierContacts.DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create(
                $"ArcaneTurretBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                    - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact,
            -5, blocked ? .88f : 1.18f);
        if (!blocked)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * .008f * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.10, 311, 269, .14f, .80f, .22f));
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
        _shader = null;
        _shaderLease?.Dispose();
        _shaderLease = null;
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
