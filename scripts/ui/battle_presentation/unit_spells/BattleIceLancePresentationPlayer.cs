using System;
using Godot;

internal sealed class BattleIceLancePresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleIceLancePresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.22, .030, .10, .25, 1.12, 1.10f, .034f, .011f, .84f))
    {
        AttachEffect(new BattleIceLanceEffect(), "res://assets/shaders/battle_ice_lance.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .18f ? BattleUnitAttackPose.Raise
                : p < .66f ? BattleUnitAttackPose.Backswing
                : p < .88f ? BattleUnitAttackPose.Swing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .08 ? BattleUnitAttackPose.Contact
            : afterRelease < .26 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .48 ? BattleUnitAttackPose.Retract
            : afterRelease < .68 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float draw = MathF.Sin(Math.Min(1, charge * 1.08f) * MathF.PI * .5f);
        float thrust = Elapsed < ReleaseTime
            ? MathF.Max(0, (charge - .72f) / .28f)
            : MathF.Max(0, 1 - (float)(Elapsed - ReleaseTime) / .22f);
        float lean = (-.050f * draw + .108f * thrust) * (1 - recovery);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -1).Normalized(), lean,
            -.020f * draw + .026f * thrust, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
