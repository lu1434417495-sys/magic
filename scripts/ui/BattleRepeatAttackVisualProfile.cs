using System;
using Godot;

// Presentation seconds only. No combat TU, damage, resources or hit probability live here.
internal static class BattleRepeatAttackVisualProfile
{
    internal const double AnticipationSeconds = 0.12;
    internal const double ContactSeconds = 0.09;
    internal const double RecoverySeconds = 0.16;
    internal const double ArcSeconds = 0.145;
    internal const double ImpactSeconds = 0.14;
    internal const double CaptionSeconds = 0.32;
    internal const double DeathSeconds = 0.16;
    internal static readonly Color Trail = new(0.43f, 0.095f, 0.12f);
    internal static readonly Color Steel = new(0.69f, 0.73f, 0.76f);
    internal static readonly Color Core = new(1f, 0.97f, 0.89f);
    internal static readonly Color Shield = new(0.60f, 0.82f, 0.91f);
    internal static readonly Color Outline = new(0.055f, 0.035f, 0.045f);

    internal static double StageSeconds(int index) => index switch
    {
        0 => 0.28,
        1 => 0.24,
        2 => 0.22,
        < 8 => 0.20,
        _ => 0.16,
    };

    internal static double ContactHoldSeconds(int index) => index < 8 ? 0.035 : 0.025;
    internal static float SwingPitch(int index) => (index % 3) switch { 0 => 1.08f, 1 => 1.20f, _ => 1.14f };

    internal static BattleUnitAttackPose AttackPose(double localSeconds, int stageIndex, bool damagingHit, bool hasNextStage)
        => AttackPose(localSeconds, stageIndex, damagingHit, hasNextStage,
            ContactSeconds, StageSeconds(stageIndex));

    internal static BattleUnitAttackPose AttackPose(double localSeconds, int stageIndex, bool damagingHit,
        bool hasNextStage, double contactSeconds, double stageSeconds)
    {
        if (localSeconds + 0.0000001 < contactSeconds)
        {
            if (stageIndex == 0)
                return localSeconds < contactSeconds * 0.5 ? BattleUnitAttackPose.Backswing : BattleUnitAttackPose.Swing;
            return localSeconds < contactSeconds / 3 ? BattleUnitAttackPose.Raise
                : localSeconds < contactSeconds * 2 / 3 ? BattleUnitAttackPose.Backswing : BattleUnitAttackPose.Swing;
        }
        double releaseAt = contactSeconds + (damagingHit ? ContactHoldSeconds(stageIndex) : 0.02);
        if (localSeconds < releaseAt) return BattleUnitAttackPose.Contact;
        double recovery = (localSeconds - releaseAt) / Math.Max(0.001, stageSeconds - releaseAt);
        return recovery < 0.25 ? BattleUnitAttackPose.FollowThrough
            : recovery < 0.5 ? BattleUnitAttackPose.Retract
            : hasNextStage ? BattleUnitAttackPose.Recover : BattleUnitAttackPose.ReturnGuard;
    }
}
