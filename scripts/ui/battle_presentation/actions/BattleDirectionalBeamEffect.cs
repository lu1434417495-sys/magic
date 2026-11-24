using System;
using Godot;

// A long dragon is split at committed cells so foreground occlusion follows the
// body as well as the head. All geometry is presentation-only.
internal partial class BattleDirectionalBeamEffect : Node2D
{
    private Vector2[] _path = Array.Empty<Vector2>();
    private BattleDirectionalBeamStrip[] _strips = Array.Empty<BattleDirectionalBeamStrip>();
    private Texture2D _texture;
    private float _size, _travel, _fade, _charge, _tailSpan;
    private int _level;
    private Color _tint;
    private bool _released, _blocked;

    internal void Configure(Vector2[] path, int[] depths, float size, Color tint, int level, Texture2D texture,
        bool blocked, CanvasItemMaterial spiritMaterial)
    {
        _path = (Vector2[])path.Clone(); _size = size; _tint = tint; _level = level; _texture = texture; _blocked = blocked;
        float distance = 0;
        for (int i = 1; i < path.Length; i++) distance += path[i].DistanceTo(path[i - 1]);
        _tailSpan = size * 3.9f / Math.Max(size * .1f, distance);
        if (_strips.Length == path.Length - 1) return;
        _strips = new BattleDirectionalBeamStrip[path.Length - 1];
        for (int i = 0; i < _strips.Length; i++)
        {
            _strips[i] = new() { Name = $"DragonStrip{i}", OwnerEffect = this, Segment = i,
                ZAsRelative = false, ZIndex = depths[i] + 1, Material = spiritMaterial };
            AddChild(_strips[i]);
        }
    }

    internal void Seek(bool released, float charge, float travel, float fade)
    {
        _released = released; _charge = charge; _travel = travel; _fade = fade; QueueRedraw();
        foreach (var strip in _strips) strip.QueueRedraw();
    }

    internal Vector2 Point(float t)
    {
        if (_path.Length == 0) return Vector2.Zero;
        float index = Mathf.Clamp(t, 0, 1) * (_path.Length - 1);
        int first = Math.Min((int)index, _path.Length - 1);
        return _path[first].Lerp(_path[Math.Min(first + 1, _path.Length - 1)], index - first);
    }

    private Vector2 Forward(float t)
    {
        Vector2 direction = (Point(Math.Min(1, t + .008f)) - Point(Math.Max(0, t - .008f))).Normalized();
        return direction.LengthSquared() > .1f ? direction : Vector2.Right;
    }

    internal void DrawStrip(CanvasItem canvas, int segment)
    {
        if (!_released || _texture == null || _fade >= 1) return;
        float start = Math.Max(segment / (float)_strips.Length, Math.Max(0, _travel - _tailSpan));
        float end = Math.Min((segment + 1f) / _strips.Length, _travel);
        if (end - start < .00001f) return;
        float height = _size * 3.9f * _texture.GetHeight() / _texture.GetWidth();
        // Keep the antlers above the jaw when the attack points left.
        float upright = (_path[^1] - _path[0]).X < 0 ? 1 : -1;
        const int pieces = 12;
        for (int i = 0; i < pieces; i++)
        {
            float a = Mathf.Lerp(start, end, i / (float)pieces), b = Mathf.Lerp(start, end, (i + 1f) / pieces);
            float ua = 1 - (_travel - a) / _tailSpan, ub = 1 - (_travel - b) / _tailSpan;
            // Parallel cross sections remain well formed even at a sharp height
            // step. Following a different tangent at each edge folds wide quads.
            Vector2 sa = (_path[^1] - _path[0]).Normalized().Orthogonal() * upright, sb = sa;
            Vector2 A = Point(a) + sa * Sway(ua), B = Point(b) + sb * Sway(ub);
            float alpha = (1 - _fade) * (1 - .25f * _fade * MathF.Sin(i * 2.7f + segment));
            // Feather the revealed end at the blade instead of exposing a hard
            // rectangular slice through the neck during the first travel cells.
            float edge = _tailSpan * .065f;
            Color ca = Colors.White with { A = alpha * SpiritDensity(ua) * Mathf.SmoothStep(0, edge, a) };
            Color cb = Colors.White with { A = alpha * SpiritDensity(ub) * Mathf.SmoothStep(0, edge, b) };
            canvas.DrawPrimitive(new[] { A - sa * height * .5f, B - sb * height * .5f,
                    B + sb * height * .5f, A + sa * height * .5f },
                new[] { ca, cb, cb, ca },
                new[] { new Vector2(ua, 0), new Vector2(ub, 0), new Vector2(ub, 1), new Vector2(ua, 1) }, _texture);
        }
    }

    // Additive light leaves the board visible through the body. Keep the face
    // and antlers readable while the long torso breathes like dispersed aura.
    private float SpiritDensity(float u) => Mathf.Lerp(.24f, .50f, Mathf.SmoothStep(.58f, .96f, u))
        * (.90f + .10f * MathF.Sin(u * 18 - _travel * 10));

    private float Sway(float u) => MathF.Sin(u * MathF.Tau * 1.7f - _travel * 10) * _size * .038f * (1 - u);

    public override void _Draw()
    {
        if (_path.Length < 2) return;
        Vector2 forward = Forward(_travel), side = forward.Orthogonal();
        Color white = _tint.Lerp(Colors.White, .9f);
        if (!_released)
        {
            float strength = Mathf.SmoothStep(0, 1, _charge) * (1 - _fade);
            for (int ribbon = 0; ribbon < 5; ribbon++)
            {
                var points = new Vector2[33];
                for (int i = 0; i < points.Length; i++)
                {
                    float t = i / 32f, radius = (1 - t) * _size * (.58f - .15f * strength);
                    float angle = t * MathF.Tau * .8f + _charge * 6 + ribbon * MathF.Tau / 5;
                    points[i] = _path[0] + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .68f) * radius;
                }
                DrawPolyline(points, _tint with { A = strength * .12f }, _size * .072f, true);
                DrawPolyline(points, white with { A = strength * .7f }, Math.Max(1, _size * .012f), true);
            }
            for (int i = 0; i < 20; i++)
            {
                float p = (_charge * 1.6f + i * .137f) % 1;
                Vector2 ray = Vector2.FromAngle(i * 2.4f);
                Vector2 at = _path[0] + ray * _size * (1 - p) * .75f;
                DrawLine(at, at - ray * _size * .07f, white with { A = strength * p }, Math.Max(1, _size * .009f), true);
            }
            for (int layer = 7; layer > 0; layer--)
                DrawCircle(_path[0], _size * (.025f + strength * .018f) * layer,
                    _tint with { A = strength * .045f * (8 - layer) });
            DrawCircle(_path[0], _size * (.025f + strength * .025f), white with { A = strength });
            return;
        }

        float alpha = 1 - _fade;
        for (int ribbon = 0; ribbon < 3; ribbon++)
        {
            var points = new Vector2[49];
            for (int i = 0; i < points.Length; i++)
            {
                float t = i / 48f, path = Math.Max(0, _travel - _tailSpan * 1.1f * (1 - t));
                points[i] = Point(path) + side * MathF.Sin(t * 8 - _travel * 12 + ribbon * 2.1f)
                    * _size * (.09f + ribbon * .07f) * MathF.Sin(t * MathF.PI);
            }
            DrawPolyline(points, _tint with { A = alpha * .15f }, _size * .044f, true);
            DrawPolyline(points, white with { A = alpha * .6f }, Math.Max(1, _size * .01f), true);
        }
        Vector2 head = Point(_travel);
        float flash = alpha * Math.Max(0, 1 - _travel * 5);
        for (int i = 0; i < 12; i++)
        {
            Vector2 ray = Vector2.FromAngle(i * MathF.Tau / 12);
            DrawLine(_path[0] + ray * _size * .08f, _path[0] + ray * _size * (.4f + _travel),
                white with { A = flash * .8f }, Math.Max(1, _size * .014f), true);
        }
        int motes = 28 + _level * 2;
        for (int i = 0; i < motes; i++)
        {
            float age = (_travel * 1.7f + i * .173f) % 1;
            float path = Math.Max(0, _travel - _tailSpan * age);
            Vector2 at = Point(path) + side * MathF.Sin(i * 2.4f) * _size * (.14f + age * .28f + _fade * .25f);
            DrawLine(at, at - forward * _size * (.035f + age * .085f),
                i % 7 == 0 ? new Color(1, .86f, .47f, alpha * (1 - age)) : white with { A = alpha * (1 - age) * .8f },
                Math.Max(1, _size * .008f), true);
        }
        // Peel forward into streaks on expiry; never imply a radial damage burst.
        if (_fade > 0)
            for (int i = -3; i <= 3; i++)
            {
                Vector2 at = head - forward * _size * (.2f + Math.Abs(i) * .1f)
                    + side * i * _size * (.045f + _fade * .055f);
                DrawLine(at, at + forward * (_blocked ? -1 : 1) * _size * (.18f + _fade * .35f),
                    white with { A = MathF.Sin(_fade * MathF.PI) * .55f }, Math.Max(1, _size * .018f), true);
            }
    }
}

internal partial class BattleDirectionalBeamStrip : Node2D
{
    internal BattleDirectionalBeamEffect OwnerEffect;
    internal int Segment;
    public override void _Draw() => OwnerEffect.DrawStrip(this, Segment);
}
