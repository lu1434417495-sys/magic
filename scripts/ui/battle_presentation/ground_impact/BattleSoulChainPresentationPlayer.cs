using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Plays one committed soul-chain ground impact. The broken chain is a brief
// contact silhouette only; it never creates a persistent link or follow-up hit.
internal sealed class BattleSoulChainPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleSoulChainEffect> _chains = new();
    private readonly List<BattleSoulChainEffect> _locks = new();
    private readonly List<BattleSoulChainEffect> _barriers = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleSoulChainEffect _casterEffect;
    private readonly Vector2 _castDirection;
    private readonly double _releaseAt, _contactAt, _endAt;
    private NativeLeaseScope _soulLease;
    private Shader _soulShader;
    private double _elapsed;
    private bool _released, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesAttackPoses => _frames != null;
    internal bool UsesSoulShader => _soulShader != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }
    internal int GroundEffectCount => _chains.Count;
    internal int LockEffectCount => _locks.Count;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();

    internal BattleSoulChainPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.SoulChain
            || profile.Template != BattleAnimationTemplateKind.SoulChain)
            throw new ArgumentException("Soul chain requires matching typed facts and profile.");

        _resources = new(stage, profile, options, "SoulChain");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Soul chain caster has no presentation token.");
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
        _contactAt = _releaseAt + .34 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released && fact.AllowedCells.Count > 0)
        {
            _soulLease = new NativeLeaseScope(nameof(BattleSoulChainPresentationPlayer),
                LifetimeDomain.SceneTree);
            _soulShader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_soul_chain.gdshader");
        }
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells) _visualCells.Add(cell.Coord);
            var ordered = fact.AllowedCells
                .Select(cell => (Cell: cell,
                    Point: stage.PresentationGroundPosition(cell.Coord, cell.Height)))
                .OrderBy(entry => (entry.Point - targetGround).Dot(_castDirection)).ToArray();
            for (int index = 0; index < ordered.Length; index++)
            {
                var effect = _resources.Add(new BattleSoulChainEffect
                {
                    Name = $"SoulChainLink{ordered[index].Cell.Coord.X}_{ordered[index].Cell.Coord.Y}",
                    Position = ordered[index].Point,
                    Rotation = _castDirection.Angle(),
                    ZIndex = stage.PresentationDepth(ordered[index].Cell.Coord) + 3,
                });
                effect.Configure(BattleSoulChainEffectKind.Chain, width,
                    stage.PresentationTileWidth * .86f, profile.EffectTint,
                    ordered[index].Cell.Coord.X * 83 + ordered[index].Cell.Coord.Y * 149,
                    index, Math.Max(1, ordered.Length), CreateSoulMaterial(ordered[index].Cell.Coord));
                _chains.Add(effect);
            }
            foreach (BattleGroundImpactTarget hit in fact.Targets)
            {
                Vector2 center = new(hit.TargetBefore.Anchor.X
                    + (hit.TargetBefore.Footprint.X - 1) * .5f,
                    hit.TargetBefore.Anchor.Y + (hit.TargetBefore.Footprint.Y - 1) * .5f);
                _locks.Add(AddDecoration(BattleSoulChainEffectKind.Lock,
                    stage.PresentationGroundPosition(center, hit.TargetBefore.Height),
                    stage.PresentationDepth(center) + 5,
                    hit.TargetBefore.Anchor.X * 113 + hit.TargetBefore.Anchor.Y * 199,
                    stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.06f),
                    $"SoulChainLock{hit.TargetBefore.UnitId}"));
            }
            var seenBarriers = new HashSet<(StringName, Vector2)>();
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barriers.Add(AddDecoration(BattleSoulChainEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"SoulChainBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddDecoration(BattleSoulChainEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 971, stage.PresentationTileWidth * profile.EffectScale,
            "SoulChainCaster");
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -8, .76f);
        UpdateVisuals();
    }

    private ShaderMaterial CreateSoulMaterial(Vector2I coord) => _soulLease.Own(
        new ShaderMaterial { Shader = _soulShader }, $"soul chain ribbon {coord.X},{coord.Y}");

    private BattleSoulChainEffect AddDecoration(BattleSoulChainEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name)
    {
        var effect = _resources.Add(new BattleSoulChainEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleSoulChainEffectKind.Caster ? _resources.AdditiveMaterial : null,
            Rotation = kind is BattleSoulChainEffectKind.Caster or BattleSoulChainEffectKind.Barrier
                ? _castDirection.Angle() : 0,
        });
        effect.Configure(kind, width, width, _profile.EffectTint, seed, 0, 1);
        return effect;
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

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle,
                -8, .72f);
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
                float pull = MathF.Sin(Math.Min(1, recovery * 3.1f) * MathF.PI);
                unit.Pose.LeanAroundFeet(new Vector2(-_castDirection.X * .12f, 1).Normalized(),
                    pull * .022f, pull * .007f, _stage.PresentationTileWidth,
                    _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose,
                    new Color(.32f, .92f, .55f), pull * .38f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color,
                    Math.Clamp(recovery * 1.25f, 0, 1));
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
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .32 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .72 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .12 ? BattleUnitAttackPose.Contact
            : afterRelease < .32 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .52 ? BattleUnitAttackPose.Retract
            : afterRelease < .72 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X, -1).Normalized(),
                -.052f * cast, .015f * cast, _stage.PresentationTileWidth,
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
        foreach (BattleSoulChainEffect effect in _chains)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
        foreach (BattleSoulChainEffect effect in _locks)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
        foreach (BattleSoulChainEffect effect in _barriers)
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
            string label = missed ? "未命中" : hit.Damage > 0 ? $"−{hit.Damage}"
                : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
                : hit.Immune ? "免疫" : "抵消";
            var details = new List<string>();
            if (!missed && hit.Critical) details.Add("暴击");
            if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0)
                details.Add($"护盾 −{hit.ShieldAbsorbed}");
            if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
            if (!missed && unit.Impact.IsAlive)
                foreach (StringName statusId in hit.AppliedStatusIds.Distinct())
                    if (unit.Impact.StatusVisuals?.Any(status => status.StatusId == statusId) == true)
                        details.Add(BattleStatusSemanticTable.GetDisplayLabel(statusId));
            unit.Caption = _resources.Add(BattleDamageCaption.Create(
                $"SoulChainResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (BattleGroundBarrierContact barrier in _fact.BarrierContacts
            .DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create(
                $"SoulChainBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                    - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact,
            -7, blocked ? .70f : .76f);
        if (!blocked)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * .007f * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.13, 139, 107, .24f, .86f, .34f));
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
        _soulShader = null;
        _soulLease?.Dispose();
        _soulLease = null;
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
