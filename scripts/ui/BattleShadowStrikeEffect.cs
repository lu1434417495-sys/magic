using Godot;

public enum BattleShadowStrikeEffectKind
{
    Departure,
    Arrival,
    Strike,
    Impact,
}

/// <summary>
/// A deterministic, seekable drawing surface. The action player owns time, world anchors,
/// draw depth and lifetime; this node never reads battle state or schedules callbacks.
/// Departure/arrival use the actor's foot anchor; strike/impact use the contact anchor.
/// </summary>
public partial class BattleShadowStrikeEffect : Node2D
{
    private static readonly Color Smoke = new(0.075f, 0.060f, 0.100f);
    private static readonly Color SmokeEdge = new(0.27f, 0.19f, 0.34f);
    private static readonly Color Blade = new(0.80f, 0.82f, 0.88f);
    private static readonly Color RearEdge = new(0.65f, 0.48f, 0.79f);
    private static readonly Color Shield = new(0.54f, 0.80f, 0.89f);

    private BattleShadowStrikeEffectKind _kind;
    private float _size = 64.0f;
    private Vector2 _direction = Vector2.Right;
    private Vector2 _normal = Vector2.Down;
    private bool _rearBonus;
    private bool _critical;
    private bool _hit;
    private int _damage;
    private int _absorbed;
    private float _progress;

    public void Configure(
        BattleShadowStrikeEffectKind kind,
        float tileWidth,
        Vector2 attackDirection,
        bool rearBonus,
        bool critical,
        bool hit,
        int damage,
        int absorbed
    )
    {
        _kind = kind;
        _size = Mathf.Max(1.0f, tileWidth);
        _direction = attackDirection.LengthSquared() > 0.0001f
            ? attackDirection.Normalized()
            : Vector2.Right;
        _normal = new Vector2(-_direction.Y, _direction.X);
        _rearBonus = rearBonus;
        _critical = critical;
        _hit = hit;
        _damage = Mathf.Max(0, damage);
        _absorbed = Mathf.Max(0, absorbed);
        _progress = 0.0f;
        QueueRedraw();
    }

    public void Seek(float normalizedProgress)
    {
        _progress = Mathf.Clamp(normalizedProgress, 0.0f, 1.0f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_progress <= 0.0f || _progress >= 1.0f)
            return;

        switch (_kind)
        {
            case BattleShadowStrikeEffectKind.Departure:
                DrawSmoke(false);
                break;
            case BattleShadowStrikeEffectKind.Arrival:
                DrawSmoke(true);
                break;
            case BattleShadowStrikeEffectKind.Strike:
                DrawStrike();
                break;
            case BattleShadowStrikeEffectKind.Impact:
                DrawImpact();
                break;
        }
    }

    private void DrawSmoke(bool arrival)
    {
        float p = _progress;
        float opacity = Envelope(Mathf.Min(1.0f, p / 0.80f), 0.10f);
        float spread = arrival ? Mathf.Lerp(0.30f, 1.0f, EaseOut(p)) : Mathf.Lerp(1.0f, 0.44f, p);

        // Irregular overlapping foot smoke, not a targeting ring or a second unit marker.
        for (int puff = 0; puff < 4; puff++)
        {
            float variation = puff * 1.91f;
            var center = new Vector2(
                Mathf.Sin(variation) * _size * 0.15f * spread,
                -_size * (0.015f + puff * 0.012f + p * 0.025f)
            );
            DrawEllipse(
                center,
                _size * (0.12f + puff * 0.013f) * spread,
                _size * (0.027f + puff * 0.002f),
                Alpha(Smoke, opacity * 0.16f)
            );
        }

        // Independent short open wisps drift apart. Paired curls with common tips read as
        // an ornamental flame glyph, so each path has its own height, onset and lifetime.
        for (int wisp = 0; wisp < 4; wisp++)
        {
            var path = wisp switch
            {
                0 => (X: -0.115f, Height: 0.215f, Drift: -0.077f, Delay: 0.00f, Life: 0.65f),
                1 => (X: 0.035f, Height: 0.325f, Drift: 0.048f, Delay: 0.06f, Life: 0.72f),
                2 => (X: 0.135f, Height: 0.170f, Drift: 0.110f, Delay: 0.01f, Life: 0.56f),
                _ => (X: -0.040f, Height: 0.250f, Drift: -0.031f, Delay: 0.12f, Life: 0.61f),
            };
            float age = (p - path.Delay) / path.Life;
            if (age <= 0.0f || age >= 1.0f)
                continue;
            float drift = EaseOut(age);
            float startX = path.X * spread + path.Drift * drift * 0.75f;
            float lift = -0.013f - drift * (0.035f + wisp * 0.009f);
            var start = new Vector2(startX, lift);
            var control1 = new Vector2(startX + path.Drift * 0.58f, lift - path.Height * 0.30f);
            var control2 = new Vector2(startX - path.Drift * 0.31f, lift - path.Height * 0.70f);
            var end = new Vector2(startX + path.Drift, lift - path.Height);
            DrawSmokeRibbon(start, control1, control2, end,
                Envelope(age, 0.12f), wisp, age);
        }

        for (int mote = 0; mote < 7; mote++)
        {
            float lane = mote * 2.399963f;
            float drift = EaseOut(p);
            var position = new Vector2(
                Mathf.Cos(lane) * (0.09f + drift * 0.12f),
                -0.06f - mote * 0.031f - drift * (0.09f + mote * 0.006f)
            ) * _size;
            float radius = _size * (0.007f + (mote % 3) * 0.002f) * (1.0f - p * 0.5f);
            DrawCircle(position, radius, Alpha(SmokeEdge, opacity * 0.36f));
        }
    }

    private void DrawSmokeRibbon(
        Vector2 a,
        Vector2 b,
        Vector2 c,
        Vector2 d,
        float opacity,
        int index,
        float age
    )
    {
        const int segments = 13;
        var polygon = new Vector2[segments * 2];
        var line = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            float pathT = Mathf.Lerp(age * 0.40f, 0.70f + age * 0.30f, t);
            Vector2 position = Cubic(a, b, c, d, pathT) * _size;
            Vector2 tangent = CubicDerivative(a, b, c, d, pathT).Normalized();
            Vector2 normal = new(-tangent.Y, tangent.X);
            float width = Mathf.Sin(t * Mathf.Pi) * _size * (0.012f + index * 0.001f)
                * (1.0f + Mathf.Sin(t * Mathf.Tau * 1.7f + index * 1.3f) * 0.24f);
            polygon[i] = position + normal * width;
            if (i > 0 && i < segments)
                polygon[polygon.Length - i] = position - normal * width;
            line[i] = position;
        }
        DrawColoredPolygon(polygon, Alpha(Smoke, opacity * 0.50f));
        DrawPolyline(line, Alpha(SmokeEdge, opacity * 0.065f), Mathf.Max(0.5f, _size * 0.003f), true);
    }

    private void DrawStrike()
    {
        float p = _progress;
        float opacity = Envelope(p, 0.12f);
        float head = Mathf.Lerp(-1.0f, 1.0f, EaseOut(Mathf.Min(1.0f, p * 1.6f)));
        float tail = Mathf.Max(-1.0f, head - 1.15f * (1.0f - p * 0.45f));
        bool emphasized = _rearBonus && _hit && (_damage > 0 || _absorbed > 0);
        DrawSlashRibbon(tail, head, 0.038f, Alpha(Smoke, opacity * 0.74f));
        DrawSlashRibbon(tail + 0.025f, head, 0.021f, Alpha(emphasized ? RearEdge : Blade, opacity * 0.62f));
        DrawSlashRibbon(tail + 0.08f, head, emphasized ? 0.012f : 0.006f,
            Alpha(Blade, opacity * (emphasized ? 0.98f : 0.72f)));
    }

    private void DrawSlashRibbon(float from, float to, float width, Color color)
    {
        if (from >= to)
            return;
        const int segments = 18;
        var polygon = new Vector2[segments * 2];
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            float u = Mathf.Lerp(from, to, t);
            float arc = (1.0f - u * u) * 0.19f;
            Vector2 point = (_direction * (arc - 0.05f) + _normal * (u * 0.34f)) * _size;
            float thickness = Mathf.Sin(t * Mathf.Pi) * width * _size;
            polygon[i] = point + _direction * thickness;
            if (i > 0 && i < segments)
                polygon[polygon.Length - i] = point - _direction * thickness;
        }
        DrawColoredPolygon(polygon, color);
    }

    private void DrawImpact()
    {
        // A miss has only the strike's air trail. Zero damage must not suggest a painful hit.
        if (!_hit || (_damage == 0 && _absorbed == 0))
            return;

        float p = _progress;
        float opacity = Envelope(p, 0.035f);
        if (_absorbed > 0)
            DrawShieldContact(opacity, p);
        if (_damage <= 0)
            return;

        Color accent = _rearBonus ? RearEdge : Blade;
        int sparkCount = _critical ? 8 : 5;
        float travel = EaseOut(p);
        float scale = _critical ? 1.16f : 1.0f;
        for (int spark = 0; spark < sparkCount; spark++)
        {
            float angle = (spark - (sparkCount - 1) * 0.5f) * 0.43f;
            Vector2 ray = _direction.Rotated(angle);
            if (spark % 3 == 0)
                ray = -ray;
            float distance = (0.04f + travel * (0.15f + spark % 3 * 0.025f)) * _size * scale;
            float length = (1.0f - p) * _size * (0.040f + spark % 2 * 0.017f);
            DrawLine(ray * distance, ray * (distance + length), Alpha(accent, opacity * 0.9f),
                Mathf.Max(0.65f, _size * 0.009f * (1.0f - p * 0.5f)), true);
        }

        float flash = Mathf.Max(0.0f, 1.0f - p * 4.5f);
        if (flash > 0.0f)
        {
            DrawCircle(Vector2.Zero, _size * 0.048f * flash * scale,
                Alpha(accent, flash * 0.24f));
            DrawLine(-_normal * _size * 0.090f * flash, _normal * _size * 0.090f * flash,
                Alpha(Blade, flash * 0.92f), Mathf.Max(0.7f, _size * 0.013f), true);
            DrawLine(-_direction * _size * 0.050f * flash, _direction * _size * 0.050f * flash,
                Alpha(Blade, flash * 0.80f), Mathf.Max(0.6f, _size * 0.008f), true);
        }
    }

    private void DrawShieldContact(float opacity, float progress)
    {
        const int segments = 15;
        var arc = new Vector2[segments + 1];
        float expand = 1.0f + EaseOut(progress) * 0.20f;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments * 2.0f - 1.0f;
            arc[i] = (_normal * (u * 0.22f) - _direction * ((1.0f - u * u) * 0.07f))
                * _size * expand;
        }
        DrawPolyline(arc, Alpha(Shield, opacity * 0.18f), _size * 0.050f, true);
        DrawPolyline(arc, Alpha(Shield, opacity * 0.84f), Mathf.Max(0.8f, _size * 0.012f), true);
    }

    private void DrawEllipse(Vector2 center, float width, float height, Color color)
    {
        const int points = 20;
        var polygon = new Vector2[points];
        for (int i = 0; i < points; i++)
        {
            float angle = Mathf.Tau * i / points;
            polygon[i] = center + new Vector2(Mathf.Cos(angle) * width, Mathf.Sin(angle) * height);
        }
        DrawColoredPolygon(polygon, color);
    }

    private static Color Alpha(Color color, float alpha) => new(color.R, color.G, color.B, alpha);
    private static float EaseOut(float t) => 1.0f - (1.0f - t) * (1.0f - t);
    private static float Envelope(float t, float attack) =>
        Mathf.SmoothStep(0.0f, attack, t) * Mathf.Pow(1.0f - t, 1.25f);
    private static Vector2 Cubic(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        float u = 1.0f - t;
        return a * (u * u * u) + b * (3.0f * u * u * t) + c * (3.0f * u * t * t) + d * (t * t * t);
    }
    private static Vector2 CubicDerivative(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        float u = 1.0f - t;
        return (b - a) * (3.0f * u * u) + (c - b) * (6.0f * u * t) + (d - c) * (3.0f * t * t);
    }
}
