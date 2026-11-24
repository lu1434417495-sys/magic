using System;
using Godot;

internal sealed class BattleSpellbreakerPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleSpellbreakerPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.06, .045, .15, .30, 1.12, .74f, .027f, .006f, .82f))
    {
        AttachEffect(new BattleSpellbreakerEffect(), "res://assets/shaders/battle_spellbreaker.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .22f ? BattleUnitAttackPose.Raise
                : p < .48f ? BattleUnitAttackPose.Swing
                : p < .78f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .12 ? BattleUnitAttackPose.Backswing
            : afterRelease < .28 ? BattleUnitAttackPose.Contact
            : afterRelease < .46 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float gather = MathF.Sin(Math.Min(1, charge * 1.16f) * MathF.PI) * (1 - recovery);
        float pull = charge < .42f ? charge / .42f : MathF.Max(0, 1 - (charge - .42f) / .58f);
        float snap = Elapsed < ContactTime ? 0
            : MathF.Sin(Math.Min(1, Progress(ContactTime, EndTime) * 2.4f) * MathF.PI);
        SourcePose.LeanAroundFeet(new Vector2(-Direction.X, 1).Normalized(),
            .062f * gather + .028f * pull - .020f * snap,
            -.026f * pull + .010f * snap,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
