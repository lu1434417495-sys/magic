using System;
using Godot;

internal sealed class BattleBlackFlamePresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleBlackFlamePresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.16, .078, .23, .48, 1.22, .72f, .034f, .006f, .76f))
    {
        AttachEffect(new BattleBlackFlameEffect(), "res://assets/shaders/battle_black_flame.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float t = Progress(0, ReleaseTime);
            return t < .34f ? BattleUnitAttackPose.Raise
                : t < .78f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Swing;
        }
        return afterRelease < .18 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .42 ? BattleUnitAttackPose.Contact
            : afterRelease < .62 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float hover = MathF.Sin(charge * MathF.PI) * (1 - recovery);
        SourcePose.LeanAroundFeet(new Vector2(-Direction.X * .35f, -1).Normalized(), .052f * hover,
            -.018f * hover, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
