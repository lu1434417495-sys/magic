using System;
using Godot;

internal sealed class BattleEarthenGraspPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleEarthenGraspPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.18, .082, .22, .50, 1.18, .46f, .042f, .012f, .76f))
    {
        AttachEffect(new BattleEarthenGraspEffect(), "res://assets/shaders/battle_earthen_grasp.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .24f ? BattleUnitAttackPose.Raise
                : p < .72f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Contact;
        }
        return afterRelease < .12 ? BattleUnitAttackPose.Contact
            : afterRelease < .29 ? BattleUnitAttackPose.Swing
            : afterRelease < .51 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float plant = MathF.Sin(Math.Min(1, charge * 1.12f) * MathF.PI) * (1 - recovery);
        SourcePose.LeanAroundFeet(new Vector2(-Direction.X * .20f, 1).Normalized(), .105f * plant,
            .045f * plant, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
