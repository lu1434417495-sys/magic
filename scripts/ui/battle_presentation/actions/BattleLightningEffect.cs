using System;
using Godot;

public enum BattleLightningEffectKind
{
    Charge, Arc, Impact, Shock, Blocked, Glow, GroundGlow, Discharge, ChargeGlow,
}

/// <summary>Seekable, deterministic drawing only; the player owns anchors, timing and lifetime.</summary>
public partial class BattleLightningEffect : Node2D
{
    private static readonly Color Blue = new(0.18f, 0.47f, 1f);
    private static readonly Color Cyan = new(0.49f, 0.84f, 1f);
    private static readonly Color Core = new(0.94f, 0.99f, 1f);
    private BattleLightningEffectKind _kind;
    private float _size;
    private float _progress;
    private float _reveal = 1;
    private float _sliceStart;
    private float _sliceEnd = 1;
    private int _seed;
    private bool _shield;
    private Vector2[][] _arcs = Array.Empty<Vector2[]>();
    private Transform2D _ground = Transform2D.Identity;
    private readonly Vector2[] _stroke = new Vector2[2];
    private readonly Vector2[] _triangle = new Vector2[3];
    private readonly Color[] _colors = new Color[3];
    private static readonly Vector2[] Uvs = new Vector2[3];

    public void Configure(BattleLightningEffectKind kind, float tileWidth, int seed = 0, bool shield = false,
        Transform2D? basis = null)
    {
        _kind = kind;
        _size = Math.Max(1, tileWidth);
        _seed = seed;
        _shield = shield;
        _ground = basis ?? Transform2D.Identity;
        QueueRedraw();
    }

    public void ConfigureArc(Vector2 from, Vector2 to, float tileWidth, int seed, float sliceStart, float sliceEnd)
    {
        Configure(BattleLightningEffectKind.Arc, tileWidth, seed);
        _sliceStart = sliceStart;
        _sliceEnd = sliceEnd;
        Vector2 direction = to - from;
        float length = direction.Length();
        Vector2 normal = length > 0.001f ? new Vector2(-direction.Y, direction.X) / length : Vector2.Up;
        int segments = Math.Clamp((int)(length / Math.Max(9, _size * 0.10f)), 7, 80);
        // Three deterministic shapes per pulse, with identical endpoints and slice seams.
        // Precompute once; changing the display phase never consumes combat randomness.
        _arcs = new Vector2[3][];
        for (int phase = 0; phase < _arcs.Length; phase++)
        {
            var points = _arcs[phase] = new Vector2[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float envelope = MathF.Sin(t * MathF.PI);
                float coarse = Noise(i / 3 + seed * 31 + phase * 193);
                float kink = (coarse * 0.65f + Noise(i * 13 + seed + phase * 97) * 0.6f)
                    * Math.Min(_size * 0.18f, length * 0.17f) * envelope;
                points[i] = from.Lerp(to, t) + normal * kink;
            }
        }
    }

    public void Seek(float normalizedProgress, float reveal = 1)
    {
        _progress = Math.Clamp(normalizedProgress, 0, 1);
        _reveal = Math.Clamp(reveal, 0, 1);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_progress >= 1) return;
        switch (_kind)
        {
            case BattleLightningEffectKind.Charge: DrawCharge(); break;
            case BattleLightningEffectKind.Arc: DrawArc(); break;
            case BattleLightningEffectKind.Impact: DrawImpact(false); break;
            case BattleLightningEffectKind.Blocked: DrawImpact(true); break;
            case BattleLightningEffectKind.Shock: DrawShock(); break;
            case BattleLightningEffectKind.Discharge: DrawDischarge(); break;
            case BattleLightningEffectKind.Glow:
                SoftGlow(_size * (_progress < 0.25f ? 0.25f : 0.18f), MathF.Pow(1 - _progress, 2) * 0.8f);
                break;
            case BattleLightningEffectKind.ChargeGlow:
                SoftGlow(_size * (0.12f + _progress * 0.15f), _progress * (1 - _progress) * 2);
                break;
            case BattleLightningEffectKind.GroundGlow:
                DrawSetTransformMatrix(_ground);
                SoftGlow(0.48f, MathF.Pow(1 - _progress, 2) * 0.45f);
                DrawSetTransformMatrix(Transform2D.Identity);
                break;
        }
    }

    private void DrawCharge()
    {
        float gather = Math.Min(1, _progress / 0.88f);
        float opacity = Math.Min(1, _progress * 8) * (1 - Math.Max(0, (_progress - 0.88f) / 0.12f));
        Glow(Vector2.Zero, _size * (0.015f + gather * 0.045f), opacity);
        int phase = Math.Min(3, (int)(_progress * 4));
        for (int strand = 0; strand < 6; strand++)
        {
            float angle = strand * 2.399963f + Noise(strand + phase * 23) * 0.6f + _seed * 0.31f;
            Vector2 direction = Vector2.Right.Rotated(angle);
            float radius = _size * (0.30f - gather * 0.19f) * (0.7f + 0.3f * MathF.Abs(Noise(strand * 17)));
            Vector2 normal = new(-direction.Y, direction.X);
            var points = new[]
            {
                direction * radius,
                direction * radius * 0.68f + normal * radius * 0.14f,
                direction * radius * 0.42f - normal * radius * 0.12f,
                direction * radius * 0.13f,
            };
            Stroke(points, opacity * (0.45f + 0.08f * strand), 0.32f);
        }
    }

    private void DrawArc()
    {
        if (_arcs.Length == 0 || _reveal <= _sliceStart) return;
        int phase = Math.Min(2, (int)(_progress * 3.4f));
        Vector2[] arc = _arcs[phase];
        float end = Math.Min(_sliceEnd, _reveal);
        float after = Math.Clamp((_progress - 0.21f) / 0.79f, 0, 1);
        float fade = MathF.Pow(1 - after, 1.6f);
        float pulse = after < 0.18f ? 1 : after < 0.40f ? 0.66f : 0.40f;
        int segmentCount = arc.Length - 1;
        for (int i = 0; i < segmentCount; i++)
        {
            float from = Math.Max(_sliceStart, (float)i / segmentCount);
            float to = Math.Min(end, (float)(i + 1) / segmentCount);
            if (to <= from) continue;
            Vector2 startPoint = arc[i].Lerp(arc[i + 1], from * segmentCount - i);
            Vector2 endPoint = arc[i].Lerp(arc[i + 1], to * segmentCount - i);
            float width = (0.80f + 0.30f * Noise(i * 11 + _seed)) * (0.48f + 0.85f * pulse);
            StrokeLine(startPoint, endPoint, fade, width);
            // Sparse short forks never suggest a second target or gameplay branch.
            if (i > 0 && (i + _seed + phase) % 4 == 2 && after < 0.60f
                && to >= (float)(i + 1) / segmentCount)
            {
                Vector2 branch = (endPoint - startPoint).Normalized()
                    .Rotated(Noise(i * 7 + _seed) >= 0 ? 0.85f : -0.85f) * _size * 0.18f;
                Vector2 bend = endPoint + branch * 0.50f + new Vector2(0, _size * 0.025f);
                StrokeLine(endPoint, bend, fade * 0.60f, 0.32f);
                StrokeLine(bend, endPoint + branch, fade * 0.35f, 0.15f);
            }
        }
    }

    private void DrawImpact(bool blocked)
    {
        float fade = MathF.Pow(1 - _progress, 2.0f);
        float travel = 1 - (1 - _progress) * (1 - _progress);
        Glow(Vector2.Zero, _size * (blocked ? 0.090f : 0.085f) * (1 - _progress * 0.80f), fade);
        for (int spark = 0; spark < (blocked ? 13 : 11); spark++)
        {
            float variation = Noise(spark * 17 + _seed * 41);
            float angle = spark * 2.399963f + _seed * 0.93f + variation * 0.55f;
            Vector2 ray = Vector2.Right.Rotated(angle);
            float length = _size * (0.12f + 0.12f * MathF.Abs(variation));
            Vector2 start = ray * (_size * 0.015f + length * travel * 0.8f);
            Vector2 end = start + ray * length * (1 - _progress);
            Vector2 kink = start.Lerp(end, 0.45f) + new Vector2(-ray.Y, ray.X) * length * variation * 0.30f;
            StrokeLine(start, kink, fade, 0.30f + MathF.Abs(variation) * 0.3f);
            StrokeLine(kink, end, fade * 0.7f, 0.17f);
        }
        if (_shield || blocked)
        {
            float radius = _size * (0.16f + travel * 0.08f);
            base.DrawArc(Vector2.Zero, radius, -2.6f, -0.55f, 16,
                Alpha(Cyan, fade * 0.75f), Math.Max(1, _size * 0.010f), true);
            base.DrawArc(Vector2.Zero, radius, 0.55f, 2.6f, 16,
                Alpha(Cyan, fade * 0.45f), Math.Max(1, _size * 0.007f), true);
        }
    }

    private void DrawShock()
    {
        float fade = MathF.Pow(1 - _progress, 1.1f);
        int phase = (int)(_progress * 9);
        for (int spark = 0; spark < 4; spark++)
        {
            float noise = Noise(spark * 53 + phase * 31 + _seed);
            if (noise < -0.45f) continue;
            float side = spark % 2 == 0 ? -1 : 1;
            Vector2 center = new Vector2(side * (0.12f + noise * 0.045f), -0.20f + spark * 0.17f) * _size;
            StrokeLine(center + new Vector2(side * _size * 0.025f, -_size * 0.07f), center,
                fade * 0.85f, 0.30f);
            Vector2 bend = center + new Vector2(-side * _size * 0.045f, _size * 0.035f);
            StrokeLine(center, bend, fade, 0.25f);
            StrokeLine(bend, center + new Vector2(0, _size * 0.105f), fade * 0.7f, 0.16f);
        }
    }

    private void DrawDischarge()
    {
        float fade = 1 - _progress;
        Glow(Vector2.Zero, _size * 0.08f, fade);
        for (int i = 0; i < 4; i++)
        {
            float angle = i * 1.7f + _seed;
            Vector2 a = Vector2.Right.Rotated(angle) * _size * (0.12f + _progress * 0.10f);
            Vector2 b = Vector2.Right.Rotated(angle + 0.6f) * _size * 0.12f;
            StrokeLine(a, b, fade, 0.35f);
            StrokeLine(b, b * 0.35f, fade, 0.22f);
        }
    }

    private void StrokeLine(Vector2 from, Vector2 to, float opacity, float width)
    {
        _stroke[0] = from; _stroke[1] = to;
        Stroke(_stroke, opacity, width);
    }

    private void Stroke(Vector2[] points, float opacity, float width)
    {
        if (opacity <= 0) return;
        DrawPolyline(points, Alpha(Blue, opacity * 0.10f), Math.Max(1.7f, _size * 0.095f * width), true);
        DrawPolyline(points, Alpha(Blue, opacity * 0.48f), Math.Max(1.2f, _size * 0.040f * width), true);
        DrawPolyline(points, Alpha(Cyan, opacity * 0.95f), Math.Max(0.8f, _size * 0.019f * width), true);
        DrawPolyline(points, Alpha(Core, opacity), Math.Max(0.6f, _size * 0.009f * width), true);
    }

    private void SoftGlow(float radius, float opacity)
    {
        const int segments = 28;
        _triangle[0] = Vector2.Zero;
        _colors[0] = Alpha(Cyan, opacity);
        _colors[1] = _colors[2] = Alpha(Blue, 0);
        for (int i = 0; i < segments; i++)
        {
            _triangle[1] = Vector2.Right.Rotated(Mathf.Tau * i / segments) * radius;
            _triangle[2] = Vector2.Right.Rotated(Mathf.Tau * (i + 1) / segments) * radius;
            DrawPrimitive(_triangle, _colors, Uvs);
        }
    }

    private void Glow(Vector2 center, float radius, float opacity)
    {
        for (int layer = 5; layer >= 1; layer--)
            DrawCircle(center, radius * layer * 0.45f, Alpha(Blue, opacity * (0.016f + (6 - layer) * 0.009f)));
        DrawCircle(center, radius * 0.43f, Alpha(Cyan, opacity * 0.72f));
        DrawCircle(center, radius * 0.21f, Alpha(Core, opacity));
    }

    private static Color Alpha(Color color, float opacity) => new(color.R, color.G, color.B, opacity);
    private static float Noise(int value)
    {
        uint bits = unchecked((uint)value * 747796405u + 2891336453u);
        bits = ((bits >> (int)((bits >> 28) + 4)) ^ bits) * 277803737u;
        bits = (bits >> 22) ^ bits;
        return (bits & 0xffff) / 32767.5f - 1;
    }
}
