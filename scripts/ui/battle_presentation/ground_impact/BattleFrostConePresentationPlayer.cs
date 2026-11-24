using System;
using System.Collections.Generic;
using Godot;

// One aggregate contact from detached ground facts; the fan of ice is visual only.
internal sealed class BattleFrostConePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .34,
        FizzleRecoverySeconds = .28,
        AttackFrameMode = BattleGroundImpactAttackFrameMode.CastPoint,
        CreateCaptionsInUnitOrder = true,
        IncludeStatusOnlyResultLabel = false,
        ShakeWhenBlocked = true,
        CasterPose = new(.4, 1, 0, .13, .29, .44),
        CasterLean = default,
        Recoil = new(1, 0, 0, 0, new Color(.83f, 1.37f, 1.75f), .68f, 1.5f),
        ChargeSound = new(-3),
        ReleaseSound = new(-3),
        ImpactSound = new(-3),
        BlockedSound = new(-3),
        Shake = new(.018f, new(.12, 170, 137, .2f, 1.1f, .45f)),
    };

    private readonly List<BattleFrostConeEffect> _ground = new();
    private readonly List<BattleFrostConeEffect> _barrierEffects = new();
    private readonly BattleFrostConeEffect _focus;

    internal bool UsesCastPoses => UsesAttackPoses;
    internal int GroundEffectCount => _ground.Count;

    internal BattleFrostConePresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.FrostCone,
            BattleAnimationTemplateKind.FrostCone, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1f);
        Vector2I forward = BattleFacingRules.Direction(CastFacing);
        Vector2 axis = stage.PresentationGroundPosition(SourceCoord + new Vector2(forward.X, forward.Y),
            fact.SourceBefore.Height) - SourceGround;
        float farthest = width;
        int farthestCenterStep = 0;
        foreach (BattleGroundImpactCell cell in fact.AllowedCells)
        {
            farthest = Math.Max(farthest,
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - SourceGround).Length());
            Vector2I offset = cell.Coord - fact.TargetCoord;
            int side = offset.X * forward.Y - offset.Y * forward.X;
            if (side == 0)
                farthestCenterStep = Math.Max(farthestCenterStep, offset.X * forward.X + offset.Y * forward.Y);
        }
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 flow = position - SourceGround;
                Vector2I offset = cell.Coord - fact.TargetCoord;
                int side = offset.X * forward.Y - offset.Y * forward.X;
                int step = offset.X * forward.X + offset.Y * forward.Y;
                BattleFrostConeEffect effect = AddEffect(BattleFrostConeEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 1, cell.Coord.X * 73 + cell.Coord.Y * 131,
                    axis, flow.Length() / farthest, width);
                effect.SetConeGeometry(side == 0, side == 0 && step == farthestCenterStep,
                    Math.Clamp((float)Math.Max(0, step) / Math.Max(1, farthestCenterStep), 0, 1),
                    Math.Sign(side));
                _ground.Add(effect);
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in fact.BarrierContacts)
            {
                Vector2 position = stage.PresentationGroundPosition(contact.ContactCoord, contact.Height);
                _barrierEffects.Add(AddEffect(BattleFrostConeEffectKind.Barrier, position,
                    stage.PresentationDepth(contact.ContactCoord) + 2,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113,
                    Vector2.Zero, 0, width));
            }
        }
        Vector2 focusPosition = stage.PresentationCastPoint(SourceToken)
            ?? SourceToken.Position + stage.PresentationBodyCenter(SourceToken);
        _focus = AddEffect(BattleFrostConeEffectKind.Focus, focusPosition,
            SourceToken.ZIndex + 2, 917, axis, 0,
            stage.PresentationTileWidth * profile.EffectScale);
        BeginPlayback();
    }

    private BattleFrostConeEffect AddEffect(BattleFrostConeEffectKind kind, Vector2 position,
        int depth, int seed, Vector2 direction, float distance, float width)
    {
        var effect = Resources.Add(new BattleFrostConeEffect
        {
            Name = $"FrostCone{kind}{seed}", Position = position, ZIndex = depth,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, direction, distance);
        return effect;
    }

    protected override void UpdateCasterPose()
    {
        double contactOffset = Elapsed - ContactTime;
        var pose = Elapsed < ReleaseTime * .4 ? BattleUnitAttackPose.Raise
            : Elapsed < ReleaseTime ? BattleUnitAttackPose.Backswing
            : contactOffset < -.16 ? BattleUnitAttackPose.Swing
            : contactOffset < .13 ? BattleUnitAttackPose.Contact
            : contactOffset < .29 ? BattleUnitAttackPose.FollowThrough
            : contactOffset < .44 ? BattleUnitAttackPose.Retract
            : contactOffset < .58 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (AttackFrames != null)
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, pose, SourcePose.Scale);
        BattlePresentationHitFeedback.Flash(SourcePose, new Color(.75f, 1.29f, 1.53f),
            Elapsed < ReleaseTime ? Progress(0, ReleaseTime) * .33f
            : Math.Max(0, 1 - (float)(Elapsed - ReleaseTime) / .26f) * .38f);
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (result?.Damage > 0 || result?.ShieldAbsorbed > 0)
            BattlePresentationHitFeedback.Flash(pose, new Color(.83f, 1.37f, 1.75f),
                MathF.Exp(-recovery * 10) * .68f);
    }

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
    {
        string label = hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (HasVisibleStatus(hit, impact, "slow")) details.Add("减速");
        if (hit.DamageSaveSucceeded) details.Add("豁免成功");
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        _focus.Position = PresentationStage.PresentationCastPoint(SourceToken) ?? _focus.Position;
        _focus.Seek(f.Time, f.Gather,
            f.Released && Fact.Released && Fact.AllowedCells.Count > 0, f.Travel, f.Contact, f.Fade);
        foreach (BattleFrostConeEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Fade);
        foreach (BattleFrostConeEffect effect in _barrierEffects)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Fade);
    }
}
