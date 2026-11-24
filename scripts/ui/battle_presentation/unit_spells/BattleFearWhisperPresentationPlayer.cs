using System;
using Godot;

internal sealed class BattleFearWhisperPresentationPlayer : BattleUnitSpellPresentationPlayerBase
{
    internal BattleFearWhisperPresentationPlayer(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            new BattleUnitSpellTiming(1.12, .075, .20, .44, 1.22, .88f, .012f, .003f, .68f))
    {
        AttachEffect(new BattleFearWhisperEffect(), "res://assets/shaders/battle_fear_whisper.gdshader");
    }

    protected override BattleUnitAttackPose ResolveCasterPose(double afterRelease)
    {
        if (Elapsed < ReleaseTime)
        {
            float p = Progress(0, ReleaseTime);
            return p < .34f ? BattleUnitAttackPose.Raise
                : p < .78f ? BattleUnitAttackPose.Contact
                : BattleUnitAttackPose.Swing;
        }
        return afterRelease < .18 ? BattleUnitAttackPose.Contact
            : afterRelease < .38 ? BattleUnitAttackPose.FollowThrough
            : afterRelease < .60 ? BattleUnitAttackPose.Retract
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected override void ApplyCasterAccent(float charge, float recovery)
    {
        float hush = MathF.Sin(Math.Min(1, charge * 1.15f) * MathF.PI) * (1 - recovery);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X * .26f, -1).Normalized(), -.034f * hush,
            MathF.Sin((float)Elapsed * 8.0f) * .006f * hush,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }
}
