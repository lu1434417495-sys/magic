using System;
using Godot;

// The curse forms at the committed contact point. The shader owns the ground
// pool and winding smoke coils; C# adds stable orchid and sparse tarnished-gold
// spores. Nothing travels from the caster to the target.
internal sealed partial class BattleHexOfFrailtyEffect : BattleUnitSpellEffect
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
        Vector2 contactCenter = ContactCenter();
        Vector2 contactGround = ContactGround();
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 1009));
        material.SetShaderParameter("origin", context.Origin);
        material.SetShaderParameter("contact_center", contactCenter);
        material.SetShaderParameter("contact_ground", contactGround);
        material.SetShaderParameter("direction", context.Direction);
        material.SetShaderParameter("tile_width", context.TileWidth);
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("released", context.Released ? 1f : 0f);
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
                DrawGatheringSpores(_context.Origin, _frame.PhaseProgress, w,
                    _frame.PhaseProgress);
                break;
            case BattleUnitSpellEffectPhase.Flight:
                DrawRisingSpores(_frame.FlightProgress, w, 1);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                DrawShrivellingSpores(_frame.PhaseProgress, w,
                    1 - Smooth(_frame.PhaseProgress));
                break;
            case BattleUnitSpellEffectPhase.Miss:
                DrawShrivellingSpores(_frame.PhaseProgress, w,
                    1 - Smooth(_frame.PhaseProgress));
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawGatheringSpores(_context.Origin, 1 - _frame.PhaseProgress, w,
                    1 - Smooth(_frame.PhaseProgress));
                break;
        }
    }

    private void DrawGatheringSpores(Vector2 center, float close, float w, float alpha)
    {
        float seedOffset = Math.Abs(_context.Seed % 97) * .047f;
        for (int spore = 0; spore < 9; spore++)
        {
            float angle = spore * 2.399963f + seedOffset
                + _frame.ElapsedSeconds * (.43f + spore * .021f);
            float radius = w * (.24f * (1 - Smooth(close)) + .025f + (spore % 3) * .012f);
            Vector2 at = center + Vector2.FromAngle(angle) * radius;
            Color color = spore % 4 == 1
                ? new Color(.76f, .48f, .20f, alpha * (.31f - spore * .012f))
                : new Color(.66f, .12f, .64f, alpha * (.36f - spore * .018f));
            DrawSpore(at, w * (.010f + (spore % 3) * .003f),
                color);
        }
    }

    private void DrawRisingSpores(float progress, float w, float alpha)
    {
        float reach = Smooth(Math.Clamp(progress, 0, 1));
        Vector2 center = ContactCenter();
        Vector2 ground = ContactGround();
        float seedOffset = Math.Abs(_context.Seed % 89) * .053f;
        for (int spore = 0; spore < 9; spore++)
        {
            float lag = spore * .055f;
            float rise = Math.Clamp((reach - lag) / Math.Max(.1f, 1 - lag), 0, 1);
            float angle = seedOffset + spore * 2.399963f
                + rise * (4.4f + (spore % 3) * .7f) + _frame.ElapsedSeconds * .32f;
            float radius = w * (.15f - rise * .075f + (spore % 2) * .012f);
            Vector2 at = ground.Lerp(center, rise * .92f)
                + new Vector2(MathF.Cos(angle) * radius,
                    MathF.Sin(angle) * radius * .20f);
            Color color = spore == 3
                ? new Color(.72f, .43f, .16f, alpha * .23f)
                : new Color(.72f, .10f, .68f, alpha * (.27f - spore * .012f));
            DrawSpore(at, w * (.009f + (spore % 3) * .002f), color);
        }
    }

    private void DrawShrivellingSpores(float p, float w, float alpha)
    {
        Vector2 center = ContactCenter();
        Vector2 ground = ContactGround();
        float seedOffset = Math.Abs(_context.Seed % 83) * .059f;
        for (int spore = 0; spore < 11; spore++)
        {
            float angle = spore * 2.399963f + seedOffset + p * .55f;
            float height = .18f + (spore % 4) * .19f;
            Vector2 at = ground.Lerp(center, height * (1 - p * .46f))
                + new Vector2(MathF.Cos(angle) * w * (.11f + p * .05f),
                    MathF.Sin(angle) * w * .035f + p * p * w * (.08f + (spore % 3) * .025f));
            Color color = _context.Shielded || _context.Blocked
                ? new Color(.48f, .67f, .92f, alpha * .22f)
                : spore % 5 == 1
                    ? new Color(.76f, .49f, .19f, alpha * .27f)
                    : new Color(.73f, .13f, .69f,
                        alpha * (.31f + (_context.Critical && spore == 2 ? .08f : 0)));
            DrawSpore(at, w * (.009f + (spore % 2) * .003f), color);
        }
    }

    private void DrawSpore(Vector2 center, float radius, Color color)
    {
        if (radius <= .25f || color.A <= .002f)
            return;
        DrawCircle(center, radius * 2.2f, color with { A = color.A * .07f });
        DrawCircle(center, radius * 1.35f, color with { A = color.A * .18f });
        DrawCircle(center, radius * .62f,
            color.Lerp(new Color(.83f, .39f, .86f, color.A), .38f)
                with { A = color.A * .38f });
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        Vector2 contactCenter = ContactCenter();
        Vector2 contactGround = ContactGround();
        float minX = Math.Min(_context.Origin.X, Math.Min(contactCenter.X, contactGround.X)) - w * 1.15f;
        float maxX = Math.Max(_context.Origin.X, Math.Max(contactCenter.X, contactGround.X)) + w * 1.15f;
        float minY = Math.Min(_context.Origin.Y, Math.Min(contactCenter.Y, contactGround.Y))
            - w * 1.15f;
        float maxY = Math.Max(_context.Origin.Y, Math.Max(contactCenter.Y, contactGround.Y))
            + w * 1.15f;
        _carrier ??= new Polygon2D
        {
            Name = "HexOfFrailtyWitherField",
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

    private Vector2 ContactCenter() => _context.Hit && !_context.Blocked
        ? _context.Aim
        : _context.Endpoint;

    private Vector2 ContactGround() => _context.Hit && !_context.Blocked
        ? _context.TargetGround
        : _context.EndpointGround;

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }
}
