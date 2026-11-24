using System;
using System.Collections.Generic;
using Godot;

// Consumes the existing ground-impact facts; three decorative rings still have one contact.
internal sealed class BattleRadialWavePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .14,
        FizzleRecoverySeconds = .25,
        AllowMissingSourceToken = true,
        KeepDefensiveFacing = true,
        AttackFrameMode = BattleGroundImpactAttackFrameMode.CastPoint,
        DistinctBarrierCaptions = false,
        CreateCaptionsInUnitOrder = true,
        CountAllUnitsAsApplied = true,
        IncludeStatusOnlyResultLabel = false,
        ShakeWhenBlocked = true,
        CasterPose = new(.45, 1, 0, .18, .34, .5),
        CasterLean = default,
        Recoil = new(1, 0, 0, 0, new Color(1.1f, 1.35f, 1.65f), .65f, 1.5f),
        ChargeSound = new(-2),
        ReleaseSound = new(0),
        ImpactSound = new(-3),
        BlockedSound = new(-3),
        Shake = new(.015f, new(.08, 175, 141, .5f, 1.2f, .4f)),
    };

    private readonly List<BattleRadialWaveEffect> _ground = new();
    private readonly BattleRadialApparitionEffect _apparition;

    internal bool UsesCastPoses => UsesAttackPoses;
    internal float ApparitionBottomOffset => _apparition?.BottomOffset ?? 0;
    internal int GroundEffectCount => _ground.Count;
    internal Rect2 ApparitionBounds => new(SourceToken.Position + new Vector2(-PresentationStage.PresentationTileWidth * .75f,
        ApparitionBottomOffset - PresentationStage.PresentationTileWidth * (1.25f * Profile.EffectScale + .6f)),
        new Vector2(PresentationStage.PresentationTileWidth * 1.5f, PresentationStage.PresentationTileWidth * (1.25f * Profile.EffectScale + .6f)));

    internal BattleRadialWavePresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.RadialWave,
            BattleAnimationTemplateKind.RadialWave, Timing)
    {
        if (!HasSourceToken) return;
        float width = stage.PresentationTileWidth;
        float reach = width * .5f;
        foreach (BattleGroundImpactCell cell in fact.RawCells)
        {
            Vector2 delta = stage.PresentationGroundPosition(cell.Coord, cell.Height)
                - stage.PresentationGroundPosition(fact.TargetCoord, cell.Height);
            reach = Math.Max(reach, new Vector2(delta.X, delta.Y * 2).Length() + width * .5f);
        }
        if (fact.Released)
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                var ground = Resources.Add(new BattleRadialWaveEffect
                {
                    Name = $"RadialWaveCell{_ground.Count}",
                    Position = position,
                    ZIndex = stage.PresentationDepth(cell.Coord) + 1,
                });
                ground.Configure(width, stage.PresentationGroundPosition(fact.TargetCoord, cell.Height) - position,
                    reach, profile.EffectTint, cell.Coord == fact.TargetCoord);
                _ground.Add(ground);
            }
        // Anchor to the stationary caster, never to a target or facing vector. The
        // complete apparition, including its lowest veil, stays above the hat.
        float bottom = stage.PresentationCaptionAnchor(SourceToken).Y - SourceToken.Position.Y - width * .16f;
        _apparition = Resources.Add(new BattleRadialApparitionEffect
        {
            Name = "RadialWaveApparition",
            Position = SourceToken.Position,
            ZIndex = SourceToken.ZIndex + 2,
        });
        _apparition.Configure(EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(profile.Assets.Atlas),
            width, bottom, profile.EffectScale, profile.EffectTint);
        BeginPlayback();
    }

    protected override void UpdateCasterPose()
    {
        double t = Elapsed - ContactTime;
        var pose = Elapsed < ReleaseTime * .45 ? BattleUnitAttackPose.Raise
            : Elapsed < ReleaseTime ? BattleUnitAttackPose.Backswing
            : t < 0 ? BattleUnitAttackPose.Swing
            : t < .18 ? BattleUnitAttackPose.Contact
            : t < .34 ? BattleUnitAttackPose.FollowThrough
            : t < .5 ? BattleUnitAttackPose.Retract
            : t < .65 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (AttackFrames != null)
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, pose, SourcePose.Scale);
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (result?.Damage > 0 || result?.ShieldAbsorbed > 0)
            BattlePresentationHitFeedback.Flash(pose, new Color(1.1f, 1.35f, 1.65f),
                MathF.Exp(-recovery * 12) * .65f);
    }

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
    {
        string label = hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (HasVisibleStatus(hit, impact, "frightened")) details.Add("恐惧");
        else if (hit.DamageSaveSucceeded) details.Add("豁免成功");
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        float fade = Fact.Released ? Progress(ContactTime + .28, EndTime) : f.Fade;
        _apparition.Seek(f.Time, f.Gather, f.Released && Fact.Released, f.Travel, fade);
        foreach (BattleRadialWaveEffect ground in _ground)
            ground.Seek(f.Time, f.Gather, f.Released, f.Travel, fade);
    }
}
