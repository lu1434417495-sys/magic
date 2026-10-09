using System;
using Godot;

// Soul threads rise from the frozen endpoint ground into a tall open crown,
// then close with a single lock. No gameplay restriction is inferred here.
internal sealed partial class BattleSoulCageEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private ShaderMaterial _material;
    private Polygon2D _carrier;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context;
        _material = material;
        ConfigureCarrier(material);
        material.SetShaderParameter("apparition_texture",
            EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>(
                "res://assets/main/battle/effects/soul_cage_apparition.png"));
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 1031));
        material.SetShaderParameter("origin", context.Origin);
        material.SetShaderParameter("endpoint", context.Endpoint);
        material.SetShaderParameter("endpoint_ground", context.EndpointGround);
        material.SetShaderParameter("direction", context.Direction);
        material.SetShaderParameter("tile_width", context.TileWidth);
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("released", context.Released ? 1f : 0f);
        material.SetShaderParameter("hit", context.Hit ? 1f : 0f);
        material.SetShaderParameter("critical", context.Critical ? 1f : 0f);
        material.SetShaderParameter("blocked", context.Blocked ? 1f : 0f);
        material.SetShaderParameter("shielded", context.Shielded ? 1f : 0f);
    }

    internal override void Seek(BattleUnitSpellEffectFrame frame)
    {
        _material.SetShaderParameter("elapsed", frame.ElapsedSeconds);
        _material.SetShaderParameter("phase", (float)frame.Phase);
        _material.SetShaderParameter("phase_progress", frame.PhaseProgress);
        _material.SetShaderParameter("flight_progress", frame.FlightProgress);
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(_context.Origin.X, _context.Endpoint.X) - w * 1.55f;
        float maxX = Math.Max(_context.Origin.X, _context.Endpoint.X) + w * 1.55f;
        float minY = Math.Min(Math.Min(_context.Origin.Y, _context.Endpoint.Y), _context.EndpointGround.Y)
            - w * 2.05f;
        float maxY = Math.Max(Math.Max(_context.Origin.Y, _context.Endpoint.Y), _context.EndpointGround.Y)
            + w * .95f;
        _carrier ??= new Polygon2D
        {
            Name = "SoulCageVerticalCrownField",
            Color = Colors.White,
            ZIndex = -1,
        };
        if (_carrier.GetParent() == null)
            AddChild(_carrier);
        _carrier.Polygon = new[]
        {
            new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY),
        };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect", new Vector4(minX, minY,
            maxX - minX, maxY - minY));
    }

    internal override void DetachMaterial()
    {
        if (_carrier != null)
            _carrier.Material = null;
    }
}
