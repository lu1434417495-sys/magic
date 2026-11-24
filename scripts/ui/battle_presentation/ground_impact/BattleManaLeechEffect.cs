using System;
using Godot;

internal enum BattleManaLeechEffectKind { Caster, Cell, Barrier }

// Translucent spore membranes pulse over committed cells and shed fragments at
// contact. They are transient force visuals, not summons or resource drains.
internal partial class BattleManaLeechEffect : Node2D
{
    private BattleManaLeechEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction, _tangent;
    private BattleManaLeechCarrier _carrier;
    internal void Configure(BattleManaLeechEffectKind kind, float width, Color tint, int seed,
        Vector2 direction, float delay = 0, ShaderMaterial sporeMaterial = null)
    {
        _kind = kind;
        _width = width;
        _seed = seed;
        _delay = Math.Clamp(delay, 0, .72f);
        _direction = direction.LengthSquared() > .001f ? direction.Normalized() : Vector2.Right;
        _tangent = new(-_direction.Y, _direction.X);
        if (kind != BattleManaLeechEffectKind.Cell || sporeMaterial == null) return;
        _carrier = new BattleManaLeechCarrier { Name = "SporeMembrane", Material = sporeMaterial };
        _carrier.Configure(width, tint, seed, sporeMaterial);
        AddChild(_carrier);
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
        _carrier?.Seek(time, LocalTravel(), contact, impact, fade);
        QueueRedraw();
    }
    public override void _Draw()
    {
        if (_width <= 0) return;
        if (_kind == BattleManaLeechEffectKind.Caster) DrawCaster();
        else if (_kind == BattleManaLeechEffectKind.Cell) DrawCell();
        else DrawBarrier();
    }
    private void DrawCaster()
    {
        float a = Smooth(_gather) * (1 - _fade);
        if (a <= .001f) return;
        for (int i = 0; i < 8; i++)
        {
            float angle = Hash(10 + i) * MathF.Tau + _time * (i % 2 == 0 ? .42f : -.34f);
            Vector2 p = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .62f) * _width * (.06f + Hash(30 + i) * .12f) * (1 - _gather * .46f);
            float r = _width * (.010f + Hash(50 + i) * .022f);
            DrawCircle(p, r, new Color(.14f, 1.16f, .66f, a * .20f));
            DrawArc(p, r, 0, MathF.Tau, 16, new Color(.62f, 1.34f, .92f, a * .58f), Math.Max(1, _width * .003f), true);
        }
    }
    private void DrawCell()
    {
        float local = LocalTravel();
        if (local <= .001f) return;
        float a = local * (1 - _fade);
        float bodyLife = _contact ? 1 - Smooth(Math.Clamp(_impact * 1.12f, 0, 1)) : local;
        DrawFloatingSpores(a, bodyLife);
        if (_contact) DrawSpores(a);
    }

    private void DrawFloatingSpores(float alpha, float bodyLife)
    {
        for (int i = 0; i < 9; i++)
        {
            float angle = Hash(180 + i) * MathF.Tau + _time * (i % 2 == 0 ? .42f : -.31f);
            Vector2 p = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .52f)
                * _width * (.12f + Hash(190 + i) * .30f)
                + Vector2.Up * _width * (.08f + Hash(200 + i) * .28f) * bodyLife;
            float radius = _width * (.006f + Hash(205 + i) * .012f) * bodyLife;
            if (radius > .001f)
                DrawCircle(p, radius, new Color(i % 3 == 0 ? .70f : .24f,
                    1.30f, i % 3 == 0 ? .90f : .58f, alpha * bodyLife * .72f));
        }
    }
    private void DrawSpores(float a)
    {
        float scatter = Smooth(_impact);
        float life = 1 - scatter;
        for (int i = 0; i < 15; i++)
        {
            float angle = Hash(210 + i) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .64f);
            Vector2 p = axis * _width * scatter * (.08f + Hash(230 + i) * .42f)
                + Vector2.Up * _width * MathF.Sin(scatter * MathF.PI) * (.02f + Hash(250 + i) * .16f);
            float r = _width * (.006f + Hash(270 + i) * .016f) * Math.Max(0,
                MathF.Sin(Math.Min(1, _impact * 1.30f) * MathF.PI));
            if (r > .001f)
                DrawCircle(p, r, new Color(i % 3 == 0 ? .72f : .18f, 1.24f,
                    i % 3 == 0 ? .88f : .52f, a * (.34f + life * .48f)));
        }
    }
    private void DrawBarrier()
    {
        if (!_contact) return;
        float a = (1 - _fade) * Math.Clamp(1 - _impact * 1.16f, 0, 1);
        for (int i = 0; i < 8; i++)
        {
            Vector2 p = _tangent * (Hash(310 + i) - .5f) * _width * .42f;
            DrawCircle(p - _direction * _width * (.04f + Hash(330 + i) * .20f) * _impact,
                _width * (.009f + Hash(350 + i) * .020f), new Color(.22f, 1.12f, .62f, a * .52f));
        }
    }
    private float LocalTravel() => !_released ? 0 : Smooth(Math.Clamp(
        (_travel - _delay) / Math.Max(.08f, 1 - _delay), 0, 1));

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private float Hash(int salt)
    {
        uint value = (uint)(_seed * 89 + salt * 8287);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleManaLeechCarrier : Node2D
{
    private float _width, _growth, _fade;
    private ShaderMaterial _material;
    internal void Configure(float width, Color tint, int seed, ShaderMaterial material)
    {
        _width = width;
        _material = material;
        material.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        material.SetShaderParameter("tint", new Vector3(
            Math.Max(tint.R, .16f), Math.Max(tint.G, .78f), Math.Max(tint.B, .42f)));
    }
    internal void Seek(float time, float growth, bool contact, float impact, float fade)
    {
        _growth = growth;
        _fade = fade;
        _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("growth", growth);
        _material.SetShaderParameter("contact", contact ? impact : 0);
        _material.SetShaderParameter("dissipation", fade);
        QueueRedraw();
    }
    public override void _Draw()
    {
        float alpha = _growth * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float side = _width * .68f;
        var points = new[]
        {
            new Vector2(-side, -_width * .86f), new Vector2(side, -_width * .86f),
            new Vector2(side, _width * .16f), new Vector2(-side, _width * .16f),
        };
        var color = new Color(1, 1, 1, alpha);
        DrawPolygon(points, new[] { color, color, color, color },
            new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down }, null);
    }
}
