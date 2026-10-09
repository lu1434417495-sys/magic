using System;
using Godot;

// The shader owns the continuous smoke body, flowing tail and contact cloud.
// C# contributes stable embers with unequal drift so the silhouette never
// falls back to a hard projectile or radial line drawing.
internal sealed partial class BattleShadowBoltEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;
    private Polygon2D _carrier;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context;
        _material = material;
        ConfigureCarrier(material);
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 1019));
        material.SetShaderParameter("origin", context.Origin);
        material.SetShaderParameter("aim", context.Aim);
        material.SetShaderParameter("endpoint", context.Endpoint);
        material.SetShaderParameter("direction", context.Direction);
        material.SetShaderParameter("tile_width", context.TileWidth);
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
                DrawChargeMotes(_frame.PhaseProgress, w, _frame.PhaseProgress);
                break;
            case BattleUnitSpellEffectPhase.Flight:
                DrawFlightMotes(_frame.FlightProgress, w, 1);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                DrawContactMotes(_context.Blocked ? _context.Endpoint : _context.Aim,
                    _frame.PhaseProgress, w, 1 - Smooth(_frame.PhaseProgress));
                break;
            case BattleUnitSpellEffectPhase.Miss:
                DrawFlightMotes(1 + _frame.PhaseProgress * .22f, w,
                    1 - Smooth(_frame.PhaseProgress));
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawChargeMotes(1 - _frame.PhaseProgress, w,
                    1 - Smooth(_frame.PhaseProgress));
                break;
        }
    }

    private void DrawChargeMotes(float gather, float w, float alpha)
    {
        Vector2 hand = _context.Origin + _context.Direction.Orthogonal() * w * .055f;
        float seedOffset = Math.Abs(_context.Seed % 97) * .0618f;
        for (int mote = 0; mote < 7; mote++)
        {
            float angle = mote * 2.399963f + seedOffset
                + _frame.ElapsedSeconds * (.76f + mote * .029f);
            float radius = w * (.17f * (1 - Smooth(gather)) + .026f + mote * .004f);
            Vector2 at = hand + Vector2.FromAngle(angle) * radius;
            Color color = mote % 3 == 1
                ? new Color(.76f, .42f, 1.10f, alpha * .40f)
                : new Color(.45f, .10f, .66f, alpha * .30f);
            DrawSoftGlow(at, w * (.012f + mote % 3 * .003f), color);
        }
    }

    private void DrawFlightMotes(float progress, float w, float alpha)
    {
        float travel = Smooth(Math.Clamp(progress, 0, 1));
        Vector2 start = _context.Origin + _context.Direction.Orthogonal() * w * .055f;
        Vector2 center = start.Lerp(_context.Endpoint, travel);
        if (progress > 1)
            center += _context.Direction * w * (progress - 1) * 1.20f;
        Vector2 normal = _context.Direction.Orthogonal();
        float seedOffset = Math.Abs(_context.Seed % 89) * .047f;
        for (int mote = 0; mote < 6; mote++)
        {
            float flicker = .70f + .30f * MathF.Sin(
                _frame.ElapsedSeconds * (7.3f + mote * .31f) + seedOffset + mote * 1.7f);
            float behind = .035f + mote * .072f;
            float lift = MathF.Sin(seedOffset + mote * 2.13f) * .055f
                - _frame.ElapsedSeconds % .28f * .018f;
            Vector2 at = center - _context.Direction * w * behind + normal * w * lift;
            Color color = mote % 3 == 0
                ? new Color(.84f, .52f, 1.16f, alpha * .38f * flicker)
                : new Color(.54f, .16f, .78f, alpha * .28f * flicker);
            DrawSoftGlow(at, w * (.012f + mote % 3 * .0035f), color);
        }
    }

    private void DrawContactMotes(Vector2 center, float p, float w, float alpha)
    {
        Color violet = _context.Shielded || _context.Blocked
            ? new Color(.58f, .72f, 1.12f, alpha * .28f)
            : new Color(.88f, .30f, 1.06f,
                alpha * (.26f + (_context.Critical ? .08f : 0)));
        float seedOffset = Math.Abs(_context.Seed % 83) * .053f;
        for (int mote = 0; mote < 9; mote++)
        {
            float angle = mote * 2.399963f + seedOffset - p * (1.9f + mote * .04f);
            float outward = MathF.Sin(p * MathF.PI);
            float distance = w * (.045f + outward * (.19f + (mote % 3) * .027f));
            Vector2 at = center + Vector2.FromAngle(angle) * distance;
            DrawSoftGlow(at, w * (.010f + (mote % 3) * .0035f),
                violet with { A = violet.A * (1 - mote * .045f) });
        }
    }

    private void DrawSoftGlow(Vector2 center, float radius, Color color)
    {
        if (radius <= .25f || color.A <= .002f)
            return;
        DrawCircle(center, radius * 2.4f, color with { A = color.A * .08f });
        DrawCircle(center, radius * 1.55f, color with { A = color.A * .18f });
        DrawCircle(center, radius, color with { A = color.A * .42f });
        DrawCircle(center, radius * .38f,
            color.Lerp(new Color(1.05f, .72f, 1.22f, color.A), .58f)
                with { A = color.A * .55f });
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(_context.Origin.X, _context.Endpoint.X) - w * 1.55f;
        float maxX = Math.Max(_context.Origin.X, _context.Endpoint.X) + w * 1.55f;
        float minY = Math.Min(_context.Origin.Y, _context.Endpoint.Y) - w * 1.55f;
        float maxY = Math.Max(_context.Origin.Y, _context.Endpoint.Y) + w * 1.55f;
        _carrier ??= new Polygon2D
        {
            Name = "ShadowBoltSmokeField",
            Color = Colors.White,
            ZIndex = -1,
        };
        if (_carrier.GetParent() == null)
            AddChild(_carrier);
        _carrier.Polygon = new[]
        {
            new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY),
        };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect", new Vector4(minX, minY,
            maxX - minX, maxY - minY));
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
