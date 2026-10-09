using System;
using Godot;

internal sealed class BattleTimeDilatePresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleTimeDilatePresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.30, .052, .20, .44, 1.46, .80f, .024f, .0048f, .76f))
    {
        AttachEffect(new BattleTimeDilateEffect(),
            "res://assets/shaders/battle_time_dilate.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .18f ? BattleUnitAttackPose.Raise
                : p < .44f ? BattleUnitAttackPose.Backswing
                : p < .72f ? BattleUnitAttackPose.Swing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .14 ? BattleUnitAttackPose.Contact
            : afterRelease < .34 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .58 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float gather = MathF.Sin(Math.Min(1, charge * 1.02f) * MathF.PI) * (1 - recovery);
        float pendulum = MathF.Sin((float)Elapsed * 5.4f) * .014f * gather;
        SourcePose.LeanAroundFeet(new Vector2(Direction.X * .26f, -1).Normalized(),
            -.043f * gather, pendulum,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
