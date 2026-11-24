using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Authored organic materials consume detached ground-impact facts. They never derive range,
// saves, damage, statuses, persistence, or barrier clipping.
internal sealed class BattleOrganicBurstPresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly BattleOrganicMotion _motion;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationShake _shake;
    private readonly Dictionary<StringName, UnitVisual> _units = new();
    private readonly List<BattleOrganicBurstEffect> _ground = new();
    private readonly List<BattleOrganicBurstEffect> _barrierEffects = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly List<float> _cellDelays = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleOrganicBurstEffect _casterEffect;
    private readonly BattleOrganicBurstEffect _projectileEffect;
    private readonly Vector2 _castDirection;
    private readonly Vector2 _sourceGround, _targetGround, _sourceCoord;
    private Vector2 _projectileLaunchPoint;
    private bool _projectileLaunchCaptured;
    private readonly double _releaseAt, _contactAt, _endAt;
    private NativeLeaseScope _materialLease;
    private Shader _materialShader;
    private double _elapsed;
    private bool _released, _disposed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesAttackPoses => _frames != null;
    internal bool UsesMaterialShader => _materialShader != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }
    internal int GroundEffectCount => _ground.Count;
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();
    internal IReadOnlyList<float> VisualCellDelays => _cellDelays.AsReadOnly();
    internal BattleOrganicMotion Motion => _motion;
    internal bool HasMobileCarrier => _projectileEffect != null;
    internal bool ProjectileLaunchCaptured => _projectileLaunchCaptured;
    internal Vector2 ProjectileLaunchPoint => _projectileLaunchPoint;

    internal static BattleAnimationTemplateKind TemplateFor(BattleGroundPresentationStyle style) => style switch
    {
        BattleGroundPresentationStyle.ApocalypseWord => BattleAnimationTemplateKind.ApocalypseWord,
        BattleGroundPresentationStyle.HallucinatoryField => BattleAnimationTemplateKind.HallucinatoryField,
        BattleGroundPresentationStyle.LivingMeteor => BattleAnimationTemplateKind.LivingMeteor,
        BattleGroundPresentationStyle.Quicksand => BattleAnimationTemplateKind.Quicksand,
        BattleGroundPresentationStyle.SilenceOrb => BattleAnimationTemplateKind.SilenceOrb,
        BattleGroundPresentationStyle.Skybreaker => BattleAnimationTemplateKind.Skybreaker,
        BattleGroundPresentationStyle.StarfallGate => BattleAnimationTemplateKind.StarfallGate,
        BattleGroundPresentationStyle.StaticField => BattleAnimationTemplateKind.StaticField,
        BattleGroundPresentationStyle.StormNexus => BattleAnimationTemplateKind.StormNexus,
        BattleGroundPresentationStyle.WitherField => BattleAnimationTemplateKind.WitherField,
        BattleGroundPresentationStyle.ColdSnap => BattleAnimationTemplateKind.ColdSnap,
        BattleGroundPresentationStyle.DispelWave => BattleAnimationTemplateKind.DispelWave,
        BattleGroundPresentationStyle.PermafrostField => BattleAnimationTemplateKind.PermafrostField,
        BattleGroundPresentationStyle.ArcaneAegis => BattleAnimationTemplateKind.ArcaneAegis,
        BattleGroundPresentationStyle.ManaFont => BattleAnimationTemplateKind.ManaFont,
        BattleGroundPresentationStyle.MassHypnosis => BattleAnimationTemplateKind.MassHypnosis,
        BattleGroundPresentationStyle.NullZone => BattleAnimationTemplateKind.NullZone,
        BattleGroundPresentationStyle.SleepDust => BattleAnimationTemplateKind.SleepDust,
        BattleGroundPresentationStyle.SpellTotem => BattleAnimationTemplateKind.SpellTotem,
        BattleGroundPresentationStyle.Spellward => BattleAnimationTemplateKind.Spellward,
        _ => throw new ArgumentException("Unsupported organic ground style."),
    };

    private static string ShaderFor(BattleGroundPresentationStyle style) => style switch
    {
        BattleGroundPresentationStyle.ApocalypseWord => "res://assets/shaders/battle_apocalypse_word.gdshader",
        BattleGroundPresentationStyle.HallucinatoryField => "res://assets/shaders/battle_hallucinatory_field.gdshader",
        BattleGroundPresentationStyle.LivingMeteor => "res://assets/shaders/battle_living_meteor.gdshader",
        BattleGroundPresentationStyle.Quicksand => "res://assets/shaders/battle_quicksand.gdshader",
        BattleGroundPresentationStyle.SilenceOrb => "res://assets/shaders/battle_silence_orb.gdshader",
        BattleGroundPresentationStyle.Skybreaker => "res://assets/shaders/battle_skybreaker.gdshader",
        BattleGroundPresentationStyle.StarfallGate => "res://assets/shaders/battle_starfall_gate.gdshader",
        BattleGroundPresentationStyle.StaticField => "res://assets/shaders/battle_static_field.gdshader",
        BattleGroundPresentationStyle.StormNexus => "res://assets/shaders/battle_storm_nexus.gdshader",
        BattleGroundPresentationStyle.WitherField => "res://assets/shaders/battle_wither_field.gdshader",
        BattleGroundPresentationStyle.ColdSnap => "res://assets/shaders/battle_cold_snap.gdshader",
        BattleGroundPresentationStyle.DispelWave => "res://assets/shaders/battle_dispel_wave.gdshader",
        BattleGroundPresentationStyle.PermafrostField => "res://assets/shaders/battle_permafrost_field.gdshader",
        BattleGroundPresentationStyle.ArcaneAegis => "res://assets/shaders/battle_arcane_aegis.gdshader",
        BattleGroundPresentationStyle.ManaFont => "res://assets/shaders/battle_mana_font.gdshader",
        BattleGroundPresentationStyle.MassHypnosis => "res://assets/shaders/battle_mass_hypnosis.gdshader",
        BattleGroundPresentationStyle.NullZone => "res://assets/shaders/battle_null_zone.gdshader",
        BattleGroundPresentationStyle.SleepDust => "res://assets/shaders/battle_sleep_dust.gdshader",
        BattleGroundPresentationStyle.SpellTotem => "res://assets/shaders/battle_spell_totem.gdshader",
        BattleGroundPresentationStyle.Spellward => "res://assets/shaders/battle_spellward.gdshader",
        _ => throw new ArgumentException("Unsupported organic ground style."),
    };

    internal BattleOrganicBurstPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        profile.Validate();
        if (profile.Template != TemplateFor(fact.Style))
            throw new ArgumentException("Organic ground material requires matching typed facts and profile.");
        _motion = profile.Motion;
        _resources = new(stage, profile, options, "OrganicBurst");
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
            throw new InvalidOperationException("Organic ground material caster has no presentation token.");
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
        // A channelled invocation keeps the standing art; weapon frames would read as an attack.
        _frames = _motion.CasterPose == BattleOrganicCasterPose.Channel ? null
            : stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);

        Vector2 sourceCenter = new(fact.SourceBefore.Anchor.X
            + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        _sourceCoord = sourceCenter;
        _sourceGround = stage.PresentationGroundPosition(sourceCenter, fact.SourceBefore.Height);
        _targetGround = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        _castDirection = (_targetGround - _sourceGround).Normalized();
        if (_castDirection == Vector2.Zero) _castDirection = Vector2.Right;

        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + BaseTravelSeconds(_motion.Origin) * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + _motion.SpreadSeconds + profile.ImpactHoldSeconds
            + profile.RecoverySeconds : _releaseAt + .24;
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.14f);
        _materialLease = new NativeLeaseScope(nameof(BattleOrganicBurstPresentationPlayer),
            LifetimeDomain.SceneTree);
        _materialShader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(ShaderFor(fact.Style));
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleOrganicBurstEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"OrganicBurstCell{cell.Coord.X}_{cell.Coord.Y}",
                    CreateEffectMaterial($"cell {cell.Coord.X},{cell.Coord.Y}")));
                _visualCells.Add(cell.Coord);
            }
            _cellDelays.AddRange(SpreadDelays(fact.AllowedCells));
            var seenBarriers = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                if (!seenBarriers.Add((contact.BarrierId, contact.ContactCoord))) continue;
                _barrierEffects.Add(AddEffect(BattleOrganicBurstEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"OrganicBurstBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}",
                    CreateEffectMaterial("barrier")));
            }
        }
        _casterEffect = AddEffect(BattleOrganicBurstEffectKind.Caster,
            stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token),
            _source.Token.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "OrganicBurstCaster", CreateEffectMaterial("caster"));
        if (fact.Released && _motion.Origin != BattleOrganicOrigin.InPlace)
            _projectileEffect = AddEffect(BattleOrganicBurstEffectKind.Projectile,
                _sourceGround - new Vector2(0, stage.PresentationTileWidth * .16f),
                stage.PresentationDepth(fact.TargetCoord) + 5, 1201,
                stage.PresentationTileWidth * profile.EffectScale, "OrganicBurstProjectile",
                CreateEffectMaterial("projectile"));
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -7, _motion.SoundPitch * 1.03f);
        UpdateVisuals();
    }

    private static double BaseTravelSeconds(BattleOrganicOrigin origin) => origin switch
    {
        BattleOrganicOrigin.Sky => .52,
        BattleOrganicOrigin.Ground => .40,
        BattleOrganicOrigin.InPlace => .22,
        _ => .44,
    };

    // Normalized order across the committed allowed cells, scaled to the authored spread window.
    private IEnumerable<float> SpreadDelays(IReadOnlyList<BattleGroundImpactCell> cells)
    {
        if (cells.Count == 0) return Array.Empty<float>();
        float window = (float)_motion.SpreadSeconds;
        float[] order = _motion.Spread switch
        {
            BattleOrganicSpread.CenterOut or BattleOrganicSpread.EdgeIn => cells.Select(cell =>
                (float)Math.Max(Math.Abs(cell.Coord.X - _fact.TargetCoord.X),
                    Math.Abs(cell.Coord.Y - _fact.TargetCoord.Y))).ToArray(),
            BattleOrganicSpread.Sweep => cells.Select(cell =>
                _stage.PresentationGroundPosition(cell.Coord, cell.Height).Dot(_castDirection)).ToArray(),
            BattleOrganicSpread.Scatter => cells.Select(cell =>
                (float)((uint)(cell.Coord.X * 73856093 ^ cell.Coord.Y * 19349663) % 1024u)).ToArray(),
            _ => cells.Select(_ => 0f).ToArray(),
        };
        float min = order.Min(), span = order.Max() - min;
        return order.Select(value =>
        {
            float normalized = span > .0001f ? (value - min) / span : 0;
            if (_motion.Spread == BattleOrganicSpread.EdgeIn) normalized = 1 - normalized;
            return normalized * window;
        });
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

    private ShaderMaterial CreateEffectMaterial(string label) => _materialLease.Own(
        new ShaderMaterial { Shader = _materialShader }, $"organic material {label}");

    private BattleOrganicBurstEffect AddEffect(BattleOrganicBurstEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial material)
    {
        var effect = _resources.Add(new BattleOrganicBurstEffect
        {
            Name = name, Position = position, ZIndex = depth,
        });
        effect.Configure(kind, width, _stage.PresentationTileWidth, _profile.EffectTint,
            seed, _castDirection, position, material);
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
                -7, _motion.SoundPitch * .97f);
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
                && (result.Damage > 0 || result.ShieldAbsorbed > 0);
            // Recoil stays damage-only; the other reactions also show a visible committed status.
            if (struck || (_motion.TargetReaction != BattleOrganicTargetReaction.Recoil
                && unit.Impact.IsAlive && ShowsAppliedStatus(unit)))
                React(unit, struck, recovery);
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

    private static bool ShowsAppliedStatus(UnitVisual unit) => unit.Result is { } result
        && (!result.HasAttackRoll || result.Hit)
        && result.AppliedStatusIds.Any(id => unit.Impact.StatusVisuals?.Any(value => value.StatusId == id) == true);

    private void React(UnitVisual unit, bool struck, float recovery)
    {
        float tile = _stage.PresentationTileWidth;
        Vector2 center = _stage.PresentationBodyCenter(unit.Token);
        float envelope;
        switch (_motion.TargetReaction)
        {
            case BattleOrganicTargetReaction.Lift:
                envelope = MathF.Sin(Math.Min(1, recovery * 2.2f) * MathF.PI);
                unit.Pose.LeanAroundFeet(Vector2.Right, 0, -.035f * envelope, tile, center);
                unit.Pose.Body.Position += new Vector2(0, -tile * .045f * envelope);
                break;
            case BattleOrganicTargetReaction.Sink:
                envelope = MathF.Sin(Math.Min(1, recovery * 1.8f) * MathF.PI);
                unit.Pose.LeanAroundFeet(Vector2.Right, 0, .075f * envelope, tile, center);
                unit.Pose.Body.Position += new Vector2(0, tile * .02f * envelope);
                break;
            case BattleOrganicTargetReaction.Sway:
                envelope = MathF.Sin(Math.Min(1, recovery * 1.5f) * MathF.PI);
                unit.Pose.LeanAroundFeet(Vector2.Right,
                    MathF.Sin(recovery * MathF.Tau * 2.4f) * .03f * envelope, 0, tile, center);
                break;
            default:
                envelope = MathF.Sin(Math.Min(1, recovery * 3.0f) * MathF.PI);
                unit.Pose.LeanAroundFeet(new Vector2(_castDirection.X * .07f, 1).Normalized(),
                    envelope * .021f, envelope * .008f, tile, center);
                break;
        }
        float flash = struck ? .42f
            : _motion.TargetReaction == BattleOrganicTargetReaction.Lift ? .30f : .16f;
        BattlePresentationHitFeedback.Flash(unit.Pose, _profile.EffectTint.Lightened(.35f), envelope * flash);
    }

    private BattleUnitAttackPose CasterPose()
    {
        double afterRelease = _elapsed - _releaseAt, afterContact = _elapsed - _contactAt;
        return _motion.CasterPose switch
        {
            // Staff held overhead while the material is called down, then a plain recovery.
            BattleOrganicCasterPose.Raise => _elapsed < _releaseAt * .35 ? BattleUnitAttackPose.Guard
                : afterContact < .10 ? BattleUnitAttackPose.Raise
                : afterContact < .34 ? BattleUnitAttackPose.Recover
                : BattleUnitAttackPose.ReturnGuard,
            // The thrust is held into the ground for the whole travel instead of following through.
            BattleOrganicCasterPose.Slam => _elapsed < _releaseAt * .45 ? BattleUnitAttackPose.Raise
                : _elapsed < _releaseAt ? BattleUnitAttackPose.Backswing
                : afterRelease < .06 ? BattleUnitAttackPose.Swing
                : afterContact < .12 ? BattleUnitAttackPose.Contact
                : afterContact < .30 ? BattleUnitAttackPose.Retract
                : afterContact < .52 ? BattleUnitAttackPose.Recover
                : BattleUnitAttackPose.ReturnGuard,
            _ => _elapsed < _releaseAt * .26 ? BattleUnitAttackPose.Raise
                : _elapsed < _releaseAt * .69 ? BattleUnitAttackPose.Backswing
                : _elapsed < _releaseAt ? BattleUnitAttackPose.Swing
                : afterRelease < .11 ? BattleUnitAttackPose.Contact
                : afterRelease < .30 ? BattleUnitAttackPose.FollowThrough
                : afterRelease < .51 ? BattleUnitAttackPose.Retract
                : afterRelease < .72 ? BattleUnitAttackPose.Recover
                : BattleUnitAttackPose.ReturnGuard,
        };
    }

    private Vector2 MobileStart()
    {
        float tile = _stage.PresentationTileWidth;
        return _motion.Origin switch
        {
            BattleOrganicOrigin.Sky => _targetGround - new Vector2(_castDirection.X * tile * .35f, tile * 2.7f),
            BattleOrganicOrigin.Ground => _sourceGround - new Vector2(0, tile * .05f),
            _ => _stage.PresentationCastPoint(_source.Token)
                ?? _source.Token.Position + _stage.PresentationBodyCenter(_source.Token),
        };
    }

    private Vector2 MobilePosition(Vector2 launch, float travel)
    {
        float tile = _stage.PresentationTileWidth;
        switch (_motion.Origin)
        {
            case BattleOrganicOrigin.Sky:
                // Accelerating fall onto the focus cell.
                return launch.Lerp(_targetGround - new Vector2(0, tile * .10f), travel * travel);
            case BattleOrganicOrigin.Ground:
                // Hugs the ground and bites in as it arrives.
                float creep = 1 - (1 - travel) * (1 - travel);
                return launch.Lerp(_targetGround - new Vector2(0, tile * .04f), creep);
            default:
                float eased = travel * travel * (3 - 2 * travel);
                return launch.Lerp(_targetGround - new Vector2(0, tile * .16f), eased)
                    - new Vector2(0, tile * MathF.Sin(travel * MathF.PI) * .09f);
        }
    }

    private int MobileDepth(float travel)
    {
        // Match the travelled ground coordinate so a cast toward the back of
        // the board cannot be hidden beneath the tiles it has not crossed yet.
        if (_motion.Origin == BattleOrganicOrigin.Sky)
            return _stage.PresentationDepth(_fact.TargetCoord) + 5;
        float progress = _motion.Origin == BattleOrganicOrigin.Ground
            ? 1 - (1 - travel) * (1 - travel)
            : travel * travel * (3 - 2 * travel);
        return _stage.PresentationDepth(_sourceCoord.Lerp(_fact.TargetCoord, progress)) + 5;
    }

    private void UpdateVisuals()
    {
        _source.Pose.Restore();
        if (_frames != null)
        {
            Vector2 scale = _source.Pose.Scale;
            // The slam lands with a brief squash so it does not read like a weapon swing.
            if (_motion.CasterPose == BattleOrganicCasterPose.Slam && _released)
            {
                float squash = MathF.Exp(-(float)(_elapsed - _releaseAt) * 14f);
                scale *= new Vector2(1 + .05f * squash, 1 - .06f * squash);
            }
            _stage.SetPresentationAttackFrame(_source.Token, _frames, CasterPose(), scale);
        }
        else
        {
            float cast = Progress(0, _releaseAt) * (1 - Progress(_contactAt, _endAt));
            float murmur = _motion.CasterPose == BattleOrganicCasterPose.Channel
                ? MathF.Sin((float)_elapsed * 9.5f) * .010f * cast : 0;
            _source.Pose.LeanAroundFeet(new Vector2(_castDirection.X, -1).Normalized(),
                -.065f * cast + murmur, .019f * cast, _stage.PresentationTileWidth,
                _stage.PresentationBodyCenter(_source.Token));
        }
        if (_projectileEffect != null && _released && !_projectileLaunchCaptured)
        {
            _projectileLaunchPoint = MobileStart();
            _projectileLaunchCaptured = true;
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
        if (_projectileEffect != null)
        {
            Vector2 launch = _projectileLaunchCaptured
                ? _projectileLaunchPoint : _projectileEffect.Position;
            _projectileEffect.Position = MobilePosition(launch, travel);
            _projectileEffect.ZIndex = MobileDepth(travel);
            _projectileEffect.Seek((float)_elapsed, gather, _released, travel,
                ImpactApplied, impact, fade);
        }
        // The committed contact is applied once; only each cell's material start is staggered.
        for (int index = 0; index < _ground.Count; index++)
        {
            double start = _contactAt + _cellDelays[index];
            _ground[index].Seek((float)_elapsed, gather, _released, travel,
                ImpactApplied && _elapsed >= start, Progress(start, _endAt),
                Progress(start + _profile.ImpactHoldSeconds, _endAt));
        }
        foreach (BattleOrganicBurstEffect effect in _barrierEffects)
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
                && hit.AppliedStatusIds.Any(id => unit.Impact.StatusVisuals?.Any(value => value.StatusId == id) == true);
            string label = missed ? "未命中"
                : hit.Damage > 0 ? $"−{hit.Damage}"
                : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
                : visibleStatus ? "生效"
                : hit.Immune ? "免疫"
                : hit.SaveResults.Any(save => save.HasSave && save.Success) ? "豁免成功" : "未生效";
            var details = new List<string>();
            if (!missed && hit.Critical) details.Add("暴击");
            if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0)
                details.Add($"护盾 −{hit.ShieldAbsorbed}");
            if (hit.DamageSaveSucceeded)
                details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
            if (!missed && unit.Impact.IsAlive)
                foreach (StringName status in hit.AppliedStatusIds.Distinct())
                    if (unit.Impact.StatusVisuals?.Any(value => value.StatusId == status) == true)
                        details.Add(status.ToString() switch
                        {
                            "marked" => "标记",
                            "shocked" => "感电",
                            "hex_of_frailty" => "虚弱诅咒",
                            _ => BattleStatusSemanticTable.GetDisplayLabel(status),
                        });
            unit.Caption = _resources.Add(BattleDamageCaption.Create(
                $"OrganicBurstResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details),
                hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        foreach (BattleGroundBarrierContact barrier in _fact.BarrierContacts
            .DistinctBy(contact => contact.BarrierId))
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create(
                $"OrganicBurstBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
                    - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        bool blocked = _fact.AllowedCells.Count == 0;
        _resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact,
            -6, _motion.SoundPitch);
        if (!blocked && _fact.Targets.Any(target => target.Damage > 0 || target.ShieldAbsorbed > 0))
        {
            // A falling mass lands vertically, a ground surge rumbles, an in-place burst snaps.
            (float amplitude, BattlePresentationShake.Wave wave) = _motion.Origin switch
            {
                BattleOrganicOrigin.Sky => (.011f, new BattlePresentationShake.Wave(.22, 96, 131, .1f, 1.3f, 1.25f)),
                BattleOrganicOrigin.Ground => (.009f, new BattlePresentationShake.Wave(.30, 58, 44, .4f, 1.1f, .85f)),
                BattleOrganicOrigin.InPlace => (.006f, new BattlePresentationShake.Wave(.12, 188, 163, .3f, .8f, .30f)),
                _ => (.007f, new BattlePresentationShake.Wave(.14, 142, 117, .24f, .92f, .38f)),
            };
            _shake.Start(_elapsed, _stage.PresentationTileWidth * amplitude * _profile.ShakeScale, wave);
        }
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
        _materialShader = null;
        _materialLease?.Dispose();
        _materialLease = null;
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
