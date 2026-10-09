using System;
using Godot;

internal enum BattleRunicTrapEffectKind { Caster, Cell, Barrier }

// Gold rune fragments weave toward the centre and shatter on the committed
// contact. The decoration is seekable and never leaves a pending trap mark.
internal partial class BattleRunicTrapEffect : Node2D
{
    private BattleRunicTrapEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction, _tangent;
    private BattleRunicTrapCarrier _carrier;

    internal void Configure(BattleRunicTrapEffectKind kind, float width, Color tint, int seed,
        Vector2 direction, float delay = 0, ShaderMaterial runeMaterial = null)
    {
        _kind = kind;
        _width = width;
        _seed = seed;
        _delay = Math.Clamp(delay, 0, .72f);
        _direction = direction.LengthSquared() > .001f ? direction.Normalized() : Vector2.Right;
        _tangent = new(-_direction.Y, _direction.X);
        if (kind != BattleRunicTrapEffectKind.Cell || runeMaterial == null) return;
        _carrier = new BattleRunicTrapCarrier { Name = "RunicWeave", Material = runeMaterial };
        _carrier.Configure(width, tint, seed, runeMaterial);
        AddChild(_carrier);
    }

    internal void Seek(float time, float gather, bool released, float travel, bool contact,
        float impact, float fade)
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
        if (_kind == BattleRunicTrapEffectKind.Caster) DrawCaster();
        else if (_kind == BattleRunicTrapEffectKind.Cell) DrawCell();
        else DrawBarrier();
    }

    private void DrawCaster()
    {
        float a = Smooth(_gather) * (1 - _fade);
        if (a <= .001f) return;
        float r = _width * (.05f + _gather * .09f);
        DrawArc(Vector2.Zero, r, -_time * 1.5f, MathF.Tau - _time * 1.5f, 32,
            new Color(1.30f, .82f, .25f, a * .76f), Math.Max(1, _width * .006f), true);
        for (int i = 0; i < 6; i++)
        {
            float angle = i * MathF.Tau / 6 + _time * .45f;
            Vector2 p = new(MathF.Cos(angle), MathF.Sin(angle) * .55f);
            DrawLine(p * r * .62f, p * r * 1.22f, new Color(.94f, .48f, .08f, a * .66f),
                Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawCell()
    {
        float local = LocalTravel();
        if (local <= .001f) return;
        float a = local * (1 - _fade);
        float close = _contact ? Smooth(_impact) : 0;
        // Floating ink belongs to the material; gilt motes rise from the weave.
        for (int i = 0; i < 7; i++)
        {
            float phase = (_time * .28f + Hash(35 + i)) % 1f;
            Vector2 p = new((Hash(45 + i) - .5f) * _width * .62f * (1 - close * .5f),
                -_width * (.04f + phase * .47f));
            float opacity = a * MathF.Sin(phase * MathF.PI) * .60f;
            DrawLine(p, p + Vector2.Up * _width * .024f,
                new Color(1, .75f, .28f, opacity), Math.Max(1, _width * .006f), true);
        }
        if (_contact) DrawShards(a);
    }

    private void DrawShards(float a)
    {
        float scatter = Smooth(_impact);
        float burst = MathF.Sin(Math.Min(1, _impact * 1.34f) * MathF.PI);
        if (burst <= .001f) return;
        for (int i = 0; i < 12; i++)
        {
            float angle = Hash(90 + i) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .55f);
            Vector2 p = axis * _width * scatter * (.10f + Hash(110 + i) * .34f)
                + Vector2.Up * _width * burst * (.02f + Hash(130 + i) * .12f);
            Vector2 side = new Vector2(-axis.Y, axis.X) * _width * .012f * burst;
            DrawColoredPolygon(new[] { p + axis * _width * .025f, p + side,
                p - axis * _width * .018f, p - side }, new Color(1.28f, .76f, .18f, a * burst * .78f));
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float a = (1 - _fade) * Math.Clamp(1 - _impact * 1.16f, 0, 1);
        for (int i = 0; i < 7; i++)
        {
            float lane = (i - 3) * _width * .065f;
            Vector2 root = _tangent * lane;
            Vector2 tip = root - _direction * _width * (.12f + Hash(170 + i) * .20f)
                + _tangent * (Hash(190 + i) - .5f) * _width * .08f;
            DrawLine(root, tip, new Color(1.28f, .72f, .14f, a * .76f),
                Math.Max(1, _width * .006f), true);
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
        uint value = (uint)(_seed * 83 + salt * 8263);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleRunicTrapCarrier : Node2D
{
    private float _width, _growth, _fade;
    private ShaderMaterial _material;

    internal void Configure(float width, Color tint, int seed, ShaderMaterial material)
    {
        _width = width;
        _material = material;
        material.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        material.SetShaderParameter("tile_scale", Math.Max(1, width));
        material.SetShaderParameter("tint", new Vector3(
            Math.Max(tint.R, .92f), Math.Max(tint.G, .48f), Math.Max(tint.B, .10f)));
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
        float side = _width * .58f;
        var points = new[]
        {
            new Vector2(-side, -_width * .74f), new Vector2(side, -_width * .74f),
            new Vector2(side, _width * .20f), new Vector2(-side, _width * .20f),
        };
        var color = new Color(1, 1, 1, alpha);
        DrawPolygon(points, new[] { color, color, color, color },
            new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down }, null);
    }
}
