using System;
using Godot;

internal sealed class BattleSoulCagePresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleSoulCagePresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.04, .064, .20, .46, 1.30, .62f, .032f, .0052f, .66f))
    {
        AttachEffect(new BattleSoulCageEffect(),
            "res://assets/shaders/battle_soul_cage.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .28f ? BattleUnitAttackPose.Raise
                : p < .72f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .18 ? BattleUnitAttackPose.Contact
            : afterRelease < .40 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .64 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float lift = MathF.Sin(Math.Min(1, charge * 1.04f) * MathF.PI) * (1 - recovery);
        float sway = MathF.Sin((float)Elapsed * 3.6f) * .012f * lift;
        SourcePose.LeanAroundFeet(new Vector2(Direction.X * .20f, -1).Normalized(),
            -.068f * lift, sway,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
