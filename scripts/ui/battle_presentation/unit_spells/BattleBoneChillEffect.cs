using System;
using Godot;

// Two oversized skeletal talons rise from grave mist around the committed
// endpoint. Their articulated fingers close at contact without covering the
// target's torso or the result caption.
internal sealed partial class BattleBoneChillEffect : BattleUnitSpellEffect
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
        material.SetShaderParameter("endpoint", context.Endpoint);
        material.SetShaderParameter("source_ground", context.SourceGround);
        material.SetShaderParameter("endpoint_ground", context.EndpointGround);
        material.SetShaderParameter("direction", context.Direction);
        material.SetShaderParameter("tile_width", context.TileWidth);
        Texture2D apparition = EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>(
            "res://assets/main/battle/effects/bone_chill_apparition.png");
        material.SetShaderParameter("apparition_texture", apparition);
        material.SetShaderParameter("apparition_texel", new Vector2(
            1f / Math.Max(1, apparition.GetWidth()), 1f / Math.Max(1, apparition.GetHeight())));
        material.SetShaderParameter("tint",
            new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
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
        _material.SetShaderParameter("charge_progress", frame.ChargeProgress);
        _material.SetShaderParameter("flight_progress", frame.FlightProgress);
        _material.SetShaderParameter("recovery_progress", frame.RecoveryProgress);
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(_context.Origin.X, _context.Endpoint.X) - w * 1.42f;
        float maxX = Math.Max(_context.Origin.X, _context.Endpoint.X) + w * 1.42f;
        float minY = Math.Min(_context.Origin.Y, _context.Endpoint.Y) - w * 1.48f;
        float maxY = Math.Max(_context.SourceGround.Y, _context.EndpointGround.Y) + w * .84f;
        _carrier ??= new Polygon2D
        {
            Name = "BoneChillTalonsField",
            Color = Colors.White,
            ZIndex = -1,
        };
        if (_carrier.GetParent() == null)
            AddChild(_carrier);
        _carrier.Polygon = new[] { new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY) };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect",
            new Vector4(minX, minY, maxX - minX, maxY - minY));
    }

    internal override void DetachMaterial()
    {
        if (_carrier != null)
            _carrier.Material = null;
    }
}
