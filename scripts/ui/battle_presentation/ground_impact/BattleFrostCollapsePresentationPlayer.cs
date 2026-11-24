using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleFrostCollapsePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .58,
        FizzleRecoverySeconds = .25,
        AllowMissingSourceToken = true,
        AttackFrameMode = BattleGroundImpactAttackFrameMode.CastPoint,
        DistinctBarrierCaptions = false,
        SeekBarrierCaptions = false,
        CreateCaptionsInUnitOrder = true,
        CountAllUnitsAsApplied = true,
        IncludeStatusOnlyResultLabel = false,
        ShakeWhenBlocked = true,
        CasterPose = new(.4, 1, 0, .16, .34, .52),
        CasterLean = default,
        Recoil = new(1, 0, 0, 0, new Color(1.1f, 1.6f, 1.85f), .8f, 1.5f),
        ChargeSound = new(-3),
        ReleaseSound = new(-3),
        ImpactSound = new(0),
        BlockedSound = new(0),
        Shake = new(.033f, BattlePresentationShake.ProjectileImpact),
    };

    private readonly List<BattleFrostCollapseEffect> _effects = new();
    private readonly BattleFrostCollapseEffect _focus;

    internal bool UsesCastPoses => UsesAttackPoses;

    internal BattleFrostCollapsePresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.FrostCollapse,
            BattleAnimationTemplateKind.FrostCollapse, Timing)
    {
        if (!HasSourceToken) return;
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
                AddEffect(BattleFrostEffectKind.Ground, stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 1, cell.Coord.X * 73 + cell.Coord.Y * 131);
            if (fact.AllowedCells.Any(c => c.Coord == fact.TargetCoord))
                AddEffect(BattleFrostEffectKind.Core, stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight),
                    stage.PresentationDepth(fact.TargetCoord) + 2, 701);
        }
        _focus = AddEffect(BattleFrostEffectKind.Focus, stage.PresentationCastPoint(SourceToken)
            ?? SourceToken.Position + stage.PresentationBodyCenter(SourceToken), SourceToken.ZIndex + 1, 917);
        BeginPlayback();
    }

    private BattleFrostCollapseEffect AddEffect(BattleFrostEffectKind kind, Vector2 position, int depth, int seed)
    {
        var effect = Resources.Add(new BattleFrostCollapseEffect
        {
            Name = $"FrostCollapse{kind}{_effects.Count}",
            Position = position,
            ZIndex = depth,
        });
        effect.Configure(kind, PresentationStage.PresentationTileWidth * Profile.EffectScale,
            Profile.EffectTint, seed, Fact.SkillLevel);
        _effects.Add(effect);
        return effect;
    }

    protected override void UpdateCasterPose()
    {
        double t = Elapsed - ContactTime;
        var pose = Elapsed < ReleaseTime * .4 ? BattleUnitAttackPose.Raise
            : Elapsed < ReleaseTime ? BattleUnitAttackPose.Backswing
            : t < -.15 ? BattleUnitAttackPose.Swing
            : t < .16 ? BattleUnitAttackPose.Contact
            : t < .34 ? BattleUnitAttackPose.FollowThrough
            : t < .52 ? BattleUnitAttackPose.Retract
            : t < .7 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        if (AttackFrames != null)
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, pose, SourcePose.Scale);
        BattlePresentationHitFeedback.Flash(SourcePose, new Color(.85f, 1.4f, 1.75f),
            t < 0 ? Progress(0, ContactTime) * .45f : Math.Max(0, 1 - (float)t / .3f) * .5f);
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (result?.Damage > 0 || result?.ShieldAbsorbed > 0)
            BattlePresentationHitFeedback.Flash(pose, new Color(1.1f, 1.6f, 1.85f),
                MathF.Exp(-recovery * 9) * .8f);
    }

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
    {
        string label = hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (HasVisibleStatus(hit, impact, "frozen")) details.Add("冰封");
        else if (hit.DamageSaveSucceeded) details.Add("豁免成功");
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        if (_focus != null)
            _focus.Position = PresentationStage.PresentationCastPoint(SourceToken) ?? _focus.Position;
        double clock = BattlePresentationHitStop.EffectTime(Elapsed, ContactTime, Profile.ImpactHoldSeconds);
        float burst = (float)Math.Clamp((clock - ContactTime) / Math.Max(.01, Profile.RecoverySeconds), 0, 1);
        float fade = Fact.Released ? burst * burst : f.Fade;
        foreach (BattleFrostCollapseEffect effect in _effects)
            effect.Seek((float)clock, Progress(0, ContactTime), f.Contact, burst, fade);
    }
}
