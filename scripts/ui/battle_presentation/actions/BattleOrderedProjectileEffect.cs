using System;
using Godot;

// All positions are supplied by the detached presentation. Curves are decorative.
internal partial class BattleOrderedProjectileEffect : Node2D
{
    internal enum Phase { Charge, Flight, Impact, Fizzle }
    private Phase _phase;
    private Vector2 _from, _to;
    private float _width, _progress;
    private int _index, _count;
    private Color _tint;
    private bool _shield;

    internal void Configure(Vector2 from, Vector2 to, float width, Color tint, int index = 0, int count = 1, bool shield = false)
    {
        _from = from; _to = to; _width = width; _tint = tint;
        _index = index; _count = count; _shield = shield;
    }

    internal void Seek(Phase phase, float progress)
    {
        _phase = phase; _progress = Mathf.Clamp(progress, 0, 1); QueueRedraw();
    }

    public override void _Draw()
    {
        switch (_phase)
        {
            case Phase.Charge: DrawCharge(); break;
            case Phase.Flight: DrawFlight(); break;
            case Phase.Impact: DrawImpact(); break;
            case Phase.Fizzle: DrawFizzle(); break;
        }
    }

    private Color Ink(float alpha) => _tint with { A = alpha };
    private static readonly Color Core = new(0.89f, 0.98f, 1);
    private static readonly Color Cyan = new(0.3f, 0.88f, 1);
    internal Color Accent { get; init; } = Cyan;

    private void Orb(Vector2 point, float radius, float alpha)
    {
        if (radius < 0.05f || alpha < 0.01f) return;
        DrawCircle(point, radius * 2.4f, Ink(alpha * 0.09f));
        DrawCircle(point, radius * 1.5f, Ink(alpha * 0.25f));
        DrawCircle(point, radius, Ink(alpha * 0.85f));
        DrawCircle(point, radius * 0.48f, Core with { A = alpha });
        DrawLine(point - Vector2.Right * radius * 1.5f, point + Vector2.Right * radius * 1.5f,
            Accent with { A = alpha * 0.6f }, 1, true);
    }

    private void DrawCharge()
    {
        float alpha = Math.Min(1, _progress * 4);
        float radius = _width * (0.19f + 0.055f * _progress);
        var ring = new Vector2[49];
        for (int i = 0; i < ring.Length; i++)
        {
            float a = MathF.Tau * i / (ring.Length - 1);
            ring[i] = _from + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.5f) * radius;
        }
        DrawPolyline(ring, Ink(alpha * 0.5f), 1.4f, true);
        DrawArc(_from, radius * 0.52f, _progress * 2, _progress * 2 + MathF.PI * 1.45f, 24,
            Accent with { A = alpha * 0.6f }, 1.5f, true);
        for (int i = 0; i < _count; i++)
        {
            float a = -MathF.PI * 0.85f + i * MathF.PI * 1.7f / Math.Max(1, _count - 1);
            Vector2 offset = new(MathF.Sin(a) * radius, -MathF.Cos(a) * radius * 0.85f);
            Orb(_from + offset, _width * 0.026f * (0.5f + _progress * 0.5f), alpha);
        }
        Orb(_from, _width * 0.028f * _progress, alpha * 0.8f);
    }

    private Vector2 Curve(float t)
    {
        Vector2 delta = _to - _from;
        Vector2 normal = delta.LengthSquared() > 0.1f ? new Vector2(-delta.Y, delta.X).Normalized() : Vector2.Up;
        float side = _index % 2 == 0 ? 1 : -1;
        float bend = Math.Min(delta.Length() * 0.25f, _width * (0.46f + _index % 3 * 0.1f));
        return _from.Lerp(_to, t) + normal * MathF.Sin(t * MathF.PI) * bend * side
            + Vector2.Up * MathF.Sin(t * MathF.PI) * _width * 0.16f;
    }

    private void DrawFlight()
    {
        float head = _progress * _progress * (3 - 2 * _progress);
        float length = 0.25f;
        for (int i = 0; i < 20; i++)
        {
            float t0 = Math.Max(0, head - length + length * i / 20);
            float t1 = Math.Max(0, head - length + length * (i + 1) / 20);
            float strength = (i + 1) / 20f;
            DrawLine(Curve(t0), Curve(t1), Ink(strength * 0.16f), _width * 0.085f * strength, true);
            DrawLine(Curve(t0), Curve(t1), Ink(strength * 0.85f), _width * 0.035f * strength, true);
            DrawLine(Curve(t0), Curve(t1), Core with { A = strength * 0.9f }, Math.Max(0.7f, _width * 0.009f * strength), true);
        }
        for (int i = 0; i < 5; i++)
        {
            float t = Math.Max(0, head - i * 0.047f);
            Vector2 sparkle = Curve(t) + new Vector2(MathF.Sin(i * 3 + _progress * 15), MathF.Cos(i * 4)) * _width * 0.02f;
            DrawCircle(sparkle, _width * 0.008f, Accent with { A = (1 - i / 6f) * 0.7f });
        }
        Orb(Curve(head), _width * 0.039f, 1);
    }

    private void DrawImpact()
    {
        float fade = MathF.Pow(1 - _progress, 1.5f);
        if (fade < 0.02f) return;
        float radius = _width * (0.05f + _progress * 0.30f);
        DrawCircle(_to, radius * 0.7f, Ink(fade * 0.17f));
        if (_shield)
        {
            var hex = new Vector2[7];
            for (int i = 0; i < hex.Length; i++) hex[i] = _to + Vector2.FromAngle(i * MathF.Tau / 6) * radius;
            DrawPolyline(hex, Accent with { A = fade }, _width * 0.018f, true);
        }
        else DrawArc(_to, radius, 0, MathF.Tau, 40, Ink(fade * 0.8f), _width * 0.015f, true);
        for (int i = 0; i < 7; i++)
        {
            float angle = i * MathF.Tau / 7 + _index * 0.67f;
            Vector2 direction = Vector2.FromAngle(angle);
            Vector2 center = _to + direction * radius * (0.7f + i % 2 * 0.35f);
            Vector2 side = new(-direction.Y, direction.X);
            float size = _width * 0.025f * fade;
            if (size < 0.1f) continue;
            DrawColoredPolygon(new[] { center + direction * size * 2, center + side * size * 0.5f,
                center - direction * size, center - side * size * 0.5f }, i % 2 == 0 ? Ink(fade) : Accent with { A = fade });
        }
        Orb(_to, _width * 0.055f * (1 - _progress), fade);
    }

    private void DrawFizzle()
    {
        for (int i = 0; i < 8; i++)
        {
            Vector2 point = _from + Vector2.FromAngle(i * MathF.Tau / 8 + _index) * _width * _progress * 0.18f
                + Vector2.Up * _width * _progress * 0.14f;
            Orb(point, _width * 0.012f * (1 - _progress), 1 - _progress);
        }
    }
}
