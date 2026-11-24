using System;
using Godot;

// Independent translucent splinters gather into a compact drilling cluster,
// then keep their separate silhouettes as they scatter through the contact.
internal sealed partial class BattleShatterLanceEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;
    private Polygon2D _carrier;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context;
        _material = material;
        Material = null;
        ConfigureCarrier(material);
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 983));
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("tile_width", context.TileWidth);
        material.SetShaderParameter("direction", context.Direction);
        material.SetShaderParameter("origin", context.Origin);
        material.SetShaderParameter("aim", context.Aim);
        material.SetShaderParameter("endpoint", context.Endpoint);
        material.SetShaderParameter("hit", context.Hit ? 1f : 0f);
        material.SetShaderParameter("blocked", context.Blocked ? 1f : 0f);
        material.SetShaderParameter("shielded", context.Shielded ? 1f : 0f);
        material.SetShaderParameter("critical", context.Critical ? 1f : 0f);
    }

    internal override void Seek(BattleUnitSpellEffectFrame frame)
    {
        _frame = frame;
        _material.SetShaderParameter("elapsed", frame.ElapsedSeconds);
        _material.SetShaderParameter("phase", (float)frame.Phase);
        _material.SetShaderParameter("phase_progress", frame.PhaseProgress);
        UpdateMaterialPose(frame);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = _context.TileWidth;
        switch (_frame.Phase)
        {
            case BattleUnitSpellEffectPhase.Charge:
                DrawDust(_context.Origin, _frame.PhaseProgress,
                    MathF.Sin(MathF.PI * Smooth(_frame.PhaseProgress)), w, 8);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                DrawDust(_context.Blocked ? _context.Endpoint : _context.Aim,
                    _frame.PhaseProgress, 1 - Smooth(_frame.PhaseProgress), w,
                    _context.Critical ? 14 : 10);
                break;
            case BattleUnitSpellEffectPhase.Miss:
                Vector2 miss = _context.Endpoint + _context.Direction * w
                    * Smooth(_frame.PhaseProgress) * .58f;
                DrawDust(miss, _frame.PhaseProgress, 1 - Smooth(_frame.PhaseProgress), w, 7);
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawDust(_context.Origin, _frame.PhaseProgress,
                    1 - Smooth(_frame.PhaseProgress), w, 9);
                break;
        }
    }

    private void UpdateMaterialPose(BattleUnitSpellEffectFrame frame)
    {
        float w = _context.TileWidth;
        float p = Smooth(frame.PhaseProgress);
        Vector2 normal = _context.Direction.Orthogonal();
        Vector2 center;
        Vector2 ground;
        float assembly;
        float scatter;
        float clusterAlpha;
        float dustAlpha;
        float impactStrength = 0;

        switch (frame.Phase)
        {
            case BattleUnitSpellEffectPhase.Charge:
                center = _context.Origin;
                ground = _context.SourceGround;
                assembly = p;
                scatter = 0;
                clusterAlpha = p * .92f;
                dustAlpha = p * .54f;
                break;

            case BattleUnitSpellEffectPhase.Flight:
                float travel = Smooth(frame.FlightProgress);
                center = _context.Origin.Lerp(_context.Endpoint, travel)
                    + normal * MathF.Sin(frame.FlightProgress * MathF.Tau * 2.6f) * w * .032f;
                ground = _context.SourceGround.Lerp(_context.EndpointGround, travel);
                assembly = 1;
                scatter = 0;
                clusterAlpha = .96f;
                dustAlpha = .60f;
                break;

            case BattleUnitSpellEffectPhase.Impact:
                center = _context.Blocked ? _context.Endpoint : _context.Aim;
                ground = _context.Blocked ? _context.EndpointGround : _context.TargetGround;
                assembly = 1;
                scatter = p;
                clusterAlpha = 1 - Smooth(Math.Clamp((p - .12f) / .88f, 0, 1));
                dustAlpha = 1 - Smooth(Math.Clamp((p - .28f) / .72f, 0, 1));
                impactStrength = Smooth(Math.Clamp(p / .09f, 0, 1)) * (1 - Smooth(p));
                break;

            case BattleUnitSpellEffectPhase.Miss:
                center = _context.Endpoint + _context.Direction * w * p * .58f
                    + normal * MathF.Sin(p * MathF.Tau * 1.2f) * w * .026f;
                ground = _context.EndpointGround + _context.Direction * w * p * .58f;
                assembly = 1;
                scatter = .08f + p * .24f;
                clusterAlpha = 1 - Smooth(Math.Clamp((p - .22f) / .78f, 0, 1));
                dustAlpha = (1 - Smooth(Math.Clamp((p - .18f) / .82f, 0, 1))) * .52f;
                break;

            default:
                center = _context.Origin + Vector2.Down * w * p * .08f;
                ground = _context.SourceGround + Vector2.Down * w * p * .04f;
                assembly = 1 - p;
                scatter = .10f + p * .72f;
                clusterAlpha = 1 - p;
                dustAlpha = (1 - Smooth(Math.Clamp((p - .14f) / .86f, 0, 1))) * .62f;
                break;
        }

        _material.SetShaderParameter("cluster_center", center);
        _material.SetShaderParameter("ground_center", ground);
        _material.SetShaderParameter("assembly", assembly);
        _material.SetShaderParameter("scatter", scatter);
        _material.SetShaderParameter("cluster_alpha", clusterAlpha);
        _material.SetShaderParameter("dust_alpha", dustAlpha);
        _material.SetShaderParameter("impact_strength", impactStrength);
    }

    private void DrawDust(Vector2 center, float progress, float alpha, float w, int count)
    {
        float p = Smooth(progress);
        for (int i = 0; i < count; i++)
        {
            float angle = i * 2.399963f + .27f;
            Vector2 ray = Vector2.FromAngle(angle);
            Vector2 at = center + ray * w * (.04f + p * (.11f + (i % 4) * .027f));
            DrawCircle(at, w * (.005f + (i % 3) * .0025f),
                new Color(.30f, .70f, .91f, alpha * (.10f + (i % 2) * .035f)));
        }
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(Math.Min(_context.Origin.X, _context.Aim.X), Math.Min(_context.Endpoint.X,
            Math.Min(_context.SourceGround.X, Math.Min(_context.TargetGround.X, _context.EndpointGround.X)))) - w * 2.2f;
        float maxX = Math.Max(Math.Max(_context.Origin.X, _context.Aim.X), Math.Max(_context.Endpoint.X,
            Math.Max(_context.SourceGround.X, Math.Max(_context.TargetGround.X, _context.EndpointGround.X)))) + w * 2.2f;
        float minY = Math.Min(Math.Min(_context.Origin.Y, _context.Aim.Y), Math.Min(_context.Endpoint.Y,
            Math.Min(_context.SourceGround.Y, Math.Min(_context.TargetGround.Y, _context.EndpointGround.Y)))) - w * 2.2f;
        float maxY = Math.Max(Math.Max(_context.Origin.Y, _context.Aim.Y), Math.Max(_context.Endpoint.Y,
            Math.Max(_context.SourceGround.Y, Math.Max(_context.TargetGround.Y, _context.EndpointGround.Y)))) + w * 2.2f;
        _carrier ??= new Polygon2D { Name = "ShatterLanceVolume", Color = Colors.White, ZIndex = -1 };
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

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }
}
