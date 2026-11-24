using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// One committed ground settlement drives one decorative comet and the residual
// fire patches for committed allowed cells. No targeting, save or status is recomputed here.
internal sealed class BattleMeteorFallPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .76,
        FizzleRecoverySeconds = .25,
        AttackFrameMode = BattleGroundImpactAttackFrameMode.CastPoint,
        IncludeStatusOnlyResultLabel = false,
        ShakeWhenBlocked = true,
        CasterPose = new(.38, 1, 0, .10, .28, .45),
        CasterLean = new(-.07f, .025f),
        Recoil = new(3.5f, 0, .048f, .024f, new Color(1.62f, .77f, .30f), .72f, 1.35f),
        ChargeSound = new(-3),
        ReleaseSound = new(-3),
        ImpactSound = new(-2),
        BlockedSound = new(-2),
        Shake = new(.025f, new(.24, 162, 127, .3f, 1.2f, .55f)),
    };

    private readonly List<BattleMeteorFallEffect> _ground = new();
    private readonly List<BattleMeteorFallEffect> _barrierEffects = new();
    private readonly BattleMeteorFallEffect _focus;
    private readonly BattleMeteorFallEffect _meteor;
    private readonly Vector2 _meteorDirection, _fallDirection, _impactPosition;

    internal bool UsesCastPoses => UsesAttackPoses;
    internal int MeteorCount => _meteor == null ? 0 : 1;
    internal int GroundEffectCount => _ground.Count;
    internal Vector2 MeteorImpactPosition => _impactPosition;

    internal BattleMeteorFallPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.MeteorFall,
            BattleAnimationTemplateKind.MeteorFall, Timing)
    {
        _impactPosition = ResolveImpactPosition(stage, fact, SourceCoord);
        _meteorDirection = (_impactPosition - SourceGround).Normalized();
        if (_meteorDirection == Vector2.Zero) _meteorDirection = Vector2.Right;
        float slant = Math.Abs(_meteorDirection.X) > .12f ? Math.Sign(_meteorDirection.X)
            : Math.Sign(BattleFacingRules.Direction(CastFacing).X);
        if (slant == 0) slant = CastFacing is BattleFacing.North or BattleFacing.West ? -1 : 1;
        _fallDirection = new Vector2(slant * .31f, 1).Normalized();

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.35f);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleMeteorFallEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 73 + cell.Coord.Y * 131, width));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleMeteorFallEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113, width));
            }
            _meteor = AddEffect(BattleMeteorFallEffectKind.Meteor, _impactPosition,
                stage.PresentationDepth(fact.TargetCoord) + 8, 1709, width,
                stage.PresentationTileWidth * (5.0f + Math.Max(0, fact.TargetHeight - fact.SourceBefore.Height) * .35f));
        }
        _focus = AddEffect(BattleMeteorFallEffectKind.Focus, CastPoint(),
            SourceToken.ZIndex + 5, 917, stage.PresentationTileWidth * profile.EffectScale);
        BeginPlayback();
    }

    private static Vector2 ResolveImpactPosition(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, Vector2 sourceCellCenter)
    {
        BattleGroundImpactCell target = fact.AllowedCells.FirstOrDefault(cell => cell.Coord == fact.TargetCoord);
        if (target != null) return stage.PresentationGroundPosition(target.Coord, target.Height);
        BattleGroundBarrierContact barrier = fact.BarrierContacts
            .OrderBy(contact => contact.ContactCoord.DistanceSquaredTo(sourceCellCenter)).FirstOrDefault();
        if (barrier != null) return stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height);
        BattleGroundImpactCell nearest = fact.AllowedCells
            .OrderBy(cell => cell.Coord.DistanceSquaredTo(fact.TargetCoord)).FirstOrDefault();
        return nearest != null ? stage.PresentationGroundPosition(nearest.Coord, nearest.Height)
            : stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
    }

    private BattleMeteorFallEffect AddEffect(BattleMeteorFallEffectKind kind, Vector2 position,
        int depth, int seed, float width, float startHeight = 0)
    {
        var effect = Resources.Add(new BattleMeteorFallEffect
        {
            Name = $"MeteorFall{kind}{seed}", Position = position, ZIndex = depth,
            Material = Resources.AdditiveMaterial,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, _fallDirection, startHeight);
        return effect;
    }

    protected override void UpdateCasterPose()
    {
        double contactOffset = Elapsed - ContactTime;
        BattleUnitAttackPose pose = Elapsed < ReleaseTime * .38 ? BattleUnitAttackPose.Raise
            : Elapsed < ReleaseTime ? BattleUnitAttackPose.Backswing
            : contactOffset < -.28 ? BattleUnitAttackPose.Swing
            : contactOffset < .10 ? BattleUnitAttackPose.Contact
            : contactOffset < .28 ? BattleUnitAttackPose.FollowThrough
            : contactOffset < .45 ? BattleUnitAttackPose.Retract
            : contactOffset < .62 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (AttackFrames != null)
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, pose, SourcePose.Scale);
        else
        {
            float invoke = Progress(0, ReleaseTime) * (1 - Progress(ContactTime + .12, EndTime));
            SourcePose.LeanAroundFeet(new Vector2(_meteorDirection.X, -1).Normalized(),
                -.07f * invoke, .025f * invoke, PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(SourceToken));
        }
        BattlePresentationHitFeedback.Flash(SourcePose, new Color(1.45f, .70f, .27f),
            Elapsed < ReleaseTime ? Progress(0, ReleaseTime) * .30f
            : Math.Max(0, 1 - (float)(Elapsed - ReleaseTime) / .32f) * .34f);
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (result?.Damage > 0 || result?.ShieldAbsorbed > 0)
        {
            float recoil = MathF.Sin(Math.Min(1, recovery * 3.5f) * MathF.PI);
            pose.LeanAroundFeet(_fallDirection, recoil * .048f, recoil * .024f,
                PresentationStage.PresentationTileWidth, PresentationStage.PresentationBodyCenter(token));
            BattlePresentationHitFeedback.Flash(pose, new Color(1.62f, .77f, .30f),
                MathF.Exp(-recovery * 9) * .72f);
        }
    }

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
    {
        string label = hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (hit.DamageSaveSucceeded) details.Add("豁免成功·半伤");
        if (HasVisibleStatus(hit, impact, "marked")) details.Add("标记");
        return (label, string.Join(" · ", details));
    }

    protected override Vector2 BarrierCaptionPosition(BattleGroundBarrierContact barrier) =>
        PresentationStage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
            - new Vector2(0, PresentationStage.PresentationTileWidth * .18f);

    protected override BattleGroundImpactShake? ResolveImpactShake(bool blocked) =>
        new BattleGroundImpactShake(blocked ? .010f : .025f, Timing.Shake.Wave);

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        _focus.Position = CastPoint();
        _focus.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Fade);
        _meteor?.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Fade);
        foreach (BattleMeteorFallEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Fade);
        foreach (BattleMeteorFallEffect effect in _barrierEffects)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Fade);
    }

    private Vector2 CastPoint()
    {
        Vector2? authored = PresentationStage.PresentationCastPoint(SourceToken);
        if (authored is Vector2 cast) return cast;
        Vector2 center = SourceToken.Position + PresentationStage.PresentationBodyCenter(SourceToken);
        return center + new Vector2(_meteorDirection.X * .08f, -.23f) * PresentationStage.PresentationTileWidth;
    }
}
