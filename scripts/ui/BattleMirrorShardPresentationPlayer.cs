using System;
using Godot;

internal sealed class BattleMirrorShardPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleMirrorShardPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(.94, .064, .18, .40, 1.04, .90f, .025f, .005f, 1.12f))
    {
        AttachEffect(new BattleMirrorShardEffect(), "res://assets/shaders/battle_mirror_shard.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .24f ? BattleUnitAttackPose.Raise
                : p < .66f ? BattleUnitAttackPose.Contact
                : BattleUnitAttackPose.Swing;
        }
        return afterRelease < .12 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .31 ? BattleUnitAttackPose.Retract
            : afterRelease < .50 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float turn = MathF.Sin(Math.Min(1, charge * 1.16f) * MathF.PI) * (1 - recovery);
        SourcePose.LeanAroundFeet(new Vector2(-Direction.X * .42f, -1).Normalized(),
            .042f * turn, MathF.Sin((float)Elapsed * 6.4f) * .010f * turn,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
