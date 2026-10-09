using System;
using Godot;

internal enum BattleGlitterDustEffectKind { Caster, Cell, Mark, Barrier }

// Draw-only glitter dust decoration. The shader supplies a self-shadowed dust
// volume; this layer supplies ribbon flow, mineral facets and ground glints.
internal partial class BattleGlitterDustEffect : Node2D
{
    private BattleGlitterDustEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _flow;
    private BattleGlitterDustVolumeCarrier _volume;

    internal void Configure(BattleGlitterDustEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 castDirection, Vector2 mapOrigin,
        ShaderMaterial volumeMaterial = null)
    {
        _kind = kind;
        _width = width;
        _seed = seed;
        _flow = castDirection.LengthSquared() > .0001f ? castDirection.Normalized() : Vector2.Right;
        if (kind == BattleGlitterDustEffectKind.Cell && volumeMaterial != null)
        {
            _volume = new BattleGlitterDustVolumeCarrier { Name = "DustVolume", Material = volumeMaterial };
            _volume.Configure(width, tileWidth, tint, seed, castDirection, mapOrigin, volumeMaterial);
            AddChild(_volume);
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
        _volume?.Seek(time, gather, released, travel, contact, impact, fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleGlitterDustEffectKind.Caster: DrawCaster(); break;
            case BattleGlitterDustEffectKind.Cell: DrawCell(); break;
            case BattleGlitterDustEffectKind.Mark: DrawMarkedTarget(); break;
            case BattleGlitterDustEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int strand = 0; strand < 4; strand++)
        {
            float side = (strand - 1.5f) * _width * .023f;
            var points = new Vector2[9];
            for (int i = 0; i < points.Length; i++)
            {
                float p = i / (points.Length - 1f);
                float coil = MathF.Sin(p * MathF.Tau * 1.35f + _time * 3.2f + strand * 1.7f);
                points[i] = tangent * (side + coil * _width * .018f * p)
                    + _flow * _width * (.12f * p - .055f) - new Vector2(0, _width * .06f * p);
            }
            Color ribbon = (strand % 3) switch
            {
                0 => new Color(1.16f, .72f, .18f, alpha * .34f),
                1 => new Color(.91f, .34f, 1.18f, alpha * .42f),
                _ => new Color(.18f, 1.02f, .91f, alpha * .36f),
            };
            DrawPolyline(points, ribbon, Math.Max(1, _width * .006f), true);
        }
        DrawMotes(alpha, tangent, .21f);
    }

    private void DrawCell()
    {
        float arrival = _released ? Smooth(_travel) : _gather * .13f;
        float alpha = arrival * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_flow.Y, _flow.X);
        DrawGroundReflection(alpha);
        DrawReflux(alpha, tangent);
        DrawMotes(alpha, tangent, .74f);
        if (_contact) DrawContactBreath(alpha, tangent);
    }

    private void DrawGroundReflection(float alpha)
    {
        var ring = new Vector2[18];
        for (int i = 0; i < ring.Length; i++)
        {
            float angle = i * MathF.Tau / ring.Length;
            float ragged = .82f + Hash(i + 31) * .22f
                + MathF.Sin(angle * 3 + _time * .9f + _seed) * .035f;
            ring[i] = new Vector2(MathF.Cos(angle) * _width * .48f * ragged,
                MathF.Sin(angle) * _width * .105f * ragged);
        }
        float pulse = .78f + MathF.Sin(_time * 2.7f + _seed) * .12f;
        DrawColoredPolygon(ring, new Color(.31f, .08f, .42f, alpha * .09f * pulse));
        for (int i = 0; i < ring.Length; i += 2)
            DrawLine(ring[i] * .48f, ring[(i + 3) % ring.Length],
                i % 4 == 0
                    ? new Color(1.14f, .73f, .20f, alpha * .08f)
                    : new Color(.22f, .92f, .86f, alpha * .055f),
                Math.Max(1, _width * .003f), true);
    }

    private void DrawReflux(float alpha, Vector2 tangent)
    {
        float inward = 1 - Smooth(_travel);
        float pulse = _contact ? MathF.Sin(Math.Clamp(_impact * 2.3f, 0, 1) * MathF.PI) : 0;
        for (int stream = 0; stream < 7; stream++)
        {
            float side = stream % 2 == 0 ? 1 : -1;
            float lane = side * _width * (.10f + Hash(stream + 61) * .26f);
            float phase = Hash(stream + 73) * MathF.Tau;
            var points = new Vector2[10];
            for (int i = 0; i < points.Length; i++)
            {
                float p = i / (points.Length - 1f);
                float curl = MathF.Sin(p * MathF.PI * 1.7f + phase + _time * 1.35f);
                float radial = lane * (1 - p * (.56f + inward * .28f));
                radial += side * pulse * _width * .09f * p;
                points[i] = tangent * (radial + curl * _width * .023f)
                    + _flow * _width * ((p - .45f) * .14f + pulse * .035f)
                    - new Vector2(0, MathF.Sin(p * MathF.PI) * _width * .035f);
            }
            Color color = (stream % 3) switch
            {
                0 => new Color(1.08f, .66f, .18f, alpha * .18f),
                1 => new Color(.82f, .28f, 1.08f, alpha * .16f),
                _ => new Color(.16f, .88f, .83f, alpha * .14f),
            };
            DrawPolyline(points, color, Math.Max(1, _width * (.006f + Hash(stream + 89) * .005f)), true);
        }
    }

    private void DrawMotes(float alpha, Vector2 tangent, float span)
    {
        for (int i = 0; i < 13; i++)
        {
            float phase = Fract(_time * (.17f + Hash(i + 111) * .23f) + Hash(i + 127));
            float flicker = .30f + .70f * MathF.Pow(MathF.Sin((phase + Hash(i + 139)) * MathF.PI), 2);
            Vector2 center = tangent * (Hash(i + 151) - .5f) * _width * span
                + _flow * (Hash(i + 163) - .5f) * _width * span * .42f
                - new Vector2(0, _width * (.025f + phase * (.08f + Hash(i + 177) * .17f)));
            float size = _width * (.0045f + Hash(i + 191) * .0065f);
            Color glow = (i % 3) switch
            {
                0 => new Color(1.28f, .78f, .22f, alpha * flicker * .78f),
                1 => new Color(1.08f, .43f, 1.22f, alpha * flicker * .74f),
                _ => new Color(.25f, 1.15f, 1.02f, alpha * flicker * .70f),
            };
            DrawLine(center - _flow * size * 2.3f, center, glow with { A = glow.A * .28f },
                Math.Max(1, size * .42f), true);
            DrawColoredPolygon(new[]
            {
                center - new Vector2(size * .22f, size * 1.8f),
                center + new Vector2(size * 1.05f, -size * .18f),
                center + new Vector2(size * .18f, size * 1.5f),
                center - new Vector2(size * .92f, size * .16f),
            }, glow);
            DrawLine(center - new Vector2(size * .20f, size * 1.25f),
                center + new Vector2(size * .62f, -size * .10f),
                new Color(1.35f, 1.25f, 1.15f, glow.A * .72f), Math.Max(1, size * .20f), true);
        }
    }

    private void DrawContactBreath(float alpha, Vector2 tangent)
    {
        float beat = MathF.Sin(Math.Clamp(_impact * 2.5f, 0, 1) * MathF.PI);
        if (beat <= .001f) return;
        for (int i = 0; i < 10; i++)
        {
            float angle = Hash(i + 223) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .34f);
            Vector2 start = axis * _width * .08f;
            Vector2 bend = axis * _width * (.17f + Hash(i + 239) * .15f) * beat
                + tangent * (Hash(i + 251) - .5f) * _width * .035f;
            DrawLine(start, bend, i % 3 == 0
                ? new Color(1.17f, .69f, .20f, alpha * beat * .29f)
                : i % 3 == 1
                    ? new Color(.92f, .34f, 1.16f, alpha * beat * .27f)
                    : new Color(.20f, 1.03f, .95f, alpha * beat * .25f),
                Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawMarkedTarget()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (.72f + MathF.Sin(_time * 13 + _seed) * .18f);
        Vector2 tangent = new(-_flow.Y, _flow.X);
        DrawMotes(alpha, tangent, .42f);
        for (int i = 0; i < 5; i++)
        {
            float phase = _time * (2.1f + Hash(i + 503)) + Hash(i + 521) * MathF.Tau;
            Vector2 center = new(MathF.Cos(phase) * _width * (.045f + Hash(i + 541) * .075f),
                MathF.Sin(phase * .83f) * _width * .11f - _width * .04f);
            float beat = .45f + MathF.Pow(MathF.Sin(phase * 1.7f), 2) * .55f;
            DrawCircle(center, _width * (.003f + Hash(i + 557) * .004f),
                i % 2 == 0 ? new Color(1.18f, .72f, .22f, alpha * beat)
                    : new Color(.90f, .28f, 1.10f, alpha * beat));
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (1 - Math.Clamp(_impact * .45f, 0, .45f));
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int i = 0; i < 9; i++)
        {
            float lane = (Hash(i + 281) - .5f) * _width * .34f;
            float recoil = Smooth(_impact) * _width * (.12f + Hash(i + 293) * .18f);
            Vector2 root = tangent * lane;
            Vector2 tip = root - _flow * recoil - new Vector2(0,
                MathF.Sin(Math.Clamp(_impact * 1.8f, 0, 1) * MathF.PI) * _width * (.04f + Hash(i + 307) * .10f));
            Color reflected = (i % 3) switch
            {
                0 => new Color(1.15f, .67f, .19f, alpha * (.38f + Hash(i + 319) * .28f)),
                1 => new Color(.86f, .31f, 1.12f, alpha * (.38f + Hash(i + 319) * .28f)),
                _ => new Color(.17f, .96f, .88f, alpha * (.38f + Hash(i + 319) * .28f)),
            };
            DrawLine(root, tip, reflected, Math.Max(1, _width * .006f), true);
        }
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private static float Fract(float value) => value - MathF.Floor(value);

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 43 + n * 7919);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
internal partial class BattleGlitterDustVolumeCarrier : Node2D
{
    private float _width, _gather, _travel, _fade;
    private bool _released;
    private ShaderMaterial _material;

    internal void Configure(float width, float tileWidth, Color tint, int seed,
        Vector2 flow, Vector2 mapOrigin, ShaderMaterial material)
    {
        _width = width;
        _material = material;
        float halfWidth = width * .72f;
        float top = -width * .43f;
        float bottom = width * .09f;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tile_scale", tileWidth);
        material.SetShaderParameter("map_origin", mapOrigin);
        material.SetShaderParameter("flow_bias", flow);
        material.SetShaderParameter("carrier_rect", new Vector4(-halfWidth, top,
            halfWidth * 2, bottom - top));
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
        float arrival = _released ? Smooth(_travel) : _gather * .10f;
        float alpha = arrival * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float halfWidth = _width * .72f;
        float top = -_width * .43f;
        float bottom = _width * .09f;
        DrawPolygon(new[]
        {
            new Vector2(-halfWidth, bottom), new Vector2(halfWidth, bottom),
            new Vector2(halfWidth, top), new Vector2(-halfWidth, top),
        }, new[] { new Color(1, 1, 1, alpha) });
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }
}
