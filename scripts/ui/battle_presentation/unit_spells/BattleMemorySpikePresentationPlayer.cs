using System;
using Godot;

internal sealed class BattleMemorySpikePresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleMemorySpikePresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(.70, .040, .11, .25, .86, .92f, .018f, .004f, 1.10f))
    {
        AttachEffect(new BattleMemorySpikeEffect(),
            "res://assets/shaders/battle_memory_spike.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .34f ? BattleUnitAttackPose.Raise
                : BattleUnitAttackPose.Contact;
        }
        return !ImpactApplied ? BattleUnitAttackPose.Contact
            : afterRelease < .34 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float prick = MathF.Sin(Math.Min(1, charge * 1.35f) * MathF.PI) * (1 - recovery);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -.32f).Normalized(),
            -.026f * prick, .010f * prick,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
