using System;
using Godot;

internal enum BattlePhoenixArcEffectKind { Caster, Arc, Barrier }

// A wing-shaped flame crosses committed cells. Its curved shader body is
// accompanied by independently falling feathers instead of a straight beam.
internal partial class BattlePhoenixArcEffect : Node2D
{
    private BattlePhoenixArcEffectKind _kind; private float _width, _time, _gather, _surge, _impact, _fade, _delay; private bool _released, _contact;
    private int _seed; private Color _tint; private BattlePhoenixArcCarrier _carrier;
    internal void Configure(BattlePhoenixArcEffectKind kind, float width, Color tint, int seed, float delay = 0, ShaderMaterial material = null)
    {
        _kind = kind; _width = width; _tint = tint; _seed = seed; _delay = delay; if (kind != BattlePhoenixArcEffectKind.Arc || material == null) return;
        _carrier = new BattlePhoenixArcCarrier { Name = "PhoenixWing", Material = material }; _carrier.Configure(width, tint, seed, material); AddChild(_carrier);
    }
    internal void Seek(float time, float gather, bool released, float surge, bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _surge = surge; _contact = contact; _impact = impact; _fade = fade; float local = Math.Clamp((surge - _delay) / Math.Max(.12f, 1 - _delay), 0, 1);
        _carrier?.Seek(time, local, contact, impact, fade); QueueRedraw();
    }
    internal void DetachMaterial() { if (_carrier != null) _carrier.Material = null; }
    public override void _Draw() { if (_width <= 0) return; if (_kind == BattlePhoenixArcEffectKind.Caster) DrawCaster(); else if (_kind == BattlePhoenixArcEffectKind.Arc) DrawArcBody(); else DrawBarrier(); }
    private void DrawCaster()
    {
        float a = Smooth(_gather) * (1 - _fade); if (a <= .001f) return; float flap = MathF.Sin(_time * 8) * _width * .018f;
        for (int side = -1; side <= 1; side += 2)
        {
            var pts = new[]{Vector2.Zero,new Vector2(side*_width*.11f,-_width*.08f+flap),new Vector2(side*_width*.24f,-_width*.02f),
            new Vector2(side*_width*.14f,_width*.04f)}; DrawColoredPolygon(pts, new Color(1.22f, .31f, .025f, a * .52f)); DrawPolyline(pts, new Color(1.38f, .94f, .30f, a * .86f), Math.Max(1, _width * .007f), true);
        }
        DrawCircle(new Vector2(0, -_width * .04f), _width * .025f, new Color(1.38f, 1.10f, .48f, a));
    }
    private void DrawArcBody()
    {
        float local = Smooth(Math.Clamp((_surge - _delay) / Math.Max(.12f, 1 - _delay), 0, 1)), a = (_released ? local : 0) * (1 - _fade); if (a <= .001f) return;
        float flash = _contact ? MathF.Exp(-_impact * 10) : 0;
        for (int feather = 0; feather < 9; feather++)
        {
            float birth = Hash(feather + 20) * .55f; float p = Math.Clamp((local - birth) / Math.Max(.1f, 1 - birth), 0, 1);
            float x = (Hash(feather + 40) * 2 - 1) * _width * .44f + p * _width * .10f; float y = -_width * (.18f + Hash(feather + 60) * .28f) + p * p * _width * .48f;
            Vector2 q = new(x, y), tip = q + new Vector2((Hash(feather + 80) - .5f) * _width * .08f, _width * .10f);
            DrawLine(q, tip, feather % 3 == 0 ? new Color(1.36f, 1.02f, .38f, a * (1 - p)) : new Color(1.18f, .19f, .015f, a * (1 - p)), Math.Max(1, _width * .009f), true);
        }
        DrawCircle(new Vector2(0, _width * .035f), _width * (.035f + flash * .018f),
            new Color(1.34f, .78f, .18f, a * (.32f + flash * .28f)));
    }
    private void DrawBarrier()
    {
        if (!_contact) return; float a = (1 - _fade) * (1 - Math.Clamp(_impact, 0, 1)); for (int i = 0; i < 6; i++)
        {
            float ang = -1.1f + i * .44f;
            DrawLine(Vector2.Zero, Vector2.FromAngle(ang) * _width * (.18f + Hash(i + 110) * .18f), new Color(1.31f, .45f, .04f, a * .78f), Math.Max(1, _width * .008f), true);
        }
    }
    private static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
    private float Hash(int s) { uint v = unchecked((uint)(_seed * 97 + s * 4001)); v ^= v >> 16; v *= 0x7feb352d; return (v & 0xffff) / 65535f; }
}

internal partial class BattlePhoenixArcCarrier : Node2D
{
    private float _width, _rise, _fade; private ShaderMaterial _material;
    internal void Configure(float width, Color tint, int seed, ShaderMaterial material)
    {
        _width = width; _material = material; material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tint", new Vector3(Math.Max(tint.R, .92f), Math.Max(tint.G, .20f), Math.Max(tint.B, .02f)));
    }
    internal void Seek(float time, float rise, bool contact, float impact, float fade)
    {
        _rise = rise; _fade = fade; _material.SetShaderParameter("elapsed", time); _material.SetShaderParameter("rise", rise);
        _material.SetShaderParameter("contact", contact ? impact : 0); _material.SetShaderParameter("dissipation", fade); QueueRedraw();
    }
    public override void _Draw()
    {
        float a = Smooth(_rise) * (1 - _fade); if (_width <= 0 || a <= .001f) return; var v = new[]{new Vector2(-_width*.62f,_width*.22f),new Vector2(_width*.62f,_width*.22f),
        new Vector2(_width*.62f,-_width*.82f),new Vector2(-_width*.62f,-_width*.82f)};
        var color = new Color(1, 1, 1, a);
        DrawPolygon(v, new[] { color, color, color, color }, new[]
        {
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0),
        }, null);
    }
    private static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
}
