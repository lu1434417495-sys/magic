using System;
using Godot;

// A compressed force pulse and a straight return lance, driven only by display time.
internal partial class BattleOrbitCounterEffect : Node2D
{
    private Vector2 _from, _to, _direction, _normal;
    private float _width, _flight, _impact, _age;
    private Color _tint;
    private bool _contact, _hit, _shield;

    internal void Configure(Vector2 from, Vector2 to, float width, Color tint, bool hit, bool shield)
    {
        _from = from; _to = to; _width = width; _tint = tint; _hit = hit; _shield = shield;
        _direction = (to - from).Normalized(); _normal = new(-_direction.Y, _direction.X);
    }

    internal void Seek(float age, float flight, bool contact, float impact)
    {
        _age = age; _flight = Mathf.Clamp(flight, 0, 1); _contact = contact;
        _impact = Mathf.Clamp(impact, 0, 1); QueueRedraw();
    }

    private Color Ink(float alpha) => _tint with { A = alpha };
    private Color Core(float alpha) => _tint.Lerp(Colors.White, 0.85f) with { A = alpha };

    public override void _Draw()
    {
        float pulse = Math.Max(0, 1 - _age / 0.19f);
        if (pulse > 0)
        {
            float radius = _width * (0.2f + (1 - pulse) * 0.15f);
            ForceRing(_from, radius, pulse, 0.32f);
            ForceRing(_from, radius * 0.7f, pulse * 0.8f, 0.32f);
            DrawLine(_from - _normal * radius * 1.15f, _from + _normal * radius * 1.15f,
                Core(pulse), Math.Max(1, _width * 0.014f * pulse), true);
            DrawCircle(_from, _width * 0.065f * pulse, Core(pulse * 0.95f));
        }
        if (!_contact) DrawReturn();
        else DrawContact();
    }

    private void ForceRing(Vector2 center, float radius, float alpha, float depth)
    {
        var ring = new Vector2[7];
        for (int i = 0; i < ring.Length; i++)
        {
            float angle = i * MathF.Tau / 6;
            ring[i] = center + (_normal * MathF.Cos(angle) + _direction * MathF.Sin(angle) * depth) * radius;
        }
        DrawColoredPolygon(ring[..6], Ink(alpha * 0.10f));
        DrawPolyline(ring, Ink(alpha * 0.24f), _width * 0.04f, true);
        DrawPolyline(ring, Ink(alpha), Math.Max(1, _width * 0.011f), true);
    }

    private void DrawReturn()
    {
        Vector2 head = _from.Lerp(_to, _flight);
        float tail = Math.Max(0, _flight - 0.65f);
        for (int i = 0; i < 16; i++)
        {
            float t0 = Mathf.Lerp(tail, _flight, i / 16f), t1 = Mathf.Lerp(tail, _flight, (i + 1) / 16f);
            float power = (i + 1) / 16f;
            Vector2 a = _from.Lerp(_to, t0), b = _from.Lerp(_to, t1);
            DrawLine(a, b, Ink(power * 0.18f), _width * 0.15f * power, true);
            DrawLine(a, b, Ink(power), _width * 0.047f * power, true);
            DrawLine(a, b, Core(power), Math.Max(1, _width * 0.011f * power), true);
        }
        float size = _width * 0.07f;
        DrawCircle(head, size * 1.6f, Ink(0.16f));
        DrawColoredPolygon(new[] { head + _direction * size * 1.65f, head + _normal * size * 0.52f,
            head - _direction * size * 1.3f, head - _normal * size * 0.52f }, Ink(1));
        DrawLine(head - _direction * size, head + _direction * size * 1.65f, Core(1), _width * 0.018f, true);
    }

    private void DrawContact()
    {
        float fade = MathF.Pow(1 - _impact, 2);
        if (fade < 0.01f) return;
        if (!_hit)
        {
            Vector2 end = _to + _direction * _width * _impact * 0.7f;
            DrawLine(_to, end, Ink(fade), _width * 0.025f * fade, true);
            return;
        }
        float radius = _width * (0.10f + MathF.Sqrt(_impact) * 0.55f);
        DrawLine(_from, _to, Ink(fade * 0.3f), _width * 0.028f * fade, true);
        ForceRing(_to, radius, fade, _shield ? 0.5f : 0.35f);
        ForceRing(_to + _direction * _width * _impact * 0.25f, radius * 0.7f, fade * 0.75f, 0.35f);
        DrawCircle(_to, _width * 0.17f * fade, Ink(fade * 0.3f));
        DrawCircle(_to, _width * 0.075f * fade, Core(fade));
        for (int i = 0; i < 10; i++)
        {
            Vector2 direction = Vector2.FromAngle(i * MathF.Tau / 10 + _direction.Angle());
            Vector2 inner = _to + direction * radius * 0.42f;
            Vector2 outer = _to + direction * radius * (i % 2 == 0 ? 1.35f : 0.85f);
            DrawLine(inner, outer, Ink(fade), Math.Max(1, _width * 0.018f * fade), true);
        }
    }
}
