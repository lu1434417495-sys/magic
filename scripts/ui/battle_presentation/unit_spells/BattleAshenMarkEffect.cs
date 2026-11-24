using System;
using Godot;

// Two hot stamp halves close around the target before the committed contact
// opens ember fissures. A miss carries the open stamp beyond the target.
internal sealed partial class BattleAshenMarkEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context;
        _material = material;
        Material = material;
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 997));
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("tile_width", context.TileWidth);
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
                DrawGather(_context.Origin, _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Flight:
                DrawClosingStamp(_context.Aim.Lerp(_context.Endpoint, _frame.FlightProgress),
                    _frame.PhaseProgress, w, 1);
                DrawThread(_context.Origin, _context.Endpoint, _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                DrawClosingStamp(_context.Endpoint, 1, w, 1 - _frame.PhaseProgress * .52f);
                DrawFissures(_context.Endpoint, _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Miss:
                DrawClosingStamp(_context.Endpoint + _context.Direction * w * _frame.PhaseProgress * .32f,
                    .72f, w, 1 - _frame.PhaseProgress);
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawGather(_context.Origin, 1, w * (1 - _frame.PhaseProgress * .35f));
                break;
        }
    }

    private void DrawGather(Vector2 center, float p, float w)
    {
        float alpha = MathF.Sin(Math.Min(1, p) * MathF.PI * .5f);
        float radius = w * (.24f - .11f * p);
        for (int i = 0; i < 7; i++)
        {
            float angle = i * MathF.Tau / 7 + p * .85f;
            Vector2 at = center + Vector2.FromAngle(angle) * radius;
            DrawCircle(at, w * (.012f + (i % 3) * .004f), new Color(1.12f, .34f, .05f, alpha * .76f));
        }
        DrawArc(center, radius, -.65f, MathF.PI + .32f, 22,
            new Color(.34f, .055f, .025f, alpha * .75f), Math.Max(1, w * .018f), true);
        DrawArc(center, radius * .68f, MathF.PI - .42f, MathF.Tau + .55f, 18,
            new Color(1.35f, .48f, .07f, alpha), Math.Max(1, w * .009f), true);
    }

    private void DrawClosingStamp(Vector2 center, float p, float w, float alpha)
    {
        float close = Smooth(Math.Clamp(p, 0, 1));
        float gap = w * (.34f * (1 - close) + .035f);
        float radius = w * .24f;
        Color coal = new(.14f, .025f, .018f, alpha * .88f);
        Color ember = _context.Shielded ? new Color(.62f, .86f, 1.25f, alpha)
            : new Color(1.35f, .28f, .035f, alpha);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 half = center + Vector2.Right * gap * side;
            float start = side < 0 ? -1.58f : 1.58f;
            float end = side < 0 ? 1.58f : 4.72f;
            DrawArc(half, radius, start, end, 18, coal, Math.Max(2, w * .07f), true);
            DrawArc(half, radius, start, end, 18, ember, Math.Max(1, w * .017f), true);
            Vector2 barb = half + Vector2.Up * radius * .74f;
            DrawPolyline(new[] { barb, barb + new Vector2(-side * w * .11f, w * .06f),
                barb + new Vector2(0, w * .13f) }, ember, Math.Max(1, w * .012f), true);
        }
        if (close > .72f)
        {
            float pulse = (close - .72f) / .28f;
            DrawDiamond(center, w * (.10f + pulse * .045f), coal, ember);
        }
    }

    private void DrawDiamond(Vector2 center, float r, Color fill, Color edge)
    {
        var points = new[] { center + Vector2.Up * r, center + Vector2.Right * r * .72f,
            center + Vector2.Down * r, center + Vector2.Left * r * .72f };
        DrawColoredPolygon(points, fill);
        DrawPolyline(new[] { points[0], points[1], points[2], points[3], points[0] },
            edge, Math.Max(1, _context.TileWidth * .012f), true);
    }

    private void DrawThread(Vector2 from, Vector2 to, float p, float w)
    {
        Vector2 end = from.Lerp(to, Smooth(p));
        Vector2 normal = _context.Direction.Orthogonal();
        var points = new Vector2[7];
        for (int i = 0; i < points.Length; i++)
        {
            float t = i / (float)(points.Length - 1);
            points[i] = from.Lerp(end, t) + normal * MathF.Sin(t * MathF.PI * 3 + p * 4) * w * .028f;
        }
        DrawPolyline(points, new Color(.72f, .12f, .025f, .42f * (1 - p * .35f)),
            Math.Max(1, w * .01f), true);
    }

    private void DrawFissures(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        int count = _context.Critical ? 9 : 7;
        for (int i = 0; i < count; i++)
        {
            float angle = i * 2.399963f + .28f;
            Vector2 ray = Vector2.FromAngle(angle);
            Vector2 bend = ray.Rotated((i % 2 == 0 ? 1 : -1) * .24f);
            float length = w * (.16f + (i % 3) * .045f) * Math.Min(1, p * 4.2f);
            Vector2 mid = center + ray * length * .48f;
            Vector2 end = mid + bend * length * .52f;
            DrawPolyline(new[] { center, mid, end }, new Color(1.45f, .42f, .035f, alpha),
                Math.Max(1, w * .014f), true);
            DrawCircle(end, w * .012f, new Color(1.65f, .72f, .12f, alpha * .82f));
        }
    }

    private static float Smooth(float v) => v * v * (3 - 2 * v);
}
