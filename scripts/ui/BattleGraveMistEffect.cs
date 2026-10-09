using System;
using Godot;

internal enum BattleGraveMistEffectKind { Caster, Cell, TargetClimb, Barrier }

// Draw-only grave mist decoration. The shader supplies folded volume; this
// layer supplies map-hugging reflux, phosphor motes, contact motion and glow.
internal partial class BattleGraveMistEffect : Node2D
{
    private BattleGraveMistEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _flow, _inward, _fieldOffset;
    private float _centerStrength;
    private BattleGraveMistVolumeCarrier _volume;

    internal void Configure(BattleGraveMistEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 castDirection, Vector2 mapOrigin,
        ShaderMaterial volumeMaterial = null, Vector2? inwardDirection = null,
        Vector2? fieldOffset = null, float centerStrength = 0)
    {
        _kind = kind;
        _width = width;
        _seed = seed;
        _flow = castDirection.LengthSquared() > .0001f ? castDirection.Normalized() : Vector2.Right;
        _inward = inwardDirection is { } inward && inward.LengthSquared() > .0001f
            ? inward.Normalized() : _flow;
        _fieldOffset = fieldOffset ?? Vector2.Zero;
        _centerStrength = Math.Clamp(centerStrength, 0, 1);
        if (kind == BattleGraveMistEffectKind.Cell && volumeMaterial != null)
        {
            _volume = new BattleGraveMistVolumeCarrier { Name = "MistVolume", Material = volumeMaterial };
            _volume.Configure(width, tileWidth, tint, seed, castDirection, mapOrigin,
                _fieldOffset, _inward, volumeMaterial);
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
            case BattleGraveMistEffectKind.Caster: DrawCaster(); break;
            case BattleGraveMistEffectKind.Cell: DrawCell(); break;
            case BattleGraveMistEffectKind.TargetClimb: DrawTargetClimb(); break;
            case BattleGraveMistEffectKind.Barrier: DrawBarrier(); break;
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
            DrawPolyline(points, new Color(strand % 2 == 0 ? .30f : .22f,
                strand % 2 == 0 ? 1.02f : .55f, strand % 2 == 0 ? .78f : 1.02f,
                alpha * (.31f + strand * .055f)), Math.Max(1, _width * .006f), true);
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
        DrawConnectedReflux(alpha);
        DrawMotes(alpha * .42f, tangent, .52f, 4);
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
        DrawColoredPolygon(ring, new Color(.055f, .38f, .23f, alpha * .038f * pulse));
        for (int i = 0; i < ring.Length; i += 4)
            DrawLine(ring[i] * .48f, ring[(i + 3) % ring.Length],
                new Color(.18f, .82f, .53f, alpha * .014f), Math.Max(.7f, _width * .002f), true);
    }

    private void DrawConnectedReflux(float alpha)
    {
        Vector2 tangent = new(-_inward.Y, _inward.X);
        float reflux = _contact ? Smooth(Math.Clamp(_impact * 2.2f, 0, 1)) : 0;
        int streamCount = _centerStrength > .55f ? 2 : 1;
        for (int stream = 0; stream < streamCount; stream++)
        {
            float lane = (stream - (streamCount - 1) * .5f) * _width * .15f
                + (Hash(stream + 61) - .5f) * _width * .08f;
            float phase = _fieldOffset.X * .61f + _fieldOffset.Y * 1.13f
                + Hash(stream + 73) * MathF.Tau;
            var points = new Vector2[12];
            for (int i = 0; i < points.Length; i++)
            {
                float p = i / (points.Length - 1f);
                float curl = MathF.Sin(p * MathF.PI * 1.35f + phase + _time * .62f);
                float along = Mathf.Lerp(-.62f, .62f, p);
                along = Mathf.Lerp(along, -along * .72f, reflux);
                points[i] = _inward * _width * along
                    + tangent * (lane + curl * _width * (.018f + (1 - p) * .012f))
                    - new Vector2(0, MathF.Sin(p * MathF.PI) * _width * .018f);
            }
            Color color = stream % 3 == 0
                ? new Color(.20f, .91f, .63f, alpha * .12f)
                : new Color(.25f, .52f, .86f, alpha * .08f);
            DrawPolyline(points, color,
                Math.Max(.75f, _width * (.004f + Hash(stream + 89) * .003f)), true);
        }
    }

    private void DrawMotes(float alpha, Vector2 tangent, float span, int count = 13)
    {
        for (int i = 0; i < count; i++)
        {
            float phase = Fract(_time * (.17f + Hash(i + 111) * .23f) + Hash(i + 127));
            float flicker = .30f + .70f * MathF.Pow(MathF.Sin((phase + Hash(i + 139)) * MathF.PI), 2);
            Vector2 center = tangent * (Hash(i + 151) - .5f) * _width * span
                + _flow * (Hash(i + 163) - .5f) * _width * span * .42f
                - new Vector2(0, _width * (.025f + phase * (.08f + Hash(i + 177) * .17f)));
            float size = _width * (.0045f + Hash(i + 191) * .0065f);
            Color glow = i % 4 == 0
                ? new Color(.31f, .65f, 1.15f, alpha * flicker * .68f)
                : new Color(.35f, 1.15f, .69f, alpha * flicker * .72f);
            DrawLine(center - _flow * size * 2.3f, center, glow with { A = glow.A * .28f },
                Math.Max(1, size * .42f), true);
            DrawColoredPolygon(new[]
            {
                center - new Vector2(0, size * 1.7f), center + new Vector2(size, 0),
                center + new Vector2(0, size * 1.7f), center - new Vector2(size, 0),
            }, glow);
        }
    }

    private void DrawTargetClimb()
    {
        if (!_contact) return;
        float rise = Smooth(Math.Clamp(_impact * 2.8f, 0, 1));
        float settle = 1 - Smooth(Math.Clamp((_impact - .28f) / .72f, 0, 1));
        float alpha = rise * settle * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int i = 0; i < 5; i++)
        {
            float side = (Hash(i + 223) - .5f) * _width * .45f;
            var points = new Vector2[9];
            for (int point = 0; point < points.Length; point++)
            {
                float p = point / (points.Length - 1f);
                float sway = MathF.Sin(p * MathF.PI * 1.7f + _time * .74f + i * 1.23f);
                points[point] = tangent * (side * (1 - p * .62f)
                    + sway * _width * .024f)
                    + _flow * _width * (Hash(i + 239) - .5f) * .09f
                    + Vector2.Up * _width * p * (.38f + Hash(i + 251) * .20f) * rise;
            }
            DrawPolyline(points,
                new Color(i % 3 == 0 ? .24f : .16f, i % 3 == 0 ? .86f : .48f,
                    i % 3 == 0 ? .63f : .87f, alpha * (.15f + Hash(i + 263) * .12f)),
                Math.Max(.8f, _width * (.004f + Hash(i + 269) * .003f)), true);
        }
        DrawMotes(alpha * .34f, tangent, .42f, 6);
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
            DrawLine(root, tip, new Color(i % 3 == 0 ? .27f : .18f,
                i % 3 == 0 ? .91f : .49f, i % 3 == 0 ? .68f : .92f,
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

internal partial class BattleGraveMistVolumeCarrier : Node2D
{
    private float _width, _gather, _travel, _fade;
    private bool _released;
    private ShaderMaterial _material;

    internal void Configure(float width, float tileWidth, Color tint, int seed,
        Vector2 flow, Vector2 mapOrigin, Vector2 fieldOffset, Vector2 inward,
        ShaderMaterial material)
    {
        _width = width;
        _material = material;
        float halfWidth = width * .72f;
        float top = -width * .31f;
        float bottom = width * .09f;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tile_scale", tileWidth);
        material.SetShaderParameter("map_origin", mapOrigin);
        material.SetShaderParameter("flow_bias", flow);
        material.SetShaderParameter("field_offset", fieldOffset);
        material.SetShaderParameter("inward_direction", inward);
        material.SetShaderParameter("carrier_rect", new Vector4(-halfWidth, top,
            halfWidth * 2, bottom - top));
        material.SetShaderParameter("tint", new Vector3(
            .26f * tint.R, .91f * tint.G, .70f * tint.B));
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
        float top = -_width * .31f;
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
