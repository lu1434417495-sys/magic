using System;
using Godot;

internal sealed class BattleLifeDrainPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleLifeDrainPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.16, .086, .24, .56, 1.32, .72f, .026f, .006f, .60f))
    {
        AttachEffect(new BattleLifeDrainEffect(),
            "res://assets/shaders/battle_life_drain.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .30f ? BattleUnitAttackPose.Raise
                : p < .72f ? BattleUnitAttackPose.Contact
                : BattleUnitAttackPose.Swing;
        }
        return afterRelease < .18 ? BattleUnitAttackPose.Contact
            : afterRelease < .40 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .67 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float weave = MathF.Sin(Math.Min(1, charge * 1.06f) * MathF.PI) * (1 - recovery);
        float orbit = MathF.Sin((float)Elapsed * 6.0f) * .013f * weave;
        float draw = MathF.Sin(Math.Min(1, recovery * 2.7f) * MathF.PI) * .018f;
        Vector2 lift = new(Direction.X * .28f, -1);
        SourcePose.LeanAroundFeet(lift.Normalized(), -.052f * weave + draw,
            orbit, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
