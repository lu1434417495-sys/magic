using System;
using Godot;

internal enum BattleConfusionWaveEffectKind { Caster, Cell, Mark, Barrier }

// Draw-only magenta mirage ribbons. The shader is clipped by one committed
// cell carrier; the C# layer adds a broken wave silhouette and true marked cue.
internal partial class BattleConfusionWaveEffect : Node2D
{
    private BattleConfusionWaveEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _flow;
    private BattleConfusionWaveCarrier _carrier;

    internal void Configure(BattleConfusionWaveEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 flow, Vector2 mapOrigin, ShaderMaterial material = null)
    {
        _kind = kind;
        _width = width;
        _seed = seed;
        _flow = flow.LengthSquared() > .0001f ? flow.Normalized() : Vector2.Right;
        if (kind == BattleConfusionWaveEffectKind.Cell && material != null)
        {
            _carrier = new BattleConfusionWaveCarrier { Name = "MirageVolume", Material = material };
            _carrier.Configure(width, tileWidth, tint, seed, _flow, mapOrigin, material);
            AddChild(_carrier);
        }
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _travel = travel;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        _carrier?.Seek(time, gather, released, travel, contact, impact, fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleConfusionWaveEffectKind.Caster: DrawCaster(); break;
            case BattleConfusionWaveEffectKind.Cell: DrawCell(); break;
            case BattleConfusionWaveEffectKind.Mark: DrawMark(); break;
            case BattleConfusionWaveEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int ribbon = 0; ribbon < 5; ribbon++)
        {
            var points = new Vector2[11];
            float offset = (ribbon - 2) * _width * .014f;
            for (int i = 0; i < points.Length; i++)
            {
                float p = i / (points.Length - 1f);
                float split = MathF.Sin(p * MathF.Tau * (1.4f + ribbon * .08f)
                    + _time * (3.2f + ribbon * .27f) + ribbon * 1.3f);
                points[i] = _flow * _width * (p * .15f - .035f)
                    + tangent * (offset + split * _width * .022f * p)
                    - Vector2.Up * _width * .045f * MathF.Sin(p * MathF.PI);
            }
            DrawPolyline(points, ribbon % 2 == 0
                ? new Color(1.16f, .18f, .78f, alpha * .55f)
                : new Color(.57f, .21f, 1.18f, alpha * .45f),
                Math.Max(1, _width * .006f), true);
        }
        DrawCircle(Vector2.Zero, _width * .020f, new Color(1.35f, .67f, 1.18f, alpha * .75f));
    }

    private void DrawCell()
    {
        float alpha = (_released ? Smooth(_travel) : _gather * .08f) * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_flow.Y, _flow.X);
        float pulse = _contact ? MathF.Sin(Math.Clamp(_impact * 2.3f, 0, 1) * MathF.PI) : 0;
        for (int band = 0; band < 5; band++)
        {
            var points = new Vector2[13];
            for (int i = 0; i < points.Length; i++)
            {
                float p = i / (points.Length - 1f);
                float side = (p - .5f) * _width * .78f;
                float offset = MathF.Sin(p * MathF.Tau * 1.7f + _time * (2.0f + band * .18f)
                    + Hash(band + 9) * MathF.Tau) * _width * (.018f + band * .004f);
                points[i] = tangent * (side + offset) + _flow * _width * ((band - 2) * .024f)
                    - Vector2.Up * _width * (.045f + .018f * MathF.Sin(p * MathF.PI));
            }
            Color color = band % 3 == 0 ? new Color(1.17f, .13f, .72f, alpha * .23f)
                : band % 3 == 1 ? new Color(.63f, .23f, 1.18f, alpha * .20f)
                : new Color(1.05f, .47f, .98f, alpha * .18f);
            DrawPolyline(points, color, Math.Max(1, _width * (.004f + pulse * .002f)), true);
        }
        if (pulse > .001f)
            DrawArc(Vector2.Zero, _width * (.17f + pulse * .17f), -.15f, MathF.PI + .15f, 28,
                new Color(1.22f, .41f, 1.13f, alpha * pulse * .36f),
                Math.Max(1, _width * .006f), true);
    }

    private void DrawMark()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (.68f + .18f * MathF.Sin(_time * 11 + _seed));
        for (int orbit = 0; orbit < 3; orbit++)
        {
            float phase = _time * (1.7f + orbit * .29f) + orbit * 2.09f;
            float radius = _width * (.075f + orbit * .024f);
            Vector2 a = new(MathF.Cos(phase) * radius, MathF.Sin(phase) * radius * .42f);
            Vector2 b = new(MathF.Cos(phase + 2.2f) * radius, MathF.Sin(phase + 2.2f) * radius * .42f);
            DrawLine(a, b, orbit == 1 ? new Color(.56f, .20f, 1.18f, alpha * .55f)
                : new Color(1.18f, .18f, .78f, alpha * .62f), Math.Max(1, _width * .006f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (1 - Math.Clamp(_impact * .55f, 0, .55f));
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int i = 0; i < 7; i++)
        {
            float lane = (Hash(i + 41) - .5f) * _width * .40f;
            Vector2 root = tangent * lane;
            Vector2 tip = root - _flow * _width * (.12f + Hash(i + 53) * .20f)
                + tangent * MathF.Sin(_time * 6 + i) * _width * .025f;
            DrawLine(root, tip, i % 2 == 0 ? new Color(1.15f, .17f, .73f, alpha * .62f)
                : new Color(.51f, .19f, 1.12f, alpha * .58f), Math.Max(1, _width * .006f), true);
        }
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private float Hash(int salt)
    {
        uint value = unchecked((uint)(_seed * 53 + salt * 7919));
        value ^= value >> 16;
        value *= 0x7feb352d;
        return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleConfusionWaveCarrier : Node2D
{
    private float _width, _gather, _travel, _fade;
    private bool _released;
    private ShaderMaterial _material;

    internal void Configure(float width, float tileWidth, Color tint, int seed, Vector2 flow,
        Vector2 mapOrigin, ShaderMaterial material)
    {
        _width = width;
        _material = material;
        float half = width * .70f;
        float top = -width * .40f;
        float bottom = width * .10f;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tile_scale", tileWidth);
        material.SetShaderParameter("map_origin", mapOrigin);
        material.SetShaderParameter("flow_direction", flow);
        material.SetShaderParameter("carrier_rect", new Vector4(-half, top, half * 2, bottom - top));
        material.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _gather = gather;
        _released = released;
        _travel = travel;
        _fade = fade;
        _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("formation", gather);
        _material.SetShaderParameter("travel", travel);
        _material.SetShaderParameter("contact", contact ? Math.Clamp(impact * 2.2f, 0, 1) : 0);
        _material.SetShaderParameter("dissipation", fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float alpha = (_released ? Smooth(_travel) : _gather * .08f) * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float half = _width * .70f;
        DrawPolygon(new[] { new Vector2(-half, _width * .10f), new Vector2(half, _width * .10f),
            new Vector2(half, -_width * .40f), new Vector2(-half, -_width * .40f) },
            new[] { new Color(1, 1, 1, alpha) });
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }
}
