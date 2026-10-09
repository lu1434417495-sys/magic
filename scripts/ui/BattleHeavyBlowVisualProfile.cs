using Godot;

// Held windup body pose: Lean is an unsigned tilt, applied away from the facing's screen side.
internal readonly record struct BattleWindupHoldPose(float Lean, float Squeeze);

// Visual timing and materials only; never used to advance the pending-cast clock.
internal static class BattleHeavyBlowVisualProfile
{
    internal const double PrepareSeconds = 0.18;
    internal const double StrikeSeconds = 0.08;
    internal const double ImpactSeconds = 0.20;
    internal const double ContactHoldSeconds = 0.07;
    internal const double ContactEndSeconds = ImpactSeconds + ContactHoldSeconds;
    internal const double ReleaseSeconds = 0.65;
    internal static readonly Color Steel = new(0.70f, 0.72f, 0.72f);
    internal static readonly Color Ember = new(0.81f, 0.35f, 0.14f);
    internal static readonly Color Core = new(1f, 0.93f, 0.76f);
    internal static readonly Color Dust = new(0.43f, 0.32f, 0.23f);
    internal static readonly Color Shield = new(0.57f, 0.84f, 0.94f);
    internal static float Intensity(int tier) => 1f + 0.16f * Mathf.Clamp(tier - 1, 0, 2);

    // Heat 0..1 follows the charge cells: the body rears back and sinks further as real work accumulates.
    internal static BattleWindupHoldPose HoldPose(float heat) => new(
        Mathf.DegToRad(Mathf.Lerp(1.8f, 3.4f, heat)), Mathf.Lerp(0.972f, 0.958f, heat));

    // Sprite rotation sign that tilts the head away from the screen side the facing art looks toward.
    internal static float LeanBackSign(BattleFacing facing) =>
        BattleUnitFacingArt.DirectionSuffixes[(int)facing].EndsWith("_right") ? -1f : 1f;

    internal static Vector2 SqueezeScale(float squeeze) => new(1 + (1 - squeeze) * 0.2f, squeeze);

    // Scales and tilts the body about its feet so the footprint stays on its cell.
    internal static void PoseBody(Sprite2D body, Vector2 ground, Vector2 basePosition, Vector2 baseScale,
        float baseRotation, Vector2 scale, float rotation, Vector2 offset)
    {
        body.Scale = baseScale * scale;
        body.Position = ground + ((basePosition - ground) * scale).Rotated(rotation) + offset;
        body.Rotation = baseRotation + rotation;
    }
}
