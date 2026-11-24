using Godot;

internal enum BattleHeavyBlowEffectKind { Prepare, Strike, Impact, Interrupt }

/// <summary>Local, draw-only motion and contact marks. No particles, physics or combat queries.</summary>
public partial class BattleHeavyBlowEffect : Node2D
{
    private BattleHeavyBlowEffectKind _kind;
    private Vector2 _direction;
    private Vector2 _normal;
    private float _size, _intensity, _progress;
    private bool _damage, _shield, _critical;

    internal void Configure(BattleHeavyBlowEffectKind kind, float tileWidth, Vector2 direction,
        int tier, bool damage = false, bool shield = false, bool critical = false)
    {
        _kind = kind;
        _size = Mathf.Max(1, tileWidth);
        _direction = direction.LengthSquared() > 0.001f ? direction.Normalized() : Vector2.Right;
        _normal = new(-_direction.Y, _direction.X);
        _intensity = BattleHeavyBlowVisualProfile.Intensity(tier);
        _damage = damage; _shield = shield; _critical = critical;
    }

    internal void Seek(float progress)
    {
        _progress = Mathf.Clamp(progress, 0, 1);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float p = _progress;
        if (p <= 0 || p >= 1) return;
        float fade = Mathf.Sin(Mathf.Pi * Mathf.Pow(p, 0.6f));
        if (_kind == BattleHeavyBlowEffectKind.Strike)
        {
            float head = Mathf.Lerp(-1.2f, 1.2f, Mathf.Min(1, p * 1.8f));
            float tail = Mathf.Max(-1.2f, head - 1.35f * (1 - p * 0.45f));
            Ribbon(tail, head, 0.030f * _intensity, Alpha(BattleHeavyBlowVisualProfile.Steel, fade * 0.65f));
            Ribbon(tail + 0.08f, head, 0.013f * _intensity, Alpha(BattleHeavyBlowVisualProfile.Ember, fade * 0.58f));
            Ribbon(tail + 0.22f, head, 0.005f, Alpha(BattleHeavyBlowVisualProfile.Core, fade * 0.88f));
            return;
        }
        if (_kind == BattleHeavyBlowEffectKind.Impact)
        {
            if (_shield)
            {
                for (int i = 0; i < 12; i++)
                {
                    float a = (float)i / 12 * 2 - 1, b = (float)(i + 1) / 12 * 2 - 1;
                    Vector2 A = (_normal * a * 0.22f - _direction * (1 - a * a) * 0.07f) * _size;
                    Vector2 B = (_normal * b * 0.22f - _direction * (1 - b * b) * 0.07f) * _size;
                    DrawLine(A, B, Alpha(BattleHeavyBlowVisualProfile.Shield, fade), _size * 0.011f, true);
                }
            }
            if (!_damage) return;
            float flash = Mathf.Max(0, 1 - p * 4);
            DrawCircle(Vector2.Zero, _size * 0.038f * _intensity * flash,
                Alpha(BattleHeavyBlowVisualProfile.Core, flash * 0.9f));
            for (int i = 0; i < (_critical ? 9 : 6); i++)
            {
                Vector2 ray = _direction.Rotated((i - 2.5f) * 0.73f);
                if (i % 3 == 0) ray = -ray;
                Vector2 at = ray * _size * (0.03f + p * (0.17f + i % 2 * 0.035f));
                DrawLine(at, at + ray * _size * (1 - p) * 0.045f,
                    Alpha(i % 2 == 0 ? BattleHeavyBlowVisualProfile.Core : BattleHeavyBlowVisualProfile.Ember,
                        fade * 0.85f), _size * 0.009f, true);
            }
            return;
        }
        // Irregular little ground fragments, never a circular area-of-effect marker.
        for (int i = 0; i < 7; i++)
        {
            float spread = _kind == BattleHeavyBlowEffectKind.Interrupt ? p : 1 - p * 0.5f;
            Vector2 at = new Vector2(Mathf.Sin(i * 2.4f) * (0.04f + spread * 0.14f),
                Mathf.Cos(i * 2.4f) * 0.035f - Mathf.Sin(p * Mathf.Pi) * 0.027f) * _size;
            DrawLine(at, at + new Vector2(_size * 0.016f, -_size * 0.007f),
                Alpha(BattleHeavyBlowVisualProfile.Dust, fade * 0.50f), _size * 0.009f, true);
        }
    }

    private void Ribbon(float from, float to, float width, Color color)
    {
        if (from >= to) return;
        const int segments = 18;
        // Each tapered tip appears once. Duplicating the zero-width endpoints
        // produces a degenerate polygon for some attack directions/heights.
        var points = new Vector2[segments * 2];
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments, u = Mathf.Lerp(from, to, t);
            Vector2 pos = (_normal * u * 0.32f + _direction * (0.13f - u * u * 0.13f)) * _size;
            Vector2 thick = i == 0 || i == segments ? Vector2.Zero
                : _direction * Mathf.Sin(t * Mathf.Pi) * width * _size;
            points[i] = pos + thick;
            if (i > 0 && i < segments) points[points.Length - i] = pos - thick;
        }
        DrawColoredPolygon(points, color);
    }

    private static Color Alpha(Color color, float alpha) => new(color.R, color.G, color.B, alpha);
}
