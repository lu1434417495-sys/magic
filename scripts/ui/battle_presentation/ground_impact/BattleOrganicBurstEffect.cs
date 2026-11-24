using System;
using Godot;

internal enum BattleOrganicBurstEffectKind { Cell, Projectile, Caster, Barrier }

// A transparent carrier for authored material silhouettes. The shader owns
// color, density, self-shadow and light; the player owns committed timing.
internal partial class BattleOrganicBurstEffect : Node2D
{
    private ShaderMaterial _material;
    private BattleOrganicBurstEffectKind _kind;
    private Vector2[] _polygon;
    private float _alpha;

    internal void Configure(BattleOrganicBurstEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 direction, Vector2 mapOrigin, ShaderMaterial material)
    {
        _kind = kind;
        _material = material;
        Material = material;
        Vector4 rect = kind switch
        {
            BattleOrganicBurstEffectKind.Cell => new(-width * .55f, -width * .82f, width * 1.10f, width * .98f),
            BattleOrganicBurstEffectKind.Projectile => new(-width * .32f, -width * .32f, width * .64f, width * .64f),
            BattleOrganicBurstEffectKind.Caster => new(-width * .25f, -width * .25f, width * .50f, width * .50f),
            _ => new(-width * .28f, -width * .54f, width * .56f, width * .70f),
        };
        _polygon = new[] { new Vector2(rect.X, rect.Y + rect.W),
            new Vector2(rect.X + rect.Z, rect.Y + rect.W),
            new Vector2(rect.X + rect.Z, rect.Y), new Vector2(rect.X, rect.Y) };
        material.SetShaderParameter("effect_mode", (float)kind);
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tile_scale", Math.Max(1, tileWidth));
        material.SetShaderParameter("map_origin", mapOrigin);
        material.SetShaderParameter("flow_bias", direction);
        material.SetShaderParameter("carrier_rect", rect);
        material.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("formation", gather);
        _material.SetShaderParameter("travel", travel);
        _material.SetShaderParameter("contact", contact ? impact : 0);
        _material.SetShaderParameter("contact_flash", contact ? MathF.Exp(-impact * 12f) : 0);
        _material.SetShaderParameter("dissipation", fade);
        _alpha = _kind switch
        {
            BattleOrganicBurstEffectKind.Cell or BattleOrganicBurstEffectKind.Barrier => contact ? 1 : 0,
            BattleOrganicBurstEffectKind.Projectile => released && !contact ? Math.Clamp(travel * 5, 0, 1) : 0,
            _ => Math.Clamp(gather * 2, 0, 1) * (released ? 1 - Math.Clamp(travel * 2, 0, 1) : 1),
        };
        _alpha *= 1 - fade;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_polygon != null && _alpha > .001f)
            DrawPolygon(_polygon, new[] { new Color(1, 1, 1, _alpha) });
    }
}
