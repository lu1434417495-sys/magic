using System;
using Godot;

// Braided translucent strands tighten into knots and pressure rings. The
// target token is never translated: the committed mechanic applies a mark.
internal sealed partial class BattleEtherPullEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;
    private Polygon2D _carrier;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context; _material = material; ConfigureCarrier(material);
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 997));
        material.SetShaderParameter("origin", context.Origin);
        material.SetShaderParameter("aim", context.Aim);
        material.SetShaderParameter("endpoint", context.Endpoint);
        material.SetShaderParameter("tile_width", context.TileWidth);
        material.SetShaderParameter("direction", context.Direction);
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("hit", context.Hit ? 1f : 0f);
        material.SetShaderParameter("blocked", context.Blocked ? 1f : 0f);
        material.SetShaderParameter("shielded", context.Shielded ? 1f : 0f);
    }

    internal override void Seek(BattleUnitSpellEffectFrame frame)
    {
        _frame = frame;
        _material.SetShaderParameter("elapsed", frame.ElapsedSeconds);
        _material.SetShaderParameter("phase", (float)frame.Phase);
        _material.SetShaderParameter("phase_progress", frame.PhaseProgress);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = _context.TileWidth;
        switch (_frame.Phase)
        {
            case BattleUnitSpellEffectPhase.Charge:
                DrawSpool(_context.Origin, _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Flight:
                DrawBraid(_frame.FlightProgress, 1, w);
                DrawSpool(_context.Origin, 1, w * .72f);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                DrawBraid(1, 1 - _frame.RecoveryProgress * .72f, w);
                if (_context.Blocked) DrawFold(_context.Endpoint, _frame.PhaseProgress, w);
                else
                {
                    DrawKnots(_context.Aim, _frame.PhaseProgress, w);
                    DrawPressure(_context.Aim, _frame.PhaseProgress, w);
                }
                break;
            case BattleUnitSpellEffectPhase.Miss:
                DrawBraid(1, 1 - _frame.PhaseProgress, w);
                DrawPressure(_context.Endpoint, _frame.PhaseProgress, w * .70f);
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawSpool(_context.Origin, 1 - _frame.PhaseProgress, w);
                break;
        }
    }

    private void DrawSpool(Vector2 center, float p, float w)
    {
        float alpha = Smooth(p);
        for (int loop = 0; loop < 3; loop++)
        {
            float radius = w * (.055f + loop * .038f) * (1.25f - p * .25f);
            float phase = _frame.ElapsedSeconds * (2.4f + loop * .42f) + loop * 2.09f;
            DrawArc(center + Vector2.FromAngle(phase) * w * .018f, radius,
                phase, phase + MathF.PI * 1.56f, 20,
                loop == 1 ? new Color(.44f, .88f, 1.28f, alpha * .72f)
                    : new Color(.62f, .34f, 1.20f, alpha * .62f),
                Math.Max(1, w * .008f), true);
        }
        DrawCircle(center, w * .016f, new Color(.83f, 1.10f, 1.35f, alpha));
    }

    private void DrawBraid(float progress, float alpha, float w)
    {
        float reach = Smooth(progress);
        Vector2 end = _context.Origin.Lerp(_context.Endpoint, reach);
        Vector2 normal = _context.Direction.Orthogonal();
        for (int strand = 0; strand < 3; strand++)
        {
            var points = new Vector2[19];
            float offset = strand * MathF.Tau / 3;
            for (int i = 0; i < points.Length; i++)
            {
                float t = i / (points.Length - 1f);
                float wave = MathF.Sin(t * MathF.Tau * 4.0f - _frame.ElapsedSeconds * 8.5f + offset);
                points[i] = _context.Origin.Lerp(end, t) + normal * wave * w * .034f
                    * MathF.Sin(t * MathF.PI);
            }
            DrawPolyline(points, strand == 0 ? new Color(.37f, .86f, 1.34f, alpha * .62f)
                : new Color(.65f, .34f, 1.24f, alpha * .54f), Math.Max(1, w * .009f), true);
        }
    }

    private void DrawKnots(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        for (int knot = 0; knot < 3; knot++)
        {
            float radius = w * (.11f + knot * .035f) * (1 - p * .22f);
            float spin = _frame.ElapsedSeconds * (knot % 2 == 0 ? 2.6f : -2.2f) + knot;
            Vector2 scale = new(1, .46f);
            var points = new Vector2[25];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i / (points.Length - 1f) * MathF.Tau + spin;
                float lobe = 1 + .16f * MathF.Sin(angle * 3 + knot);
                points[i] = center + Vector2.FromAngle(angle) * scale * radius * lobe;
            }
            DrawPolyline(points, knot == 1 ? new Color(.40f, .92f, 1.35f, alpha * .72f)
                : new Color(.70f, .38f, 1.25f, alpha * .64f), Math.Max(1, w * .010f), true);
        }
    }

    private void DrawPressure(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        for (int ring = 0; ring < 3; ring++)
        {
            float local = Math.Clamp(p * 1.9f - ring * .22f, 0, 1);
            DrawArc(center, w * (.08f + local * (.17f + ring * .035f)), 0, MathF.Tau, 36,
                new Color(.62f, .88f, 1.28f, alpha * (1 - local) * .55f),
                Math.Max(1, w * .007f), true);
        }
    }

    private void DrawFold(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        Vector2 normal = _context.Direction.Orthogonal();
        for (int i = -3; i <= 3; i++)
        {
            Vector2 root = center + normal * i * w * .055f;
            DrawLine(root, root - _context.Direction * w * (.12f + Math.Abs(i) * .025f),
                new Color(.52f, .69f, 1.28f, alpha * .70f), Math.Max(1, w * .010f), true);
        }
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(_context.Origin.X, _context.Endpoint.X) - w * .66f;
        float maxX = Math.Max(_context.Origin.X, _context.Endpoint.X) + w * .66f;
        float minY = Math.Min(_context.Origin.Y, _context.Endpoint.Y) - w * .62f;
        float maxY = Math.Max(_context.Origin.Y, _context.Endpoint.Y) + w * .62f;
        _carrier ??= new Polygon2D { Name = "EtherPullVolume", Color = Colors.White, ZIndex = -1 };
        if (_carrier.GetParent() == null) AddChild(_carrier);
        _carrier.Polygon = new[] { new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY) };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect", new Vector4(minX, minY, maxX - minX, maxY - minY));
    }

    internal override void DetachMaterial() { if (_carrier != null) _carrier.Material = null; }
    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
}
