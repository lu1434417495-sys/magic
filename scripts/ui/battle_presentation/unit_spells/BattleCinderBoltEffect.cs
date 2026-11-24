using System;
using Godot;

// A compact, fast spark with an uneven comet tail and discrete ember shedding.
internal sealed partial class BattleCinderBoltEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context; _material = material; Material = material;
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 977));
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("tile_width", context.TileWidth);
        material.SetShaderParameter("flow_direction", context.Direction);
    }

    internal override void Seek(BattleUnitSpellEffectFrame frame)
    {
        _frame = frame;
        _material.SetShaderParameter("elapsed", frame.ElapsedSeconds);
        _material.SetShaderParameter("phase", (float)frame.Phase);
        _material.SetShaderParameter("phase_progress", frame.PhaseProgress);
        _material.SetShaderParameter("local_origin", CinderOrigin());
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = _context.TileWidth;
        if (_frame.Phase == BattleUnitSpellEffectPhase.Charge)
        {
            float p = _frame.PhaseProgress;
            Vector2 at = _context.Origin + Vector2.FromAngle(p * MathF.Tau * 2.2f) * w * (.09f * (1 - p));
            Vector2 chargeDirection = _context.Direction.Rotated(MathF.Sin(p * 5.8f) * .20f);
            DrawCometCore(at, chargeDirection, w * (.10f + p * .15f),
                w * (.030f + p * .045f), p, 1);
            for (int i = 0; i < 4; i++)
            {
                Vector2 mote = _context.Origin + Vector2.FromAngle(i * 1.8f + p * 3)
                    * w * (.16f - p * .08f);
                DrawOrientedEllipse(mote, chargeDirection, w * .018f, w * .006f,
                    new Color(1.4f, .42f, .04f, p * .62f));
            }
            return;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Flight)
        {
            float p = EaseOut(_frame.PhaseProgress);
            Vector2 normal = _context.Direction.Orthogonal();
            Vector2 at = _context.Origin.Lerp(_context.Endpoint, p)
                + normal * MathF.Sin(p * MathF.PI) * w * .075f;
            DrawComet(at, p, w, 1);
            return;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Impact)
        {
            DrawBurst(_context.Endpoint, _frame.PhaseProgress, w);
            return;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Miss)
        {
            float p = _frame.PhaseProgress;
            DrawComet(_context.Endpoint + _context.Direction * w * p * .42f, 1 + p, w, 1 - p);
            return;
        }
        float fade = 1 - _frame.PhaseProgress;
        DrawCometCore(_context.Origin + Vector2.Down * w * _frame.PhaseProgress * .10f,
            _context.Direction, w * .18f * fade, w * .055f * fade,
            _frame.ElapsedSeconds, fade);
    }

    private void DrawComet(Vector2 head, float p, float w, float alpha)
    {
        Vector2 back = -_context.Direction;
        Vector2 normal = _context.Direction.Orthogonal();
        for (int strand = 0; strand < 4; strand++)
        {
            var tail = new Vector2[14];
            for (int i = 0; i < tail.Length; i++)
            {
                float t = i / (float)(tail.Length - 1);
                float curl = MathF.Sin(t * (8.3f + strand * .9f) + p * 13.0f + strand * 1.7f)
                    + MathF.Sin(t * 3.1f - p * 6.2f + strand) * .43f;
                tail[i] = head + back * w * (.055f + t * (.48f + strand * .055f))
                    + normal * curl * w * (.012f + t * (.042f + strand * .010f));
            }
            Color haze = new(.88f, .105f, .010f, alpha * (.12f - strand * .018f));
            DrawPolyline(tail, haze, Math.Max(2, w * (.050f - strand * .006f)), true);
            Color filament = _context.Shielded ? new Color(.66f, .88f, 1.28f, alpha * .54f)
                : new Color(1.55f, .34f, .018f, alpha * (.62f - strand * .08f));
            DrawPolyline(tail, filament, Math.Max(1, w * (.013f - strand * .0015f)), true);
            for (int i = 4 + strand; i < tail.Length; i += 5)
            {
                float tailFade = 1 - i / (float)tail.Length;
                DrawOrientedEllipse(tail[i], back.Rotated(.12f * (strand - 1.5f)),
                    w * (.030f + strand * .004f), w * .010f,
                    haze with { A = alpha * tailFade * .20f });
            }
        }
        DrawCometCore(head, _context.Direction, w * .33f, w * .092f, p, alpha);
        for (int i = 0; i < 7; i++)
        {
            float t = ((p * 1.7f + i * .143f) % 1);
            Vector2 at = head + back * w * (.10f + t * .62f)
                + normal * MathF.Sin(i * 2.3f + p * 8) * w * (.04f + t * .09f);
            Vector2 emberDirection = back.Rotated(MathF.Sin(i * 2.7f + p * 5) * .28f);
            DrawOrientedEllipse(at, emberDirection, w * (.018f + (i % 3) * .008f),
                w * (.004f + (i % 2) * .0025f),
                new Color(1.55f, .36f, .025f, alpha * (1 - t) * .72f));
        }
    }

    private void DrawCometCore(Vector2 center, Vector2 direction, float length,
        float width, float phase, float alpha)
    {
        if (length <= .4f || width <= .2f || alpha <= .002f) return;
        Color orange = _context.Shielded ? new Color(.72f, .92f, 1.35f, alpha)
            : new Color(1.55f, .37f, .025f, alpha);
        float flicker = .90f + MathF.Sin(phase * 17.0f) * .08f;
        DrawTeardrop(center - direction * length * .04f, direction, length * 1.42f,
            width * 1.78f, new Color(.92f, .09f, .006f, alpha * .18f));
        DrawTeardrop(center, direction, length * 1.04f, width * 1.04f * flicker,
            new Color(1.20f, .22f, .012f, alpha * .78f));
        DrawTeardrop(center + direction * length * .10f, direction, length * .74f,
            width * .55f, orange with { A = alpha * .96f });
        DrawTeardrop(center + direction * length * .20f, direction, length * .42f,
            width * .25f, new Color(1.82f, 1.36f, .64f, alpha));
    }

    private void DrawBurst(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        Color light = _context.Shielded ? new Color(.68f, .92f, 1.38f, alpha)
            : new Color(1.65f, .48f, .04f, alpha);
        DrawOrientedEllipse(center, _context.Direction, w * (.20f + p * .12f),
            w * (.10f + p * .08f), new Color(1.10f, .14f, .01f, alpha * .12f));
        for (int i = 0; i < 8; i++)
        {
            float a = i * 2.399963f + MathF.Sin(i * 1.71f) * .18f;
            Vector2 ray = Vector2.FromAngle(a);
            Vector2 tangent = ray.Orthogonal();
            var curl = new Vector2[7];
            for (int step = 0; step < curl.Length; step++)
            {
                float t = step / (float)(curl.Length - 1);
                curl[step] = center + ray * w * (.035f + p * .08f + t * (.12f + p * (.18f + i % 3 * .035f)))
                    + tangent * MathF.Sin(t * MathF.PI) * w * (.018f + i % 2 * .012f);
            }
            DrawPolyline(curl, light with { A = alpha * .20f }, Math.Max(2, w * .038f), true);
            DrawPolyline(curl, light with { A = alpha * .64f }, Math.Max(1, w * .010f), true);
            DrawTeardrop(curl[^1], ray, w * (.080f + i % 3 * .025f),
                w * (.018f + i % 2 * .006f), light with { A = alpha * .52f });
        }
        DrawTeardrop(center + _context.Direction * w * .025f, _context.Direction,
            w * .20f * (1 - p * .42f), w * .060f * (1 - p * .55f),
            new Color(1.8f, 1.22f, .52f, alpha * .90f));
    }

    private void DrawTeardrop(Vector2 center, Vector2 direction, float length,
        float width, Color color)
    {
        if (length <= .3f || width <= .15f || color.A <= .002f) return;
        Vector2 normal = direction.Orthogonal();
        var points = new Vector2[22];
        for (int i = 0; i < 11; i++)
        {
            float t = i / 10f;
            float along = (-.62f + t * 1.17f) * length;
            float sine = Math.Max(0, MathF.Sin(t * MathF.PI));
            float halfWidth = MathF.Pow(sine, .72f) * width
                * (.72f + t * .28f);
            points[i] = center + direction * along + normal * halfWidth;
            points[21 - i] = center + direction * along - normal * halfWidth;
        }
        DrawColoredPolygon(points, color);
    }

    private void DrawOrientedEllipse(Vector2 center, Vector2 direction, float length,
        float width, Color color)
    {
        if (length <= .2f || width <= .1f || color.A <= .002f) return;
        Vector2 normal = direction.Orthogonal();
        var points = new Vector2[18];
        for (int i = 0; i < points.Length; i++)
        {
            float angle = i * MathF.Tau / points.Length;
            points[i] = center + direction * MathF.Cos(angle) * length
                + normal * MathF.Sin(angle) * width;
        }
        DrawColoredPolygon(points, color);
    }

    private Vector2 CinderOrigin()
    {
        float w = _context.TileWidth;
        if (_frame.Phase == BattleUnitSpellEffectPhase.Charge)
        {
            float p = _frame.PhaseProgress;
            return _context.Origin + Vector2.FromAngle(p * MathF.Tau * 2.2f)
                * w * (.09f * (1 - p));
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Flight)
        {
            float p = EaseOut(_frame.PhaseProgress);
            return _context.Origin.Lerp(_context.Endpoint, p)
                + _context.Direction.Orthogonal() * MathF.Sin(p * MathF.PI) * w * .075f;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Miss)
            return _context.Endpoint + _context.Direction * w * _frame.PhaseProgress * .42f;
        if (_frame.Phase == BattleUnitSpellEffectPhase.Impact)
            return _context.Endpoint;
        return _context.Origin + Vector2.Down * w * _frame.PhaseProgress * .10f;
    }

    private static float Smooth(float v) => v * v * (3 - 2 * v);
    private static float EaseOut(float v) => 1 - MathF.Pow(1 - v, 3);
}
