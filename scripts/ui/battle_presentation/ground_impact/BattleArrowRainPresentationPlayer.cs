using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A rain of decorative shafts shares one committed ground contact. This player
// never derives target rolls, damage, affected cells, or barrier clipping.
internal sealed class BattleArrowRainPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .58,
        AttackFrameMode = BattleGroundImpactAttackFrameMode.ProjectilePoint,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.20, .64, .09, .22, .38, .54),
        CasterLean = new(-.055f, .018f),
        Recoil = new(3.2f, 0, .035f, .018f, new Color(1.18f, .88f, .61f), .47f, 1.45f),
        ChargeSound = new(-8),
        ReleaseSound = new(-7),
        ImpactSound = new(-7),
        BlockedSound = new(-7),
        Shake = new(.011f, new(.12, 170, 137, .2f, 1.1f, .44f)),
    };

    private readonly List<BattleArrowRainEffect> _ground = new();
    private readonly List<BattleArrowRainEffect> _barrierEffects = new();
    private readonly BattleArrowRainEffect _launch;
    private readonly Vector2 _fallDirection;
    private bool _launchOriginFrozen;

    internal BattleArrowRainPresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.ArrowRain,
            BattleAnimationTemplateKind.ArrowRain, Timing)
    {
        float slant = Math.Abs(CastDirection.X) > .12f ? Math.Sign(CastDirection.X) : Math.Sign(CastDirection.Y);
        if (slant == 0) slant = 1;
        _fallDirection = new Vector2(slant * .28f, 1).Normalized();

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.15f);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleArrowRainEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 73 + cell.Coord.Y * 131, width,
                    $"ArrowRainCell{cell.Coord.X}_{cell.Coord.Y}"));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleArrowRainEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 3,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113, width,
                    $"ArrowRainBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _launch = AddEffect(BattleArrowRainEffectKind.Launch, ProjectilePoint(), SourceToken.ZIndex + 3,
            917, stage.PresentationTileWidth * profile.EffectScale, "ArrowRainLaunch");
        BeginPlayback();
    }

    private BattleArrowRainEffect AddEffect(BattleArrowRainEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name)
    {
        var effect = Resources.Add(new BattleArrowRainEffect { Name = name, Position = position, ZIndex = depth });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection);
        return effect;
    }

    protected override void UpdateCasterPose()
    {
        if (AttackFrames != null)
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, ResolveCasterPose(),
                SourcePose.Scale);
        else
        {
            float draw = Progress(0, ReleaseTime) * (1 - Progress(ReleaseTime, ReleaseTime + .24));
            SourcePose.LeanAroundFeet(new Vector2(CastDirection.X, -1).Normalized(), -.055f * draw,
                .018f * draw, PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(SourceToken));
        }
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        float recoil = MathF.Sin(Math.Min(1, recovery * 3.2f) * MathF.PI);
        pose.LeanAroundFeet(_fallDirection, recoil * .035f, recoil * .018f,
            PresentationStage.PresentationTileWidth, PresentationStage.PresentationBodyCenter(token));
        BattlePresentationHitFeedback.Flash(pose, new Color(1.18f, .88f, .61f), recoil * .47f);
    }

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
    {
        bool missed = hit.HasAttackRoll && !hit.Hit;
        string label = missed ? "未命中"
            : hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (!missed && hit.Critical) details.Add("暴击");
        if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0)
            details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (hit.DamageSaveSucceeded) details.Add("豁免成功");
        return (label, string.Join(" · ", details));
    }

    protected override Vector2 BarrierCaptionPosition(BattleGroundBarrierContact barrier) =>
        base.BarrierCaptionPosition(barrier) - CastDirection * PresentationStage.PresentationTileWidth * .6f;

    protected override BattleGroundImpactShake? ResolveImpactShake(bool blocked)
    {
        if (blocked) return null;
        bool critical = Fact.Targets.Any(target => target.HasAttackRoll && target.Hit && target.Critical);
        return new BattleGroundImpactShake(critical ? .016f : .011f, Timing.Shake.Wave);
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        if (!_launchOriginFrozen)
        {
            // The first released sample is still the authored Contact frame. Freeze
            // its projectile socket so the airborne volley does not follow recovery.
            _launch.Position = ProjectilePoint();
            if (f.Released) _launchOriginFrozen = true;
        }
        _launch.Seek(f.Time, f.Gather, f.Released && Fact.Released, f.Travel, f.Contact, f.Fade);
        foreach (BattleArrowRainEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Fade);
        foreach (BattleArrowRainEffect effect in _barrierEffects)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Fade);
    }

    private Vector2 ProjectilePoint()
    {
        if (SourceToken.TokenBody() is { Texture: BattleUnitSpriteTexture art } body
            && art.ProjectilePoint != Vector2.Zero)
            return SourceToken.Transform * (body.Transform * (art.ProjectilePoint - art.GetSize() * .5f));
        return SourceToken.Position + PresentationStage.PresentationBodyCenter(SourceToken)
            + new Vector2(CastDirection.X, -1).Normalized() * PresentationStage.PresentationTileWidth * .08f;
    }
}
