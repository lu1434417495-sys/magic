using System;
using Godot;

internal sealed class BattleCinderBoltPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleCinderBoltPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(.70, .034, .09, .22, .72, 1.02f, .021f, .004f, 1.28f))
    {
        AttachEffect(new BattleCinderBoltEffect(), "res://assets/shaders/battle_cinder_bolt.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
            return Progress(0, ReleaseTime) < .58f ? BattleUnitAttackPose.Raise : BattleUnitAttackPose.Swing;
        return afterRelease < .06 ? BattleUnitAttackPose.Contact
            : afterRelease < .18 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .30 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float snap = Elapsed < ReleaseTime
            ? charge * charge
            : MathF.Max(0, 1 - (float)(Elapsed - ReleaseTime) / .16f);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -1).Normalized(), -.045f * snap * (1 - recovery),
            -.010f * snap, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
