using System;
using Godot;

internal sealed class BattleConductiveMarkPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleConductiveMarkPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(.94, .056, .16, .36, 1.02, .76f, .030f, .007f, 1.12f))
    {
        AttachEffect(new BattleConductiveMarkEffect(), "res://assets/shaders/battle_conductive_mark.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float t = Progress(0, ReleaseTime);
            return t < .28f ? BattleUnitAttackPose.Raise
                : t < .62f ? BattleUnitAttackPose.Swing
                : BattleUnitAttackPose.Backswing;
        }
        return afterRelease < .09 ? BattleUnitAttackPose.Contact
            : afterRelease < .25 ? BattleUnitAttackPose.Swing
            : afterRelease < .42 ? BattleUnitAttackPose.FollowThrough
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float stitch = MathF.Sin(charge * MathF.PI * 2.0f) * charge * (1 - recovery);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -1).Normalized(), -.04f * stitch,
            .015f * MathF.Abs(stitch), PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
