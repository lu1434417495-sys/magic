using System;
using Godot;

internal enum BattleMudWaveEffectKind { Caster, Wave, Barrier }

// A low, weighty wave: the shader supplies the wet body while this node draws
// a rolling lip, entrained soil, bubbles and a ground-clinging wake.
internal partial class BattleMudWaveEffect : Node2D
{
    private BattleMudWaveEffectKind _kind; private float _width, _time, _gather, _surge, _impact, _fade, _delay;
    private bool _released, _contact; private int _seed; private Color _tint; private BattleMudWaveCarrier _carrier;
    private float _flowAngle;
    internal void Configure(BattleMudWaveEffectKind kind, float width, Color tint, int seed, float delay = 0, ShaderMaterial material = null)
    {
        _kind = kind; _width = width; _tint = tint; _seed = seed; _delay = delay;
        if (kind != BattleMudWaveEffectKind.Wave || material == null) return;
        _carrier = new BattleMudWaveCarrier { Name = "MudBody", Material = material }; _carrier.Configure(width, tint, seed, material); AddChild(_carrier);
    }
    internal void Seek(float time, float gather, bool released, float surge, bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _surge = surge; _contact = contact; _impact = impact; _fade = fade;
        float local = Math.Clamp((surge - _delay) / Math.Max(.12f, 1 - _delay), 0, 1); _carrier?.Seek(time, local, contact, impact, fade); QueueRedraw();
    }
    internal void DetachMaterial() { if (_carrier != null) _carrier.Material = null; }
    internal void SetFlowAngle(float angle)
    {
        _flowAngle = angle;
        _carrier?.SetFlowAngle(angle);
    }
    public override void _Draw() { if (_width <= 0) return; if (_kind == BattleMudWaveEffectKind.Caster) DrawCaster(); else if (_kind == BattleMudWaveEffectKind.Wave) DrawWave(); else DrawBarrier(); }
    private void DrawCaster()
    {
        float a = Smooth(_gather) * (1 - _fade); if (a <= .001f) return;
        for (int i = 0; i < 3; i++)
        {
            float r = _width * (.07f + i * .045f + _gather * .035f); DrawArc(Vector2.Zero, r, _time * .8f + i, _time * .8f + i + 4.8f, 24,
            i == 1 ? new Color(.48f, .55f, .22f, a * .8f) : new Color(.20f, .15f, .045f, a * .68f), Math.Max(1, _width * .010f), true);
        }
        for (int i = 0; i < 6; i++)
        {
            float p = Fract(_time * (.35f + Hash(i) * .3f) + Hash(i + 12)); Vector2 q = new((Hash(i + 24) * 2 - 1) * _width * .16f, -p * _width * .20f);
            DrawCircle(q, _width * (.008f + Hash(i + 36) * .007f), new Color(.38f, .29f, .10f, a * (1 - p)));
        }
    }
    private void DrawWave()
    {
        float local = Smooth(Math.Clamp((_surge - _delay) / Math.Max(.12f, 1 - _delay), 0, 1)), a = (_released ? local : 0) * (1 - _fade); if (a <= .001f) return;
        float halfWidth = _width * (.38f + Hash(14) * .12f);
        DrawEllipse(new Vector2(0, _width * .075f), halfWidth * 1.10f,
            _width * .070f, new Color(.10f, .075f, .025f, a * .12f));
        for (int i = 0; i < 7; i++)
        {
            float p = Fract(local * (.7f + Hash(i + 50)) + Hash(i + 70)); float x = (Hash(i + 90) * 2 - 1) * _width * .47f;
            Vector2 q = new(x, -_width * (.08f + p * (.13f + Hash(i + 110) * .22f)));
            if (i % 3 == 0) DrawArc(q, _width * (.010f + Hash(i + 130) * .008f), 0, MathF.Tau, 12, new Color(.62f, .60f, .31f, a * (1 - p) * .48f), Math.Max(1, _width * .004f), true);
            else DrawCircle(q, _width * (.005f + Hash(i + 150) * .006f), new Color(.20f, .13f, .035f, a * (1 - p) * .78f));
        }
        if (_contact)
        {
            float splash = MathF.Sin(Math.Min(1, _impact * 1.8f) * MathF.PI); for (int i = 0; i < 8; i++)
            {
                Vector2 q = new((Hash(i + 180) * 2 - 1) * _width * .45f, -splash * _width * (.10f + Hash(i + 200) * .26f));
                DrawLine(q + new Vector2(0, _width * .05f), q, new Color(.40f, .34f, .12f, a * (1 - _impact)), Math.Max(1, _width * .007f), true);
            }
        }
    }
    private void DrawBarrier()
    {
        if (!_contact) return; float a = (1 - _fade) * (1 - Math.Clamp(_impact, 0, 1)); for (int i = 0; i < 7; i++)
        {
            float y = (Hash(i + 230) - .5f) * _width * .30f;
            Vector2 direction = Vector2.FromAngle(_flowAngle);
            Vector2 tangent = new(-direction.Y, direction.X);
            Vector2 point = -direction * (_impact * _width * .24f) + tangent * y;
            DrawCircle(point, _width * (.018f + Hash(i + 250) * .018f),
                new Color(.31f, .23f, .07f, a * .75f));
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
    private static float Fract(float v) => v - MathF.Floor(v);
    private float Hash(int s) { uint v = unchecked((uint)(_seed * 83 + s * 3571)); v ^= v >> 16; v *= 0x7feb352d; return (v & 0xffff) / 65535f; }
}

internal partial class BattleMudWaveCarrier : Node2D
{
    private float _width, _rise, _fade; private ShaderMaterial _material;
    internal void Configure(float width, Color tint, int seed, ShaderMaterial material)
    {
        _width = width; _material = material; material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tint", new Vector3(Math.Max(tint.R, .28f), Math.Max(tint.G, .25f), Math.Max(tint.B, .08f)));
    }
    internal void SetFlowAngle(float angle) => _material.SetShaderParameter("flow_angle", angle);
    internal void Seek(float time, float rise, bool contact, float impact, float fade)
    {
        _rise = rise; _fade = fade; _material.SetShaderParameter("elapsed", time); _material.SetShaderParameter("rise", rise);
        _material.SetShaderParameter("contact", contact ? impact : 0); _material.SetShaderParameter("dissipation", fade); QueueRedraw();
    }
    public override void _Draw()
    {
        float a = Smooth(_rise) * (1 - _fade); if (_width <= 0 || a <= .001f) return; var v = new[]{new Vector2(-_width*.62f,_width*.20f),new Vector2(_width*.62f,_width*.20f),
        new Vector2(_width*.62f,-_width*.72f),new Vector2(-_width*.62f,-_width*.72f)};
        var color = new Color(1, 1, 1, a);
        DrawPolygon(v, new[] { color, color, color, color }, new[]
        {
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0),
        }, null);
    }
    private static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
}
