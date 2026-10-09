using System;
using Godot;

internal sealed class BattlePhantomCagePresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattlePhantomCagePresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.22, .082, .22, .52, 1.32, .80f, .018f, .004f, .74f))
    {
        AttachEffect(new BattlePhantomCageEffect(),
            "res://assets/shaders/battle_phantom_cage.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .20f ? BattleUnitAttackPose.Raise
                : p < .58f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .17 ? BattleUnitAttackPose.Contact
            : afterRelease < .38 ? BattleUnitAttackPose.Swing
            : afterRelease < .64 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float fold = MathF.Sin(Math.Min(1, charge * 1.10f) * MathF.PI) * (1 - recovery);
        float stagger = MathF.Sin((float)Elapsed * 6.8f) * .009f * fold;
        float release = MathF.Sin(Math.Min(1, recovery * 2.4f) * MathF.PI) * .014f;
        Vector2 command = new(Direction.X * .18f, -1);
        SourcePose.LeanAroundFeet(command.Normalized(), -.058f * fold + release,
            .031f * fold + stagger, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
