using System;
using Godot;

internal sealed class BattleCryoLockPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleCryoLockPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.04, .070, .18, .42, 1.08, .72f, .028f, .007f, .90f))
    {
        AttachEffect(new BattleCryoLockEffect(), "res://assets/shaders/battle_cryo_lock.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .20f ? BattleUnitAttackPose.Raise
                : p < .58f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Swing;
        }
        return afterRelease < .10 ? BattleUnitAttackPose.Contact
            : afterRelease < .24 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .42 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float spread = MathF.Sin(Math.Min(1, charge * 1.18f) * MathF.PI) * (1 - recovery);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -1).Normalized(), -.070f * spread,
            .026f * spread, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
