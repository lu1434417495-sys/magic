using System;
using Godot;

// Two independently kinked filaments stitch a conductor glyph at contact.
// Branches are decorative and consume no extra hit or status events.
internal sealed partial class BattleConductiveMarkEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context; _material = material; Material = material;
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 971));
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
        Vector2 normal = _context.Direction.Orthogonal();
        if (_frame.Phase == BattleUnitSpellEffectPhase.Charge)
        {
            float p = _frame.PhaseProgress;
            DrawFilament(_context.Origin - normal * w * .15f, _context.Origin - normal * w * (.04f + .04f * (1 - p)),
                p, w, 7, new Color(1.48f, 1.24f, .18f, p));
            DrawFilament(_context.Origin + normal * w * .15f, _context.Origin + normal * w * (.04f + .04f * (1 - p)),
                p + .31f, w, 7, new Color(.72f, .28f, 1.35f, p));
            DrawArc(_context.Origin, w * (.17f - p * .07f), p * 2, p * 2 + MathF.PI * 1.55f,
                21, new Color(.92f, .62f, 1.25f, p * .55f), Math.Max(1, w * .010f), true);
            return;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Flight)
        {
            float p = Smooth(_frame.PhaseProgress);
            Vector2 left = _context.Origin - normal * w * .08f;
            Vector2 right = _context.Origin + normal * w * .08f;
            Vector2 leftEnd = left.Lerp(_context.Endpoint - normal * w * .13f, p);
            Vector2 rightEnd = right.Lerp(_context.Endpoint + normal * w * .13f, p);
            DrawFilament(left, leftEnd, p * 3.1f, w, 12, new Color(1.58f, 1.34f, .20f, .92f));
            DrawFilament(right, rightEnd, p * 3.1f + .57f, w, 12, new Color(.74f, .28f, 1.42f, .88f));
            DrawCircle(leftEnd, w * .035f, new Color(1.72f, 1.52f, .55f, 1));
            DrawCircle(rightEnd, w * .035f, new Color(.94f, .62f, 1.65f, 1));
            return;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Impact)
        {
            DrawGlyph(_context.Endpoint, _frame.PhaseProgress, w);
            return;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Miss)
        {
            float p = _frame.PhaseProgress;
            Vector2 start = _context.Endpoint;
            Vector2 end = start + _context.Direction * w * (.15f + p * .36f);
            DrawFilament(start - normal * w * .05f, end, p * 5, w, 8,
                new Color(1.45f, 1.18f, .17f, 1 - p));
            DrawFilament(start + normal * w * .05f, end, p * 5 + .5f, w, 8,
                new Color(.67f, .24f, 1.25f, 1 - p));
            return;
        }
        float fade = 1 - _frame.PhaseProgress;
        DrawFilament(_context.Origin - normal * w * .09f, _context.Origin + normal * w * .09f,
            _frame.ElapsedSeconds * 4, w, 7, new Color(.73f, .31f, 1.20f, fade));
    }

    private void DrawGlyph(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        float stitch = Math.Min(1, p * 5.5f);
        Color yellow = _context.Shielded ? new Color(.68f, .94f, 1.42f, alpha)
            : new Color(1.58f, 1.30f, .18f, alpha);
        Color violet = new(.72f, .27f, 1.38f, alpha * .90f);
        Vector2 up = Vector2.Up * w * .27f;
        Vector2 right = Vector2.Right * w * .23f;
        var rune = new[] { center - up, center - right * .38f, center + up * .08f,
            center + right * .62f, center + up, center + right * .10f, center - up * .12f,
            center - right * .70f, center - up };
        int visible = Math.Max(2, (int)MathF.Ceiling((rune.Length - 1) * stitch) + 1);
        var partial = new Vector2[visible];
        Array.Copy(rune, partial, visible);
        DrawPolyline(partial, violet with { A = alpha * .30f }, Math.Max(2, w * .065f), true);
        DrawPolyline(partial, yellow, Math.Max(1, w * .016f), true);
        DrawCircle(center, w * .045f * (1 - p * .55f), new Color(1.75f, 1.64f, .75f, alpha));
        if (p < .78f)
            for (int i = 0; i < 8; i++)
            {
                float a = i * MathF.Tau / 8 + p * .4f;
                Vector2 start = center + Vector2.FromAngle(a) * w * .18f;
                Vector2 end = center + Vector2.FromAngle(a + (i % 2 == 0 ? .18f : -.14f)) * w * (.35f + p * .18f);
                DrawFilament(start, end, p * 7 + i, w, 4, i % 2 == 0 ? yellow : violet);
            }
    }

    private void DrawFilament(Vector2 from, Vector2 to, float phase, float w, int segments, Color color)
    {
        Vector2 delta = to - from;
        Vector2 normal = delta.LengthSquared() > .001f ? delta.Normalized().Orthogonal() : Vector2.Up;
        var points = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float envelope = MathF.Sin(t * MathF.PI);
            float kink = MathF.Sin(i * 4.37f + phase * 5.1f) * w * .028f * envelope;
            points[i] = from.Lerp(to, t) + normal * kink;
        }
        DrawPolyline(points, color with { A = color.A * .25f }, Math.Max(2, w * .055f), true);
        DrawPolyline(points, color, Math.Max(1, w * .012f), true);
    }

    private static float Smooth(float v) => v * v * (3 - 2 * v);
}
