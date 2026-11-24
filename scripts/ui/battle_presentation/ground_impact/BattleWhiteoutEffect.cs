using System;
using Godot;

internal enum BattleWhiteoutEffectKind { Caster, Cell, Barrier }

// Draw-only blizzard layers. Gameplay contacts and status remain owned by the
// frozen BattleGroundImpactPresentation consumed by the player.
internal partial class BattleWhiteoutEffect : Node2D
{
    private BattleWhiteoutEffectKind _kind;
    private float _width, _time, _gather, _surge, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _wind;
    private Color _tint;
    private Polygon2D _volume;
    private ShaderMaterial _volumeMaterial;

    internal void ConfigureSweep(Vector2 fieldCenter, float minimum, float maximum, float tileScale)
    {
        if (_volumeMaterial == null) return;
        // Every carrier samples one world-space wind sheet; only the committed
        // cells own carriers, so a barrier still leaves the actual clipped gap.
        _volumeMaterial.SetShaderParameter("seed", 47.25f);
        _volumeMaterial.SetShaderParameter("sweep_origin", fieldCenter / Math.Max(1, tileScale));
        _volumeMaterial.SetShaderParameter("sweep_min", minimum / Math.Max(1, tileScale) - .5f);
        _volumeMaterial.SetShaderParameter("sweep_max", maximum / Math.Max(1, tileScale) + .5f);
    }

    internal void Configure(BattleWhiteoutEffectKind kind, float width, float tileScale, Color tint,
        int seed, Vector2 wind, ShaderMaterial volumeMaterial = null)
    {
        _kind = kind;
        _width = width;
        _seed = seed;
        _tint = tint;
        _wind = wind.LengthSquared() > .0001f ? wind.Normalized() : new Vector2(1, -.18f).Normalized();
        _volumeMaterial = volumeMaterial;
        if (kind != BattleWhiteoutEffectKind.Cell || volumeMaterial == null) return;

        float halfWidth = width * .56f;
        float top = -width * .42f;
        float bottom = width * .10f;
        _volume = new Polygon2D
        {
            Name = "SnowVolume",
            Polygon = new[]
            {
                new Vector2(-halfWidth, top), new Vector2(halfWidth, top),
                new Vector2(halfWidth, bottom), new Vector2(-halfWidth, bottom),
            },
            UV = new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down },
            Color = Colors.White,
            Material = volumeMaterial,
            ZIndex = 1,
        };
        AddChild(_volume);
        volumeMaterial.SetShaderParameter("seed", Hash(601) * 113.0f);
        volumeMaterial.SetShaderParameter("carrier_rect",
            new Vector4(-halfWidth, top, halfWidth * 2, bottom - top));
        volumeMaterial.SetShaderParameter("tile_scale", tileScale);
        volumeMaterial.SetShaderParameter("map_origin", Position);
        volumeMaterial.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
        volumeMaterial.SetShaderParameter("wind_direction", _wind);
    }

    internal void Seek(float time, float gather, bool released, float surge,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _surge = surge;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        if (_volumeMaterial != null)
        {
            _volumeMaterial.SetShaderParameter("elapsed", time);
            _volumeMaterial.SetShaderParameter("formation", gather);
            _volumeMaterial.SetShaderParameter("travel", released ? surge : 0f);
            _volumeMaterial.SetShaderParameter("contact", contact ? impact : 0f);
            _volumeMaterial.SetShaderParameter("impact_applied", contact);
            _volumeMaterial.SetShaderParameter("dissipation", fade);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleWhiteoutEffectKind.Caster: DrawCaster(); break;
            case BattleWhiteoutEffectKind.Cell: DrawCell(); break;
            case BattleWhiteoutEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_wind.Y, _wind.X);
        float reach = _width * (.07f + _gather * .12f);
        for (int i = 0; i < 11; i++)
        {
            float phase = Hash(i + 13) * MathF.Tau + _time * (1.8f + Hash(i + 27));
            Vector2 center = tangent * MathF.Sin(phase) * reach * .44f
                + _wind * reach * (Hash(i + 39) - .35f);
            float length = _width * (.016f + Hash(i + 51) * .035f);
            DrawLine(center - _wind * length, center + _wind * length,
                new Color(.72f, .91f, 1.08f, alpha * (.38f + Hash(i + 63) * .46f)),
                Math.Max(1, _width * (.0025f + Hash(i + 75) * .003f)), true);
        }
        Vector2 mouth = _wind * reach;
        DrawArc(mouth, _width * .045f, 0, MathF.Tau, 18,
            new Color(_tint.Lightened(.34f), alpha * .64f), Math.Max(1, _width * .004f), true);
    }

    private void DrawCell()
    {
        float alpha = 1 - _fade;
        float reveal = _released ? Smooth(_surge) : _gather * .18f;
        if (reveal <= .001f) return;
        DrawGroundReflection(reveal, alpha);
        DrawWindSnow(reveal, alpha, false);
        DrawWindSnow(reveal, alpha, true);
        if (_contact) DrawIceGrit(alpha * .42f);
    }

    private void DrawGroundReflection(float reveal, float alpha)
    {
        var reflection = new Color(.30f, .68f, .88f, alpha * reveal * .045f);
        var shadow = new Color(.21f, .15f, .37f, alpha * reveal * .04f);
        for (int i = 0; i < 2; i++)
        {
            float x = (Hash(i + 101) - .5f) * _width * .58f;
            float y = (Hash(i + 113) - .5f) * _width * .13f;
            float rx = _width * (.055f + Hash(i + 125) * .12f) * reveal;
            DrawColoredPolygon(Ellipse(new Vector2(x, y), rx, rx * .20f, 14), i % 2 == 0 ? reflection : shadow);
        }
    }

    private void DrawWindSnow(float reveal, float alpha, bool near)
    {
        Vector2 tangent = new(-_wind.Y, _wind.X);
        int count = near ? 4 : 5;
        for (int i = 0; i < count; i++)
        {
            int salt = (near ? 300 : 180) + i * 11;
            float speed = near ? 2.15f : 1.35f;
            float flowPhase = Position.Dot(_wind) / Math.Max(1, _width);
            float loop = PositiveMod(Hash(salt) + flowPhase + _time * speed + _surge * .65f, 1f);
            float lane = Hash(salt + 3) - .5f;
            float lift = Hash(salt + 5);
            Vector2 center = _wind * ((loop - .5f) * _width * .88f)
                + tangent * lane * _width * .50f
                - new Vector2(0, _width * (.04f + lift * (near ? .24f : .15f)));
            float streak = _width * (near ? .068f : .034f) * (1 + Hash(salt + 7) * 1.25f);
            float size = _width * (near ? .0065f : .0038f) * (.7f + Hash(salt + 9));
            Color color = i % 5 == 0
                ? new Color(.71f, .57f, .95f, alpha * reveal * (near ? .54f : .28f))
                : new Color(.78f, .95f, 1.08f, alpha * reveal * (near ? .78f : .40f));
            DrawLine(center - _wind * streak, center + _wind * streak, color,
                Math.Max(1, size), true);
            if (near && i % 3 == 0)
                DrawCircle(center + tangent * size, size * .68f,
                    new Color(1.05f, 1.07f, 1.12f, alpha * reveal * .80f));
        }
    }

    private void DrawIceGrit(float alpha)
    {
        float scatter = Smooth(_impact);
        Vector2 tangent = new(-_wind.Y, _wind.X);
        for (int i = 0; i < 12; i++)
        {
            float side = Hash(i + 410) - .5f;
            Vector2 center = _wind * _width * (.04f + scatter * (.10f + Hash(i + 421) * .28f))
                + tangent * side * _width * .48f
                - Vector2.Up * _width * MathF.Sin(scatter * MathF.PI) * (.03f + Hash(i + 433) * .09f);
            float size = _width * (.005f + Hash(i + 445) * .012f);
            DrawColoredPolygon(new[]
            {
                center - _wind * size * 1.5f, center - tangent * size * .55f,
                center + _wind * size, center + tangent * size * .45f,
            }, new Color(i % 4 == 0 ? .69f : .90f, .94f, 1.09f, alpha * (.42f + Hash(i + 457) * .40f)));
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (1 - _impact * .30f);
        Vector2 tangent = new(-_wind.Y, _wind.X);
        for (int i = 0; i < 10; i++)
        {
            float lane = Hash(i + 510) - .5f;
            Vector2 center = tangent * lane * _width * .42f
                - Vector2.Up * _width * (.02f + Hash(i + 522) * .25f);
            float length = _width * (.03f + Hash(i + 534) * .08f) * Smooth(_impact);
            DrawLine(center - _wind * length, center + _wind * length,
                new Color(i % 3 == 0 ? .68f : .91f, .88f, 1.08f, alpha * .78f),
                Math.Max(1, _width * .004f), true);
        }
    }

    private static Vector2[] Ellipse(Vector2 center, float rx, float ry, int segments)
    {
        var points = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float phase = i * MathF.Tau / segments;
            points[i] = center + new Vector2(MathF.Cos(phase) * rx, MathF.Sin(phase) * ry);
        }
        return points;
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private static float PositiveMod(float value, float modulus) => (value % modulus + modulus) % modulus;

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 47 + n * 7919);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
