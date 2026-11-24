using System;
using Godot;

internal sealed class BattleBoulderThrowPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleBoulderThrowPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.24, .095, .28, .62, 1.18, .58f, .064f, .020f, .72f))
    {
        AttachEffect(new BattleBoulderThrowEffect(), "res://assets/shaders/battle_boulder_throw.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float t = Progress(0, ReleaseTime);
            return t < .22f ? BattleUnitAttackPose.Raise
                : t < .72f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Swing;
        }
        return afterRelease < .11 ? BattleUnitAttackPose.Contact
            : afterRelease < .31 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .55 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float load = MathF.Sin(Math.Min(1, charge * 1.08f) * MathF.PI) * (1 - recovery);
        float release = Elapsed >= ReleaseTime
            ? MathF.Sin(Math.Min(1, (float)(Elapsed - ReleaseTime) / .24f) * MathF.PI)
            : 0;
        SourcePose.LeanAroundFeet(new Vector2(-Direction.X, 1).Normalized(), .12f * load - .075f * release,
            .055f * load, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
