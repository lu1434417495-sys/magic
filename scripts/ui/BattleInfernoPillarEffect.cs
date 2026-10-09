using System;
using Godot;

internal enum BattleInfernoPillarEffectKind { Caster, Pillar, Barrier }

// Vertical fire columns own a shader carrier; embers, smoke and the molten base
// remain programmatic so their silhouette stays readable over every map tile.
internal partial class BattleInfernoPillarEffect : Node2D
{
    private BattleInfernoPillarEffectKind _kind;
    private float _width, _time, _gather, _surge, _impact, _fade, _delay;
    private bool _released, _contact;
    private int _seed;
    private Color _tint;
    private BattleInfernoPillarCarrier _carrier;

    internal void Configure(BattleInfernoPillarEffectKind kind, float width, Color tint,
        int seed, float delay = 0, ShaderMaterial material = null)
    {
        _kind = kind; _width = width; _tint = tint; _seed = seed; _delay = delay;
        if (kind != BattleInfernoPillarEffectKind.Pillar || material == null) return;
        _carrier = new BattleInfernoPillarCarrier { Name = "InfernoCore", Material = material };
        _carrier.Configure(width, tint, seed, material);
        AddChild(_carrier);
    }

    internal void Seek(float time, float gather, bool released, float surge,
        bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _surge = surge;
        _contact = contact; _impact = impact; _fade = fade;
        float local = Math.Clamp((surge - _delay) / Math.Max(.12f, 1 - _delay), 0, 1);
        _carrier?.Seek(time, local, contact, impact, fade);
        QueueRedraw();
    }

    internal void DetachMaterial()
    {
        if (_carrier != null) _carrier.Material = null;
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        if (_kind == BattleInfernoPillarEffectKind.Caster) DrawCaster();
        else if (_kind == BattleInfernoPillarEffectKind.Pillar) DrawPillar();
        else DrawBarrier();
    }

    private void DrawCaster()
    {
        float a = Smooth(_gather) * (1 - _fade);
        if (a <= .001f) return;
        for (int ring = 0; ring < 3; ring++)
        {
            float radius = _width * (.08f + ring * .045f + _gather * .04f);
            DrawArc(Vector2.Zero, radius, _time * (2.8f + ring) + ring, _time * (2.8f + ring) + 4.7f,
                28, ring == 1 ? new Color(1.35f, 1.02f, .42f, a * .9f)
                    : new Color(1.16f, .20f, .02f, a * .62f), Math.Max(1, _width * .009f), true);
        }
        for (int ember = 0; ember < 7; ember++)
        {
            float angle = ember * .897f + _time * (1.4f + Hash(ember));
            float radius = _width * (.08f + Hash(ember + 17) * .16f) * _gather;
            DrawCircle(Vector2.FromAngle(angle) * radius, Math.Max(1, _width * .009f),
                new Color(1.28f, .49f, .05f, a * .8f));
        }
    }

    private void DrawPillar()
    {
        float local = Smooth(Math.Clamp((_surge - _delay) / Math.Max(.12f, 1 - _delay), 0, 1));
        float a = (_released ? local : 0) * (1 - _fade);
        if (a <= .001f) return;
        float flash = _contact ? MathF.Exp(-_impact * 9) : 0;
        DrawEllipse(new Vector2(0, _width * .03f), _width * (.34f + flash * .11f),
            _width * (.095f + flash * .022f), new Color(.88f, .12f, .008f, a * .045f));
        DrawEllipse(new Vector2(0, _width * .02f), _width * .22f,
            _width * .048f, new Color(1.24f, .45f, .055f, a * (.045f + flash * .055f)));
        for (int ember = 0; ember < 12; ember++)
        {
            float p = Fract(local * (1.3f + Hash(ember)) + Hash(ember + 31));
            float x = (Hash(ember + 47) * 2 - 1) * _width * (.18f + p * .24f);
            float y = -p * _width * (1.10f + Hash(ember + 59) * .55f);
            DrawLine(new Vector2(x, y + _width * .045f), new Vector2(x, y),
                ember % 3 == 0 ? new Color(1.38f, 1.04f, .48f, a * (1 - p))
                    : new Color(1.18f, .20f, .018f, a * (1 - p)),
                Math.Max(1, _width * .006f), true);
        }
        if (!_contact) return;
        for (int puff = 0; puff < 5; puff++)
        {
            float drift = _impact * _width * (.16f + Hash(puff + 83) * .22f);
            Vector2 pos = new((Hash(puff + 71) * 2 - 1) * _width * .22f + drift * .35f,
                -_width * (.75f + Hash(puff + 91) * .62f) - drift);
            DrawCircle(pos, _width * (.035f + _impact * .055f),
                new Color(.14f, .09f, .08f, a * (1 - _impact) * .35f));
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float a = (1 - _fade) * (1 - Math.Clamp(_impact, 0, 1));
        for (int i = 0; i < 9; i++)
        {
            float angle = -1.3f + i * .32f;
            Vector2 end = Vector2.FromAngle(angle) * _width * (.14f + Hash(i + 113) * .24f);
            DrawLine(Vector2.Zero, end, new Color(1.25f, .34f, .025f, a * .72f),
                Math.Max(1, _width * .007f), true);
        }
    }

    private void DrawEllipse(Vector2 c, float rx, float ry, Color color)
    {
        var points = new Vector2[32];
        for (int i = 0; i < points.Length; i++)
        { float a = MathF.Tau * i / points.Length; points[i] = c + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry); }
        DrawColoredPolygon(points, color);
    }
    private static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
    private static float Fract(float v) => v - MathF.Floor(v);
    private float Hash(int salt) { uint v = unchecked((uint)(_seed * 71 + salt * 3851)); v ^= v >> 16; v *= 0x7feb352d; return (v & 0xffff) / 65535f; }
}

internal partial class BattleInfernoPillarCarrier : Node2D
{
    private float _width, _rise, _fade; private ShaderMaterial _material;
    internal void Configure(float width, Color tint, int seed, ShaderMaterial material)
    {
        _width = width; _material = material;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tint", new Vector3(Math.Max(tint.R, .88f), Math.Max(tint.G, .12f), Math.Max(tint.B, .015f)));
    }
    internal void Seek(float time, float rise, bool contact, float impact, float fade)
    {
        _rise = rise; _fade = fade; _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("rise", rise); _material.SetShaderParameter("contact", contact ? impact : 0);
        _material.SetShaderParameter("dissipation", fade); QueueRedraw();
    }
    public override void _Draw()
    {
        float a = Smooth(_rise) * (1 - _fade); if (_width <= 0 || a <= .001f) return;
        var v = new[] { new Vector2(-_width*.52f, _width*.10f), new Vector2(_width*.52f, _width*.10f),
            new Vector2(_width*.43f, -_width*1.65f), new Vector2(-_width*.43f, -_width*1.65f) };
        var color = new Color(1, 1, 1, a);
        DrawPolygon(v, new[] { color, color, color, color }, new[]
        {
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0),
        }, null);
    }
    private static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
}
