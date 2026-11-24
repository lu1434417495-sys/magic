using System;
using Godot;

internal enum BattleSnowblindEffectKind { Caster, Cell, Slow, Barrier }

// Draw-only diagonal snow curtain with silver backlight. The broad carrier is
// shallow enough to keep token silhouettes and health bars readable.
internal partial class BattleSnowblindEffect : Node2D
{
    private BattleSnowblindEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _flow;
    private BattleSnowblindCarrier _carrier;

    internal void Configure(BattleSnowblindEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 flow, Vector2 mapOrigin, ShaderMaterial material = null)
    {
        _kind = kind; _width = width; _seed = seed;
        _flow = flow.LengthSquared() > .0001f ? flow.Normalized() : Vector2.Right;
        if (kind == BattleSnowblindEffectKind.Cell && material != null)
        {
            _carrier = new BattleSnowblindCarrier { Name = "SnowCurtain", Material = material };
            _carrier.Configure(width, tileWidth, tint, seed, _flow, mapOrigin, material); AddChild(_carrier);
        }
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _travel = travel;
        _contact = contact; _impact = impact; _fade = fade;
        _carrier?.Seek(time, gather, released, travel, contact, impact, fade); QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleSnowblindEffectKind.Caster: DrawCaster(); break;
            case BattleSnowblindEffectKind.Cell: DrawCell(); break;
            case BattleSnowblindEffectKind.Slow: DrawSlow(); break;
            case BattleSnowblindEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int i = 0; i < 9; i++)
        {
            float phase = _time * (2.0f + Hash(i + 5)) + i;
            Vector2 p = tangent * (Hash(i + 17) - .5f) * _width * .12f
                + _flow * _width * (.035f + .055f * Hash(i + 29))
                + new Vector2(MathF.Cos(phase), MathF.Sin(phase)) * _width * .018f;
            DrawLine(p - new Vector2(_width * .014f, -_width * .008f),
                p + new Vector2(_width * .014f, _width * .008f),
                new Color(.78f, 1.06f, 1.22f, alpha * .70f), Math.Max(1, _width * .0035f), true);
        }
        DrawCircle(Vector2.Zero, _width * .022f, new Color(1.18f, 1.24f, 1.31f, alpha * .72f));
    }

    private void DrawCell()
    {
        float alpha = (_released ? Smooth(_travel) : _gather * .06f) * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 diagonal = (_flow + new Vector2(-.28f, -.78f)).Normalized();
        Vector2 tangent = new(-diagonal.Y, diagonal.X);
        for (int i = 0; i < 13; i++)
        {
            float phase = Fract(_time * (1.45f + Hash(i + 43) * .85f) + Hash(i + 59));
            Vector2 centre = tangent * (Hash(i + 71) - .5f) * _width * .84f
                + diagonal * (phase - .5f) * _width * .58f - Vector2.Up * _width * .07f;
            float length = _width * (.025f + Hash(i + 83) * .045f);
            Color color = i % 4 == 0 ? new Color(1.22f, 1.25f, 1.31f, alpha * .72f)
                : new Color(.64f, .91f, 1.19f, alpha * .48f);
            DrawLine(centre - diagonal * length, centre + diagonal * length, color,
                Math.Max(1, _width * .0035f), true);
        }
        for (int i = 0; i < 6; i++)
        {
            float phase = _time * (.8f + Hash(i + 101)) + i;
            Vector2 p = new((Hash(i + 113) - .5f) * _width * .60f,
                -_width * (.06f + Hash(i + 127) * .16f));
            float r = _width * (.006f + Hash(i + 139) * .004f);
            for (int spoke = 0; spoke < 3; spoke++)
            {
                float angle = phase + spoke * MathF.PI / 3;
                Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle));
                DrawLine(p - axis * r, p + axis * r, new Color(.88f, 1.12f, 1.27f, alpha * .62f),
                    Math.Max(1, _width * .0025f), true);
            }
        }
        if (_contact)
        {
            float beat = MathF.Sin(Math.Clamp(_impact * 2.5f, 0, 1) * MathF.PI);
            DrawArc(Vector2.Zero, _width * (.11f + .22f * beat), -.25f, MathF.PI + .25f, 26,
                new Color(.75f, 1.08f, 1.26f, alpha * beat * .34f), Math.Max(1, _width * .005f), true);
        }
    }

    private void DrawSlow()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (.66f + MathF.Sin(_time * 8 + _seed) * .13f);
        DrawArc(new Vector2(0, _width * .07f), _width * .12f, .15f, MathF.PI - .15f, 20,
            new Color(.57f, .91f, 1.20f, alpha * .62f), Math.Max(1, _width * .006f), true);
        for (int i = 0; i < 5; i++)
        {
            float angle = .32f + i * .62f;
            Vector2 root = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * _width * .12f
                + new Vector2(0, _width * .07f);
            DrawLine(root, root + Vector2.Up * _width * .025f,
                new Color(.84f, 1.13f, 1.28f, alpha * .68f), Math.Max(1, _width * .003f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (1 - Math.Clamp(_impact * .50f, 0, .50f));
        Vector2 diagonal = (_flow + new Vector2(-.26f, -.76f)).Normalized();
        Vector2 tangent = new(-diagonal.Y, diagonal.X);
        for (int i = 0; i < 8; i++)
        {
            Vector2 root = tangent * (i - 3.5f) * _width * .048f;
            Vector2 tip = root - _flow * _width * (.10f + Hash(i + 151) * .18f)
                + diagonal * _width * (.03f + Hash(i + 163) * .08f);
            DrawLine(root, tip, new Color(.73f, 1.04f, 1.24f, alpha * .68f),
                Math.Max(1, _width * .005f), true);
        }
    }

    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
    private static float Fract(float value) => value - MathF.Floor(value);
    private float Hash(int salt)
    {
        uint value = unchecked((uint)(_seed * 79 + salt * 3253)); value ^= value >> 16;
        value *= 0x7feb352d; return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleSnowblindCarrier : Node2D
{
    private float _width, _gather, _travel, _fade; private bool _released; private ShaderMaterial _material;
    internal void Configure(float width, float tileWidth, Color tint, int seed, Vector2 flow,
        Vector2 mapOrigin, ShaderMaterial material)
    {
        _width = width; _material = material;
        float half = width * .72f, top = -width * .42f, bottom = width * .09f;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tile_scale", tileWidth); material.SetShaderParameter("map_origin", mapOrigin);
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
        _material.SetShaderParameter("contact", contact ? Math.Clamp(impact * 2.2f, 0, 1) : 0);
        _material.SetShaderParameter("dissipation", fade); QueueRedraw();
    }
    public override void _Draw()
    {
        float alpha = (_released ? Smooth(_travel) : _gather * .06f) * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float half = _width * .72f;
        DrawPolygon(new[] { new Vector2(-half, _width * .09f), new Vector2(half, _width * .09f),
            new Vector2(half, -_width * .42f), new Vector2(-half, -_width * .42f) },
            new[] { new Color(1, 1, 1, alpha) });
    }
    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
}
