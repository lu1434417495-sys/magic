using System;
using Godot;

internal enum BattleSunflareBombEffectKind { Caster, Projectile, Cell, Barrier }

// Draw-only sunflare bomb decoration. The shader supplies lit flame and smoke;
// this layer supplies the staff core, curling tongues, ground light and flare.
internal partial class BattleSunflareBombEffect : Node2D
{
    private BattleSunflareBombEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _flow;
    private BattleSunflareBombVolumeCarrier _volume;

    internal void Configure(BattleSunflareBombEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 castDirection, Vector2 mapOrigin,
        ShaderMaterial volumeMaterial = null)
    {
        _kind = kind;
        _width = width;
        _seed = seed;
        _flow = castDirection.LengthSquared() > .0001f ? castDirection.Normalized() : Vector2.Right;
        if (kind == BattleSunflareBombEffectKind.Cell && volumeMaterial != null)
        {
            _volume = new BattleSunflareBombVolumeCarrier { Name = "FlameVolume", Material = volumeMaterial };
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
            case BattleSunflareBombEffectKind.Caster: DrawCaster(); break;
            case BattleSunflareBombEffectKind.Projectile: DrawProjectile(); break;
            case BattleSunflareBombEffectKind.Cell: DrawCell(); break;
            case BattleSunflareBombEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawProjectile()
    {
        if (!_released || _travel <= 0 || _contact) return;
        float alpha = Smooth(Math.Min(1, _travel * 4)) * (1 - _fade);
        Vector2 tangent = new(-_flow.Y, _flow.X);
        float pulse = .88f + MathF.Sin(_time * 17f) * .09f;
        for (int tongue = 0; tongue < 5; tongue++)
        {
            float side = (tongue - 2) * _width * .012f;
            var points = new Vector2[8];
            for (int i = 0; i < points.Length; i++)
            {
                float p = i / (points.Length - 1f);
                float curl = MathF.Sin(p * MathF.Tau * 1.15f + tongue * 1.27f - _time * 8.4f);
                points[i] = -_flow * _width * p * (.10f + tongue * .008f)
                    + tangent * (side + curl * _width * .014f * p);
            }
            DrawPolyline(points, tongue % 2 == 0
                ? new Color(1.22f, .70f, .13f, alpha * .58f)
                : new Color(.96f, .19f, .025f, alpha * .48f),
                Math.Max(1, _width * (.007f - tongue * .0006f)), true);
        }
        DrawCircle(Vector2.Zero, _width * .035f * pulse,
            new Color(1.18f, .64f, .10f, alpha * .88f));
        DrawCircle(-_flow * _width * .005f, _width * .017f * pulse,
            new Color(1.24f, 1.15f, .88f, alpha));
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
            DrawPolyline(points, new Color(1.10f,
                strand % 2 == 0 ? .86f : .36f, strand % 2 == 0 ? .34f : .08f,
                alpha * (.31f + strand * .055f)), Math.Max(1, _width * .006f), true);
        }
        // A small white-hot body is allowed to read as the source; the moving
        // asymmetric tongues above carry the silhouette instead of ring stacks.
        float breathe = .88f + MathF.Sin(_time * 8.2f) * .10f;
        DrawCircle(_flow * _width * .016f - new Vector2(0, _width * .012f),
            _width * .030f * breathe, new Color(1.18f, .97f, .69f, alpha * .88f));
        DrawCircle(_flow * _width * .016f - new Vector2(0, _width * .012f),
            _width * .013f * breathe, new Color(1.25f, 1.20f, 1.05f, alpha));
        DrawMotes(alpha, tangent, .21f);
    }

    private void DrawCell()
    {
        float arrival = _released ? Smooth(_travel) : _gather * .13f;
        float alpha = arrival * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_flow.Y, _flow.X);
        DrawGroundReflection(alpha);
        DrawFlameTongues(alpha, tangent);
        DrawMotes(alpha, tangent, .74f);
        if (_contact) DrawContactBreath(alpha, tangent);
    }

    private void DrawGroundReflection(float alpha)
    {
        float contactFlash = _contact ? MathF.Exp(-_impact * 11f) : 0;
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
        DrawColoredPolygon(ring, new Color(1.0f, .31f, .035f,
            alpha * (.105f + contactFlash * .075f) * pulse));
        var hotPatch = new Vector2[12];
        for (int i = 0; i < hotPatch.Length; i++)
        {
            float angle = i * MathF.Tau / hotPatch.Length;
            float ragged = .73f + Hash(i + 347) * .30f;
            hotPatch[i] = new Vector2(MathF.Cos(angle) * _width * .25f * ragged,
                MathF.Sin(angle) * _width * .052f * ragged);
        }
        DrawColoredPolygon(hotPatch, new Color(1.18f, .72f, .19f,
            alpha * (.075f + contactFlash * .24f)));
        for (int i = 0; i < ring.Length; i += 2)
            DrawLine(ring[i] * .48f, ring[(i + 3) % ring.Length],
                new Color(1.12f, .67f, .18f, alpha * .045f), Math.Max(1, _width * .003f), true);
    }

    private void DrawFlameTongues(float alpha, Vector2 tangent)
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
            float contactFlash = _contact ? MathF.Exp(-_impact * 10f) : 0;
            Color color = stream % 3 == 0
                ? new Color(1.20f, .78f, .19f, alpha * (.31f + contactFlash * .23f))
                : new Color(1.02f, .24f, .035f, alpha * (.23f + contactFlash * .14f));
            DrawPolyline(points, color, Math.Max(1,
                _width * (.0082f + Hash(stream + 89) * .0058f)), true);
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
            Color glow = i % 4 == 0
                ? new Color(.32f, .17f, .12f, alpha * flicker * .62f)
                : new Color(1.18f, .53f, .10f, alpha * flicker * .78f);
            DrawLine(center - _flow * size * 2.3f, center, glow with { A = glow.A * .28f },
                Math.Max(1, size * .42f), true);
            DrawColoredPolygon(new[]
            {
                center - new Vector2(0, size * 1.7f), center + new Vector2(size, 0),
                center + new Vector2(0, size * 1.7f), center - new Vector2(size, 0),
            }, glow);
        }
    }

    private void DrawContactBreath(float alpha, Vector2 tangent)
    {
        float beat = MathF.Exp(-_impact * 11f);
        if (beat <= .001f) return;
        for (int i = 0; i < 7; i++)
        {
            float side = (Hash(i + 223) - .5f) * _width * .42f;
            float height = _width * (.18f + Hash(i + 239) * .23f);
            var points = new Vector2[7];
            for (int step = 0; step < points.Length; step++)
            {
                float p = step / (points.Length - 1f);
                float curl = MathF.Sin(p * MathF.PI * (1.15f + Hash(i + 251) * .9f)
                    + i * 1.31f) * _width * .026f * p;
                points[step] = tangent * (side * (1 - p * .42f) + curl)
                    - new Vector2(0, height * p)
                    + _flow * _width * (Hash(i + 263) - .5f) * .05f * p;
            }
            Color color = i % 3 == 0
                ? new Color(1.30f, 1.20f, .92f, alpha * beat * .92f)
                : new Color(1.22f, .70f, .12f, alpha * beat * .72f);
            DrawPolyline(points, color, Math.Max(1, _width * (.007f + Hash(i + 277) * .006f)), true);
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
            DrawLine(root, tip, new Color(i % 3 == 0 ? 1.18f : .82f,
                i % 3 == 0 ? .76f : .18f, i % 3 == 0 ? .25f : .055f,
                alpha * (.38f + Hash(i + 319) * .28f)), Math.Max(1, _width * .006f), true);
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
internal partial class BattleSunflareBombVolumeCarrier : Node2D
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
        float top = -width * .58f;
        float bottom = width * .10f;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tile_scale", tileWidth);
        material.SetShaderParameter("map_origin", mapOrigin);
        material.SetShaderParameter("flow_bias", flow);
        material.SetShaderParameter("carrier_rect", new Vector4(-halfWidth, top,
            halfWidth * 2, bottom - top));
        material.SetShaderParameter("tint", new Vector3(
            1.05f * Math.Max(tint.R, .72f), .50f * Math.Max(tint.G, .40f),
            .10f * Math.Max(tint.B, .24f)));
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
        _material.SetShaderParameter("contact_flash", contact ? MathF.Exp(-impact * 11f) : 0);
        _material.SetShaderParameter("dissipation", fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float arrival = _released ? Smooth(_travel) : _gather * .10f;
        float alpha = arrival * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float halfWidth = _width * .72f;
        float top = -_width * .58f;
        float bottom = _width * .10f;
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
