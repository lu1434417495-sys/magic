using System;
using Godot;

// A ground fissure carries the spell. Five jointed stone fingers rise once and
// close at committed contact; they do not create a lasting prop or extra hit.
internal sealed partial class BattleEarthenGraspEffect : BattleUnitSpellEffect
{
    private BattleUnitSpellEffectContext _context;
    private BattleUnitSpellEffectFrame _frame;
    private ShaderMaterial _material;
    private Polygon2D _carrier;

    internal override void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material)
    {
        _context = context; _material = material; ConfigureCarrier(material);
        material.SetShaderParameter("seed", (float)Math.Abs(context.Seed % 997));
        material.SetShaderParameter("origin", context.SourceGround);
        material.SetShaderParameter("aim", context.TargetGround);
        material.SetShaderParameter("endpoint", context.EndpointGround);
        material.SetShaderParameter("tile_width", context.TileWidth);
        Vector2 groundDirection = (context.EndpointGround - context.SourceGround).Normalized();
        material.SetShaderParameter("direction", groundDirection == Vector2.Zero
            ? context.Direction : groundDirection);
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
                DrawPalmSeal(_context.SourceGround, _frame.PhaseProgress, w);
                DrawGrit(_context.SourceGround, _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Flight:
                DrawFissure(_frame.FlightProgress, 1, w);
                DrawGrit(_context.SourceGround.Lerp(_context.EndpointGround,
                    _frame.FlightProgress), 1, w);
                break;
            case BattleUnitSpellEffectPhase.Impact:
                DrawFissure(1, 1 - _frame.RecoveryProgress * .62f, w);
                if (_context.Blocked) DrawRubbleBurst(_context.EndpointGround, _frame.PhaseProgress, w);
                else DrawFingers(_context.TargetGround, _context.Aim, _frame.PhaseProgress, w);
                break;
            case BattleUnitSpellEffectPhase.Miss:
                DrawFissure(1, 1 - _frame.PhaseProgress, w);
                DrawRubbleBurst(_context.EndpointGround, _frame.PhaseProgress, w * .72f);
                break;
            case BattleUnitSpellEffectPhase.Fizzle:
                DrawPalmSeal(_context.SourceGround, 1 - _frame.PhaseProgress, w);
                break;
        }
    }

    private void DrawPalmSeal(Vector2 center, float p, float w)
    {
        float alpha = Smooth(p);
        DrawArc(center, w * (.08f + p * .07f), .05f, MathF.PI - .05f, 18,
            new Color(.88f, .54f, .20f, alpha * .78f), Math.Max(1, w * .018f), true);
        for (int i = 0; i < 4; i++)
        {
            float x = (i - 1.5f) * w * .045f;
            DrawLine(center + new Vector2(x, 0), center + new Vector2(x * 1.32f, -w * .11f),
                new Color(.50f, .28f, .10f, alpha * .72f), Math.Max(1, w * .018f), true);
        }
    }

    private void DrawFissure(float progress, float alpha, float w)
    {
        Vector2 from = _context.SourceGround;
        Vector2 to = from.Lerp(_context.EndpointGround, Smooth(progress));
        Vector2 groundDirection = (_context.EndpointGround - _context.SourceGround).Normalized();
        if (groundDirection == Vector2.Zero) groundDirection = _context.Direction;
        Vector2 normal = groundDirection.Orthogonal();
        var points = new Vector2[17];
        for (int i = 0; i < points.Length; i++)
        {
            float t = i / (points.Length - 1f);
            float jag = (Hash(i * 17 + 5) - .5f) * w * (.07f + .03f * MathF.Sin(t * MathF.PI));
            points[i] = from.Lerp(to, t) + normal * jag;
        }
        DrawPolyline(points, new Color(.15f, .065f, .018f, alpha * .92f), Math.Max(2, w * .034f), true);
        DrawPolyline(points, new Color(1.05f, .55f, .16f, alpha * .58f), Math.Max(1, w * .009f), true);
        for (int i = 3; i < points.Length - 1; i += 3)
        {
            Vector2 branch = points[i] + normal * (i % 2 == 0 ? 1 : -1) * w * (.08f + Hash(i) * .07f);
            DrawLine(points[i], branch, new Color(.45f, .23f, .075f, alpha * .64f),
                Math.Max(1, w * .012f), true);
        }
    }

    private void DrawFingers(Vector2 ground, Vector2 gripCenter, float p, float w)
    {
        float fade = 1 - Smooth(p);
        float rise = Math.Min(1, .30f + (1 - p) * 1.4f);
        DrawColoredPolygon(new[] { ground + new Vector2(-w * .30f, 0), ground + new Vector2(0, -w * .075f),
            ground + new Vector2(w * .30f, 0), ground + new Vector2(0, w * .07f) },
            new Color(.16f, .08f, .02f, fade * .56f));
        for (int finger = 0; finger < 5; finger++)
        {
            float lane = (finger - 2) * w * .105f;
            float side = MathF.Sign(lane == 0 ? 1 : lane);
            Vector2 root = ground + new Vector2(lane, 0);
            Vector2 joint = root + new Vector2(-side * w * .035f, -w * (.17f + .03f * (finger % 2))) * rise;
            Vector2 claspPoint = gripCenter + new Vector2(lane * .20f, (finger - 2) * w * .012f);
            Vector2 tip = joint.Lerp(claspPoint, .58f + p * .15f);
            Color dark = new(.18f, .13f, .085f, fade * .98f);
            Color stone = finger % 2 == 0
                ? new Color(.50f, .37f, .22f, fade * .96f)
                : new Color(.42f, .34f, .25f, fade * .96f);
            Color facet = new(.91f, .69f, .35f, fade * .84f);
            DrawStoneSegment(root, joint, w * .047f, w * .037f, dark, stone, facet);
            DrawStoneSegment(joint, tip, w * .038f, w * .020f, dark, stone.Lightened(.10f), facet);
            DrawCircle(joint, w * .044f, dark);
            DrawCircle(joint + new Vector2(-w * .009f, -w * .009f), w * .026f, stone);
        }
        DrawGrit(ground, fade, w);
    }

    private void DrawStoneSegment(Vector2 from, Vector2 to, float fromHalfWidth, float toHalfWidth,
        Color dark, Color stone, Color facet)
    {
        Vector2 axis = to - from;
        Vector2 normal = axis.LengthSquared() > .001f ? axis.Normalized().Orthogonal() : Vector2.Right;
        Vector2 a = from + normal * fromHalfWidth;
        Vector2 b = to + normal * toHalfWidth;
        Vector2 c = to - normal * toHalfWidth;
        Vector2 d = from - normal * fromHalfWidth;
        DrawColoredPolygon(new[] { a, b, c, d }, dark);
        Vector2 insetFrom = from.Lerp(to, .10f);
        Vector2 insetTo = from.Lerp(to, .88f);
        DrawColoredPolygon(new[] { insetFrom + normal * fromHalfWidth * .58f,
            insetTo + normal * toHalfWidth * .62f, insetTo - normal * toHalfWidth * .18f,
            insetFrom - normal * fromHalfWidth * .24f }, stone);
        DrawColoredPolygon(new[] { insetFrom + normal * fromHalfWidth * .48f,
            insetTo + normal * toHalfWidth * .52f, insetFrom - normal * fromHalfWidth * .02f }, facet);
        DrawPolyline(new[] { a, b, c, d, a }, facet.Darkened(.24f),
            Math.Max(1, _context.TileWidth * .008f), true);
    }

    private void DrawGrit(Vector2 center, float alpha, float w)
    {
        for (int i = 0; i < 12; i++)
        {
            float angle = Hash(i + 71) * MathF.Tau;
            float radius = w * (.04f + Hash(i + 93) * .24f);
            Vector2 at = center + Vector2.FromAngle(angle) * radius
                + Vector2.Up * w * .05f * MathF.Sin(_frame.ElapsedSeconds * 5 + i);
            DrawCircle(at, w * (.007f + Hash(i + 117) * .009f),
                new Color(.72f, .43f, .16f, alpha * .58f));
        }
    }

    private void DrawRubbleBurst(Vector2 center, float p, float w)
    {
        float alpha = 1 - Smooth(p);
        for (int i = 0; i < 10; i++)
        {
            Vector2 ray = Vector2.FromAngle(i * 2.399963f + .4f);
            Vector2 at = center + ray * w * (.04f + p * (.12f + Hash(i) * .14f));
            float r = w * (.012f + Hash(i + 33) * .018f);
            DrawColoredPolygon(new[] { at + Vector2.Up * r, at + Vector2.Right * r,
                at + Vector2.Down * r, at + Vector2.Left * r },
                new Color(.58f, .31f, .09f, alpha * .82f));
        }
    }

    private float Hash(int salt)
    {
        uint value = unchecked((uint)(_context.Seed * 97 + salt * 7919));
        value ^= value >> 16; value *= 0x7feb352d;
        return (value & 0xffff) / 65535f;
    }

    private void ConfigureCarrier(ShaderMaterial material)
    {
        float w = _context.TileWidth;
        float minX = Math.Min(Math.Min(_context.SourceGround.X, _context.EndpointGround.X),
            _context.Aim.X) - w * .70f;
        float maxX = Math.Max(Math.Max(_context.SourceGround.X, _context.EndpointGround.X),
            _context.Aim.X) + w * .70f;
        float minY = Math.Min(Math.Min(_context.SourceGround.Y, _context.EndpointGround.Y),
            _context.Aim.Y) - w * .50f;
        float maxY = Math.Max(Math.Max(_context.SourceGround.Y, _context.EndpointGround.Y),
            _context.Aim.Y) + w * .42f;
        _carrier ??= new Polygon2D { Name = "EarthenGraspHeat", Color = Colors.White, ZIndex = -1 };
        if (_carrier.GetParent() == null) AddChild(_carrier);
        _carrier.Polygon = new[] { new Vector2(minX, minY), new Vector2(maxX, minY),
            new Vector2(maxX, maxY), new Vector2(minX, maxY) };
        _carrier.Material = material;
        material.SetShaderParameter("carrier_rect", new Vector4(minX, minY, maxX - minX, maxY - minY));
    }

    internal override void DetachMaterial() { if (_carrier != null) _carrier.Material = null; }
    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
}
