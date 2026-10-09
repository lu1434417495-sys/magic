using System;
using System.Collections.Generic;
using Godot;

internal enum BattleFireballEffectKind
{
    Core, Trail, Glow, GroundGlow, Shadow, GroundFlame, Scorch, Burst, Ring, Jet, Puff, Cling, Shield, Blocked,
}

// Local flame drawing only. The action player supplies immutable anchors, the owning
// cell's ground basis and the clock; nothing here reads battle state or randomness.
public partial class BattleFireballEffect : Node2D
{
    // fire_atlas.png: frames 0-7 loop the projectile core, 8-14 burn, 15-19 cool into smoke.
    private const int Columns = 4, Rows = 5;
    private static readonly Vector2[] TriangleUvs = new Vector2[3];
    private static readonly Vector2[] QuadUvs = new Vector2[4];
    private Texture2D _atlas;
    private BattleFireballEffectKind _kind;
    private float _width;
    // Screen vectors of one board step along x and y. Flat kinds are drawn in cell units.
    private Transform2D _ground = Transform2D.Identity;
    private Vector2 _axis = Vector2.Right;
    private float _rise;
    private float _thickness = 0.5f;
    private Color _tint = Colors.White;
    private int _seed;
    private float _progress;
    private float _opacity = 1;
    private Vector2[] _trail = Array.Empty<Vector2>();

    internal BattleFireballEffectKind Kind => _kind;

    internal void Configure(BattleFireballEffectKind kind, Texture2D atlas, float width, Transform2D ground,
        int seed = 0, Vector2? axis = null, float rise = 0, float thickness = 0.5f, Color? tint = null)
    {
        _kind = kind;
        _atlas = atlas;
        _width = width;
        _ground = ground;
        _seed = seed;
        _axis = axis ?? Vector2.Right;
        _rise = rise;
        _thickness = thickness;
        _tint = tint ?? Colors.White;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    internal void Seek(float progress, float opacity = 1)
    {
        _progress = Math.Clamp(progress, 0, 1);
        _opacity = Math.Clamp(opacity, 0, 1);
        QueueRedraw();
    }

    // Trail points are in this node's space, head first.
    internal void SetTrail(Vector2[] points, float opacity)
    {
        _trail = points ?? Array.Empty<Vector2>();
        _opacity = Math.Clamp(opacity, 0, 1);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_opacity <= 0) return;
        float p = _progress;
        switch (_kind)
        {
            case BattleFireballEffectKind.Core:
                DrawFrame((int)(p * 7.999f), Vector2.Zero, Vector2.One * _width, 0, _tint, _opacity);
                break;
            case BattleFireballEffectKind.Trail:
                DrawRibbon();
                break;
            case BattleFireballEffectKind.Glow:
                DrawRadial(Transform2D.Identity, _width, _tint, _opacity);
                break;
            case BattleFireballEffectKind.GroundGlow:
            case BattleFireballEffectKind.Shadow:
                DrawRadial(_ground, _width, _tint, _opacity);
                break;
            case BattleFireballEffectKind.Scorch:
                DrawScorch();
                break;
            case BattleFireballEffectKind.GroundFlame:
                DrawGroundFlame(p);
                break;
            case BattleFireballEffectKind.Burst:
            {
                // Only the bright frames sit at body height; rising puffs carry the dark cooling
                // phase, so a unit inside the blast is never buried under charred flame.
                float grow = EaseOut(p);
                DrawFrame(10 + Math.Min(2, (int)(MathF.Pow(p, 0.7f) * 3)), new Vector2(0, -_rise * grow),
                    Vector2.One * _width * (1 + 0.18f * grow), Rotation0(), _tint,
                    _opacity * (1 - SmoothStep(0.3f, 0.9f, p)));
                break;
            }
            case BattleFireballEffectKind.Ring:
            {
                // A flat shock ring painted onto the ground plane of the impact cell.
                float size = _width * (0.72f + 0.42f * EaseOut(p));
                DrawFrame(9 + Math.Min(5, (int)(p * 6)), Vector2.Zero, Vector2.One * size, Rotation0(), _tint,
                    _opacity * 0.9f * MathF.Pow(1 - p, 1.3f), _ground);
                break;
            }
            case BattleFireballEffectKind.Jet:
                DrawJet(p);
                break;
            case BattleFireballEffectKind.Puff:
                DrawPuff(p);
                break;
            case BattleFireballEffectKind.Cling:
                DrawCling(p);
                break;
            default:
                DrawGuardFlash(p);
                break;
        }
    }

    private void DrawGroundFlame(float p)
    {
        // The unit square is precisely one allowed tile top, so the flame cannot spill
        // into a forbidden neighbour however the camera turns the board.
        DrawSetTransformMatrix(_ground);
        float fade = (1 - p) * _opacity;
        DrawTextureRectRegion(_atlas, new Rect2(-0.48f, -0.48f, 0.96f, 0.96f),
            FrameRect(9 + Math.Min(5, (int)(p * 6))), new Color(1, 0.78f, 0.36f, fade * 0.8f));
        if (p < 0.35f)
        {
            // Heat on the exact tile: bright centre, readable diamond edge.
            float heat = (0.35f - p) / 0.35f * _opacity;
            Vector2[] rim = { new(-0.48f, -0.48f), new(0, -0.48f), new(0.48f, -0.48f), new(0.48f, 0),
                new(0.48f, 0.48f), new(0, 0.48f), new(-0.48f, 0.48f), new(-0.48f, 0) };
            var centre = new Color(1, 0.62f, 0.14f, heat * 0.55f);
            var edge = new Color(1, 0.45f, 0.08f, heat * 0.30f);
            for (int i = 0; i < rim.Length; i++)
                DrawTriangle(Vector2.Zero, rim[i], rim[(i + 1) % rim.Length], centre, edge, edge);
        }
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void DrawScorch()
    {
        // Short-lived scorch on the tile top; it is not terrain and fades before the action ends.
        DrawSetTransformMatrix(_ground);
        Vector2[] rim = { new(-0.5f, -0.5f), new(0, -0.5f), new(0.5f, -0.5f), new(0.5f, 0),
            new(0.5f, 0.5f), new(0, 0.5f), new(-0.5f, 0.5f), new(-0.5f, 0) };
        var centre = new Color(0.10f, 0.055f, 0.03f, 0.26f * _opacity);
        for (int i = 0; i < rim.Length; i++)
        {
            // Corners stay clear; edge midpoints keep a little uneven soot.
            float a = i % 2 == 1 ? 0.10f + 0.10f * Hash(i) : 0;
            float b = (i + 1) % 2 == 1 ? 0.10f + 0.10f * Hash(i + 1) : 0;
            DrawTriangle(Vector2.Zero, rim[i] * 0.94f, rim[(i + 1) % rim.Length] * 0.94f, centre,
                centre with { A = centre.A * a }, centre with { A = centre.A * b });
        }
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void DrawJet(float p)
    {
        // A flame tongue lying on the ground plane, rooted at the edge that faces the
        // blast centre and licking outward along the cross arm. It stays inside its tile.
        float length = _width * (0.45f + 0.55f * EaseOut(Math.Min(1, p / 0.3f)));
        Vector2 across = new(-_axis.Y, _axis.X);
        var local = new Transform2D(_axis, across, _axis * (-0.48f + length * 0.5f));
        DrawSetTransformMatrix(_ground * local);
        float alpha = _opacity * (1 - SmoothStep(0.45f, 1, p));
        DrawTextureRectRegion(_atlas, new Rect2(-length * 0.5f, -_thickness * 0.5f, length, _thickness),
            FrameRect(9 + Math.Min(5, (int)(p * 6))), _tint with { A = _tint.A * alpha });
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void DrawPuff(float p)
    {
        // One billow of the rising plume: hot flame first, then cooling grey smoke.
        float travel = EaseOut(p);
        Vector2 at = _axis * travel + new Vector2(0, -_rise * travel);
        float size = _width * (0.62f + 0.62f * travel);
        float fadeIn = Math.Min(1, p / 0.08f);
        float fadeOut = 1 - SmoothStep(0.55f, 1, p);
        bool hot = p < 0.42f;
        int frame = hot ? 11 + Math.Min(3, (int)(p / 0.42f * 4)) : 16 + Math.Min(3, (int)((p - 0.42f) / 0.58f * 4));
        Color hotTint = new(1.15f, 1.05f, 0.95f), smoke = new(0.74f, 0.71f, 0.69f);
        Color tint = hot ? hotTint.Lerp(new Color(1, 0.86f, 0.74f), p / 0.42f)
            : new Color(1, 0.86f, 0.74f).Lerp(smoke, Math.Min(1, (p - 0.42f) / 0.3f));
        // Thin, light smoke: it must not bury the units standing in the blast.
        DrawFrame(frame, at, Vector2.One * size, Rotation0() + p * 0.7f, tint * _tint,
            _opacity * fadeIn * fadeOut * (hot ? 1 : 0.5f));
    }

    private void DrawCling(float p)
    {
        // Three short tongues licking up from the burning unit's feet.
        float envelope = Math.Min(1, p / 0.12f) * (1 - SmoothStep(0.62f, 1, p));
        for (int i = 0; i < 3; i++)
        {
            float phase = (p * 1.7f + i * 0.33f + Hash(i) * 0.1f) % 1;
            var at = new Vector2((i - 1) * _width * 0.34f, -phase * _rise);
            var size = new Vector2(_width * 0.40f, _width * (0.55f + 0.5f * phase));
            int frame = (int)((p * 3.1f + i * 0.37f) * 8) % 8;
            DrawFrame(frame, at, size, 0, new Color(1.1f, 0.78f, 0.42f),
                _opacity * envelope * MathF.Sin(phase * MathF.PI));
        }
    }

    private void DrawGuardFlash(float p)
    {
        float fade = (1 - p) * _opacity;
        Color tint = _kind == BattleFireballEffectKind.Shield
            ? new Color(0.45f, 0.83f, 1, fade) : new Color(1, 0.69f, 0.29f, fade);
        float radius = _width * (0.20f + 0.16f * p);
        float line = Math.Max(1.2f, _width * 0.014f);
        DrawArc(Vector2.Zero, radius, -2.6f, -0.5f, 22, tint, line, true);
        DrawArc(Vector2.Zero, radius, 0.5f, 2.6f, 22, tint with { A = tint.A * 0.6f }, line * 0.6f, true);
        for (int i = 0; i < 7; i++)
        {
            // Motes leave from the ring edge outward, never cluttering its centre.
            Vector2 ray = Vector2.Right.Rotated(i * 2.399963f + _seed);
            Vector2 point = ray * radius * (1 + p * 0.6f);
            DrawLine(point, point + ray * _width * 0.03f, tint with { A = tint.A * 0.8f }, line * 0.8f, true);
        }
    }

    private void DrawRibbon()
    {
        // One continuous tapered strip: neighbouring quads share their edge vertices, so
        // no segment overlaps another and the trail has no bright seams. Colour falls off
        // from the centre line to transparent edges; the head narrows behind the ball.
        int n = _trail.Length;
        if (n < 2) return;
        var left = new Vector2[n];
        var right = new Vector2[n];
        var colors = new Color[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 tangent = _trail[Math.Max(0, i - 1)] - _trail[Math.Min(n - 1, i + 1)];
            Vector2 normal = tangent.LengthSquared() > 0.0001f ? tangent.Normalized().Orthogonal() : Vector2.Up;
            float t = (float)i / (n - 1);
            float half = Math.Max(0.6f, _width * 0.5f * Math.Min(1, 0.35f + t * 5) * MathF.Pow(1 - t, 0.75f));
            left[i] = _trail[i] + normal * half;
            right[i] = _trail[i] - normal * half;
            Color tail = new(_tint.R, _tint.G * 0.45f, _tint.B * 0.25f);
            colors[i] = _tint.Lerp(tail, t) with { A = _tint.A * _opacity * MathF.Pow(1 - t, 1.25f) };
        }
        for (int i = 0; i < n - 1; i++)
        {
            if (_trail[i].DistanceSquaredTo(_trail[i + 1]) < 0.0001f) continue;
            Color a = colors[i], b = colors[i + 1];
            Color ae = a with { A = 0 }, be = b with { A = 0 };
            DrawPrimitive(new[] { _trail[i], _trail[i + 1], left[i + 1], left[i] }, new[] { a, b, be, ae }, QuadUvs);
            DrawPrimitive(new[] { _trail[i], right[i], right[i + 1], _trail[i + 1] }, new[] { a, ae, be, b }, QuadUvs);
        }
    }

    private void DrawRadial(Transform2D basis, float radius, Color color, float opacity)
    {
        // Two-band falloff approximates a soft light without a texture.
        const int segments = 20;
        var centre = color with { A = color.A * opacity };
        var middle = color with { A = color.A * opacity * 0.42f };
        var rim = color with { A = 0 };
        DrawSetTransformMatrix(basis);
        for (int i = 0; i < segments; i++)
        {
            Vector2 a = Vector2.Right.Rotated(Mathf.Tau * i / segments) * radius;
            Vector2 b = Vector2.Right.Rotated(Mathf.Tau * (i + 1) / segments) * radius;
            DrawTriangle(Vector2.Zero, a * 0.45f, b * 0.45f, centre, middle, middle);
            DrawPrimitive(new[] { a * 0.45f, a, b, b * 0.45f }, new[] { middle, rim, rim, middle }, QuadUvs);
        }
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void DrawTriangle(Vector2 a, Vector2 b, Vector2 c, Color ca, Color cb, Color cc) =>
        DrawPrimitive(new[] { a, b, c }, new[] { ca, cb, cc }, TriangleUvs);

    private Rect2 FrameRect(int index)
    {
        Vector2 cell = _atlas.GetSize() / new Vector2(Columns, Rows);
        // Leave a subpixel inset to prevent bilinear sampling into adjacent frames.
        return new Rect2(new Vector2(index % Columns, index / Columns) * cell + Vector2.One, cell - Vector2.One * 2);
    }

    private void DrawFrame(int frame, Vector2 centre, Vector2 size, float rotation, Color tint, float opacity,
        Transform2D? basis = null)
    {
        if (_atlas == null || opacity <= 0) return;
        DrawSetTransformMatrix((basis ?? Transform2D.Identity) * new Transform2D(rotation, centre));
        DrawTextureRectRegion(_atlas, new Rect2(-size * 0.5f, size), FrameRect(frame),
            tint with { A = tint.A * opacity });
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private float Rotation0() => Hash(0) * Mathf.Tau;

    private float Hash(int salt)
    {
        uint h = (uint)_seed * 747796405u + (uint)salt * 2891336453u;
        h ^= h >> 16;
        h *= 0x7feb352du;
        h ^= h >> 15;
        return (h >> 8) / 16777216f;
    }
    private static float EaseOut(float t) => 1 - (1 - t) * (1 - t);
    private static float SmoothStep(float from, float to, float t)
    {
        float x = Math.Clamp((t - from) / (to - from), 0, 1);
        return x * x * (3 - 2 * x);
    }

    public override void _ExitTree()
    {
        _atlas = null; // Borrowed from the engine-asset owner.
        _trail = Array.Empty<Vector2>();
    }
}

// Additive sparks on closed-form ballistic paths. The player emits them and owns the
// clock, which it freezes during the hit stop; nothing here draws on battle randomness.
public partial class BattleFireballSparks : Node2D
{
    private readonly record struct Spark(Vector2 Origin, Vector2 Velocity, double Born, float Life,
        float Width, float Gravity);
    private readonly List<Spark> _sparks = new();
    private double _now;

    internal int Count => _sparks.Count;

    internal void Emit(Vector2 origin, Vector2 velocity, double born, float life, float width, float gravity) =>
        _sparks.Add(new Spark(origin, velocity, born, life, width, gravity));

    internal void Seek(double now)
    {
        _now = now;
        _sparks.RemoveAll(spark => now - spark.Born >= spark.Life);
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (Spark spark in _sparks)
        {
            float age = (float)(_now - spark.Born);
            if (age < 0) continue;
            float t = age / spark.Life;
            Vector2 at = spark.Origin + spark.Velocity * age + new Vector2(0, 0.5f * spark.Gravity * age * age);
            Vector2 velocity = spark.Velocity + new Vector2(0, spark.Gravity * age);
            Vector2 tail = at - velocity * 0.03f;
            Color hot = t < 0.3f ? new Color(1, 0.96f, 0.72f).Lerp(new Color(1, 0.66f, 0.18f), t / 0.3f)
                : new Color(1, 0.66f, 0.18f).Lerp(new Color(0.85f, 0.22f, 0.05f), (t - 0.3f) / 0.7f);
            DrawLine(tail, at, hot with { A = 1 - t * t }, spark.Width * (1 - 0.5f * t), true);
        }
    }
}
