using System;
using Godot;

// A compact gold-cyan plasma point snaps forward with curved streamers. The
// short contact forks are a visual discharge of one frozen single-target hit.
internal sealed partial class BattleSparkJavelinEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;
    private Polygon2D _carrier;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context;
        _material = material;
        Material = null;
        ConfigureCarrier(material);
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 977));
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("tile_width", context.TileWidth);
        material.SetShaderParameter("direction", context.Direction);
        material.SetShaderParameter("origin", context.Origin);
        material.SetShaderParameter("aim", context.Aim);
        material.SetShaderParameter("endpoint", context.Endpoint);
        material.SetShaderParameter("hit", context.Hit ? 1f : 0f);
        material.SetShaderParameter("blocked", context.Blocked ? 1f : 0f);
        material.SetShaderParameter("shielded", context.Shielded ? 1f : 0f);
        material.SetShaderParameter("critical", context.Critical ? 1f : 0f);
    }

    internal override void Seek(BattleUnitSpellEffectFrame frame)
    {
        _frame = frame;
        _material.SetShaderParameter("elapsed", frame.ElapsedSeconds);
        _material.SetShaderParameter("phase", (float)frame.Phase);
        _material.SetShaderParameter("phase_progress", frame.PhaseProgress);
        UpdateMaterialPose(frame);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = _context.TileWidth;
        switch (_frame.Phase)
        {
            case BattleUnitSpellEffectPhase.Charge:
                DrawSparks(_context.Origin, _frame.PhaseProgress,
                    MathF.Sin(MathF.PI * Smooth(_frame.PhaseProgress)), w, 7);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                DrawSparks(_context.Blocked ? _context.Endpoint : _context.Aim,
                    _frame.PhaseProgress, 1 - Smooth(_frame.PhaseProgress), w,
                    _context.Critical ? 12 : 8);
                break;
            case BattleUnitSpellEffectPhase.Miss:
                Vector2 miss = _context.Endpoint + _context.Direction * w
                    * Smooth(_frame.PhaseProgress) * .88f;
                DrawSparks(miss, _frame.PhaseProgress,
                    1 - Smooth(_frame.PhaseProgress), w, 6);
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawSparks(_context.Origin, _frame.PhaseProgress,
                    1 - Smooth(_frame.PhaseProgress), w, 8);
                break;
        }
    }

    private void UpdateMaterialPose(BattleUnitSpellEffectFrame frame)
    {
        float w = _context.TileWidth;
        float p = Smooth(frame.PhaseProgress);
        Vector2 head;
        Vector2 ground;
        Vector2 impactCenter = _context.Blocked ? _context.Endpoint : _context.Aim;
        float bodyLength;
        float bodyWidth;
        float bodyAlpha;
        float filamentAlpha;
        float trailLength = 0;
        float contactStrength = 0;

        switch (frame.Phase)
        {
            case BattleUnitSpellEffectPhase.Charge:
                head = _context.Origin + _context.Direction * w * (.06f + p * .12f);
                ground = _context.SourceGround;
                bodyLength = w * (.18f + p * .44f);
                bodyWidth = w * (.020f + p * .028f);
                bodyAlpha = p * .94f;
                filamentAlpha = p * .78f;
                break;

            case BattleUnitSpellEffectPhase.Flight:
                float travel = Fast(frame.FlightProgress);
                head = _context.Origin.Lerp(_context.Endpoint, travel);
                ground = _context.SourceGround.Lerp(_context.EndpointGround, travel);
                bodyLength = w * .70f;
                bodyWidth = w * .048f;
                bodyAlpha = .98f;
                filamentAlpha = .94f;
                trailLength = _context.Origin.DistanceTo(head);
                break;

            case BattleUnitSpellEffectPhase.Impact:
                head = impactCenter - _context.Direction * w * (.10f - p * .12f);
                ground = _context.Blocked ? _context.EndpointGround : _context.TargetGround;
                bodyLength = w * (.64f - p * .34f);
                bodyWidth = w * (.046f - p * .012f);
                bodyAlpha = 1 - Smooth(Math.Clamp(p / .18f, 0, 1));
                filamentAlpha = 1 - Smooth(Math.Clamp((p - .08f) / .56f, 0, 1));
                contactStrength = Smooth(Math.Clamp(p / .055f, 0, 1)) * (1 - Smooth(p));
                break;

            case BattleUnitSpellEffectPhase.Miss:
                head = _context.Endpoint + _context.Direction * w * p * .88f;
                ground = _context.EndpointGround + _context.Direction * w * p * .88f;
                bodyLength = w * .66f;
                bodyWidth = w * .044f;
                bodyAlpha = 1 - Smooth(Math.Clamp((p - .18f) / .82f, 0, 1));
                filamentAlpha = 1 - Smooth(Math.Clamp((p - .12f) / .88f, 0, 1));
                break;

            default:
                head = _context.Origin + Vector2.Down * w * p * .08f;
                ground = _context.SourceGround + Vector2.Down * w * p * .04f;
                bodyLength = w * (.58f - p * .30f);
                bodyWidth = w * (.042f - p * .014f);
                bodyAlpha = 1 - p;
                filamentAlpha = 1 - Smooth(Math.Clamp((p - .10f) / .90f, 0, 1));
                break;
        }

        _material.SetShaderParameter("head", head);
        _material.SetShaderParameter("ground_center", ground);
        _material.SetShaderParameter("impact_center", impactCenter);
        _material.SetShaderParameter("body_length", bodyLength);
        _material.SetShaderParameter("body_width", bodyWidth);
        _material.SetShaderParameter("body_alpha", bodyAlpha);
        _material.SetShaderParameter("filament_alpha", filamentAlpha);
        _material.SetShaderParameter("trail_length", trailLength);
        _material.SetShaderParameter("contact_strength", contactStrength);
    }

    private void DrawSparks(Vector2 center, float progress, float alpha, float w, int count)
    {
        float p = Smooth(progress);
        for (int i = 0; i < count; i++)
        {
            float angle = i * 2.399963f + p * 2.8f;
            Vector2 ray = Vector2.FromAngle(angle);
            Vector2 at = center + ray * w * (.025f + p * (.075f + (i % 3) * .025f));
            Color color = i % 3 == 0
                ? new Color(.08f, .72f, .91f, alpha * .30f)
                : new Color(1.00f, .68f, .12f, alpha * .34f);
            DrawCircle(at, w * (.0055f + (i % 2) * .0030f), color);
        }
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(Math.Min(_context.Origin.X, _context.Aim.X), Math.Min(_context.Endpoint.X,
            Math.Min(_context.SourceGround.X, Math.Min(_context.TargetGround.X, _context.EndpointGround.X)))) - w * 2.4f;
        float maxX = Math.Max(Math.Max(_context.Origin.X, _context.Aim.X), Math.Max(_context.Endpoint.X,
            Math.Max(_context.SourceGround.X, Math.Max(_context.TargetGround.X, _context.EndpointGround.X)))) + w * 2.4f;
        float minY = Math.Min(Math.Min(_context.Origin.Y, _context.Aim.Y), Math.Min(_context.Endpoint.Y,
            Math.Min(_context.SourceGround.Y, Math.Min(_context.TargetGround.Y, _context.EndpointGround.Y)))) - w * 2.4f;
        float maxY = Math.Max(Math.Max(_context.Origin.Y, _context.Aim.Y), Math.Max(_context.Endpoint.Y,
            Math.Max(_context.SourceGround.Y, Math.Max(_context.TargetGround.Y, _context.EndpointGround.Y)))) + w * 2.4f;
        _carrier ??= new Polygon2D { Name = "SparkJavelinVolume", Color = Colors.White, ZIndex = -1 };
        if (_carrier.GetParent() == null)
            AddChild(_carrier);
        _carrier.Polygon = new[] { new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY) };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect", new Vector4(minX, minY, maxX - minX, maxY - minY));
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

    private static float Fast(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return 1 - MathF.Pow(1 - value, 3.8f);
    }
}
