using System;
using Godot;

internal enum BattleGlacierEdgeEffectKind { Caster, Cell, Barrier }

// Draw-only rising ice edge. The spikes follow committed allowed cells and
// shatter at the single contact without adding extra hits or persistent ice.
internal partial class BattleGlacierEdgeEffect : Node2D
{
    private BattleGlacierEdgeEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction, _tangent;
    private Color _tint;
    private ShaderMaterial _iceMaterial;

    internal void Configure(BattleGlacierEdgeEffectKind kind, float width, Color tint,
        int seed, Vector2 direction, float delay = 0, ShaderMaterial iceMaterial = null)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _delay = Math.Clamp(delay, 0, .72f);
        _direction = direction.LengthSquared() > .0001f ? direction.Normalized() : Vector2.Right;
        _tangent = new Vector2(-_direction.Y, _direction.X);
        _iceMaterial = iceMaterial;
        if (kind != BattleGlacierEdgeEffectKind.Cell || iceMaterial == null) return;

        float side = width * .48f;
        float top = -width * .72f;
        float bottom = width * .12f;
        var refraction = new Polygon2D
        {
            Name = "GlacierRefraction",
            Polygon = new[]
            {
                -_tangent * side + Vector2.Up * -top,
                _tangent * side + Vector2.Up * -top,
                _tangent * side + Vector2.Up * -bottom,
                -_tangent * side + Vector2.Up * -bottom,
            },
            Color = Colors.White,
            Material = iceMaterial,
            ZIndex = 1,
        };
        AddChild(refraction);
        iceMaterial.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        iceMaterial.SetShaderParameter("tile_scale", Math.Max(1, width));
        iceMaterial.SetShaderParameter("edge_direction", _direction);
        iceMaterial.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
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
        if (_iceMaterial != null)
        {
            _iceMaterial.SetShaderParameter("elapsed", time);
            _iceMaterial.SetShaderParameter("growth", LocalTravel());
            _iceMaterial.SetShaderParameter("contact", contact ? impact : 0f);
            _iceMaterial.SetShaderParameter("dissipation", fade);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleGlacierEdgeEffectKind.Caster: DrawCaster(); break;
            case BattleGlacierEdgeEffectKind.Cell: DrawCell(); break;
            case BattleGlacierEdgeEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        float radius = _width * (.035f + _gather * .06f);
        for (int i = 0; i < 6; i++)
        {
            float phase = Hash(i + 10) * MathF.Tau + _time * (.55f + i * .035f);
            Vector2 center = new Vector2(MathF.Cos(phase), MathF.Sin(phase) * .46f) * radius;
            float size = _width * (.012f + Hash(i + 20) * .019f);
            DrawColoredPolygon(new[]
            {
                center + Vector2.Up * size * 1.8f,
                center + Vector2.Right * size,
                center + Vector2.Down * size * .85f,
                center + Vector2.Left * size,
            }, new Color(.36f, 1.12f, 1.34f, alpha * .64f));
            DrawLine(center + Vector2.Up * size * 1.8f, center + Vector2.Right * size,
                new Color(1.12f, 1.25f, 1.40f, alpha * .88f),
                Math.Max(1, _width * .003f), true);
        }
        DrawArc(Vector2.Zero, radius * 1.18f, 0, MathF.Tau, 28,
            new Color(.32f, .88f, 1.32f, alpha * .62f), Math.Max(1, _width * .004f), true);
    }

    private void DrawCell()
    {
        float growth = LocalTravel();
        if (growth <= .001f) return;
        float alpha = growth * (1 - _fade);
        DrawFrostBase(alpha, growth);
        DrawSpikes(alpha, growth);
        DrawColdMist(alpha, growth);
        if (_contact) DrawShards(alpha);
    }

    private void DrawFrostBase(float alpha, float growth)
    {
        DrawSetTransform(Vector2.Zero, 0, new Vector2(1, .34f));
        for (int ring = 0; ring < 3; ring++)
            DrawArc(Vector2.Zero, _width * (.13f + ring * .075f) * growth,
                0, MathF.Tau, 28,
                new Color(.22f + ring * .09f, .72f + ring * .11f, 1.20f,
                    alpha * (.30f - ring * .055f)),
                Math.Max(1, _width * (.005f - ring * .0008f)), true);
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawSpikes(float alpha, float growth)
    {
        int count = 4;
        for (int i = 0; i < count; i++)
        {
            float stagger = i * .075f + Hash(i + 50) * .035f;
            float rise = Sharp(Math.Clamp((growth - stagger) / Math.Max(.08f, 1 - stagger), 0, 1));
            if (rise <= .001f) continue;
            float lane = (i - 1.5f) * _width * .17f
                + (Hash(i + 60) - .5f) * _width * .07f;
            Vector2 root = _tangent * lane
                + _direction * (Hash(i + 70) - .5f) * _width * .17f;
            float height = _width * (.32f + Hash(i + 80) * .38f) * rise;
            float half = _width * (.045f + Hash(i + 90) * .045f) * rise;
            Vector2 lean = _direction * _width * (Hash(i + 100) - .5f) * .10f * rise;
            Vector2 tip = root + Vector2.Up * height + lean;
            Vector2 left = root - _tangent * half;
            Vector2 right = root + _tangent * half;
            DrawTriangleIfVisible(left, tip, root,
                new Color(.055f, .42f, .70f, alpha * .88f),
                new Color(.60f, 1.28f, 1.45f, alpha),
                new Color(.08f, .36f, .62f, alpha * .86f));
            DrawTriangleIfVisible(root, tip, right,
                new Color(.07f, .30f, .54f, alpha * .82f),
                new Color(1.12f, 1.42f, 1.55f, alpha),
                new Color(.16f, .62f, .94f, alpha * .84f));
            Vector2 ridge = root.Lerp(tip, .38f);
            DrawTriangleIfVisible(left.Lerp(root, .24f), tip, ridge,
                new Color(.18f, .78f, 1.12f, alpha * .62f),
                new Color(.82f, 1.36f, 1.54f, alpha * .82f),
                new Color(.22f, .86f, 1.18f, alpha * .68f));
            DrawTriangleIfVisible(ridge, tip, right.Lerp(root, .24f),
                new Color(.32f, .98f, 1.30f, alpha * .62f),
                new Color(1.20f, 1.45f, 1.58f, alpha * .86f),
                new Color(.20f, .72f, 1.02f, alpha * .62f));
            DrawLine(left, tip, new Color(.70f, 1.28f, 1.48f, alpha * .88f),
                Math.Max(1, _width * .004f), true);
            DrawLine(tip, right, new Color(1.18f, 1.42f, 1.56f, alpha * .92f),
                Math.Max(1, _width * .003f), true);
            DrawLine(ridge, tip, new Color(.82f, 1.32f, 1.52f, alpha * .70f),
                Math.Max(.7f, _width * .0024f), true);
        }
    }

    private void DrawTriangleIfVisible(Vector2 a, Vector2 b, Vector2 c,
        Color aColor, Color bColor, Color cColor)
    {
        if (MathF.Abs((b - a).Cross(c - a)) < .05f) return;
        DrawPolygon(new[] { a, b, c }, new[] { aColor, bColor, cColor });
    }

    private void DrawColdMist(float alpha, float growth)
    {
        float mist = _contact
            ? MathF.Sin(Math.Min(1, _impact * 1.25f) * MathF.PI)
            : growth * (1 - growth) * 1.4f;
        for (int i = 0; i < 8 && mist > .001f; i++)
        {
            float lane = (Hash(i + 150) - .5f) * _width * .78f;
            Vector2 center = _tangent * lane + _direction * _width * mist
                * (Hash(i + 160) - .5f) * .17f
                - Vector2.Up * _width * (.02f + Hash(i + 170) * .08f);
            float radius = _width * (.02f + Hash(i + 180) * .045f) * mist;
            DrawSetTransform(center, 0, new Vector2(1.6f, .42f));
            DrawCircle(Vector2.Zero, radius,
                new Color(.52f, .92f, 1.15f, alpha * mist * (.10f + Hash(i + 190) * .10f)));
            DrawSetTransform(Vector2.Zero);
        }
    }

    private void DrawShards(float alpha)
    {
        float scatter = Smooth(_impact);
        float burst = MathF.Sin(Math.Min(1, scatter * 1.30f) * MathF.PI);
        for (int i = 0; i < 11; i++)
        {
            Vector2 axis = (_tangent * (Hash(i + 220) - .5f) * 1.4f
                + _direction * (Hash(i + 230) - .5f)).Normalized();
            Vector2 center = axis * _width * scatter * (.08f + Hash(i + 240) * .28f)
                - Vector2.Up * _width * MathF.Sin(scatter * MathF.PI)
                    * (.04f + Hash(i + 250) * .14f);
            float size = _width * (.008f + Hash(i + 260) * .019f) * burst;
            if (size <= .05f) continue;
            Vector2 side = new(-axis.Y, axis.X);
            DrawColoredPolygon(new[]
            {
                center + axis * size * 2.3f,
                center + side * size * .75f,
                center - axis * size,
                center - side * size * .55f,
            }, new Color(i % 3 == 0 ? .82f : .24f, 1.10f, 1.35f,
                alpha * burst * .78f));
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float scatter = Smooth(_impact);
        float alpha = (1 - _fade) * MathF.Sin(Math.Min(1, scatter * 1.25f) * MathF.PI);
        for (int i = 0; i < 9; i++)
        {
            Vector2 root = _tangent * (Hash(i + 300) - .5f) * _width * .44f;
            Vector2 axis = (-_direction + _tangent * (Hash(i + 310) - .5f) * 1.2f).Normalized();
            Vector2 tip = root + axis * _width * scatter * (.07f + Hash(i + 320) * .20f)
                - Vector2.Up * _width * MathF.Sin(scatter * MathF.PI) * .09f;
            DrawLine(root, tip, new Color(.50f, 1.08f, 1.42f, alpha * .82f),
                Math.Max(1, _width * .005f), true);
        }
    }

    private float LocalTravel()
    {
        if (!_released) return 0;
        return Smooth(Math.Clamp((_travel - _delay) / Math.Max(.08f, 1 - _delay), 0, 1));
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private static float Sharp(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return 1 - MathF.Pow(1 - value, 4);
    }

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 73 + n * 8231);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
