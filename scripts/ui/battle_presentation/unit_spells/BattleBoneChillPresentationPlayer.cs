using System;
using Godot;

internal sealed class BattleBoneChillPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleBoneChillPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.18, .078, .22, .50, 1.26, .74f, .032f, .006f, .66f))
    {
        AttachEffect(new BattleBoneChillEffect(),
            "res://assets/shaders/battle_bone_chill.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .24f ? BattleUnitAttackPose.Raise
                : p < .66f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .15 ? BattleUnitAttackPose.Contact
            : afterRelease < .34 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .58 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float clutch = MathF.Sin(Math.Min(1, charge * 1.08f) * MathF.PI) * (1 - recovery);
        float contract = MathF.Sin(Math.Min(1, recovery * 3.0f) * MathF.PI) * .012f;
        Vector2 press = new(Direction.X * .42f, 1);
        SourcePose.LeanAroundFeet(press.Normalized(), -.072f * clutch,
            -.028f * clutch + contract, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
