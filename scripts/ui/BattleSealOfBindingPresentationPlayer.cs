using System;
using Godot;

internal sealed class BattleSealOfBindingPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleSealOfBindingPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.24, .056, .18, .40, 1.20, .76f, .030f, .0054f, .84f))
    {
        AttachEffect(new BattleSealOfBindingEffect(),
            "res://assets/shaders/battle_seal_of_binding.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .22f ? BattleUnitAttackPose.Raise
                : p < .58f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .12 ? BattleUnitAttackPose.Contact
            : afterRelease < .28 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .52 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float write = MathF.Sin(Math.Min(1, charge * 1.06f) * MathF.PI) * (1 - recovery);
        float brushFlick = MathF.Sin((float)Elapsed * 15.0f) * .016f * write;
        SourcePose.LeanAroundFeet(new Vector2(Direction.X * .38f, -1).Normalized(),
            -.050f * write, brushFlick,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
