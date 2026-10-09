using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A translucent winged sprite spirals above each committed cell, closes its
// wings for one cold flash, and falls away as inert crystal dust.
internal sealed class BattleFrostSpritePresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleFrostSpriteEffect> _ground = new();
    private readonly List<BattleFrostSpriteEffect> _barriers = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleFrostSpriteEffect _casterEffect;
    private readonly Vector2 _direction;
    private readonly double _releaseAt, _contactAt, _endAt;
    private NativeLeaseScope _shaderLease;
    private Shader _shader;
    private Texture2D _apparitionTexture;
    private double _elapsed;
    private bool _released, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal BattleFacing CastFacing { get; }
    internal bool UsesAttackPoses => _frames != null;
    internal bool UsesFrostSpriteShader => _shader != null;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();
    internal int GroundEffectCount => _ground.Count;
    internal int AppliedUnitCount { get; private set; }

    internal BattleFrostSpritePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile; profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.FrostSprite
            || profile.Template != BattleAnimationTemplateKind.FrostSprite)
            throw new ArgumentException("Frost sprite requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "FrostSprite"); _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot value in fact.UnitsBefore) Register(value);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Frost sprite caster has no presentation token.");
        foreach (BattleActionUnitSnapshot value in fact.UnitsAfter)
            if (_units.TryGetValue(value.UnitId, out UnitVisual unit)) unit.After = value;
        foreach (BattleActionUnitSnapshot value in fact.UnitsAtImpact ?? fact.UnitsAfter)
            if (_units.TryGetValue(value.UnitId, out UnitVisual unit)) unit.Impact = value;
        foreach (BattleGroundImpactTarget value in fact.Targets)
            if (_units.TryGetValue(value.TargetBefore.UnitId, out UnitVisual unit)) unit.Result = value;
        _source.After = fact.SourceAfter;
        Vector2I castVector = fact.TargetCoord * 2 - (fact.SourceBefore.Anchor * 2
            + fact.SourceBefore.Footprint - Vector2I.One);
        CastFacing = BattleFacingRules.FaceVector(castVector, fact.SourceBefore.Facing);
        stage.SetPresentationAttackFacing(_source.Token, fact.SourceBefore, CastFacing);
        _source.Pose.Capture(); _frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);
        Vector2 sourceCenter = new(fact.SourceBefore.Anchor.X + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        Vector2 targetGround = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        _direction = (targetGround - stage.PresentationGroundPosition(sourceCenter, fact.SourceBefore.Height)).Normalized();
        if (_direction == Vector2.Zero) _direction = ResolveLineDirection(stage, fact, targetGround);

        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .66 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released)
        {
            _shaderLease = new NativeLeaseScope(nameof(BattleFrostSpritePresentationPlayer), LifetimeDomain.SceneTree);
            _shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_frost_sprite.gdshader");
            _apparitionTexture = EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>(
                "res://assets/main/battle/effects/frost_sprite_apparition.png");
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(cell =>
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - targetGround).Length());
            foreach (var cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float distance = (position - targetGround).Length();
                float distanceRatio = maxDistance <= .01f ? 0 : distance / maxDistance;
                float variation = CoordinateVariation(cell.Coord);
                bool isPrimary = cell.Coord == fact.TargetCoord;
                float prominence = isPrimary ? 1 : .16f + (1 - distanceRatio) * .20f;
                float spiritScale = isPrimary ? 1.30f
                    : (.54f + (1 - distanceRatio) * .15f) * (.91f + variation * .17f);
                float delay = isPrimary ? 0 : distanceRatio * .24f + variation * .05f;
                _ground.Add(AddEffect(BattleFrostSpriteEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 4, cell.Coord.X * 181 + cell.Coord.Y * 241,
                    width * spiritScale, $"FrostSpriteCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    CreateMaterial(cell.Coord), prominence,
                    isPrimary ? _apparitionTexture : null));
                _visualCells.Add(cell.Coord);
            }
            var seen = new HashSet<(StringName, Vector2)>();
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (!seen.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barriers.Add(AddEffect(BattleFrostSpriteEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 191 + contact.TargetCoord.Y * 251, width,
                    $"FrostSpriteBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleFrostSpriteEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token) ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 1511, stage.PresentationTileWidth * profile.EffectScale, "FrostSpriteCaster");
        IsPlaying = true; Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -7, 1.28f); UpdateVisuals();
    }

    private static Vector2 ResolveLineDirection(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, Vector2 targetGround)
    {
        Vector2 direction = fact.AllowedCells.Select(cell =>
            stage.PresentationGroundPosition(cell.Coord, cell.Height) - targetGround)
            .OrderByDescending(offset => offset.LengthSquared()).FirstOrDefault().Normalized();
        return direction == Vector2.Zero ? Vector2.Right : direction;
    }

    private ShaderMaterial CreateMaterial(Vector2I coord) => _shaderLease.Own(
        new ShaderMaterial { Shader = _shader }, $"frost sprite {coord.X},{coord.Y}");

    private static float CoordinateVariation(Vector2I coord)
    {
        uint value = unchecked((uint)(coord.X * 83492791 ^ coord.Y * 297121507));
        value ^= value >> 16; value *= 0x7feb352d; value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        Node2D token = _stage.PreparePresentationToken(snapshot); if (token == null) return;
        _units.Add(snapshot.UnitId, new UnitVisual { Token = token, Before = snapshot,
            Impact = snapshot, After = snapshot, Pose = new(token, _stage.PresentationGroundBias),
            Color = token.Modulate });
    }

    private BattleFrostSpriteEffect AddEffect(BattleFrostSpriteEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0, ShaderMaterial material = null,
        float prominence = 0, Texture2D apparitionTexture = null)
    {
        var effect = _resources.Add(new BattleFrostSpriteEffect { Name = name, Position = position,
            ZIndex = depth, Material = kind == BattleFrostSpriteEffectKind.Caster ? _resources.AdditiveMaterial : null });
        effect.Configure(kind, width, _profile.EffectTint, seed, _direction, delay, material,
            prominence, apparitionTexture);
        return effect;
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle, -7, 1.30f);
        }
        if (_fact.Released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        UpdateVisuals(); float recovery = Progress(_contactAt, _endAt);
        foreach (UnitVisual unit in _units.Values)
        {
            if (!ImpactApplied || !GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Caption?.Seek(recovery);
            if (unit != _source && IsStruck(unit))
            {
                unit.Pose.Restore();
                float chill = MathF.Sin(Math.Min(1, recovery * 2.7f) * MathF.PI);
                unit.Pose.LeanAroundFeet(Vector2.Up, MathF.Sin(recovery * 12f) * .012f * chill,
                    -.012f * chill, _stage.PresentationTileWidth, _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(.54f, 1.10f, 1.36f), chill * .50f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color, Math.Clamp(recovery * 1.24f, 0, 1));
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

    private static bool IsStruck(UnitVisual unit) => unit.Result is { } result
        && (!result.HasAttackRoll || result.Hit)
        && (result.Damage > 0 || result.ShieldAbsorbed > 0 || result.AppliedStatusIds.Count > 0);

    private void UpdateVisuals()
    {
        _source.Pose.Restore(); double afterRelease = _elapsed - _releaseAt;
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .28 ? BattleUnitAttackPose.Guard
            : _elapsed < _releaseAt * .62 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Backswing
            : afterRelease < .20 ? BattleUnitAttackPose.Contact
            : afterRelease < .43 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .65 ? BattleUnitAttackPose.Retract
            : afterRelease < .86 ? BattleUnitAttackPose.Recover : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null) _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            float sway = MathF.Sin((float)_elapsed * 8.5f) * .012f * cast;
            _source.Pose.LeanAroundFeet(new Vector2(_direction.X, -1).Normalized(), -.046f * cast + sway,
                -.012f * cast, _stage.PresentationTileWidth, _stage.PresentationBodyCenter(_source.Token));
        }
        _casterEffect.Position = _stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);
        float gather = Progress(0, _releaseAt), travel = Progress(_releaseAt, _contactAt);
        float impact = Progress(_contactAt, _endAt);
        float fade = _fact.Released ? Progress(_contactAt + _profile.ImpactHoldSeconds, _endAt)
            : Progress(_releaseAt, _endAt);
        _casterEffect.Seek((float)_elapsed, gather, _released && _fact.Released, travel, ImpactApplied, impact, fade);
        foreach (BattleFrostSpriteEffect effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, travel, ImpactApplied, impact, fade);
        foreach (BattleFrostSpriteEffect effect in _barriers)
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
            AppliedUnitCount++; bool missed = hit.HasAttackRoll && !hit.Hit;
            bool visibleStatus = !missed && unit.Impact.IsAlive && hit.AppliedStatusIds.Any(id =>
                unit.Impact.StatusVisuals?.Any(value => value.StatusId == id) == true);
            string label = missed ? "未命中" : hit.Damage > 0 ? $"−{hit.Damage}"
                : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
                : visibleStatus ? "生效" : hit.Immune ? "免疫" : "抵消";
            var details = new List<string>();
            if (!missed && hit.Critical) details.Add("暴击");
            if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
            if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
            if (!missed && unit.Impact.IsAlive)
                foreach (StringName status in hit.AppliedStatusIds.Distinct())
                    if (unit.Impact.StatusVisuals?.Any(value => value.StatusId == status) == true)
                        details.Add(BattleStatusSemanticTable.GetDisplayLabel(status));
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"FrostSpriteResult{unit.Before.UnitId}",
                label, _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details), hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing); _source.Pose.Capture();
        foreach (BattleGroundBarrierContact barrier in _fact.BarrierContacts.DistinctBy(value => value.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create($"FrostSpriteBarrier{barrier.BarrierId}",
                "阻断", _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                    - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -5, blocked ? 1.04f : 1.32f);
        if (!blocked) _shake.Start(_elapsed, _stage.PresentationTileWidth * .007f * _profile.ShakeScale,
            new BattlePresentationShake.Wave(.12, 293, 257, .18f, .82f, .24f));
    }

    private float Progress(double start, double end) =>
        (float)Math.Clamp((_elapsed - start) / Math.Max(.001, end - start), 0, 1);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None;
        _shake.Dispose(); _resources.Dispose(); _shader = null; _apparitionTexture = null;
        _shaderLease?.Dispose(); _shaderLease = null;
        foreach (UnitVisual unit in _units.Values)
        {
            if (!GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Pose.Restore(); unit.Token.Modulate = unit.Color;
            _stage.SetPresentationPose(unit.Token, unit.After); _stage.SetPresentationHealth(unit.Token, unit.After);
            unit.Token.Visible = unit.After.IsAlive;
        }
    }
}
