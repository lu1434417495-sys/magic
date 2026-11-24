using System;
using Godot;

internal sealed class BattleManaBurstPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleManaBurstPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.14, .047, .14, .32, .98, .72f, .034f, .007f, .90f))
    {
        AttachEffect(new BattleManaBurstEffect(), "res://assets/shaders/battle_mana_burst.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .26f ? BattleUnitAttackPose.Raise
                : p < .70f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .09 ? BattleUnitAttackPose.Contact
            : afterRelease < .24 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .44 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float compression = MathF.Sin(Math.Min(1, charge * 1.08f) * MathF.PI) * (1 - recovery);
        float instability = MathF.Sin((float)Elapsed * 23.0f) * .006f * compression;
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -1).Normalized(),
            -.076f * compression, .020f * compression + instability,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
