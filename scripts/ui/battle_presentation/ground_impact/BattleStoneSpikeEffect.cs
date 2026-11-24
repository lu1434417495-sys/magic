using System;
using Godot;

internal enum BattleStoneSpikeEffectKind { Caster, Spike, Barrier }

// Faceted stone rises in a staggered sequence. The amber fault line and dust
// are separate layers, keeping the rock readable against dark and light maps.
internal partial class BattleStoneSpikeEffect : Node2D
{
    private BattleStoneSpikeEffectKind _kind; private float _width, _time, _gather, _surge, _impact, _fade, _delay; private bool _released, _contact;
    private int _seed; private Color _tint; private BattleStoneSpikeCarrier _carrier;
    internal void Configure(BattleStoneSpikeEffectKind kind, float width, Color tint, int seed, float delay = 0, ShaderMaterial material = null)
    {
        _kind = kind; _width = width; _tint = tint; _seed = seed; _delay = delay; if (kind != BattleStoneSpikeEffectKind.Spike || material == null) return;
        _carrier = new BattleStoneSpikeCarrier { Name = "StoneFacet", Material = material }; _carrier.Configure(width, tint, seed, material); AddChild(_carrier);
    }
    internal void Seek(float time, float gather, bool released, float surge, bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _surge = surge; _contact = contact; _impact = impact; _fade = fade; float local = Math.Clamp((surge - _delay) / Math.Max(.12f, 1 - _delay), 0, 1);
        _carrier?.Seek(time, local, contact, impact, fade); QueueRedraw();
    }
    internal void DetachMaterial() { if (_carrier != null) _carrier.Material = null; }
    public override void _Draw() { if (_width <= 0) return; if (_kind == BattleStoneSpikeEffectKind.Caster) DrawCaster(); else if (_kind == BattleStoneSpikeEffectKind.Spike) DrawSpike(); else DrawBarrier(); }
    private void DrawCaster()
    {
        float a = Smooth(_gather) * (1 - _fade); if (a <= .001f) return;
        for (int crack = 0; crack < 6; crack++)
        {
            float angle = crack * MathF.Tau / 6 + Hash(crack) * .25f; Vector2 mid = Vector2.FromAngle(angle) * _width * .10f, end = Vector2.FromAngle(angle) * _width * (.20f + Hash(crack + 20) * .08f);
            DrawPolyline(new[] { Vector2.Zero, mid, end }, new Color(1.10f, .55f, .08f, a * .75f), Math.Max(1, _width * .006f), true);
        }
        DrawArc(Vector2.Zero, _width * .08f, 0, MathF.Tau, 22, new Color(.42f, .60f, .58f, a * .72f), Math.Max(1, _width * .009f), true);
    }
    private void DrawSpike()
    {
        float local = Smooth(Math.Clamp((_surge - _delay) / Math.Max(.12f, 1 - _delay), 0, 1)), a = (_released ? local : 0) * (1 - _fade); if (a <= .001f) return;
        DrawEllipse(new Vector2(0, _width * .075f), _width * (.30f + Hash(21) * .08f),
            _width * .075f, new Color(.10f, .14f, .13f, a * .20f));
        for (int chip = 0; chip < 8; chip++)
        {
            float p = Math.Clamp((local - Hash(chip + 30) * .5f) / .5f, 0, 1); float x = (Hash(chip + 50) * 2 - 1) * _width * .38f;
            Vector2 q = new(x - p * _width * (Hash(chip + 70) - .5f) * .22f, -p * _width * (.10f + Hash(chip + 90) * .28f));
            float r = _width * (.009f + Hash(chip + 110) * .012f) * (1 - p);
            if (r <= .5f) continue;
            var tri = new[] { q + new Vector2(0, -r), q + new Vector2(r, r), q + new Vector2(-r, r) };
            DrawColoredPolygon(tri, chip % 2 == 0 ? new Color(.37f, .51f, .50f, a * (1 - p)) : new Color(.16f, .23f, .22f, a * (1 - p)));
        }
        if (_contact) for (int dust = 0; dust < 7; dust++)
            {
                float p = Math.Clamp(_impact * (.8f + Hash(dust + 140) * .7f), 0, 1); Vector2 q = new((Hash(dust + 160) * 2 - 1) * _width * (.20f + p * .22f), -p * _width * .15f);
                DrawCircle(q, _width * (.016f + p * .025f), new Color(.34f, .31f, .25f, a * (1 - p) * .35f));
            }
    }
    private void DrawBarrier()
    {
        if (!_contact) return; float a = (1 - _fade) * (1 - Math.Clamp(_impact, 0, 1)); for (int i = 0; i < 6; i++)
        {
            float angle = -1.25f + i * .5f;
            Vector2 end = Vector2.FromAngle(angle) * _width * (.12f + Hash(i + 190) * .25f); DrawLine(Vector2.Zero, end, new Color(.45f, .58f, .55f, a * .72f), Math.Max(1, _width * .009f), true);
        }
    }
    private void DrawEllipse(Vector2 center, float radiusX, float radiusY, Color color)
    {
        var points = new Vector2[28];
        for (int i = 0; i < points.Length; i++)
        {
            float angle = MathF.Tau * i / points.Length;
            points[i] = center + new Vector2(MathF.Cos(angle) * radiusX, MathF.Sin(angle) * radiusY);
        }
        DrawColoredPolygon(points, color);
    }
    private static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
    private float Hash(int s) { uint v = unchecked((uint)(_seed * 107 + s * 4441)); v ^= v >> 16; v *= 0x7feb352d; return (v & 0xffff) / 65535f; }
}

internal partial class BattleStoneSpikeCarrier : Node2D
{
    private float _width, _rise, _fade; private ShaderMaterial _material;
    internal void Configure(float width, Color tint, int seed, ShaderMaterial material)
    {
        _width = width; _material = material; material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tint", new Vector3(Math.Max(tint.R, .30f), Math.Max(tint.G, .42f), Math.Max(tint.B, .42f)));
    }
    internal void Seek(float time, float rise, bool contact, float impact, float fade)
    {
        _rise = rise; _fade = fade; _material.SetShaderParameter("elapsed", time); _material.SetShaderParameter("rise", rise);
        _material.SetShaderParameter("contact", contact ? impact : 0); _material.SetShaderParameter("dissipation", fade); QueueRedraw();
    }
    public override void _Draw()
    {
        float a = Smooth(_rise) * (1 - _fade); if (_width <= 0 || a <= .001f) return; var v = new[]{new Vector2(-_width*.42f,_width*.10f),new Vector2(_width*.42f,_width*.10f),
        new Vector2(_width*.36f,-_width*1.18f),new Vector2(-_width*.36f,-_width*1.18f)};
        var color = new Color(1, 1, 1, a);
        DrawPolygon(v, new[] { color, color, color, color }, new[]
        {
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0),
        }, null);
    }
    private static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
}
