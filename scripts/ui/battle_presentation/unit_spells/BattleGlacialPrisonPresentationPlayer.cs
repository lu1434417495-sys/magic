using System;
using Godot;

internal sealed class BattleGlacialPrisonPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleGlacialPrisonPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.26, .088, .24, .54, 1.30, .50f, .034f, .014f, .82f))
    {
        AttachEffect(new BattleGlacialPrisonEffect(), "res://assets/shaders/battle_glacial_prison.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .20f ? BattleUnitAttackPose.Raise
                : p < .60f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .12 ? BattleUnitAttackPose.Contact
            : afterRelease < .30 ? BattleUnitAttackPose.Swing
            : afterRelease < .54 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .76 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float seal = MathF.Sin(Math.Min(1, charge * 1.08f) * MathF.PI) * (1 - recovery);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -1).Normalized(), -.082f * seal,
            .032f * seal, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
