using System;
using Godot;

// Thin mauve whispers cross the lane, then orbit the target's head as broken
// ghost mouths. The response stays visual and deliberately avoids hard recoil.
internal sealed partial class BattleFearWhisperEffect : BattleUnitSpellEffect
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
                DrawHush(_context.Origin, _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Flight:
                DrawWhispers(_frame.FlightProgress, 1, w);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                if (_context.Blocked) DrawMutedEcho(_context.Endpoint, _frame.PhaseProgress, w);
                else DrawMouthOrbit(_context.Aim - Vector2.Up * w * .12f, _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Miss:
                DrawWhispers(1, 1 - _frame.PhaseProgress, w);
                DrawMutedEcho(_context.Endpoint, _frame.PhaseProgress, w * .75f);
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawHush(_context.Origin, 1 - _frame.PhaseProgress, w);
                break;
        }
    }

    private void DrawHush(Vector2 center, float p, float w)
    {
        float alpha = Smooth(p);
        for (int ribbon = 0; ribbon < 4; ribbon++)
        {
            float angle = ribbon * MathF.Tau / 4 + _frame.ElapsedSeconds * (.7f + ribbon * .09f);
            Vector2 at = center + Vector2.FromAngle(angle) * w * (.05f + .09f * p);
            DrawArc(at, w * (.035f + ribbon * .006f), angle, angle + MathF.PI * 1.25f, 12,
                new Color(.86f, .34f, 1.05f, alpha * .55f), Math.Max(1, w * .006f), true);
        }
    }

    private void DrawWhispers(float progress, float alpha, float w)
    {
        float reach = Smooth(progress);
        Vector2 normal = _context.Direction.Orthogonal();
        for (int whisper = 0; whisper < 8; whisper++)
        {
            float lane = Math.Clamp(reach - whisper * .095f, 0, 1);
            if (lane <= .001f) continue;
            float sway = MathF.Sin(_frame.ElapsedSeconds * (3.5f + whisper * .17f) + whisper * 1.9f);
            Vector2 at = _context.Origin.Lerp(_context.Endpoint, lane)
                + normal * sway * w * (.035f + (whisper % 3) * .010f);
            Vector2 tail = at - _context.Direction * w * (.055f + (whisper % 2) * .025f);
            Vector2 tip = at + _context.Direction * w * .030f;
            DrawPolyline(new[] { tail, at + normal * sway * w * .018f, tip },
                whisper % 2 == 0 ? new Color(.90f, .34f, 1.10f, alpha * .56f)
                    : new Color(.51f, .18f, .76f, alpha * .48f),
                Math.Max(1, w * .007f), true);
            Vector2 mouthAxis = normal * w * .025f;
            DrawPolyline(new[] { at - mouthAxis, at + _context.Direction * w * .012f,
                at + mouthAxis }, new Color(1.08f, .49f, 1.15f, alpha * .65f),
                Math.Max(1, w * .006f), true);
        }
    }

    private void DrawMouthOrbit(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        for (int mouth = 0; mouth < 4; mouth++)
        {
            float angle = mouth * MathF.Tau / 4 + _frame.ElapsedSeconds * (1.25f + mouth * .13f);
            Vector2 at = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .45f)
                * w * (.20f + mouth * .018f);
            Vector2 tangent = Vector2.FromAngle(angle + MathF.PI * .5f);
            float open = .45f + .55f * MathF.Abs(MathF.Sin(_frame.ElapsedSeconds * 7 + mouth));
            Vector2 left = at - tangent * w * .038f;
            Vector2 right = at + tangent * w * .038f;
            DrawPolyline(new[] { left, at + Vector2.Down * w * .018f * open, right },
                new Color(1.08f, .46f, 1.13f, alpha * .72f), Math.Max(1, w * .007f), true);
            DrawPolyline(new[] { left, at - Vector2.Down * w * .018f * open, right },
                new Color(.52f, .18f, .72f, alpha * .62f), Math.Max(1, w * .006f), true);
            Vector2 tail = at - _context.Direction * w * .11f
                + _context.Direction.Orthogonal() * MathF.Sin(_frame.ElapsedSeconds * 5 + mouth) * w * .025f;
            DrawLine(at, tail, new Color(.74f, .25f, .91f, alpha * .28f), Math.Max(1, w * .009f), true);
        }
        DrawArc(center, w * (.11f + p * .10f), 0, MathF.Tau, 28,
            new Color(.65f, .22f, .83f, alpha * .24f), Math.Max(1, w * .006f), true);
    }

    private void DrawMutedEcho(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        for (int echo = 0; echo < 3; echo++)
        {
            float radius = w * (.07f + echo * .055f + p * .10f);
            DrawArc(center, radius, -.68f, .68f, 14,
                new Color(.76f, .30f, 1.02f, alpha * (.50f - echo * .09f)),
                Math.Max(1, w * .007f), true);
        }
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(_context.Origin.X, _context.Endpoint.X) - w * .68f;
        float maxX = Math.Max(_context.Origin.X, _context.Endpoint.X) + w * .68f;
        float minY = Math.Min(_context.Origin.Y, _context.Endpoint.Y) - w * .72f;
        float maxY = Math.Max(_context.Origin.Y, _context.Endpoint.Y) + w * .65f;
        _carrier ??= new Polygon2D { Name = "FearWhisperMist", Color = Colors.White, ZIndex = -1 };
        if (_carrier.GetParent() == null) AddChild(_carrier);
        _carrier.Polygon = new[] { new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY) };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect", new Vector4(minX, minY, maxX - minX, maxY - minY));
    }

    internal override void DetachMaterial() { if (_carrier != null) _carrier.Material = null; }
    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
}
