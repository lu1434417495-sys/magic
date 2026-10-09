using System;
using Godot;

internal sealed class BattleShatterLancePresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleShatterLancePresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(.98, .040, .12, .31, 1.18, .92f, .040f, .013f, .96f))
    {
        AttachEffect(new BattleShatterLanceEffect(), "res://assets/shaders/battle_shatter_lance.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .26f ? BattleUnitAttackPose.Raise
                : p < .52f ? BattleUnitAttackPose.Swing
                : p < .78f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .11 ? BattleUnitAttackPose.Contact
            : afterRelease < .30 ? BattleUnitAttackPose.Swing
            : afterRelease < .50 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .72 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float wind = MathF.Sin(charge * MathF.PI * 2.5f) * charge;
        float drive = Elapsed < ReleaseTime
            ? MathF.Max(0, (charge - .62f) / .38f)
            : MathF.Max(0, 1 - (float)(Elapsed - ReleaseTime) / .28f);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -1).Normalized(),
            (-.036f * wind + .082f * drive) * (1 - recovery),
            .024f * MathF.Abs(wind) - .012f * drive,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
