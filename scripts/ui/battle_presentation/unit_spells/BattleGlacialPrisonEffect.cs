using System;
using Godot;

// A needle trace reaches the target, then tall asymmetric panels close in a
// deliberate sequence. The one committed contact fractures them into mist.
internal sealed partial class BattleGlacialPrisonEffect : BattleUnitSpellEffect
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
        material.SetShaderParameter("critical", context.Critical ? 1f : 0f);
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
                DrawNeedleHalo(_context.Origin, _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Flight:
                DrawNeedleTrail(_frame.FlightProgress, 1, w);
                if (_context.Hit && !_context.Blocked)
                    DrawClosingPanels(_context.Aim, _context.TargetGround,
                        _frame.FlightProgress, 1, w);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                if (_context.Blocked)
                {
                    DrawNeedleTrail(1, 1 - _frame.RecoveryProgress, w);
                    DrawBarrierShards(_context.Endpoint, _frame.PhaseProgress, w);
                }
                else
                {
                    DrawClosingPanels(_context.Aim, _context.TargetGround,
                        1, 1 - _frame.RecoveryProgress * .35f, w);
                    DrawFractureMist(_context.Aim, _frame.PhaseProgress, w);
                }
                break;
            case BattleUnitSpellEffectPhase.Miss:
                DrawNeedleTrail(1, 1 - _frame.PhaseProgress, w);
                DrawBarrierShards(_context.Endpoint, _frame.PhaseProgress, w * .70f);
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawNeedleHalo(_context.Origin, 1 - _frame.PhaseProgress, w);
                break;
        }
    }

    private void DrawNeedleHalo(Vector2 center, float p, float w)
    {
        float alpha = Smooth(p);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.Tau / 8 + p * .42f;
            Vector2 radial = Vector2.FromAngle(angle);
            Vector2 root = center + radial * w * (.07f + .08f * p);
            Vector2 tip = root + radial * w * (.055f + .025f * (i % 3));
            DrawLine(root, tip, new Color(.68f, 1.10f, 1.38f, alpha * .84f),
                Math.Max(1, w * .008f), true);
        }
        DrawCircle(center, w * .018f, new Color(.92f, 1.25f, 1.42f, alpha));
    }

    private void DrawNeedleTrail(float progress, float alpha, float w)
    {
        float reach = Smooth(progress);
        Vector2 end = _context.Origin.Lerp(_context.Endpoint, reach);
        Vector2 normal = _context.Direction.Orthogonal();
        DrawLine(_context.Origin, end, new Color(.34f, .82f, 1.25f, alpha * .58f),
            Math.Max(1, w * .008f), true);
        for (int i = 1; i < 10; i++)
        {
            float t = i / 10f;
            if (t > reach) break;
            Vector2 center = _context.Origin.Lerp(_context.Endpoint, t);
            float side = i % 2 == 0 ? 1 : -1;
            Vector2 root = center + normal * side * w * .018f;
            Vector2 tip = root - _context.Direction * w * .055f
                + normal * side * w * (.040f + (i % 3) * .010f);
            DrawLine(root, tip, new Color(.72f, 1.12f, 1.38f, alpha * .70f),
                Math.Max(1, w * .007f), true);
        }
    }

    private void DrawClosingPanels(Vector2 center, Vector2 ground, float progress, float alpha, float w)
    {
        float overall = Smooth(Math.Clamp((progress - .50f) / .50f, 0, 1));
        DrawColoredPolygon(new[] { ground + new Vector2(-w * .31f, 0), ground + new Vector2(0, -w * .07f),
            ground + new Vector2(w * .31f, 0), ground + new Vector2(0, w * .06f) },
            new Color(.025f, .20f, .38f, alpha * overall * .44f));
        for (int panel = 0; panel < 5; panel++)
        {
            float local = Smooth(Math.Clamp((overall * 1.70f - panel * .18f), 0, 1));
            if (local <= .001f) continue;
            float side = panel % 2 == 0 ? -1 : 1;
            float lane = (panel - 2) * w * .115f;
            float height = w * (.43f + (panel % 3) * .075f) * local;
            float close = lane * (1 - local * .44f);
            Vector2 baseAt = ground + new Vector2(close, 0);
            var facet = new[] { baseAt + new Vector2(-w * .075f, 0),
                baseAt + new Vector2(-w * .045f + side * w * .025f, -height * .72f),
                baseAt + new Vector2(side * w * .018f, -height),
                baseAt + new Vector2(w * .070f, -height * .18f) };
            Color fill = panel % 2 == 0 ? new Color(.10f, .51f, .83f, alpha * local * .50f)
                : new Color(.45f, .91f, 1.18f, alpha * local * .44f);
            DrawColoredPolygon(facet, fill);
            DrawPolyline(new[] { facet[0], facet[1], facet[2], facet[3], facet[0] },
                new Color(.76f, 1.18f, 1.40f, alpha * local * .78f),
                Math.Max(1, w * .008f), true);
            DrawLine(facet[0].Lerp(facet[3], .45f), facet[2].Lerp(facet[1], .38f),
                new Color(.82f, 1.24f, 1.45f, alpha * local * .34f), Math.Max(1, w * .005f), true);
        }
    }

    private void DrawFractureMist(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        int shardCount = _context.Critical ? 15 : 11;
        for (int i = 0; i < shardCount; i++)
        {
            float angle = i * 2.399963f + .24f;
            Vector2 ray = Vector2.FromAngle(angle);
            Vector2 at = center + ray * w * (.08f + p * (.12f + (i % 4) * .028f));
            float r = w * (.013f + (i % 3) * .006f);
            DrawColoredPolygon(new[] { at + ray * r * 1.8f,
                at + ray.Rotated(2.25f) * r, at + ray.Rotated(-2.1f) * r },
                new Color(.58f, 1.04f, 1.34f, alpha * .76f));
        }
        for (int cloud = 0; cloud < 9; cloud++)
        {
            float angle = cloud * MathF.Tau / 9 + _frame.ElapsedSeconds * .35f;
            Vector2 at = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .42f)
                * w * (.10f + p * .24f);
            DrawCircle(at, w * (.025f + (cloud % 3) * .009f),
                new Color(.62f, .90f, 1.08f, alpha * .20f));
        }
    }

    private void DrawBarrierShards(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        Vector2 normal = _context.Direction.Orthogonal();
        for (int i = -4; i <= 4; i++)
        {
            Vector2 root = center + normal * i * w * .045f;
            Vector2 tip = root - _context.Direction * w * (.08f + Math.Abs(i) * .018f)
                + Vector2.Up * w * (.025f + (i & 1) * .02f);
            DrawLine(root, tip, new Color(.68f, 1.08f, 1.36f, alpha * .76f),
                Math.Max(1, w * .009f), true);
        }
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(_context.Origin.X, _context.Endpoint.X) - w * .72f;
        float maxX = Math.Max(_context.Origin.X, _context.Endpoint.X) + w * .72f;
        float minY = Math.Min(_context.Origin.Y, _context.Endpoint.Y) - w * .82f;
        float maxY = Math.Max(_context.Origin.Y, _context.Endpoint.Y) + w * .68f;
        _carrier ??= new Polygon2D { Name = "GlacialPrisonRefraction", Color = Colors.White, ZIndex = -1 };
        if (_carrier.GetParent() == null) AddChild(_carrier);
        _carrier.Polygon = new[] { new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY) };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect", new Vector4(minX, minY, maxX - minX, maxY - minY));
    }

    internal override void DetachMaterial() { if (_carrier != null) _carrier.Material = null; }
    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
}
