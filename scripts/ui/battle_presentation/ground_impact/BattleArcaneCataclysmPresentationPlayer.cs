using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A violet arcane collapse consumes one committed ground-impact fact. Every
// rendered cell, height, barrier contact, target result and status comes from
// BattleGroundImpactPresentation; the player never re-runs combat rules.
internal sealed class BattleArcaneCataclysmPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleArcaneCataclysmEffect> _ground = new();
    private readonly List<BattleArcaneCataclysmEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleArcaneCataclysmEffect _casterEffect;
    private readonly BattleArcaneCataclysmEffect _focalEffect;
    private readonly Vector2 _castDirection;
    private readonly double _releaseAt, _contactAt, _endAt;
    private NativeLeaseScope _arcaneLease;
    private Shader _arcaneShader;
    private double _elapsed;
    private bool _released, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesAttackPoses => _frames != null;
    internal bool UsesArcaneVolumeShader => _arcaneShader != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }
    internal int GroundEffectCount => _ground.Count;
    internal int BarrierEffectCount => _barrierEffects.Count;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();

    internal BattleArcaneCataclysmPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.ArcaneCataclysm
            || profile.Template != BattleAnimationTemplateKind.ArcaneCataclysm)
            throw new ArgumentException("Arcane cataclysm requires matching typed facts and profile.");

        _resources = new(stage, profile, options, "ArcaneCataclysm");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Arcane cataclysm caster has no presentation token.");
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
        _contactAt = _releaseAt + .36 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : _releaseAt + .24;
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.15f);

        if (fact.Released)
        {
            _arcaneLease = new NativeLeaseScope(nameof(BattleArcaneCataclysmPresentationPlayer),
                LifetimeDomain.SceneTree);
            _arcaneShader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_arcane_cataclysm.gdshader");

            BattleGroundImpactCell focusCell = fact.AllowedCells
                .OrderBy(cell => (cell.Coord - fact.TargetCoord).LengthSquared())
                .ThenBy(cell => cell.Coord.Y).ThenBy(cell => cell.Coord.X).FirstOrDefault();
            Vector2 targetCenter = focusCell == null ? targetGround
                : stage.PresentationGroundPosition(focusCell.Coord, focusCell.Height);
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 radial = position - targetCenter;
                float radialDelay = Math.Clamp(radial.Length() / Math.Max(width * 4.4f, 1), 0, 1) * .17f;
                Vector2 inward = radial.LengthSquared() > .0001f ? -radial.Normalized() : Vector2.Zero;
                Vector2 fieldOffset = radial / Math.Max(width, 1);
                float centerStrength = 1 - Math.Clamp(radial.Length() / Math.Max(width * 3.4f, 1), 0, 1);
                int seed = cell.Coord.X * 103 + cell.Coord.Y * 181;
                _ground.Add(AddEffect(BattleArcaneCataclysmEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 2, seed, width,
                    $"ArcaneCataclysmCell{cell.Coord.X}_{cell.Coord.Y}", radialDelay,
                    CreateArcaneMaterial(cell.Coord), inward, fieldOffset, centerStrength,
                    cell.Coord == fact.TargetCoord));
                _visualCells.Add(cell.Coord);
            }

            if (fact.AllowedCells.Count > 0)
            {
                float farthest = fact.AllowedCells.Max(cell =>
                    stage.PresentationGroundPosition(cell.Coord, cell.Height).DistanceTo(targetCenter));
                _focalEffect = AddEffect(BattleArcaneCataclysmEffectKind.FocalCore,
                    targetCenter, stage.PresentationDepth(focusCell.Coord) + 5, 1879,
                    Math.Max(stage.PresentationTileWidth * Math.Max(3.1f, profile.EffectScale * 3.4f),
                        farthest * 1.72f),
                    "ArcaneCataclysmFocalCore", 0, CreateArcaneMaterial(focusCell.Coord), null, null, 1, true);
            }

            var seenBarriers = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barrierEffects.Add(AddEffect(BattleArcaneCataclysmEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 109 + contact.TargetCoord.Y * 151, width,
                    $"ArcaneCataclysmBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }

        _casterEffect = AddEffect(BattleArcaneCataclysmEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 1601, stage.PresentationTileWidth * profile.EffectScale,
            "ArcaneCataclysmCaster");
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -6, .78f);
        UpdateVisuals();
    }

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        Node2D token = _stage.PreparePresentationToken(snapshot);
        if (token != null)
            _units.Add(snapshot.UnitId, new UnitVisual
            {
                Token = token,
                Before = snapshot,
                Impact = snapshot,
                After = snapshot,
                Pose = new(token, _stage.PresentationGroundBias),
                Color = token.Modulate,
            });
    }

    private ShaderMaterial CreateArcaneMaterial(Vector2I coord) => _arcaneLease.Own(
        new ShaderMaterial { Shader = _arcaneShader },
        $"arcane cataclysm volume {coord.X},{coord.Y}");

    private BattleArcaneCataclysmEffect AddEffect(BattleArcaneCataclysmEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name, float collapseDelay = 0,
        ShaderMaterial arcaneMaterial = null, Vector2? inwardDirection = null,
        Vector2? fieldOffset = null, float centerStrength = 0, bool isCenter = false)
    {
        var effect = _resources.Add(new BattleArcaneCataclysmEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleArcaneCataclysmEffectKind.Caster
                ? _resources.AdditiveMaterial : arcaneMaterial,
        });
        effect.Configure(kind, width, _profile.EffectTint, seed, _castDirection,
            collapseDelay, arcaneMaterial, inwardDirection, fieldOffset, centerStrength, isCenter);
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
                -6, _fact.Released ? .72f : .9f);
        }
        if (_fact.Released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        UpdateVisuals();

        float p = Progress(_contactAt, _endAt);
        foreach (UnitVisual unit in _units.Values)
        {
            if (!ImpactApplied || !GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Caption?.Seek(p);
            if (unit == _source) continue;
            unit.Pose.Restore();
            bool struck = unit.Result is { } result && (!result.HasAttackRoll || result.Hit)
                && (result.Damage > 0 || result.ShieldAbsorbed > 0
                    || result.AppliedStatusIds.Count > 0);
            if (struck)
            {
                float recoil = MathF.Sin(Math.Min(1, p * 3.7f) * MathF.PI);
                unit.Pose.LeanAroundFeet(new Vector2(_castDirection.X * .14f, 1).Normalized(),
                    recoil * .031f, recoil * .010f, _stage.PresentationTileWidth,
                    _stage.PresentationBodyCenter(unit.Token));
                BattlePresentationHitFeedback.Flash(unit.Pose,
                    new Color(1.02f, .84f, 1.18f), recoil * .48f);
            }
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color,
                    Math.Clamp(p * 1.48f, 0, 1));
            }
        }

        foreach (BattleDamageCaption caption in _barrierCaptions) caption.Seek(p);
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
        BattleUnitAttackPose pose = _elapsed < _releaseAt * .24 ? BattleUnitAttackPose.Raise
            : _elapsed < _releaseAt * .68 ? BattleUnitAttackPose.Backswing
            : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
            : afterRelease < .10 ? BattleUnitAttackPose.Contact
            : afterRelease < .27 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .46 ? BattleUnitAttackPose.Retract
            : afterRelease < .66 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null)
            _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X, -1).Normalized(),
                -.065f * cast, .022f * cast, _stage.PresentationTileWidth,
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
        _focalEffect?.Seek((float)_elapsed, gather, _released, collapse,
            ImpactApplied, impact, fade);
        foreach (BattleArcaneCataclysmEffect effect in _ground)
            effect.Seek((float)_elapsed, gather, _released, collapse, ImpactApplied, impact, fade);
        foreach (BattleArcaneCataclysmEffect effect in _barrierEffects)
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
            bool markedVisible = !missed && hit.AppliedStatusIds.Contains((StringName)"marked")
                && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(status => status.StatusId == "marked") == true;
            if (markedVisible) details.Add("奥术脆弱");
            unit.Caption = _resources.Add(BattleDamageCaption.Create(
                $"ArcaneCataclysmResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }

        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (BattleGroundBarrierContact barrier in _fact.BarrierContacts
            .DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create(
                $"ArcaneCataclysmBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                    - new Vector2(0, _stage.PresentationTileWidth * .16f))));

        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact,
            -3, blocked ? .82f : .68f);
        if (!blocked)
            _shake.Start(_elapsed, _stage.PresentationTileWidth * .017f * _profile.ShakeScale,
                new BattlePresentationShake.Wave(.17, 179, 143, .27f, 1.12f, .49f));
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
        _arcaneShader = null;
        _arcaneLease?.Dispose();
        _arcaneLease = null;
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
