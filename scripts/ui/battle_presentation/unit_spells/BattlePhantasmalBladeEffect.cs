using System;
using Godot;

// Two hollow decoys feint beside the committed endpoint and dissolve before
// the opposite true blade performs the single close curved cut.
internal sealed partial class BattlePhantasmalBladeEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private ShaderMaterial _material;
    private Polygon2D _carrier;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context;
        _material = material;
        ConfigureCarrier(material);
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 1019));
        material.SetShaderParameter("origin", context.Origin);
        material.SetShaderParameter("endpoint", context.Endpoint);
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
        float minX = Math.Min(Math.Min(_context.Origin.X, _context.Endpoint.X),
            Math.Min(_context.SourceGround.X, _context.EndpointGround.X)) - w * 1.35f;
        float maxX = Math.Max(Math.Max(_context.Origin.X, _context.Endpoint.X),
            Math.Max(_context.SourceGround.X, _context.EndpointGround.X)) + w * 1.35f;
        float minY = Math.Min(Math.Min(_context.Origin.Y, _context.Endpoint.Y),
            Math.Min(_context.SourceGround.Y, _context.EndpointGround.Y)) - w * 1.35f;
        float maxY = Math.Max(Math.Max(_context.Origin.Y, _context.Endpoint.Y),
            Math.Max(_context.SourceGround.Y, _context.EndpointGround.Y)) + w * 1.35f;
        _carrier ??= new Polygon2D
        {
            Name = "PhantasmalBladeLocalCutField",
            Color = Colors.White,
            ZIndex = -1,
        };
        if (_carrier.GetParent() == null)
            AddChild(_carrier);
        _carrier.Polygon = new[] { new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY) };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect", new Vector4(minX, minY, maxX - minX, maxY - minY));
    }

    internal override void DetachMaterial()
    {
        if (_carrier != null)
            _carrier.Material = null;
    }
}
