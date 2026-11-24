using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Authored organic materials consume detached ground-impact facts. They never derive range,
// saves, damage, statuses, persistence, or barrier clipping.
internal sealed class BattleOrganicBurstPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private readonly BattleOrganicMotion _motion;
    private readonly List<BattleOrganicBurstEffect> _ground = new();
    private readonly List<BattleOrganicBurstEffect> _barrierEffects = new();
    private readonly List<float> _cellDelays = new();
    private readonly BattleOrganicBurstEffect _casterEffect;
    private readonly BattleOrganicBurstEffect _projectileEffect;
    private Vector2 _projectileLaunchPoint;
    private bool _projectileLaunchCaptured;

    internal bool UsesMaterialShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;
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

    private static BattleGroundImpactTiming BuildTiming(BattleSpellVisualProfile profile)
    {
        profile.Validate();
        BattleOrganicMotion motion = profile.Motion;
        return new BattleGroundImpactTiming
        {
            ContactDelay = BaseTravelSeconds(motion.Origin),
            ExtraDurationSeconds = motion.SpreadSeconds,
            AttackFrameMode = motion.CasterPose == BattleOrganicCasterPose.Channel
                ? BattleGroundImpactAttackFrameMode.None : BattleGroundImpactAttackFrameMode.Any,
            RecoilRequiresDamage = true,
            CasterPose = new(.26, .69, .11, .30, .51, .72),
            CasterLean = new(-.065f, .019f),
            Recoil = new(3.0f, .07f, .021f, .008f, profile.EffectTint.Lightened(.35f), .42f, 1.24f),
            ChargeSound = new(-7, motion.SoundPitch * 1.03f),
            ReleaseSound = new(-7, motion.SoundPitch * .97f),
            ImpactSound = new(-6, motion.SoundPitch),
            BlockedSound = new(-6, motion.SoundPitch),
            Shake = default,
        };
    }

    internal BattleOrganicBurstPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, fact.Style, TemplateFor(fact.Style), BuildTiming(profile))
    {
        _motion = profile.Motion;
        string shaderPath = ShaderFor(fact.Style);
        PreloadShader(shaderPath);
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.14f);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleOrganicBurstEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"OrganicBurstCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial(shaderPath, $"organic material cell {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            _cellDelays.AddRange(SpreadDelays(fact.AllowedCells));
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleOrganicBurstEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"OrganicBurstBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}",
                    OwnShaderMaterial(shaderPath, "organic material barrier")));
            }
        }
        _casterEffect = AddEffect(BattleOrganicBurstEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "OrganicBurstCaster", OwnShaderMaterial(shaderPath, "organic material caster"));
        if (fact.Released && _motion.Origin != BattleOrganicOrigin.InPlace)
            _projectileEffect = AddEffect(BattleOrganicBurstEffectKind.Projectile,
                SourceGround - new Vector2(0, stage.PresentationTileWidth * .16f),
                stage.PresentationDepth(fact.TargetCoord) + 5, 1201,
                stage.PresentationTileWidth * profile.EffectScale, "OrganicBurstProjectile",
                OwnShaderMaterial(shaderPath, "organic material projectile"));
        BeginPlayback();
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
                (float)Math.Max(Math.Abs(cell.Coord.X - Fact.TargetCoord.X),
                    Math.Abs(cell.Coord.Y - Fact.TargetCoord.Y))).ToArray(),
            BattleOrganicSpread.Sweep => cells.Select(cell =>
                PresentationStage.PresentationGroundPosition(cell.Coord, cell.Height).Dot(CastDirection)).ToArray(),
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

    private BattleOrganicBurstEffect AddEffect(BattleOrganicBurstEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial material)
    {
        var effect = Resources.Add(new BattleOrganicBurstEffect
        {
            Name = name, Position = position, ZIndex = depth,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, CastDirection, position, material);
        return effect;
    }

    protected override void UpdateCasterPose()
    {
        if (AttackFrames != null)
        {
            Vector2 scale = SourcePose.Scale;
            // The slam lands with a brief squash so it does not read like a weapon swing.
            if (_motion.CasterPose == BattleOrganicCasterPose.Slam && ReleaseReached)
            {
                float squash = MathF.Exp(-(float)(Elapsed - ReleaseTime) * 14f);
                scale *= new Vector2(1 + .05f * squash, 1 - .06f * squash);
            }
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, CasterPose(), scale);
        }
        else
        {
            float cast = Progress(0, ReleaseTime) * (1 - Progress(ContactTime, EndTime));
            float murmur = _motion.CasterPose == BattleOrganicCasterPose.Channel
                ? MathF.Sin((float)Elapsed * 9.5f) * .010f * cast : 0;
            SourcePose.LeanAroundFeet(new Vector2(CastDirection.X, -1).Normalized(),
                -.065f * cast + murmur, .019f * cast, PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(SourceToken));
        }
    }

    private BattleUnitAttackPose CasterPose()
    {
        double afterRelease = Elapsed - ReleaseTime, afterContact = Elapsed - ContactTime;
        return _motion.CasterPose switch
        {
            // Staff held overhead while the material is called down, then a plain recovery.
            BattleOrganicCasterPose.Raise => Elapsed < ReleaseTime * .35 ? BattleUnitAttackPose.Guard
                : afterContact < .10 ? BattleUnitAttackPose.Raise
                : afterContact < .34 ? BattleUnitAttackPose.Recover
                : BattleUnitAttackPose.ReturnGuard,
            // The thrust is held into the ground for the whole travel instead of following through.
            BattleOrganicCasterPose.Slam => Elapsed < ReleaseTime * .45 ? BattleUnitAttackPose.Raise
                : Elapsed < ReleaseTime ? BattleUnitAttackPose.Backswing
                : afterRelease < .06 ? BattleUnitAttackPose.Swing
                : afterContact < .12 ? BattleUnitAttackPose.Contact
                : afterContact < .30 ? BattleUnitAttackPose.Retract
                : afterContact < .52 ? BattleUnitAttackPose.Recover
                : BattleUnitAttackPose.ReturnGuard,
            _ => ResolveCasterPose(),
        };
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        bool struck = IsUnitStruck(result);
        // Recoil stays damage-only; the other reactions also show a visible committed status.
        if (!struck && (_motion.TargetReaction == BattleOrganicTargetReaction.Recoil
            || !impact.IsAlive || !ShowsAppliedStatus(result, impact)))
            return;
        float tile = PresentationStage.PresentationTileWidth;
        Vector2 center = PresentationStage.PresentationBodyCenter(token);
        float envelope;
        switch (_motion.TargetReaction)
        {
            case BattleOrganicTargetReaction.Lift:
                envelope = MathF.Sin(Math.Min(1, recovery * 2.2f) * MathF.PI);
                pose.LeanAroundFeet(Vector2.Right, 0, -.035f * envelope, tile, center);
                pose.Body.Position += new Vector2(0, -tile * .045f * envelope);
                break;
            case BattleOrganicTargetReaction.Sink:
                envelope = MathF.Sin(Math.Min(1, recovery * 1.8f) * MathF.PI);
                pose.LeanAroundFeet(Vector2.Right, 0, .075f * envelope, tile, center);
                pose.Body.Position += new Vector2(0, tile * .02f * envelope);
                break;
            case BattleOrganicTargetReaction.Sway:
                envelope = MathF.Sin(Math.Min(1, recovery * 1.5f) * MathF.PI);
                pose.LeanAroundFeet(Vector2.Right,
                    MathF.Sin(recovery * MathF.Tau * 2.4f) * .03f * envelope, 0, tile, center);
                break;
            default:
                envelope = MathF.Sin(Math.Min(1, recovery * 3.0f) * MathF.PI);
                pose.LeanAroundFeet(new Vector2(CastDirection.X * .07f, 1).Normalized(),
                    envelope * .021f, envelope * .008f, tile, center);
                break;
        }
        float flash = struck ? .42f
            : _motion.TargetReaction == BattleOrganicTargetReaction.Lift ? .30f : .16f;
        BattlePresentationHitFeedback.Flash(pose, Profile.EffectTint.Lightened(.35f), envelope * flash);
    }

    private static bool ShowsAppliedStatus(BattleGroundImpactTarget result, BattleActionUnitSnapshot impact) =>
        result is not null && (!result.HasAttackRoll || result.Hit)
        && result.AppliedStatusIds.Any(id => impact.StatusVisuals?.Any(value => value.StatusId == id) == true);

    private Vector2 MobileStart()
    {
        float tile = PresentationStage.PresentationTileWidth;
        return _motion.Origin switch
        {
            BattleOrganicOrigin.Sky => TargetGround - new Vector2(CastDirection.X * tile * .35f, tile * 2.7f),
            BattleOrganicOrigin.Ground => SourceGround - new Vector2(0, tile * .05f),
            _ => CasterCastPoint(),
        };
    }

    private Vector2 MobilePosition(Vector2 launch, float travel)
    {
        float tile = PresentationStage.PresentationTileWidth;
        switch (_motion.Origin)
        {
            case BattleOrganicOrigin.Sky:
                // Accelerating fall onto the focus cell.
                return launch.Lerp(TargetGround - new Vector2(0, tile * .10f), travel * travel);
            case BattleOrganicOrigin.Ground:
                // Hugs the ground and bites in as it arrives.
                float creep = 1 - (1 - travel) * (1 - travel);
                return launch.Lerp(TargetGround - new Vector2(0, tile * .04f), creep);
            default:
                float eased = travel * travel * (3 - 2 * travel);
                return launch.Lerp(TargetGround - new Vector2(0, tile * .16f), eased)
                    - new Vector2(0, tile * MathF.Sin(travel * MathF.PI) * .09f);
        }
    }

    private int MobileDepth(float travel)
    {
        // Match the travelled ground coordinate so a cast toward the back of
        // the board cannot be hidden beneath the tiles it has not crossed yet.
        if (_motion.Origin == BattleOrganicOrigin.Sky)
            return PresentationStage.PresentationDepth(Fact.TargetCoord) + 5;
        float progress = _motion.Origin == BattleOrganicOrigin.Ground
            ? 1 - (1 - travel) * (1 - travel)
            : travel * travel * (3 - 2 * travel);
        return PresentationStage.PresentationDepth(SourceCoord.Lerp(Fact.TargetCoord, progress)) + 5;
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        if (_projectileEffect != null && f.Released && !_projectileLaunchCaptured)
        {
            _projectileLaunchPoint = MobileStart();
            _projectileLaunchCaptured = true;
        }
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(f.Time, f.Gather, f.Released && Fact.Released,
            f.Travel, f.Contact, f.Impact, f.Fade);
        if (_projectileEffect != null)
        {
            Vector2 launch = _projectileLaunchCaptured
                ? _projectileLaunchPoint : _projectileEffect.Position;
            _projectileEffect.Position = MobilePosition(launch, f.Travel);
            _projectileEffect.ZIndex = MobileDepth(f.Travel);
            _projectileEffect.Seek(f.Time, f.Gather, f.Released, f.Travel,
                f.Contact, f.Impact, f.Fade);
        }
        // The committed contact is applied once; only each cell's material start is staggered.
        for (int index = 0; index < _ground.Count; index++)
        {
            double start = ContactTime + _cellDelays[index];
            _ground[index].Seek(f.Time, f.Gather, f.Released, f.Travel,
                f.Contact && Elapsed >= start, Progress(start, EndTime),
                Progress(start + Profile.ImpactHoldSeconds, EndTime));
        }
        foreach (BattleOrganicBurstEffect effect in _barrierEffects)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
    }

    protected override (string Label, string Details) DescribeTargetResult(
        BattleGroundImpactTarget hit, BattleActionUnitSnapshot impact)
    {
        bool missed = hit.HasAttackRoll && !hit.Hit;
        bool visibleStatus = !missed && impact.IsAlive
            && hit.AppliedStatusIds.Any(id => impact.StatusVisuals?.Any(value => value.StatusId == id) == true);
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
        if (!missed && impact.IsAlive)
            foreach (StringName status in hit.AppliedStatusIds.Distinct())
                if (impact.StatusVisuals?.Any(value => value.StatusId == status) == true)
                    details.Add(status.ToString() switch
                    {
                        "marked" => "标记",
                        "shocked" => "感电",
                        "hex_of_frailty" => "虚弱诅咒",
                        _ => BattleStatusSemanticTable.GetDisplayLabel(status),
                    });
        return (label, string.Join(" · ", details));
    }

    protected override BattleGroundImpactShake? ResolveImpactShake(bool blocked)
    {
        if (blocked || !Fact.Targets.Any(target => target.Damage > 0 || target.ShieldAbsorbed > 0))
            return null;
        // A falling mass lands vertically, a ground surge rumbles, an in-place burst snaps.
        return _motion.Origin switch
        {
            BattleOrganicOrigin.Sky => new(.011f, new BattlePresentationShake.Wave(.22, 96, 131, .1f, 1.3f, 1.25f)),
            BattleOrganicOrigin.Ground => new(.009f, new BattlePresentationShake.Wave(.30, 58, 44, .4f, 1.1f, .85f)),
            BattleOrganicOrigin.InPlace => new(.006f, new BattlePresentationShake.Wave(.12, 188, 163, .3f, .8f, .30f)),
            _ => new(.007f, new BattlePresentationShake.Wave(.14, 142, 117, .24f, .92f, .38f)),
        };
    }
}
