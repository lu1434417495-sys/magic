using System;
using Godot;

internal sealed class BattleShadowBoltPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleShadowBoltPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(.94, .068, .18, .43, 1.08, .82f, .034f, .007f, .82f))
    {
        AttachEffect(new BattleShadowBoltEffect(),
            "res://assets/shaders/battle_shadow_bolt.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .22f ? BattleUnitAttackPose.Raise
                : p < .60f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Swing;
        }
        return afterRelease < .13 ? BattleUnitAttackPose.Contact
            : afterRelease < .31 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .49 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float shove = MathF.Sin(Math.Min(1, charge * 1.12f) * MathF.PI) * (1 - recovery);
        Vector2 sideHand = (Direction + Direction.Orthogonal() * .38f).Normalized();
        SourcePose.LeanAroundFeet(sideHand, -.058f * shove, .024f * shove,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
