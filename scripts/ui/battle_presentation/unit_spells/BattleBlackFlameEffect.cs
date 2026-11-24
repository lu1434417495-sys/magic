using System;
using Godot;

// A low, cold-burning wisp travels close to the map and curls upward at contact.
// The inward smoke motion is visual only and never implies healing or displacement.
internal sealed partial class BattleBlackFlameEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context; _material = material; Material = material;
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 991));
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("tile_width", context.TileWidth);
    }

    internal override void Seek(BattleUnitSpellEffectFrame frame)
    {
        _frame = frame;
        _material.SetShaderParameter("elapsed", frame.ElapsedSeconds);
        _material.SetShaderParameter("phase", (float)frame.Phase);
        _material.SetShaderParameter("phase_progress", frame.PhaseProgress);
        _material.SetShaderParameter("local_origin", FlameOrigin());
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = _context.TileWidth;
        Vector2 lowOrigin = _context.Origin + Vector2.Down * w * .13f;
        Vector2 lowEnd = _context.Endpoint + Vector2.Down * w * .24f;
        if (_frame.Phase == BattleUnitSpellEffectPhase.Charge)
        {
            DrawFlame(lowOrigin, w * (.20f + .08f * _frame.PhaseProgress),
                _frame.PhaseProgress, 1);
            DrawSmoke(lowOrigin, w, _frame.PhaseProgress, .55f);
        }
        else if (_frame.Phase == BattleUnitSpellEffectPhase.Flight)
        {
            float p = Smooth(_frame.PhaseProgress);
            Vector2 normal = _context.Direction.Orthogonal();
            Vector2 at = lowOrigin.Lerp(lowEnd, p)
                + normal * MathF.Sin(p * MathF.PI * 2.5f) * w * .10f
                + Vector2.Down * MathF.Sin(p * MathF.PI) * w * .06f;
            DrawFlame(at, w * .25f, p, 1);
            DrawTrail(lowOrigin, at, p, w);
        }
        else if (_frame.Phase == BattleUnitSpellEffectPhase.Impact)
        {
            float p = _frame.PhaseProgress;
            float alpha = 1 - Smooth(p);
            DrawFlame(lowEnd + Vector2.Up * w * p * .18f, w * (.34f + p * .14f), p, alpha);
            DrawAbsorption(lowEnd, p, w, alpha);
        }
        else if (_frame.Phase == BattleUnitSpellEffectPhase.Miss)
        {
            float alpha = 1 - _frame.PhaseProgress;
            DrawFlame(lowEnd + _context.Direction * w * _frame.PhaseProgress * .28f,
                w * .22f * alpha, _frame.ElapsedSeconds, alpha);
            DrawSmoke(lowEnd, w, _frame.PhaseProgress, alpha);
        }
        else
            DrawSmoke(lowOrigin, w, _frame.PhaseProgress, 1 - _frame.PhaseProgress);
    }

    private void DrawFlame(Vector2 basePoint, float size, float phase, float alpha)
    {
        if (size <= .5f || alpha <= .002f) return;
        Color outer = new(.035f, .008f, .065f, 1);
        Color violet = _context.Shielded ? new Color(.42f, .72f, 1.2f, 1)
            : new Color(.48f, .10f, .78f, 1);
        Color inner = _context.Shielded ? new Color(.72f, 1.05f, 1.38f, 1)
            : new Color(.78f, .30f, 1.18f, 1);
        DrawEllipse(basePoint + Vector2.Down * size * .02f, size * .82f, size * .20f,
            new Color(.026f, .004f, .045f, alpha * .48f));
        for (int tongue = 0; tongue < 6; tongue++)
        {
            float lane = tongue - 2.5f;
            float offset = lane * size * .17f;
            float sway = MathF.Sin(phase * 4.7f + tongue * 1.61f) * size * (.12f + tongue % 2 * .035f);
            float height = size * (.72f + (tongue % 3) * .31f + (tongue == 2 ? .28f : 0));
            Vector2 root = basePoint + Vector2.Right * offset;
            for (int step = 0; step < 9; step++)
            {
                float t = step / 8f;
                float taper = MathF.Pow(1 - t, .72f);
                float curl = MathF.Sin(t * 5.4f + phase * 3.1f + tongue * 1.37f)
                    * size * (.035f + t * .075f);
                Vector2 at = root + new Vector2(sway * t + curl, -height * t);
                float radius = size * (.21f + .055f * MathF.Sin((t + .10f) * MathF.PI))
                    * taper * (tongue is 0 or 5 ? .76f : 1);
                if (radius < .55f) continue;
                DrawSoftPuff(at, radius, outer, violet, inner,
                    alpha * (.62f + .30f * (1 - t)), tongue is 2 or 3 && t < .66f);
            }
        }
    }

    private void DrawTrail(Vector2 from, Vector2 to, float p, float w)
    {
        Vector2 normal = _context.Direction.Orthogonal();
        for (int strand = 0; strand < 3; strand++)
        {
            var points = new Vector2[13];
            for (int i = 0; i < points.Length; i++)
            {
                float t = i / (float)(points.Length - 1);
                points[i] = from.Lerp(to, t) + normal
                    * (MathF.Sin(t * 9.4f + strand * 2.1f + p * 5.3f)
                        + MathF.Sin(t * 3.7f - p * 2.2f) * .42f)
                    * w * (.023f + strand * .013f);
            }
            Color smoke = new(.19f, .025f, .31f, .24f - strand * .035f);
            DrawPolyline(points, smoke with { A = smoke.A * .30f },
                Math.Max(2, w * (.052f - strand * .006f)), true);
            DrawPolyline(points, smoke, Math.Max(1, w * (.015f - strand * .002f)), true);
            for (int i = strand + 2; i < points.Length - 1; i += 4)
                DrawSoftSmoke(points[i], w * (.028f + i * .0025f), smoke.A * .75f);
        }
    }

    private void DrawAbsorption(Vector2 center, float p, float w, float alpha)
    {
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.Tau / 8 + p * .9f;
            Vector2 outer = center + Vector2.FromAngle(angle) * w * (.42f * (1 - p) + .10f);
            Vector2 inner = center + Vector2.Up * w * (.18f + p * .34f);
            DrawLine(outer, outer.Lerp(inner, Smooth(p)),
                new Color(.35f, .07f, .56f, alpha * .62f), Math.Max(1, w * .012f), true);
        }
        DrawSmoke(center + Vector2.Up * w * .12f, w, p, alpha);
    }

    private void DrawSmoke(Vector2 center, float w, float p, float alpha)
    {
        for (int i = 0; i < 7; i++)
        {
            float t = (p + i * .137f) % 1;
            Vector2 at = center + new Vector2(MathF.Sin(i * 2.1f + p * 5) * w * (.05f + t * .13f), -t * w * .62f);
            DrawSoftSmoke(at, w * (.035f + t * .050f), alpha * (1 - t) * .44f);
        }
    }

    private void DrawSoftPuff(Vector2 center, float radius, Color outer, Color mid,
        Color core, float alpha, bool hotCore)
    {
        DrawCircle(center, radius * 1.18f, outer with { A = outer.A * alpha * .16f });
        DrawCircle(center, radius, outer with { A = outer.A * alpha * .27f });
        DrawCircle(center + Vector2.Up * radius * .08f, radius * .72f,
            mid with { A = mid.A * alpha * .34f });
        DrawCircle(center + new Vector2(-radius * .11f, -radius * .14f), radius * .43f,
            (hotCore ? core : mid) with { A = alpha * (hotCore ? .32f : .18f) });
    }

    private void DrawSoftSmoke(Vector2 center, float radius, float alpha)
    {
        DrawCircle(center, radius * 1.35f, new Color(.045f, .010f, .070f, alpha * .10f));
        DrawCircle(center, radius, new Color(.080f, .020f, .13f, alpha * .16f));
        DrawCircle(center + Vector2.Up * radius * .10f, radius * .62f,
            new Color(.20f, .055f, .31f, alpha * .12f));
    }

    private Vector2 FlameOrigin()
    {
        float w = _context.TileWidth;
        Vector2 lowOrigin = _context.Origin + Vector2.Down * w * .13f;
        Vector2 lowEnd = _context.Endpoint + Vector2.Down * w * .24f;
        if (_frame.Phase == BattleUnitSpellEffectPhase.Flight)
        {
            float p = Smooth(_frame.PhaseProgress);
            return lowOrigin.Lerp(lowEnd, p) + _context.Direction.Orthogonal()
                * MathF.Sin(p * MathF.PI * 2.5f) * w * .10f
                + Vector2.Down * MathF.Sin(p * MathF.PI) * w * .06f;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Impact)
            return lowEnd + Vector2.Up * w * _frame.PhaseProgress * .18f;
        if (_frame.Phase == BattleUnitSpellEffectPhase.Miss)
            return lowEnd + _context.Direction * w * _frame.PhaseProgress * .28f;
        return lowOrigin;
    }

    private void DrawEllipse(Vector2 center, float rx, float ry, Color color)
    {
        var points = new Vector2[25];
        for (int i = 0; i < points.Length; i++)
        { float a = i * MathF.Tau / points.Length; points[i] = center + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry); }
        DrawColoredPolygon(points, color);
    }

    private static float Smooth(float v) => v * v * (3 - 2 * v);
}
