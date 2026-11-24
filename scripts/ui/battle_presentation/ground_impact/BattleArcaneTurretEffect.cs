using System;
using Godot;

internal enum BattleArcaneTurretEffectKind { Caster, Cell, Barrier }

// A temporary three-legged construct assembles, compresses its core, fires one
// vertical pulse, then separates into harmless arcane parts.
internal partial class BattleArcaneTurretEffect : Node2D
{
    private BattleArcaneTurretEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction, _tangent;
    private BattleArcaneTurretCarrier _carrier;

    internal void Configure(BattleArcaneTurretEffectKind kind, float width, Color tint,
        int seed, Vector2 direction, float delay = 0, ShaderMaterial material = null, float primaryWeight = 1)
    {
        _kind = kind; _width = width; _seed = seed; _delay = Math.Clamp(delay, 0, .68f);
        _direction = direction.LengthSquared() > .001f ? direction.Normalized() : Vector2.Right;
        _tangent = new(-_direction.Y, _direction.X);
        if (kind != BattleArcaneTurretEffectKind.Cell || material == null) return;
        _carrier = new BattleArcaneTurretCarrier { Name = "ArcaneTurretMaterial", Material = material };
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
        if (_kind == BattleArcaneTurretEffectKind.Caster) DrawCaster();
        else if (_kind == BattleArcaneTurretEffectKind.Barrier) DrawBarrier();
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        float tighten = 1 - Smooth(_gather) * .72f;
        for (int i = 0; i < 3; i++)
        {
            float angle = i * MathF.Tau / 3 + _time * .55f;
            Vector2 p = new(MathF.Cos(angle), MathF.Sin(angle) * .55f);
            DrawCircle(p * _width * (.15f * tighten + .025f), _width * .012f,
                new Color(.58f, .26f, 1.30f, alpha * .72f));
            DrawLine(p * _width * .04f, p * _width * (.14f * tighten + .02f),
                new Color(.30f, .72f, 1.36f, alpha * .62f), Math.Max(1, _width * .005f), true);
        }
        DrawCircle(Vector2.Zero, _width * (.018f + _gather * .025f),
            new Color(1.28f, .86f, 1.40f, alpha * .86f));
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * 1.5f, 0, 1);
        for (int i = -2; i <= 2; i++)
        {
            Vector2 root = _tangent * i * _width * .055f;
            Vector2 tip = root - _direction * _width * (.14f + .035f * Math.Abs(i));
            DrawLine(root, tip, new Color(.58f, .45f, 1.42f, alpha),
                Math.Max(1, _width * .009f), true);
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

internal partial class BattleArcaneTurretCarrier : Node2D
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
                "res://assets/main/battle/effects/arcane_turret_construct.png"));
        material.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        material.SetShaderParameter("tile_scale", Math.Max(1, width));
        material.SetShaderParameter("tint", new Vector3(
            Math.Max(tint.R, .40f), Math.Max(tint.G, .28f), Math.Max(tint.B, .92f)));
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
