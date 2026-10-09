using System;
using Godot;

// A faceted stone follows a high ballistic arc, spins visibly, and breaks into
// gritty fragments at the frozen endpoint. The fragments never move a unit.
internal sealed partial class BattleBoulderThrowEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context; _material = material; Material = material;
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 983));
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("tile_width", context.TileWidth);
    }

    internal override void Seek(BattleUnitSpellEffectFrame frame)
    {
        _frame = frame;
        _material.SetShaderParameter("elapsed", frame.ElapsedSeconds);
        _material.SetShaderParameter("phase", (float)frame.Phase);
        _material.SetShaderParameter("phase_progress", frame.PhaseProgress);
        _material.SetShaderParameter("local_origin", MaterialOrigin());
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = _context.TileWidth;
        if (_frame.Phase == BattleUnitSpellEffectPhase.Charge)
        {
            float p = Smooth(_frame.PhaseProgress);
            Vector2 center = _context.Origin + Vector2.Up * w * (.08f + p * .12f);
            DrawShadow(_context.SourceGround, w * (.10f + p * .13f), .16f + p * .16f);
            DrawBoulder(center, w * (.12f + p * .20f), p * 1.7f, p);
            DrawGatheringGrit(center, p, w);
            return;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Flight)
        {
            float p = Smooth(_frame.PhaseProgress);
            Vector2 ground = _context.Origin.Lerp(_context.Endpoint, p);
            Vector2 groundShadow = _context.SourceGround.Lerp(_context.EndpointGround, p);
            float arc = 4 * p * (1 - p);
            Vector2 at = ground + Vector2.Up * w * (.18f + arc * .94f);
            DrawShadow(groundShadow, w * (.22f + arc * .10f), .24f + (1 - arc) * .18f);
            DrawBoulder(at, w * .32f, p * MathF.Tau * 1.65f, 1);
            DrawFlightChips(at, p, w);
            return;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Impact)
        {
            float p = _frame.PhaseProgress;
            DrawShadow(_context.EndpointGround, w * (.30f + p * .18f), (1 - p) * .34f);
            DrawImpact(_context.Endpoint + Vector2.Down * w * .10f, p, w,
                _context.Shielded ? new Color(.60f, .86f, 1.20f) : new Color(.71f, .52f, .27f));
            return;
        }
        if (_frame.Phase == BattleUnitSpellEffectPhase.Miss)
        {
            float p = _frame.PhaseProgress;
            Vector2 at = _context.Endpoint + _context.Direction * w * p * .38f + Vector2.Down * w * p * p * .26f;
            DrawShadow(_context.EndpointGround + _context.Direction * w * p * .38f,
                w * .24f * (1 - p * .45f), (1 - p) * .26f);
            DrawBoulder(at, w * .30f * (1 - p * .72f), p * 4.8f, 1 - p);
            DrawFlightChips(at, p, w);
            return;
        }
        float fade = 1 - _frame.PhaseProgress;
        DrawBoulder(_context.Origin + Vector2.Down * w * _frame.PhaseProgress * .12f,
            w * .24f * fade, _frame.PhaseProgress, fade);
    }

    private void DrawBoulder(Vector2 center, float radius, float rotation, float alpha)
    {
        if (radius <= .5f || alpha <= .002f) return;
        float[] radii = { .78f, .94f, .82f, 1.02f, .87f, .96f, .76f, 1.00f, .84f, .91f, .73f };
        float[] offsets = { -.08f, .035f, -.025f, .07f, -.055f, .02f, -.075f, .055f, -.03f, .065f, -.04f };
        var outline = new Vector2[radii.Length];
        for (int i = 0; i < outline.Length; i++)
        {
            float a = i * MathF.Tau / outline.Length + rotation + offsets[i];
            outline[i] = center + Vector2.FromAngle(a) * radius * radii[i];
        }
        Color dark = _context.Shielded ? new Color(.12f, .25f, .34f, alpha)
            : new Color(.16f, .13f, .085f, alpha);
        Color mid = _context.Shielded ? new Color(.28f, .48f, .59f, alpha)
            : new Color(.34f, .28f, .18f, alpha);
        Color light = _context.Shielded ? new Color(.61f, .82f, .91f, alpha)
            : new Color(.62f, .49f, .29f, alpha);
        DrawColoredPolygon(outline, dark);

        Vector2 facetHub = center + new Vector2(-radius * .11f, -radius * .09f);
        Vector2 lightDirection = new Vector2(-.68f, -.74f).Normalized();
        for (int i = 0; i < outline.Length; i++)
        {
            int next = (i + 1) % outline.Length;
            Vector2 faceDirection = ((outline[i] + outline[next]) * .5f - center).Normalized();
            float illumination = Math.Clamp((faceDirection.Dot(lightDirection) + 1) * .5f, 0, 1);
            if (faceDirection.Y > .22f) illumination *= .50f;
            Color face = dark.Lerp(mid, .36f + illumination * .42f).Lerp(light, illumination * .34f);
            DrawColoredPolygon(new[] { facetHub, outline[i], outline[next] }, face);
        }

        // Broad planes break the radial fan and make the mass read as a chunky boulder.
        DrawColoredPolygon(new[] { outline[6], outline[7], outline[8], facetHub },
            light with { A = alpha * .72f });
        DrawColoredPolygon(new[] { facetHub, outline[1], outline[2], outline[3] },
            mid.Lerp(light, .28f) with { A = alpha * .90f });
        DrawColoredPolygon(new[] { facetHub, outline[10], outline[0], outline[1] },
            dark.Lerp(mid, .26f));
        DrawColoredPolygon(new[] { facetHub, outline[3], outline[4], outline[5] },
            dark with { A = alpha * .96f });

        Color seam = new(.095f, .072f, .042f, alpha * .72f);
        for (int i = 0; i < 4; i++)
        {
            float angle = rotation + new[] { -.72f, .18f, 1.18f, 2.48f }[i];
            Vector2 start = facetHub + Vector2.FromAngle(angle + .42f) * radius * (.05f + i * .018f);
            Vector2 bend = start + Vector2.FromAngle(angle) * radius * (.24f + i % 2 * .07f);
            Vector2 end = bend + Vector2.FromAngle(angle + (i % 2 == 0 ? -.46f : .39f)) * radius * .20f;
            DrawPolyline(new[] { start, bend, end }, seam, Math.Max(1, radius * .026f), true);
        }
        DrawLine(outline[6], outline[7], light with { A = alpha * .48f },
            Math.Max(1, radius * .024f), true);
    }

    private void DrawGatheringGrit(Vector2 center, float p, float w)
    {
        for (int i = 0; i < 10; i++)
        {
            float a = i * 2.399963f + p * 2.4f;
            float radius = w * (.43f * (1 - p) + .11f);
            Vector2 at = center + Vector2.FromAngle(a) * radius;
            DrawCircle(at, w * (.012f + i % 3 * .005f), new Color(.56f, .43f, .25f, .68f * p));
        }
    }

    private void DrawFlightChips(Vector2 center, float p, float w)
    {
        Vector2 back = -_context.Direction;
        Vector2 normal = _context.Direction.Orthogonal();
        for (int i = 0; i < 6; i++)
        {
            float d = w * (.12f + i * .065f);
            Vector2 at = center + back * d + normal * MathF.Sin(i * 2.4f + p * 8) * w * .055f;
            DrawCircle(at, w * (.010f + i % 2 * .006f), new Color(.52f, .41f, .27f, .64f - i * .07f));
        }
    }

    private void DrawImpact(Vector2 center, float p, float w, Color light)
    {
        float alpha = 1 - Smooth(p);
        for (int i = 0; i < 12; i++)
        {
            float a = i * 2.399963f + .16f;
            Vector2 ray = Vector2.FromAngle(a);
            float split = Smooth(Math.Min(1, p * 1.45f));
            float speed = .22f + (i % 4) * .065f;
            Vector2 at = center + ray * w * split * speed
                + Vector2.Down * w * p * p * (.09f + i % 3 * .030f);
            float r = w * (.028f + (i % 4) * .012f) * (1 - p * .60f);
            Vector2 tangent = ray.Orthogonal();
            var chip = new[] { at + ray * r * 1.55f,
                at + ray * r * .18f + tangent * r * (.76f + i % 2 * .22f),
                at - ray * r * (1.0f + i % 3 * .16f),
                at - tangent * r * (.58f + i % 2 * .25f) };
            Color rock = i % 3 == 0 ? light with { A = alpha * .68f }
                : i % 3 == 1 ? new Color(.34f, .28f, .18f, alpha)
                : new Color(.17f, .13f, .08f, alpha);
            DrawColoredPolygon(chip, rock);
            if (r > 1.2f)
                DrawLine(chip[1], chip[3], new Color(.70f, .53f, .29f, alpha * .34f),
                    Math.Max(1, r * .12f), true);
        }
        for (int i = 0; i < 11; i++)
        {
            float a = i * MathF.Tau / 7;
            Vector2 at = center + Vector2.FromAngle(a) * w * (.10f + p * (.24f + i % 3 * .035f))
                + Vector2.Down * w * p * p * .08f;
            DrawCircle(at, w * (.012f + (i % 3) * .007f),
                new Color(.42f, .32f, .18f, alpha * (.46f - i % 2 * .10f)));
        }
    }

    private void DrawShadow(Vector2 center, float radius, float alpha)
    {
        var points = new Vector2[28];
        for (int i = 0; i < points.Length; i++)
        { float a = i * MathF.Tau / points.Length; points[i] = center + new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius * .24f); }
        DrawColoredPolygon(points, new Color(.055f, .045f, .035f, alpha));
    }

    private Vector2 MaterialOrigin()
    {
        float w = _context.TileWidth;
        return _frame.Phase switch
        {
            BattleUnitSpellEffectPhase.Charge => _context.Origin + Vector2.Up * w
                * (.08f + Smooth(_frame.PhaseProgress) * .12f),
            BattleUnitSpellEffectPhase.Flight => _context.Origin.Lerp(_context.Endpoint,
                    Smooth(_frame.PhaseProgress))
                + Vector2.Up * w * (.18f + 4 * Smooth(_frame.PhaseProgress)
                    * (1 - Smooth(_frame.PhaseProgress)) * .94f),
            BattleUnitSpellEffectPhase.Impact => _context.Endpoint + Vector2.Down * w * .10f,
            BattleUnitSpellEffectPhase.Miss => _context.Endpoint
                + _context.Direction * w * _frame.PhaseProgress * .38f
                + Vector2.Down * w * _frame.PhaseProgress * _frame.PhaseProgress * .26f,
            _ => _context.Origin,
        };
    }

    private static float Smooth(float v) => v * v * (3 - 2 * v);
}
