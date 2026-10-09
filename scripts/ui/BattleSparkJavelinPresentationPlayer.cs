using System;
using Godot;

internal sealed class BattleSparkJavelinPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleSparkJavelinPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(.70, .018, .06, .15, .82, 1.34f, .025f, .008f, 1.24f))
    {
        AttachEffect(new BattleSparkJavelinEffect(), "res://assets/shaders/battle_spark_javelin.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .32f ? BattleUnitAttackPose.Raise
                : p < .68f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Swing;
        }
        return afterRelease < .045 ? BattleUnitAttackPose.Contact
            : afterRelease < .15 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .29 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float prime = MathF.Sin(Math.Min(1, charge * 1.35f) * MathF.PI);
        float snap = Elapsed < ReleaseTime
            ? MathF.Max(0, (charge - .64f) / .36f)
            : MathF.Max(0, 1 - (float)(Elapsed - ReleaseTime) / .13f);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -1).Normalized(),
            (-.028f * prime + .122f * snap) * (1 - recovery),
            .014f * prime + .018f * snap,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
