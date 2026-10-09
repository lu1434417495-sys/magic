using System;
using Godot;

internal sealed class BattlePhantasmalBladePresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattlePhantasmalBladePresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.18, .052, .14, .34, .92, .82f, .032f, .0055f, 1.04f))
    {
        AttachEffect(new BattlePhantasmalBladeEffect(), "res://assets/shaders/battle_phantasmal_blade.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .56f ? BattleUnitAttackPose.Raise
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .16 ? BattleUnitAttackPose.Contact
            : afterRelease < .30 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float command = MathF.Sin(Math.Min(1, charge * 1.18f) * MathF.PI) * (1 - recovery);
        float side = ((Fact.SourceBefore.Anchor.X * 193 + Fact.SourceBefore.Anchor.Y * 389
            + Fact.TargetBefore.Anchor.X * 769 + Fact.TargetBefore.Anchor.Y * 1543) & 1) == 0
            ? 1 : -1;
        float lateral = MathF.Sin((float)Elapsed * 5.4f) * .012f * command * side;
        SourcePose.LeanAroundFeet(new Vector2(0, -1),
            -.040f * command, lateral,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
