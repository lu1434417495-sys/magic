using System;
using Godot;

internal enum BattleCrystalSentinelEffectKind { Caster, Cell, Barrier }

internal partial class BattleCrystalSentinelEffect : Node2D
{
    private BattleCrystalSentinelEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay;
    private bool _released, _contact;
    private Vector2 _direction, _tangent;
    private BattleCrystalSentinelCarrier _carrier;

    internal void Configure(BattleCrystalSentinelEffectKind kind, float width, Color tint,
        int seed, Vector2 direction, float delay = 0, ShaderMaterial material = null, float primaryWeight = 1)
    {
        _kind = kind; _width = width; _delay = Math.Clamp(delay, 0, .68f);
        _direction = direction.LengthSquared() > .001f ? direction.Normalized() : Vector2.Right;
        _tangent = new(-_direction.Y, _direction.X);
        if (kind != BattleCrystalSentinelEffectKind.Cell || material == null) return;
        _carrier = new BattleCrystalSentinelCarrier { Name = "CrystalSentinelMaterial", Material = material };
        _carrier.Configure(width, tint, seed, material, primaryWeight, _direction);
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
        if (_kind == BattleCrystalSentinelEffectKind.Caster) DrawCaster();
        else if (_kind == BattleCrystalSentinelEffectKind.Barrier) DrawBarrier();
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        for (int i = 0; i < 7; i++)
        {
            float angle = i * MathF.Tau / 7 + _time * .22f;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .48f);
            Vector2 p = axis * _width * (.15f - _gather * .08f);
            DrawLine(p - axis * _width * .022f, p + axis * _width * .025f,
                new Color(.38f, .82f, 1.30f, alpha * .70f), Math.Max(1, _width * .009f), true);
        }
        DrawArc(Vector2.Zero, _width * .075f, 0, MathF.Tau, 24,
            new Color(.74f, .96f, 1.36f, alpha * .75f), Math.Max(1, _width * .008f), true);
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * 1.25f, 0, 1);
        for (int i = -2; i <= 2; i++)
        {
            Vector2 root = _tangent * i * _width * .060f;
            Vector2 tip = root - _direction * _width * (.12f + .05f * Math.Abs(i));
            DrawLine(root, tip, new Color(.55f, .94f, 1.34f, alpha),
                Math.Max(2, _width * .012f), true);
        }
    }

    private float LocalTravel() => !_released ? 0 : Smooth(Math.Clamp(
        (_travel - _delay) / Math.Max(.08f, 1 - _delay), 0, 1));

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }
}

internal partial class BattleCrystalSentinelCarrier : Node2D
{
    private float _width, _alpha;
    private ShaderMaterial _material;

    internal void Configure(float width, Color tint, int seed, ShaderMaterial material,
        float primaryWeight, Vector2 direction)
    {
        _width = width; _material = material;
        material.SetShaderParameter("primary_weight", primaryWeight);
        material.SetShaderParameter("facing_sign", direction.X < 0 ? -1f : 1f);
        material.SetShaderParameter("construct_texture",
            EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>(
                "res://assets/main/battle/effects/crystal_sentinel_construct.png"));
        material.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        material.SetShaderParameter("tile_scale", Math.Max(1, width));
        material.SetShaderParameter("tint", new Vector3(
            Math.Max(tint.R, .25f), Math.Max(tint.G, .70f), Math.Max(tint.B, .92f)));
    }

    internal void Seek(float time, float formation, bool contact, float impact, float fade)
    {
        _alpha = formation * (1 - fade);
        _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("formation", formation);
        _material.SetShaderParameter("contact", contact ? impact : 0);
        _material.SetShaderParameter("contact_active", contact ? 1f : 0f);
        _material.SetShaderParameter("dissipation", fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0 || _alpha <= .001f) return;
        float side = _width * .94f;
        var points = new[] { new Vector2(-side, _width * .43f), new Vector2(side, _width * .43f),
            new Vector2(side, -_width * 1.30f), new Vector2(-side, -_width * 1.30f) };
        DrawPolygon(points, new[] { Colors.White },
            new[] { Vector2.Down, Vector2.One, Vector2.Right, Vector2.Zero });
    }
}
