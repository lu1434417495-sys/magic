using System;
using Godot;

internal enum BattlePrismSprayEffectKind { Caster, Cell, Mark, Barrier }

// Draw-only optic burst: a silver charge separates into narrow spectral rays
// and facet dust. It does not infer secondary status choices.
internal partial class BattlePrismSprayEffect : Node2D
{
    private static readonly Color[] Spectrum =
    {
        new(1.18f, .18f, .24f), new(1.16f, .55f, .12f), new(1.12f, .98f, .18f),
        new(.27f, 1.08f, .42f), new(.20f, .72f, 1.18f), new(.39f, .31f, 1.18f),
        new(.94f, .25f, 1.12f),
    };

    private BattlePrismSprayEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _flow;
    private BattlePrismSprayCarrier _carrier;

    internal void Configure(BattlePrismSprayEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 flow, Vector2 mapOrigin, ShaderMaterial material = null)
    {
        _kind = kind; _width = width; _seed = seed;
        _flow = flow.LengthSquared() > .0001f ? flow.Normalized() : Vector2.Right;
        if (kind == BattlePrismSprayEffectKind.Cell && material != null)
        {
            _carrier = new BattlePrismSprayCarrier { Name = "PrismVolume", Material = material };
            _carrier.Configure(width, tileWidth, tint, seed, _flow, mapOrigin, material);
            AddChild(_carrier);
        }
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _travel = travel;
        _contact = contact; _impact = impact; _fade = fade;
        _carrier?.Seek(time, gather, released, travel, contact, impact, fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattlePrismSprayEffectKind.Caster: DrawCaster(); break;
            case BattlePrismSprayEffectKind.Cell: DrawCell(); break;
            case BattlePrismSprayEffectKind.Mark: DrawMark(); break;
            case BattlePrismSprayEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        float radius = _width * (.018f + .018f * _gather);
        var diamond = new[] { new Vector2(0, -radius * 1.55f), new Vector2(radius, 0),
            new Vector2(0, radius * 1.55f), new Vector2(-radius, 0) };
        DrawColoredPolygon(diamond, new Color(1.22f, 1.22f, 1.30f, alpha * .72f));
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int i = 0; i < Spectrum.Length; i++)
        {
            float lane = (i - 3) * _width * .009f;
            Vector2 start = _flow * radius * .35f + tangent * lane * .2f;
            Vector2 end = _flow * _width * (.10f + .012f * i) + tangent * lane;
            DrawLine(start, end, Spectrum[i] with { A = alpha * .44f }, Math.Max(1, _width * .0035f), true);
        }
    }

    private void DrawCell()
    {
        float alpha = (_released ? Smooth(_travel) : _gather * .05f) * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int i = 0; i < Spectrum.Length; i++)
        {
            float lane = (i - 3) * _width * .065f + (Hash(i + 5) - .5f) * _width * .025f;
            Vector2 start = -_flow * _width * .38f + tangent * lane;
            Vector2 end = _flow * _width * .40f + tangent * (lane * .72f
                + MathF.Sin(_time * 4.1f + i) * _width * .012f);
            DrawLine(start, end, Spectrum[i] with { A = alpha * .29f },
                Math.Max(1, _width * .0036f), true);
        }
        for (int i = 0; i < 11; i++)
        {
            float phase = Fract(_time * (.34f + Hash(i + 31) * .28f) + Hash(i + 47));
            Vector2 p = tangent * (Hash(i + 59) - .5f) * _width * .68f
                + _flow * (phase - .5f) * _width * .52f - Vector2.Up * _width * (.03f + phase * .10f);
            float size = _width * (.0035f + Hash(i + 71) * .004f);
            Color color = Spectrum[i % Spectrum.Length] with { A = alpha * (1 - phase) * .73f };
            DrawColoredPolygon(new[] { p + Vector2.Up * size * 1.7f, p + Vector2.Right * size,
                p + Vector2.Down * size * 1.4f, p + Vector2.Left * size }, color);
        }
        if (_contact)
        {
            float beat = MathF.Sin(Math.Clamp(_impact * 2.6f, 0, 1) * MathF.PI);
            DrawArc(Vector2.Zero, _width * (.10f + .19f * beat), 0, MathF.Tau, 28,
                new Color(1.25f, 1.25f, 1.31f, alpha * beat * .32f), Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawMark()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (.64f + MathF.Sin(_time * 12 + _seed) * .16f);
        for (int i = 0; i < 6; i++)
        {
            float angle = i * MathF.Tau / 6 + _time * .55f;
            Vector2 p = new(MathF.Cos(angle) * _width * .10f, MathF.Sin(angle) * _width * .038f);
            DrawLine(p, p + Vector2.Up * _width * .035f, Spectrum[i] with { A = alpha * .72f },
                Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (1 - Math.Clamp(_impact * .52f, 0, .52f));
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int i = 0; i < 7; i++)
        {
            float lane = (i - 3) * _width * .045f;
            Vector2 origin = tangent * lane;
            Vector2 reflected = -_flow.Rotated((i - 3) * .11f) * _width * (.15f + Hash(i + 91) * .18f);
            DrawLine(origin, origin + reflected, Spectrum[i] with { A = alpha * .70f },
                Math.Max(1, _width * .0045f), true);
        }
    }

    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
    private static float Fract(float value) => value - MathF.Floor(value);
    private float Hash(int salt)
    {
        uint value = unchecked((uint)(_seed * 59 + salt * 6151));
        value ^= value >> 15; value *= 0x2c1b3c6d; return (value & 0xffff) / 65535f;
    }
}

internal partial class BattlePrismSprayCarrier : Node2D
{
    private float _width, _gather, _travel, _fade;
    private bool _released;
    private ShaderMaterial _material;

    internal void Configure(float width, float tileWidth, Color tint, int seed, Vector2 flow,
        Vector2 mapOrigin, ShaderMaterial material)
    {
        _width = width; _material = material;
        float half = width * .69f, top = -width * .37f, bottom = width * .09f;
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
        _gather = gather; _released = released; _travel = travel; _fade = fade;
        _material.SetShaderParameter("elapsed", time); _material.SetShaderParameter("formation", gather);
        _material.SetShaderParameter("travel", travel);
        _material.SetShaderParameter("contact", contact ? Math.Clamp(impact * 2.3f, 0, 1) : 0);
        _material.SetShaderParameter("dissipation", fade); QueueRedraw();
    }

    public override void _Draw()
    {
        float alpha = (_released ? Smooth(_travel) : _gather * .05f) * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float half = _width * .69f;
        DrawPolygon(new[] { new Vector2(-half, _width * .09f), new Vector2(half, _width * .09f),
            new Vector2(half, -_width * .37f), new Vector2(-half, -_width * .37f) },
            new[] { new Color(1, 1, 1, alpha) });
    }

    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
}
