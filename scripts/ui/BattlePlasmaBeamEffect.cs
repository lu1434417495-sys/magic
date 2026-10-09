using System;
using Godot;

internal enum BattlePlasmaBeamEffectKind { Caster, Beam, Barrier }

// A compressed blue-white core is held by two counter-rotating magnetic coils;
// short branch filaments break away only around the committed cell carrier.
internal partial class BattlePlasmaBeamEffect : Node2D
{
    private BattlePlasmaBeamEffectKind _kind; private float _width, _time, _gather, _surge, _impact, _fade, _delay; private bool _released, _contact;
    private int _seed; private Color _tint; private BattlePlasmaBeamCarrier _carrier;
    internal void Configure(BattlePlasmaBeamEffectKind kind, float width, Color tint, int seed, float delay = 0, ShaderMaterial material = null)
    {
        _kind = kind; _width = width; _tint = tint; _seed = seed; _delay = delay; if (kind != BattlePlasmaBeamEffectKind.Beam || material == null) return;
        _carrier = new BattlePlasmaBeamCarrier { Name = "PlasmaCore", Material = material }; _carrier.Configure(width, tint, seed, material); AddChild(_carrier);
    }
    internal void Seek(float time, float gather, bool released, float surge, bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _surge = surge; _contact = contact; _impact = impact; _fade = fade; float local = Math.Clamp((surge - _delay) / Math.Max(.08f, 1 - _delay), 0, 1);
        _carrier?.Seek(time, local, contact, impact, fade); QueueRedraw();
    }
    internal void DetachMaterial() { if (_carrier != null) _carrier.Material = null; }
    public override void _Draw() { if (_width <= 0) return; if (_kind == BattlePlasmaBeamEffectKind.Caster) DrawCaster(); else if (_kind == BattlePlasmaBeamEffectKind.Beam) DrawBeam(); else DrawBarrier(); }
    private void DrawCaster()
    {
        float a = Smooth(_gather) * (1 - _fade); if (a <= .001f) return;
        float squeeze = 1 - Smooth(_gather);
        float haloRadius = _width * (.12f - squeeze * .035f);
        DrawCircle(Vector2.Zero, haloRadius, new Color(.18f, .42f, 1.20f, a * .18f));
        DrawCircle(Vector2.Zero, _width * (.055f - squeeze * .012f), new Color(.68f, 1.18f, 1.42f, a * .82f));
        DrawCircle(Vector2.Zero, _width * (.021f + _gather * .008f), new Color(1.22f, 1.40f, 1.46f, a));
        for (int coil = 0; coil < 3; coil++)
        {
            float phase = _time * (coil == 1 ? -9 : 8 + coil) + coil * MathF.Tau / 3;
            var points = new Vector2[29];
            for (int i = 0; i < points.Length; i++)
            {
                float x = (i / (points.Length - 1f) - .5f) * _width * (.46f - _gather * .15f);
                float envelope = MathF.Sin(i / (points.Length - 1f) * MathF.PI);
                points[i] = new Vector2(x, MathF.Sin(i * .76f + phase) * _width * .055f * envelope);
            }
            Color color = coil == 1
                ? new Color(.66f, .24f, 1.26f, a * .62f)
                : new Color(.12f, .78f, 1.38f, a * .70f);
            DrawPolyline(points, color, Math.Max(1, _width * .006f), true);
        }
        for (int spark = 0; spark < 6; spark++)
        {
            float angle = Hash(spark + 280) * MathF.Tau + _time * (spark % 2 == 0 ? 5 : -4);
            float inner = _width * (.07f + Hash(spark + 300) * .03f);
            float outer = inner + _width * (.035f + Hash(spark + 320) * .04f);
            Vector2 radial = Vector2.FromAngle(angle);
            DrawLine(radial * inner, radial * outer,
                spark % 3 == 0 ? new Color(.67f, .28f, 1.32f, a * .58f) : new Color(.20f, .88f, 1.40f, a * .62f),
                Math.Max(1, _width * .004f), true);
        }
    }
    private void DrawBeam()
    {
        float local = Smooth(Math.Clamp((_surge - _delay) / Math.Max(.08f, 1 - _delay), 0, 1)), a = (_released ? local : 0) * (1 - _fade); if (a <= .001f) return;
        float flash = _contact ? MathF.Exp(-_impact * 14) : 0;
        Vector2 start = new(-_width * .50f, 0);
        Vector2 end = new(_width * .50f, 0);
        DrawLine(start, end, new Color(.14f, .24f, 1.10f, a * .18f), Math.Max(3, _width * .11f), true);
        DrawLine(start, end, new Color(.14f, .78f, 1.36f, a * .30f), Math.Max(2, _width * .056f), true);
        DrawLine(start, end, new Color(.74f, 1.24f, 1.44f, a * (.82f + flash * .18f)), Math.Max(2, _width * .019f), true);
        DrawLine(start, end, new Color(1.32f, 1.44f, 1.48f, a * .92f), Math.Max(1, _width * .007f), true);
        for (int branch = 0; branch < 9; branch++)
        {
            float x = (Hash(branch + 20) - .5f) * _width * .92f; float side = branch % 2 == 0 ? 1 : -1;
            float reach = .12f + Hash(branch + 80) * .12f;
            var points = new[]
            {
                new Vector2(x, 0),
                new Vector2(x + _width * (Hash(branch + 40) - .5f) * .07f, side * _width * reach * .34f),
                new Vector2(x + _width * (Hash(branch + 60) - .5f) * .15f, side * _width * reach * .68f),
                new Vector2(x + _width * (Hash(branch + 90) - .5f) * .22f, side * _width * reach),
            };
            DrawPolyline(points, branch % 3 == 0
                ? new Color(.68f, .27f, 1.38f, a * .68f)
                : new Color(.18f, .88f, 1.42f, a * .70f), Math.Max(1, _width * .005f), true);
        }
        for (int ring = 0; ring < 4; ring++)
        {
            float x = (-.38f + ring * .25f + Fract(_time * (.82f + ring * .11f)) * .14f) * _width;
            float radius = _width * (.075f + ring * .006f);
            DrawArc(new Vector2(x, 0), radius, -.92f, .92f, 12,
                new Color(.28f, .92f, 1.42f, a * .48f), Math.Max(1, _width * .005f), true);
            DrawArc(new Vector2(x, 0), radius, MathF.PI - .92f, MathF.PI + .92f, 12,
                new Color(.66f, .22f, 1.32f, a * .42f), Math.Max(1, _width * .005f), true);
        }
    }
    private void DrawBarrier()
    {
        if (!_contact) return; float a = (1 - _fade) * (1 - Math.Clamp(_impact, 0, 1)); for (int i = 0; i < 9; i++)
        {
            float y = (Hash(i + 100) - .5f) * _width * .34f;
            Vector2 mid = new(-_width * .10f, y), end = new(-_width * (.18f + Hash(i + 120) * .20f), y + (Hash(i + 140) - .5f) * _width * .16f);
            DrawPolyline(new[] { Vector2.Zero, mid, end }, new Color(.30f, .91f, 1.38f, a * .76f), Math.Max(1, _width * .006f), true);
        }
    }
    private static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
    private static float Fract(float v) => v - MathF.Floor(v);
    private float Hash(int s) { uint v = unchecked((uint)(_seed * 101 + s * 4211)); v ^= v >> 16; v *= 0x7feb352d; return (v & 0xffff) / 65535f; }
}

internal partial class BattlePlasmaBeamCarrier : Node2D
{
    private float _width, _rise, _fade; private ShaderMaterial _material;
    internal void Configure(float width, Color tint, int seed, ShaderMaterial material)
    {
        _width = width; _material = material; material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tint", new Vector3(Math.Max(tint.R, .06f), Math.Max(tint.G, .56f), Math.Max(tint.B, .96f)));
    }
    internal void Seek(float time, float rise, bool contact, float impact, float fade)
    {
        _rise = rise; _fade = fade; _material.SetShaderParameter("elapsed", time); _material.SetShaderParameter("rise", rise);
        _material.SetShaderParameter("contact", contact ? impact : 0); _material.SetShaderParameter("dissipation", fade); QueueRedraw();
    }
    public override void _Draw()
    {
        float a = Smooth(_rise) * (1 - _fade); if (_width <= 0 || a <= .001f) return; var v = new[]{new Vector2(-_width*.54f,_width*.32f),new Vector2(_width*.54f,_width*.32f),
        new Vector2(_width*.54f,-_width*.32f),new Vector2(-_width*.54f,-_width*.32f)};
        var color = new Color(1, 1, 1, a);
        DrawPolygon(v, new[] { color, color, color, color }, new[]
        {
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0),
        }, null);
    }
    private static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
}
