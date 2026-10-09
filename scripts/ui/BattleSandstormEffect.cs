using System;
using Godot;

internal enum BattleSandstormEffectKind { Caster, Cell, Barrier }

// Draw-only sand volume. Its wide, low silhouette follows committed allowed
// cells; grains and gravel are decoration around the single committed contact.
internal partial class BattleSandstormEffect : Node2D
{
    private BattleSandstormEffectKind _kind;
    private float _width, _time, _gather, _sweep, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _wind;
    private Color _tint;
    private BattleSandstormVolumeCarrier _volume;

    internal void Configure(BattleSandstormEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 castDirection, Vector2 mapOrigin,
        ShaderMaterial volumeMaterial = null)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _wind = castDirection.LengthSquared() > .0001f
            ? castDirection.Normalized() : Vector2.Right;
        if (kind == BattleSandstormEffectKind.Cell && volumeMaterial != null)
        {
            _volume = new BattleSandstormVolumeCarrier
            {
                Name = "DustVolume", Material = volumeMaterial,
            };
            _volume.Configure(width, tileWidth, tint, seed, castDirection, mapOrigin,
                volumeMaterial);
            AddChild(_volume);
        }
    }

    internal void Seek(float time, float gather, bool released, float sweep,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _sweep = sweep;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        _volume?.Seek(time, gather, released, sweep, contact, impact, fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleSandstormEffectKind.Caster: DrawCaster(); break;
            case BattleSandstormEffectKind.Cell: DrawCell(); break;
            case BattleSandstormEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_wind.Y, _wind.X);
        float reach = _width * (.08f + _gather * .11f);
        for (int band = 0; band < 3; band++)
        {
            float lane = (band - 1) * _width * .032f;
            float flutter = MathF.Sin(_time * (5.2f + band) + Hash(band) * MathF.Tau);
            Vector2 root = tangent * lane - _wind * reach * .55f;
            Vector2 tip = root + _wind * reach * (1.25f + band * .13f)
                + tangent * flutter * _width * .018f;
            float thickness = _width * (.015f + band * .003f);
            DrawColoredPolygon(new[]
            {
                root - tangent * thickness, tip - tangent * thickness * .32f,
                tip + tangent * thickness * .32f, root + tangent * thickness,
            }, new Color(_tint.Darkened(.28f), alpha * (.24f + band * .07f)));
        }
        for (int i = 0; i < 9; i++)
        {
            float phase = Fract(_time * (.75f + Hash(i + 20) * .48f) + Hash(i + 30));
            Vector2 point = -_wind * reach * .65f + _wind * reach * 1.7f * phase
                + tangent * (Hash(i + 40) - .5f) * _width * .13f;
            float size = _width * (.006f + Hash(i + 50) * .007f);
            DrawCircle(point, size, new Color(.92f, .77f, .53f, alpha * .72f));
        }
    }

    private void DrawCell()
    {
        float arrival = _released ? Smooth(_sweep) : _gather * .22f;
        float alpha = arrival * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_wind.Y, _wind.X);
        float stagger = (Hash(3) - .5f) * _width * .20f;

        // The child carrier owns the broad shader volume. This draw layer adds
        // only a soft ground shadow and discrete grains around it.
        DrawFeatheredEllipse(_wind * stagger * .12f, _width * .46f, _width * .115f,
            new Color(.18f, .13f, .09f, alpha * .12f));
        DrawFineSand(alpha, tangent);
        if (_contact) DrawGravel(alpha, tangent);
    }

    private void DrawFineSand(float alpha, Vector2 tangent)
    {
        for (int i = 0; i < 18; i++)
        {
            float speed = .58f + Hash(i + 130) * .76f;
            float phase = Fract(_time * speed + Hash(i + 145) + _sweep * .24f);
            float along = (phase - .5f) * _width * .92f;
            float lane = (Hash(i + 160) - .5f) * _width * .58f;
            float lift = MathF.Sin(phase * MathF.PI) * _width
                * (.018f + Hash(i + 175) * .13f);
            Vector2 point = _wind * along + tangent * lane - new Vector2(0, lift);
            float length = _width * (.010f + Hash(i + 190) * .025f);
            float thickness = Math.Max(.65f, _width * (.0025f + Hash(i + 205) * .002f));
            Color grain = i % 4 == 0
                ? new Color(.96f, .83f, .61f, alpha * .62f)
                : new Color(.49f, .37f, .25f, alpha * .52f);
            DrawLine(point - _wind * length, point + _wind * length * .30f,
                grain, thickness, true);
        }
    }

    private void DrawGravel(float alpha, Vector2 tangent)
    {
        float scatter = Smooth(Math.Min(1, _impact * 1.7f));
        for (int i = 0; i < 8; i++)
        {
            float travel = scatter * _width * (.13f + Hash(i + 230) * .28f);
            float arc = MathF.Sin(scatter * MathF.PI) * _width
                * (.035f + Hash(i + 245) * .10f);
            Vector2 axis = (_wind * (.45f + Hash(i + 260))
                + tangent * (Hash(i + 275) - .5f) * 1.35f).Normalized();
            Vector2 center = axis * travel - new Vector2(0, arc);
            float size = _width * (.010f + Hash(i + 290) * .014f) * (1 - scatter * .22f);
            DrawColoredPolygon(new[]
            {
                center - axis * size,
                center + tangent * size * .58f,
                center + axis * size * .82f,
                center - tangent * size * .48f,
            }, new Color(i % 3 == 0 ? .63f : .36f, .29f, .19f,
                alpha * (.78f - scatter * .22f)));
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (1 - Math.Clamp(_impact * .45f, 0, .45f));
        Vector2 tangent = new(-_wind.Y, _wind.X);
        float spread = _width * (.08f + Smooth(_impact) * .30f);
        for (int i = 0; i < 9; i++)
        {
            float lane = (Hash(i + 320) - .5f) * _width * .34f;
            float lift = MathF.Sin(Math.Clamp(_impact, 0, 1) * MathF.PI) * _width
                * (.05f + Hash(i + 335) * .18f);
            Vector2 center = -_wind * spread * (.35f + Hash(i + 350))
                + tangent * lane - new Vector2(0, lift);
            float length = _width * (.018f + Hash(i + 365) * .032f);
            DrawLine(center - _wind * length, center + _wind * length,
                new Color(.91f, .73f, .46f, alpha * .74f),
                Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawFeatheredEllipse(Vector2 center, float xRadius, float yRadius, Color color)
    {
        if (xRadius < .5f || yRadius < .5f || color.A <= .001f) return;
        for (int layer = 0; layer < 4; layer++)
        {
            float scale = 1 - layer * .17f;
            var points = new Vector2[28];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * MathF.Tau / points.Length;
                points[i] = center + new Vector2(MathF.Cos(angle) * xRadius * scale,
                    MathF.Sin(angle) * yRadius * scale);
            }
            float opacity = color.A * (.10f + layer * .18f);
            DrawColoredPolygon(points, color with { A = opacity });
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

// A single convex quad supplies stable local coordinates to the sand shader.
// All visible contour breakup happens in the material, so cast direction
// cannot create a self-intersecting polygon.
internal partial class BattleSandstormVolumeCarrier : Node2D
{
    private float _width, _gather, _sweep, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Color _tint;
    private ShaderMaterial _volumeMaterial;

    internal void Configure(float width, float tileWidth, Color tint, int seed,
        Vector2 windDirection, Vector2 mapOrigin, ShaderMaterial volumeMaterial)
    {
        _width = width;
        _tint = tint;
        _seed = seed;
        _volumeMaterial = volumeMaterial;
        float halfWidth = width * .72f;
        float top = -width * .40f;
        float bottom = width * .08f;
        volumeMaterial.SetShaderParameter("wind_dir", windDirection);
        volumeMaterial.SetShaderParameter("tile_scale", tileWidth);
        volumeMaterial.SetShaderParameter("map_origin", mapOrigin);
        volumeMaterial.SetShaderParameter("carrier_rect",
            new Vector4(-halfWidth, top, halfWidth * 2, bottom - top));
        volumeMaterial.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
    }

    internal void Seek(float time, float gather, bool released, float sweep,
        bool contact, float impact, float fade)
    {
        _gather = gather;
        _released = released;
        _sweep = sweep;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        _volumeMaterial.SetShaderParameter("elapsed", time);
        _volumeMaterial.SetShaderParameter("gust", Math.Clamp(gather * .45f + sweep * .55f, 0, 1));
        _volumeMaterial.SetShaderParameter("dissipation", fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float arrival = _released ? Smooth(_sweep) : _gather * .18f;
        float alpha = arrival * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;

        float halfWidth = _width * .72f;
        float top = -_width * .40f;
        float bottom = _width * .08f;
        Vector2[] quad =
        {
            new(-halfWidth, bottom),
            new(halfWidth, bottom),
            new(halfWidth, top),
            new(-halfWidth, top),
        };
        DrawPolygon(quad, new[] { new Color(1, 1, 1, alpha) });
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

}
