using System;
using Godot;

internal sealed class BattleAshenMarkPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleAshenMarkPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.08, .062, .16, .34, 1.08, .78f, .026f, .005f, .92f))
    {
        AttachEffect(new BattleAshenMarkEffect(), "res://assets/shaders/battle_ashen_mark.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float t = Progress(0, ReleaseTime);
            return t < .18f ? BattleUnitAttackPose.Raise
                : t < .54f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .15 ? BattleUnitAttackPose.Contact
            : afterRelease < .30 ? BattleUnitAttackPose.Swing
            : afterRelease < .48 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float press = MathF.Sin(Math.Min(1, charge * 1.25f) * MathF.PI) * (1 - recovery);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -1).Normalized(), -.085f * press,
            .024f * press, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
