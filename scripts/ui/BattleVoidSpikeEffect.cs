using System;
using Godot;

internal enum BattleVoidSpikeEffectKind { Caster, Cell, Barrier }

// Negative-space seams fold their edge light inward, then snap into one
// committed contact. Every cell node is anchored to the frozen allowed set.
internal partial class BattleVoidSpikeEffect : Node2D
{
    private BattleVoidSpikeEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction, _tangent;
    private BattleVoidSpikeCarrier _carrier;

    internal void Configure(BattleVoidSpikeEffectKind kind, float width, Color tint,
        int seed, Vector2 direction, float delay = 0, ShaderMaterial voidMaterial = null)
    {
        _kind = kind; _width = width; _seed = seed;
        _delay = Math.Clamp(delay, 0, .72f);
        _direction = direction.LengthSquared() > .001f ? direction.Normalized() : Vector2.Right;
        _tangent = new(-_direction.Y, _direction.X);
        if (kind != BattleVoidSpikeEffectKind.Cell || voidMaterial == null) return;
        _carrier = new BattleVoidSpikeCarrier { Name = "VoidMembrane", Material = voidMaterial };
        _carrier.Configure(width, tint, seed, direction, voidMaterial);
        AddChild(_carrier);
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _travel = travel;
        _contact = contact; _impact = impact; _fade = fade;
        _carrier?.Seek(time, LocalTravel(), contact, impact, fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        if (_kind == BattleVoidSpikeEffectKind.Caster) DrawCaster();
        else if (_kind == BattleVoidSpikeEffectKind.Cell) DrawCell();
        else DrawBarrier();
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        float contraction = 1 - _gather * .76f;
        for (int seam = 0; seam < 6 && alpha > .001f; seam++)
        {
            float angle = Hash(10 + seam) * MathF.Tau + _time * (seam % 2 == 0 ? .7f : -.55f);
            Vector2 from = new Vector2(MathF.Cos(angle), MathF.Sin(angle))
                * _width * (.11f + Hash(20 + seam) * .16f) * contraction;
            Vector2 to = _direction * _width * .025f;
            DrawLine(from, to, new Color(.56f, .18f, 1.20f, alpha * .54f),
                Math.Max(1, _width * .005f), true);
            DrawCircle(from.Lerp(to, .76f), _width * .009f,
                new Color(.92f, .60f, 1.36f, alpha * .72f));
        }
        DrawSetTransform(Vector2.Zero, 0, new Vector2(1, .48f));
        DrawArc(Vector2.Zero, _width * (.08f + contraction * .08f), 0, MathF.Tau, 34,
            new Color(.45f, .08f, 1.05f, alpha * .55f), Math.Max(1, _width * .006f), true);
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawCell()
    {
        float local = LocalTravel();
        if (local <= .001f) return;
        float alpha = local * (1 - _fade);
        float close = _contact ? Smooth(Math.Min(1, _impact * 1.45f)) : 0;
        // The shader owns the torn hollow volume; this layer only pulls in motes.
        int moteCount = 9;
        for (int mote = 0; mote < moteCount; mote++)
        {
            float angle = Hash(100 + mote) * MathF.Tau + _time * .38f;
            Vector2 outer = new(MathF.Cos(angle), MathF.Sin(angle) * .48f);
            float radius = _width * (.12f + Hash(120 + mote) * .32f) * (1 - close * .82f);
            Vector2 center = outer * radius + Vector2.Up * _width * (.06f + Hash(160 + mote) * .36f);
            Vector2 inward = -outer.Normalized() * _width * (.025f + Hash(140 + mote) * .055f);
            DrawLine(center - inward, center + inward, new Color(.48f, .09f, .92f,
                alpha * (.24f + close * .46f)), Math.Max(1, _width * .0035f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * 1.18f, 0, 1);
        for (int i = 0; i < 8; i++)
        {
            Vector2 outer = -_direction * _width * (.16f + Hash(260 + i) * .28f)
                + _tangent * (Hash(280 + i) - .5f) * _width * .45f;
            DrawLine(outer, outer.Lerp(Vector2.Zero, .76f),
                new Color(.58f, .15f, 1.16f, alpha * (.38f + Hash(300 + i) * .42f)),
                Math.Max(1, _width * .005f), true);
        }
    }

    private float LocalTravel()
    {
        if (!_released) return 0;
        return Smooth(Math.Clamp((_travel - _delay) / Math.Max(.08f, 1 - _delay), 0, 1));
    }

    private static float Smooth(float value)
    { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }

    private float Hash(int salt)
    {
        uint value = (uint)(_seed * 71 + salt * 8209);
        value ^= value >> 16; value *= 0x7feb352d; value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleVoidSpikeCarrier : Node2D
{
    private float _width, _growth, _fade;
    private ShaderMaterial _material;

    internal void Configure(float width, Color tint, int seed, Vector2 direction,
        ShaderMaterial material)
    {
        _width = width; _material = material;
        material.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        material.SetShaderParameter("tile_scale", Math.Max(1, width));
        material.SetShaderParameter("flow_direction", direction);
        material.SetShaderParameter("tint", new Vector3(
            Math.Max(tint.R, .42f), Math.Max(tint.G, .08f), Math.Max(tint.B, .76f)));
    }

    internal void Seek(float time, float growth, bool contact, float impact, float fade)
    {
        _growth = growth; _fade = fade;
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
        float side = _width * .56f;
        var points = new[] { new Vector2(-side, -_width * .88f), new Vector2(side, -_width * .88f),
            new Vector2(side, _width * .13f), new Vector2(-side, _width * .13f) };
        var color = new Color(1, 1, 1, alpha);
        DrawPolygon(points, new[] { color, color, color, color },
            new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down }, null);
    }
}
