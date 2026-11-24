using System;
using Godot;

internal sealed class BattleHexOfFrailtyPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleHexOfFrailtyPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.08, .060, .17, .38, 1.18, .64f, .026f, .004f, .72f))
    {
        AttachEffect(new BattleHexOfFrailtyEffect(),
            "res://assets/shaders/battle_hex_of_frailty.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .22f ? BattleUnitAttackPose.Raise
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .10 ? BattleUnitAttackPose.Contact
            : afterRelease < .26 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .50 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float press = MathF.Sin(Math.Min(1, charge * 1.16f) * MathF.PI) * (1 - recovery);
        Vector2 downward = new(Direction.X * .30f, 1);
        SourcePose.LeanAroundFeet(downward.Normalized(), -.055f * press,
            .060f * press, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
