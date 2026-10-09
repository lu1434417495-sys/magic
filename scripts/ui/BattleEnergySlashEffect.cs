using System;
using Godot;

// Deterministic drawing only: the player supplies sockets, phase and actual result.
internal partial class BattleEnergySlashEffect : Node2D
{
    internal enum Phase { Charge, Flight, Impact, Miss }
    private Vector2 _from, _to, _bladeBase, _bladeTip;
    private float _size, _progress;
    private Color _tint;
    private bool _shield, _critical;
    private Phase _phase;

    internal void Configure(Vector2 from, Vector2 to, float size, Color tint, bool shield, bool critical)
    {
        _from = from; _to = to; _size = size; _tint = tint; _shield = shield; _critical = critical;
    }

    internal void SetBlade(Vector2 bladeBase, Vector2 bladeTip)
    { _bladeBase = bladeBase; _bladeTip = bladeTip; }

    internal void Seek(Phase phase, float progress)
    { _phase = phase; _progress = Mathf.Clamp(progress, 0, 1); QueueRedraw(); }

    public override void _Draw()
    {
        Vector2 direction = (_to - _from).Normalized();
        if (direction.LengthSquared() < 0.1f) direction = Vector2.Right;
        Vector2 normal = direction.Orthogonal();
        Color core = _tint.Lerp(Colors.White, 0.85f);
        if (_phase == Phase.Charge)
        {
            float alpha = MathF.Sin(_progress * MathF.PI * 0.5f);
            Vector2 tip = _bladeBase.Lerp(_bladeTip, Mathf.SmoothStep(0, 1, _progress));
            DrawLine(_bladeBase, tip, _tint with { A = alpha * 0.14f }, _size * 0.15f, true);
            DrawLine(_bladeBase, tip, _tint with { A = alpha * 0.55f }, _size * 0.055f, true);
            DrawLine(_bladeBase, tip, core with { A = alpha * 0.95f }, Math.Max(1, _size * 0.014f), true);
            for (int i = 0; i < 5; i++)
            {
                float t = (_progress * 1.5f + i * 0.2f) % 1;
                Vector2 at = _bladeBase.Lerp(_bladeTip, t);
                DrawCircle(at + normal * MathF.Sin(t * MathF.Tau + i) * _size * 0.06f,
                    _size * 0.013f, _tint with { A = alpha * (1 - t) });
            }
            return;
        }
        if (_phase is Phase.Flight or Phase.Miss)
        {
            float alpha = _phase == Phase.Miss ? 1 - _progress : 1;
            Vector2 at = _from.Lerp(_to, _progress);
            float growth = _phase == Phase.Flight ? Mathf.Lerp(0.6f, 1, Math.Min(1, _progress * 4)) : 1;
            Crescent(at, direction, normal, _size * growth, _tint with { A = alpha * 0.13f }, 1.22f);
            Crescent(at, direction, normal, _size * growth, _tint with { A = alpha * 0.8f }, 1);
            Crescent(at + direction * _size * 0.045f, direction, normal, _size * growth,
                core with { A = alpha * 0.95f }, 0.68f);
            for (int i = -1; i <= 1; i++)
            {
                Vector2 start = at + normal * i * _size * 0.12f;
                float length = Math.Min(_from.DistanceTo(at), _size * (0.65f - Math.Abs(i) * 0.15f));
                DrawLine(start - direction * length, start, _tint with { A = alpha * 0.22f }, _size * 0.022f, true);
            }
            return;
        }
        float fade = MathF.Pow(1 - _progress, 1.5f);
        Color impact = _shield ? new Color(0.65f, 0.87f, 1) : _tint;
        Vector2 slash = (normal + direction * 0.35f).Normalized();
        float radius = _size * (_critical ? 0.6f : 0.44f);
        Vector2 offset = slash * radius * (0.65f + _progress * 0.5f);
        DrawLine(_to - offset, _to + offset, impact with { A = fade * 0.17f }, _size * 0.18f, true);
        DrawLine(_to - offset, _to + offset, impact with { A = fade }, _size * 0.047f, true);
        DrawLine(_to - offset * 0.85f, _to + offset * 0.85f, core with { A = fade }, _size * 0.015f, true);
        if (_shield)
            DrawArc(_to, radius * (0.5f + _progress), 0, MathF.Tau, 36, impact with { A = fade * 0.65f }, _size * 0.025f, true);
        int count = _critical ? 13 : 8;
        for (int i = 0; i < count; i++)
        {
            float angle = i * 2.399963f;
            Vector2 ray = new(MathF.Cos(angle), MathF.Sin(angle));
            Vector2 start = _to + ray * radius * (0.13f + _progress * (0.7f + i % 3 * 0.2f));
            DrawLine(start, start + ray * radius * (0.18f - _progress * 0.1f),
                impact with { A = fade }, Math.Max(1, _size * 0.015f), true);
        }
    }

    private void Crescent(Vector2 at, Vector2 direction, Vector2 normal, float size, Color color, float scale)
    {
        const int segments = 20;
        var points = new Vector2[(segments + 1) * 2];
        for (int i = 0; i <= segments; i++)
        {
            float t = -1 + 2f * i / segments;
            float curve = 1 - t * t;
            points[i] = at + normal * t * size * 0.39f * scale + direction * curve * size * 0.26f * scale;
            points[points.Length - 1 - i] = at + normal * t * size * 0.39f * scale
                + direction * (curve * size * 0.26f - curve * size * 0.12f) * scale;
        }
        // The two tips coincide geometrically; remove duplicate endpoints for triangulation.
        var polygon = new Vector2[points.Length - 2];
        Array.Copy(points, polygon, segments + 1);
        Array.Copy(points, segments + 2, polygon, segments + 1, segments - 1);
        DrawColoredPolygon(polygon, color);
    }
}
