using System;
using Godot;

// Two uneven ice chains travel independently, then become broad body clamps.
// The low blue diamond is a transient cast shadow and owns no terrain state.
internal sealed partial class BattleCryoLockEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;
    private Polygon2D _carrier;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context;
        _material = material;
        ConfigureCarrier(material, .72f, .70f);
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
                DrawCharge(_frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Flight:
                DrawChains(_frame.FlightProgress, 1, w);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                DrawChains(1, 1 - _frame.RecoveryProgress * .58f, w);
                if (_context.Blocked) DrawBarrierBreak(_frame.PhaseProgress, w);
                else DrawClamp(_context.Aim, _context.TargetGround, _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Miss:
                DrawChains(1, 1 - _frame.PhaseProgress, w);
                DrawOpenHooks(_context.Endpoint, 1 - _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawCharge(1 - _frame.PhaseProgress, w);
                break;
        }
    }

    private void DrawCharge(float p, float w)
    {
        float alpha = Smooth(p);
        for (int side = -1; side <= 1; side += 2)
        {
            float angle = side * (.55f + p * .44f);
            Vector2 hook = _context.Origin + Vector2.FromAngle(angle) * w * (.10f + .08f * p);
            DrawArc(hook, w * .065f, angle - 1.8f, angle + .35f, 12,
                new Color(.45f, .95f, 1.30f, alpha * .82f), Math.Max(1, w * .012f), true);
        }
        DrawCircle(_context.Origin, w * (.018f + .012f * p),
            new Color(.88f, 1.18f, 1.35f, alpha));
    }

    private void DrawChains(float progress, float alpha, float w)
    {
        float reach = Smooth(progress);
        Vector2 normal = _context.Direction.Orthogonal();
        Vector2 end = _context.Origin.Lerp(_context.Endpoint, reach);
        for (int strand = -1; strand <= 1; strand += 2)
        {
            var points = new Vector2[15];
            for (int i = 0; i < points.Length; i++)
            {
                float t = i / (points.Length - 1f);
                float wave = MathF.Sin(t * MathF.Tau * 3.2f + strand * 1.4f
                    - _frame.ElapsedSeconds * 8.0f) * w * .025f;
                points[i] = _context.Origin.Lerp(end, t)
                    + normal * (strand * w * .030f + wave * (1 - t * .55f));
            }
            DrawPolyline(points, strand < 0
                ? new Color(.18f, .62f, 1.12f, alpha * .74f)
                : new Color(.64f, 1.08f, 1.34f, alpha * .78f),
                Math.Max(1, w * .013f), true);
            for (int link = 2; link < points.Length - 1; link += 2)
                DrawArc(points[link], w * .025f, 0, MathF.Tau, 8,
                    new Color(.82f, 1.22f, 1.42f, alpha * .66f), Math.Max(1, w * .006f), true);
        }
    }

    private void DrawClamp(Vector2 center, Vector2 ground, float p, float w)
    {
        float fade = 1 - Smooth(p);
        float close = 1 - MathF.Exp(-8 * Math.Max(.02f, 1 - p));
        Vector2 shadowCenter = ground;
        DrawColoredPolygon(new[] { shadowCenter + new Vector2(-w * .26f, 0),
            shadowCenter + new Vector2(0, -w * .07f), shadowCenter + new Vector2(w * .26f, 0),
            shadowCenter + new Vector2(0, w * .07f) },
            new Color(.02f, .18f, .36f, fade * .38f));
        for (int band = 0; band < 3; band++)
        {
            float y = (band - 1) * w * .14f;
            float radius = w * (.29f - band * .025f) * (1.16f - close * .16f);
            DrawArc(center + new Vector2(0, y), radius, .10f, MathF.PI - .10f, 24,
                new Color(.22f, .73f, 1.20f, fade * .72f), Math.Max(1, w * .024f), true);
            DrawArc(center + new Vector2(0, y), radius, MathF.PI + .10f, MathF.Tau - .10f, 24,
                new Color(.72f, 1.14f, 1.38f, fade * .78f), Math.Max(1, w * .013f), true);
        }
        DrawOpenHooks(center, fade, w);
    }

    private void DrawOpenHooks(Vector2 center, float alpha, float w)
    {
        Vector2 normal = _context.Direction.Orthogonal();
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 root = center + normal * side * w * .18f;
            DrawPolyline(new[] { root - _context.Direction * w * .08f, root,
                root - normal * side * w * .08f + _context.Direction * w * .06f },
                new Color(.70f, 1.10f, 1.35f, alpha * .78f), Math.Max(1, w * .014f), true);
        }
    }

    private void DrawBarrierBreak(float p, float w)
    {
        float alpha = 1 - Smooth(p);
        for (int i = 0; i < 9; i++)
        {
            float angle = i * 2.399963f + .3f;
            Vector2 ray = Vector2.FromAngle(angle);
            Vector2 at = _context.Endpoint + ray * w * (.05f + p * (.10f + i % 3 * .025f));
            DrawLine(at, at + ray.Rotated(.48f) * w * .045f,
                new Color(.57f, .95f, 1.26f, alpha * .78f), Math.Max(1, w * .008f), true);
        }
    }

    private void ConfigureCarrier(ShaderMaterial material, float horizontalPad, float verticalPad)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(_context.Origin.X, _context.Endpoint.X) - w * horizontalPad;
        float maxX = Math.Max(_context.Origin.X, _context.Endpoint.X) + w * horizontalPad;
        float minY = Math.Min(_context.Origin.Y, _context.Endpoint.Y) - w * verticalPad;
        float maxY = Math.Max(_context.Origin.Y, _context.Endpoint.Y) + w * verticalPad;
        Vector4 rect = new(minX, minY, maxX - minX, maxY - minY);
        _carrier ??= new Polygon2D { Name = "CryoLockRefraction", Color = Colors.White, ZIndex = -1 };
        if (_carrier.GetParent() == null) AddChild(_carrier);
        _carrier.Polygon = new[] { new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY) };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect", rect);
    }

    internal override void DetachMaterial()
    {
        if (_carrier != null) _carrier.Material = null;
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }
}
