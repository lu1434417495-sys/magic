using System;
using Godot;

// Memory fragments condense around the frozen head anchor and pinch inward.
// The shared player owns the one contact, including barrier and missed endpoints.
internal sealed partial class BattleMemorySpikeEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private ShaderMaterial _material;
    private Polygon2D _carrier;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context;
        _material = material;
        ConfigureCarrier(material);
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 1013));
        material.SetShaderParameter("origin", context.Origin);
        material.SetShaderParameter("endpoint", VisualEndpoint());
        material.SetShaderParameter("tile_width", context.TileWidth);
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("critical", context.Critical ? 1f : 0f);
        material.SetShaderParameter("blocked", context.Blocked ? 1f : 0f);
        material.SetShaderParameter("shielded", context.Shielded ? 1f : 0f);
        material.SetShaderParameter("released", context.Released ? 1f : 0f);
    }

    internal override void Seek(BattleUnitSpellEffectFrame frame)
    {
        _material.SetShaderParameter("elapsed", frame.ElapsedSeconds);
        _material.SetShaderParameter("phase", (float)frame.Phase);
        _material.SetShaderParameter("phase_progress", frame.PhaseProgress);
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        Vector2 endpoint = VisualEndpoint();
        float minX = Math.Min(_context.Origin.X, endpoint.X) - w;
        float maxX = Math.Max(_context.Origin.X, endpoint.X) + w;
        float minY = Math.Min(_context.Origin.Y, endpoint.Y) - w;
        float maxY = Math.Max(_context.Origin.Y, endpoint.Y) + w;
        _carrier ??= new Polygon2D
        {
            Name = "MemorySpikeInwardFragments",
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

    // Head height follows frozen map projections, independently of material scale.
    // A miss retains the whole committed overshoot; a barrier keeps its actual point.
    private Vector2 VisualEndpoint() => _context.Blocked
        ? _context.Endpoint
        : _context.Endpoint + Vector2.Up
            * Math.Abs(_context.TargetGround.Y - _context.Aim.Y) * .78f;
}
