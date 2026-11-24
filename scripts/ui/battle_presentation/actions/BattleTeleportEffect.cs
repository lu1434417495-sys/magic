using System;
using Godot;

// Draw-only endpoint effects. Ground and air have separate sorting depths;
// nothing is drawn between the two occupied cells.
public partial class BattleTeleportEffect : Node2D
{
    private static readonly Color Violet = new(0.57f, 0.36f, 0.94f);
    private static readonly Color Blue = new(0.30f, 0.72f, 1.0f);
    private static readonly Color Core = new(0.81f, 0.94f, 1.0f);
    private float _size, _height, _time;
    private bool _arrival, _air, _failed;

    internal void Configure(float size, float height, bool arrival, bool air, bool failed = false)
    {
        _size = size;
        _height = height;
        _arrival = arrival;
        _air = air;
        _failed = failed;
    }

    internal void Seek(double time) { _time = (float)time; QueueRedraw(); }

    public override void _Draw()
    {
        float start = _arrival ? 0.24f : 0;
        float duration = _arrival ? 0.32f : 0.30f;
        float p = Mathf.Clamp((_time - start) / duration, 0, 1);
        if (_time < start || p >= 1) return;
        float alpha = MathF.Pow(Mathf.Sin(p * Mathf.Pi), 0.65f);
        if (_air) { DrawAir(p, alpha); return; }

        float radius = _size * (_arrival ? Mathf.Lerp(0.19f, 0.56f, EaseOut(p))
            : _failed ? Mathf.Lerp(0.32f, 0.45f, p) : Mathf.Lerp(0.48f, 0.10f, p * p));
        Color rim = _failed ? Violet : Blue;
        Ellipse(radius, 0, Mathf.Tau, rim with { A = alpha * 0.13f }, _size * 0.09f);
        Ellipse(radius, 0, Mathf.Tau, Violet with { A = alpha * 0.75f }, _size * 0.025f);
        Ellipse(radius * 0.91f, 0, Mathf.Tau, Core with { A = alpha * 0.90f }, _size * 0.012f);
        for (int i = 0; i < 6; i++)
        {
            float angle = i * Mathf.Tau / 6 + p * (_arrival ? 0.5f : -0.5f);
            Ellipse(radius * 1.17f, angle, angle + 0.55f, rim with { A = alpha * 0.8f }, _size * 0.018f);
            Vector2 a = EllipsePoint(radius * 1.24f, angle + 0.25f);
            Vector2 b = EllipsePoint(radius * 1.36f, angle + 0.25f);
            DrawLine(a, b, Core with { A = alpha * 0.7f }, _size * 0.012f, true);
        }
    }

    private void DrawAir(float p, float alpha)
    {
        if (_failed) return;
        float pulse = _arrival ? MathF.Pow(1 - p, 3) : MathF.Pow(Mathf.Sin(p * Mathf.Pi), 4);
        float width = _size * 0.055f * pulse;
        Vector2 center = new(0, -_height * 0.50f);
        Vector2 top = center + new Vector2(0, -_height * 0.52f);
        Vector2 bottom = new(0, _size * 0.04f);
        if (pulse > 0.001f)
        {
            DrawColoredPolygon(new[] { top, center + new Vector2(width * 3, 0), bottom,
                center - new Vector2(width * 3, 0) }, Violet with { A = pulse * 0.24f });
            DrawColoredPolygon(new[] { top, center + new Vector2(width, 0), bottom,
                center - new Vector2(width, 0) }, Core with { A = pulse * 0.88f });
        }
        if (alpha <= 0.001f) return;

        for (int i = 0; i < 20; i++)
        {
            float seed = (i * 0.618034f) % 1;
            float angle = i * 2.39996f;
            float radial = _size * (0.10f + seed * 0.29f) * (_arrival ? EaseOut(p) : 1 - p);
            Vector2 point = new(Mathf.Cos(angle) * radial,
                -_height * (0.10f + (i * 0.371f) % 0.83f) + Mathf.Sin(angle) * radial * 0.35f);
            point.Y -= p * _size * 0.08f;
            float size = _size * (0.012f + seed * 0.014f) * alpha;
            Color color = (i % 3 == 0 ? Violet : Core) with { A = alpha * (0.45f + seed * 0.5f) };
            DrawColoredPolygon(new[] { point + new Vector2(0, -size * 1.8f),
                point + new Vector2(size * 0.65f, 0), point + new Vector2(0, size * 1.8f),
                point - new Vector2(size * 0.65f, 0) }, color);
        }
    }

    private static float EaseOut(float p) => 1 - (1 - p) * (1 - p);
    private static Vector2 EllipsePoint(float radius, float angle) =>
        new(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * 0.46f);

    private void Ellipse(float radius, float start, float end, Color color, float width)
    {
        const int segments = 48;
        var points = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
            points[i] = EllipsePoint(radius, Mathf.Lerp(start, end, (float)i / segments));
        DrawPolyline(points, color, width, true);
    }
}
