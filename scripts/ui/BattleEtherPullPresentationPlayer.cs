using System;
using Godot;

internal sealed class BattleEtherPullPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleEtherPullPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(.94, .064, .17, .38, 1.12, .70f, .018f, .005f, 1.08f))
    {
        AttachEffect(new BattleEtherPullEffect(), "res://assets/shaders/battle_ether_pull.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .28f ? BattleUnitAttackPose.Raise
                : p < .64f ? BattleUnitAttackPose.Swing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .16 ? BattleUnitAttackPose.Contact
            : afterRelease < .34 ? BattleUnitAttackPose.Retract
            : afterRelease < .54 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float cast = MathF.Sin(Math.Min(1, charge * 1.22f) * MathF.PI) * (1 - recovery);
        float reel = Elapsed < ContactTime ? 0
            : MathF.Sin(Math.Min(1, Progress(ContactTime, EndTime) * 2.3f) * MathF.PI);
        SourcePose.LeanAroundFeet(new Vector2(-Direction.X, 1).Normalized(),
            .035f * cast + .070f * reel, .018f * cast,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
