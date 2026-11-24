using System;
using Godot;

// A translucent frost core condenses during windup, accelerates as one long
// piercing lance, then disperses into a brief cloud of fine ice mist.
internal sealed partial class BattleIceLanceEffect : BattleUnitSpellEffect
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

        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 991));
        material.SetShaderParameter("tint", new Vector3(context.Tint.R, context.Tint.G, context.Tint.B));
        material.SetShaderParameter("tile_width", context.TileWidth);
        material.SetShaderParameter("direction", context.Direction);
        material.SetShaderParameter("origin", context.Origin);
        material.SetShaderParameter("aim", context.Aim);
        material.SetShaderParameter("endpoint", context.Endpoint);
        material.SetShaderParameter("source_ground", context.SourceGround);
        material.SetShaderParameter("target_ground", context.TargetGround);
        material.SetShaderParameter("endpoint_ground", context.EndpointGround);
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
                DrawCondensingMotes(_frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                DrawContactMotes(_frame.PhaseProgress, w, _context.Blocked
                    ? _context.Endpoint : _context.Aim);
                break;
            case BattleUnitSpellEffectPhase.Miss:
                DrawPassingMotes(_frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawFizzleMotes(_frame.PhaseProgress, w);
                break;
        }
    }

    private void UpdateMaterialPose(BattleUnitSpellEffectFrame frame)
    {
        float w = _context.TileWidth;
        float p = Smooth(frame.PhaseProgress);
        Vector2 center;
        Vector2 ground;
        Vector2 impactCenter = _context.Hit && !_context.Blocked ? _context.Aim : _context.Endpoint;
        float length;
        float width;
        float bodyAlpha;
        float mistAlpha;
        float impactStrength = 0;

        switch (frame.Phase)
        {
            case BattleUnitSpellEffectPhase.Charge:
                center = _context.Origin - _context.Direction * w * (.15f - p * .07f);
                ground = _context.SourceGround;
                length = w * (.18f + p * 1.00f);
                width = w * (.042f + p * .058f);
                bodyAlpha = p * .88f;
                mistAlpha = p * .52f;
                break;

            case BattleUnitSpellEffectPhase.Flight:
                float travel = Accelerate(frame.FlightProgress);
                center = _context.Origin.Lerp(_context.Endpoint, travel);
                ground = _context.SourceGround.Lerp(_context.EndpointGround, travel);
                length = w * 1.24f;
                width = w * .102f;
                bodyAlpha = .94f;
                mistAlpha = .82f;
                break;

            case BattleUnitSpellEffectPhase.Impact:
                ground = _context.Blocked ? _context.EndpointGround : _context.TargetGround;
                if (_context.Blocked)
                {
                    center = _context.Endpoint - _context.Direction * w * (.24f + p * .14f);
                    length = w * (.82f - p * .40f);
                    width = w * (.094f - p * .020f);
                    bodyAlpha = (1 - Smooth(Math.Clamp(p / .24f, 0, 1))) * .76f;
                }
                else
                {
                    center = _context.Aim + _context.Direction * w * (.08f + p * .12f);
                    length = w * (1.20f - p * .56f);
                    width = w * (.098f - p * .022f);
                    bodyAlpha = (1 - Smooth(Math.Clamp(p / .22f, 0, 1))) * .90f;
                }
                mistAlpha = 1 - Smooth(Math.Clamp((p - .38f) / .62f, 0, 1));
                impactStrength = Smooth(Math.Clamp(p / .10f, 0, 1)) * (1 - p);
                break;

            case BattleUnitSpellEffectPhase.Miss:
                center = _context.Endpoint + _context.Direction * w * p * .78f;
                ground = _context.EndpointGround + _context.Direction * w * p * .78f;
                length = w * 1.20f;
                width = w * .094f;
                bodyAlpha = (1 - p) * .88f;
                mistAlpha = (1 - Smooth(Math.Clamp((p - .28f) / .72f, 0, 1))) * .70f;
                break;

            default:
                center = _context.Origin + Vector2.Down * w * p * .10f;
                ground = _context.SourceGround + Vector2.Down * w * p * .05f;
                length = w * (1.08f - p * .62f);
                width = w * (.092f - p * .028f);
                bodyAlpha = (1 - p) * .68f;
                mistAlpha = (1 - p) * .62f;
                break;
        }

        _material.SetShaderParameter("visual_center", center);
        _material.SetShaderParameter("ground_center", ground);
        _material.SetShaderParameter("impact_center", impactCenter);
        _material.SetShaderParameter("body_length", length);
        _material.SetShaderParameter("body_width", width);
        _material.SetShaderParameter("body_alpha", bodyAlpha);
        _material.SetShaderParameter("mist_alpha", mistAlpha);
        _material.SetShaderParameter("impact_strength", impactStrength);
    }

    private void DrawCondensingMotes(float progress, float w)
    {
        float p = Smooth(progress);
        Vector2 normal = _context.Direction.Orthogonal();
        for (int i = 0; i < 9; i++)
        {
            float lane = i - 4;
            float along = w * (.26f * (1 - p) + .035f * (i % 3));
            Vector2 at = _context.Origin - _context.Direction * along
                + normal * lane * w * .026f * (1 - p * .72f);
            float radius = w * (.007f + (i % 3) * .003f);
            DrawCircle(at, radius, new Color(.56f, .91f, 1.12f, p * (.10f + (i % 2) * .035f)));
        }
    }

    private void DrawContactMotes(float progress, float w, Vector2 center)
    {
        float p = Smooth(progress);
        float alpha = 1 - p;
        int count = _context.Critical ? 14 : 10;
        for (int i = 0; i < count; i++)
        {
            float angle = i * 2.399963f + .24f;
            Vector2 ray = Vector2.FromAngle(angle);
            Vector2 at = center + ray * w * (.035f + p * (.12f + (i % 4) * .025f));
            float radius = w * (.006f + (i % 3) * .003f);
            DrawCircle(at, radius, new Color(.60f, 1.00f, 1.20f, alpha * .20f));

            if (i >= 4 || (i & 1) != 0)
                continue;
            Vector2 tangent = ray.Orthogonal();
            DrawColoredPolygon(new[]
            {
                at + ray * radius * 1.8f,
                at + tangent * radius * .55f,
                at - ray * radius * .85f,
                at - tangent * radius * .45f,
            }, new Color(.48f, .92f, 1.16f, alpha * .18f));
        }
    }

    private void DrawPassingMotes(float progress, float w)
    {
        float p = Smooth(progress);
        Vector2 head = _context.Endpoint + _context.Direction * w * p * .78f;
        Vector2 normal = _context.Direction.Orthogonal();
        for (int i = 0; i < 7; i++)
        {
            Vector2 at = head - _context.Direction * w * (.30f + i * .11f)
                + normal * w * MathF.Sin(i * 1.73f + p * 4) * .045f;
            DrawCircle(at, w * (.006f + (i % 2) * .003f),
                new Color(.42f, .84f, 1.08f, (1 - p) * .12f));
        }
    }

    private void DrawFizzleMotes(float progress, float w)
    {
        float p = Smooth(progress);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * 2.399963f + .5f;
            Vector2 ray = Vector2.FromAngle(angle);
            Vector2 at = _context.Origin + ray * w * (.025f + p * (.08f + (i % 3) * .018f))
                + Vector2.Down * w * p * .06f;
            DrawCircle(at, w * (.006f + (i % 3) * .002f),
                new Color(.43f, .82f, 1.05f, (1 - p) * .14f));
        }
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(Math.Min(_context.Origin.X, _context.Aim.X), Math.Min(_context.Endpoint.X,
            Math.Min(_context.SourceGround.X, Math.Min(_context.TargetGround.X, _context.EndpointGround.X)))) - w * 2.35f;
        float maxX = Math.Max(Math.Max(_context.Origin.X, _context.Aim.X), Math.Max(_context.Endpoint.X,
            Math.Max(_context.SourceGround.X, Math.Max(_context.TargetGround.X, _context.EndpointGround.X)))) + w * 2.35f;
        float minY = Math.Min(Math.Min(_context.Origin.Y, _context.Aim.Y), Math.Min(_context.Endpoint.Y,
            Math.Min(_context.SourceGround.Y, Math.Min(_context.TargetGround.Y, _context.EndpointGround.Y)))) - w * 2.35f;
        float maxY = Math.Max(Math.Max(_context.Origin.Y, _context.Aim.Y), Math.Max(_context.Endpoint.Y,
            Math.Max(_context.SourceGround.Y, Math.Max(_context.TargetGround.Y, _context.EndpointGround.Y)))) + w * 2.35f;

        _carrier ??= new Polygon2D
        {
            Name = "IceLanceVolume",
            Color = Colors.White,
            ZIndex = -1,
        };
        if (_carrier.GetParent() == null)
            AddChild(_carrier);
        _carrier.Polygon = new[]
        {
            new Vector2(minX, minY),
            new Vector2(maxX, minY),
            new Vector2(maxX, maxY),
            new Vector2(minX, maxY),
        };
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

    private static float Accelerate(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (.72f + .28f * value);
    }
}
