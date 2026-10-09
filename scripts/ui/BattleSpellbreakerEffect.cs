using System;
using Godot;

// The target-local inscription is sampled again for its torn halves, so the
// impact reads as one coherent spell being split instead of unrelated debris.
internal sealed partial class BattleSpellbreakerEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private ShaderMaterial _material;
    private Polygon2D _carrier;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context;
        _material = material;
        ConfigureCarrier(material);
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 1021));
        material.SetShaderParameter("origin", context.Origin);
        material.SetShaderParameter("endpoint", context.Endpoint);
        material.SetShaderParameter("inscription_center", ResolveInscriptionCenter(context));
        material.SetShaderParameter("source_ground", context.SourceGround);
        material.SetShaderParameter("endpoint_ground", context.EndpointGround);
        material.SetShaderParameter("direction", context.Direction);
        material.SetShaderParameter("tile_width", context.TileWidth);
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("released", context.Released ? 1f : 0f);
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
        Vector2 inscriptionCenter = ResolveInscriptionCenter(_context);
        float minX = Math.Min(_context.Origin.X, inscriptionCenter.X) - w * 1.34f;
        float maxX = Math.Max(_context.Origin.X, inscriptionCenter.X) + w * 1.34f;
        float minY = Math.Min(_context.Origin.Y, inscriptionCenter.Y) - w * 1.34f;
        float maxY = Math.Max(_context.Origin.Y, inscriptionCenter.Y) + w * 1.34f;
        _carrier ??= new Polygon2D { Name = "SpellbreakerInscriptionVolume", Color = Colors.White, ZIndex = -1 };
        if (_carrier.GetParent() == null)
            AddChild(_carrier);
        _carrier.Polygon = new[] { new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY) };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect", new Vector4(minX, minY, maxX - minX, maxY - minY));
    }

    private static Vector2 ResolveInscriptionCenter(BattleUnitSpellEffectContext context)
    {
        if (!context.Released)
            return context.Origin;
        return context.Endpoint;
    }

    internal override void DetachMaterial()
    {
        if (_carrier != null)
            _carrier.Material = null;
    }
}
