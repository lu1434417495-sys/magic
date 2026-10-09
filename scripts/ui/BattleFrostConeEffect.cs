using System;
using System.Collections.Generic;
using Godot;

internal enum BattleFrostConeEffectKind { Focus, Cell, Barrier }

// Draw-only fragments. A cell fragment never spans into a neighboring (possibly blocked) tile.
internal partial class BattleFrostConeEffect : Node2D
{
    private static readonly Vector2[] TileNormals = { new(1, 2), new(1, -2), new(-1, 2), new(-1, -2) };
    private BattleFrostConeEffectKind _kind;
    private float _width, _time, _gather, _flow, _fade, _distance;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction;
    private Color _tint;
    private bool _spine, _terminal;
    private float _taper;
    private int _side;

    internal void Configure(BattleFrostConeEffectKind kind, float width, Color tint,
        int seed, Vector2 direction, float distance)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _direction = direction.LengthSquared() > .0001f ? direction.Normalized() : Vector2.Right;
        _distance = Math.Clamp(distance, 0, 1);
    }

    internal void SetConeGeometry(bool spine, bool terminal, float taper, int side)
    {
        _spine = spine;
        _terminal = terminal;
        _taper = Math.Clamp(taper, 0, 1);
        _side = Math.Sign(side);
    }

    internal void Seek(float time, float gather, bool released, float flow, bool contact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _flow = flow;
        _contact = contact;
        _fade = fade;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleFrostConeEffectKind.Focus: DrawFocus(); break;
            case BattleFrostConeEffectKind.Cell: DrawCell(); break;
            case BattleFrostConeEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawFocus()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 normal = new(-_direction.Y, _direction.X);
        float length = _width * (.11f + _gather * .05f) * (_released ? 1 - _flow * .36f : 1);
        Vector2[] crystal = { -_direction * length, normal * length * .4f,
            _direction * length * .86f, -normal * length * .4f };
        DrawColoredPolygon(crystal, new Color(.12f, .6f, .85f, alpha * .5f));
        DrawLine(crystal[0], crystal[2], new Color(.9f, 1, 1, alpha * .92f), Math.Max(1, _width * .009f), true);
        DrawLine(crystal[1], crystal[3], new Color(_tint, alpha * .78f), Math.Max(1, _width * .006f), true);
        for (int i = 0; i < 9; i++)
        {
            float a = i * MathF.Tau / 9 + _time * (i % 2 == 0 ? 1.5f : -1.2f);
            Vector2 axis = new(MathF.Cos(a), MathF.Sin(a));
            float r = _width * (.22f - _gather * .11f + .04f * Hash(i));
            DrawLine(axis * r, axis * (r + _width * .028f),
                new Color(.85f, 1, 1, alpha * .62f), Math.Max(1, _width * .005f), true);
        }
        if (_released)
        {
            float jet = Math.Clamp(_flow * 3, 0, 1) * (1 - _fade);
            for (int band = -2; band <= 2; band++)
            {
                float lateral = band * _width * .022f;
                Vector2 start = normal * lateral + _direction * length * .5f;
                Vector2 end = normal * lateral * 1.4f + _direction * _width * (.34f + .16f * jet);
                Vector2[] plume = { start - normal * _width * .016f, start + normal * _width * .016f,
                    end + normal * _width * .045f, end - normal * _width * .045f };
                DrawColoredPolygon(plume, new Color(band == 0 ? .76f : .25f, .9f, 1,
                    alpha * jet * (band == 0 ? .38f : .17f)));
                DrawLine(start, end, new Color(.88f, 1, 1, alpha * jet * .62f),
                    Math.Max(1, _width * .005f), true);
            }
        }
        else if (_fade > 0)
            DrawArc(Vector2.Zero, length * (1 + _fade * 1.7f), 0, MathF.Tau, 28,
                new Color(_tint, alpha * (1 - _fade) * .38f), Math.Max(1, _width * .007f), true);
    }

    private void DrawCell()
    {
        if (!_released) return;
        // The wave reaches each committed tile in distance order, with no guessed
        // intermediate geometry. This visual delay does not change contact settlement.
        float arrival = Math.Clamp((_flow - _distance * .55f) / .38f, 0, 1);
        if (arrival <= .001f) return;
        float alpha = arrival * (1 - _fade);
        float front = MathF.Exp(-MathF.Max(0, _flow - _distance * .55f) * 3.2f);
        Vector2[] diamond = { new(-.485f, 0), new(0, -.238f), new(.485f, 0), new(0, .238f) };
        for (int i = 0; i < diamond.Length; i++) diamond[i] *= _width;
        DrawColoredPolygon(diamond, new Color(.035f, .38f, .55f, alpha * (.06f + front * .05f)));
        Vector2 normal = new(-_direction.Y, _direction.X);
        for (int band = -2; band <= 2; band++)
        {
            float phase = _time * 4.8f - _distance * 2.4f + band * .61f;
            float lateral = band * _width * .045f;
            float width = _width * (band == 0 ? .055f : .039f);
            for (int step = 0; step < 5; step++)
            {
                Vector2 a = RibbonPoint(step / 5f, lateral, phase, normal);
                Vector2 b = RibbonPoint((step + 1) / 5f, lateral, phase, normal);
                DrawClippedQuad(a, b, normal, width * 1.85f,
                    new Color(.33f, .82f, 1, alpha * (band == 0 ? .12f : .09f)));
                DrawClippedQuad(a, b, normal, width,
                    new Color(band == 0 ? .82f : .43f, .94f, 1,
                        alpha * (band == 0 ? .33f : .23f)));
            }
        }
        DrawCrystalBlade(alpha, normal);
        // Faster bright fragments ride along the same axis without crossing the tile mask.
        for (int i = 0; i < 15; i++)
        {
            float phase = (_time * (2.1f + Hash(i + 70)) + Hash(i + 83) - _distance * .6f) % 1;
            if (phase < 0) phase += 1;
            float lateral = (Hash(i + 91) - .5f) * _width * .31f;
            Vector2 center = _direction * ((phase - .5f) * _width * .83f) + normal * lateral;
            Vector2 start = InsideDiamond(center - _direction * _width * (.045f + Hash(i + 27) * .025f));
            Vector2 end = InsideDiamond(center + _direction * _width * (.055f + Hash(i + 43) * .07f));
            float shimmer = MathF.Sin(phase * MathF.PI) * alpha;
            DrawLine(start, end, new Color(.86f, 1, 1, shimmer * (.46f + front * .36f)),
                Math.Max(1, _width * .005f), true);
            if (i % 3 == 0)
            {
                Vector2 wing = InsideDiamond(end - _direction * _width * .025f + normal * _width * .024f);
                DrawLine(end, wing, new Color(.95f, 1, 1, shimmer * .65f),
                    Math.Max(1, _width * .004f), true);
            }
        }
        if (_contact)
        {
            float haze = MathF.Sin(MathF.PI * Math.Clamp(_fade, 0, 1));
            DrawCircle(Vector2.Zero, _width * (.08f + .10f * haze),
                new Color(.66f, .92f, 1, alpha * haze * .08f), true);
        }
    }

    private void DrawCrystalBlade(float alpha, Vector2 normal)
    {
        // Each blade has a ground footprint wholly inside its committed tile.
        // The lifted facets give it a waist-high silhouette without extending a
        // ground polygon into an unconfirmed or barrier-clipped neighbor.
        float lift = _width * (.27f + (1 - _taper) * .075f);
        Vector2 up = new(0, lift);
        if (_spine)
        {
            float half = _width * (.105f - _taper * .065f);
            Vector2 rootGround = InsideDiamond(-_direction * _width * .43f);
            Vector2 leftGround = InsideDiamond(-_direction * _width * .025f + normal * half);
            Vector2 rightGround = InsideDiamond(-_direction * _width * .025f - normal * half);
            Vector2 tipGround = InsideDiamond(_direction * _width * (_terminal ? .475f : .42f));
            Vector2 root = rootGround - up * .56f;
            Vector2 left = leftGround - up;
            Vector2 right = rightGround - up;
            Vector2 tip = tipGround - up * (_terminal ? 1.37f : 1.13f);
            DrawFacet(rootGround, leftGround, left, new Color(.025f, .24f, .36f, alpha * .46f));
            DrawFacet(rootGround, left, root, new Color(.025f, .24f, .36f, alpha * .46f));
            DrawFacet(rootGround, root, right, new Color(.015f, .19f, .33f, alpha * .45f));
            DrawFacet(rootGround, right, rightGround, new Color(.015f, .19f, .33f, alpha * .45f));
            DrawFacet(root, left, tip, new Color(.27f, .76f, .95f, alpha * .8f));
            DrawFacet(root, tip, right, new Color(.025f, .31f, .48f, alpha * .82f));
            DrawLine(left, tip, new Color(.87f, 1, 1, alpha * .98f),
                Math.Max(1.5f, _width * .011f), true);
            DrawLine(root, tip, new Color(.63f, .95f, 1, alpha * .88f),
                Math.Max(1, _width * .006f), true);
            DrawLine(right, tip, new Color(.39f, .83f, 1, alpha * .72f),
                Math.Max(1, _width * .006f), true);
            if (_terminal)
            {
                Vector2 inner = root.Lerp(tip, .66f);
                DrawFacet(inner, left.Lerp(tip, .58f), tip,
                    new Color(.8f, .98f, 1, alpha * .53f));
                DrawFacet(inner, tip, right.Lerp(tip, .58f),
                    new Color(.38f, .84f, 1, alpha * .38f));
                DrawLine(inner, tip, new Color(.98f, 1, 1, alpha),
                    Math.Max(1.5f, _width * .008f), true);
            }
            DrawSideSpike(-1, alpha * .77f, normal, lift * .7f);
            DrawSideSpike(1, alpha * .77f, normal, lift * .7f);
        }
        else
        {
            DrawSideSpike(_side == 0 ? 1 : _side, alpha, normal, lift);
            DrawSideSpike(_side == 0 ? -1 : _side, alpha * .66f, normal, lift * .71f);
        }
    }

    private void DrawSideSpike(int side, float alpha, Vector2 normal, float lift)
    {
        float half = _width * (.065f - _taper * .026f);
        Vector2 rootGround = InsideDiamond(-_direction * _width * .20f + normal * side * _width * .075f);
        Vector2 tipGround = InsideDiamond(_direction * _width * .29f + normal * side * _width * .17f);
        Vector2 left = InsideDiamond(rootGround + normal * half) - new Vector2(0, lift * .35f);
        Vector2 right = InsideDiamond(rootGround - normal * half) - new Vector2(0, lift * .35f);
        Vector2 tip = tipGround - new Vector2(0, lift * 1.04f);
        DrawFacet(rootGround, left, tip, new Color(.35f, .83f, .98f, alpha * .72f));
        DrawFacet(rootGround, tip, right, new Color(.018f, .34f, .5f, alpha * .79f));
        DrawLine(left, tip, new Color(.83f, 1, 1, alpha * .9f),
            Math.Max(1, _width * .007f), true);
    }

    private void DrawFacet(Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        if (Math.Abs(Cross(b - a, c - a)) <= .5f) return;
        DrawColoredPolygon(new[] { a, b, c }, color);
    }

    private Vector2 RibbonPoint(float progress, float lateral, float phase, Vector2 normal)
    {
        float travel = (progress - .5f) * _width * .92f;
        float bend = MathF.Sin(progress * MathF.PI * 1.7f + phase) * _width * .026f;
        return _direction * travel + normal * (lateral + bend);
    }

    private void DrawClippedQuad(Vector2 from, Vector2 to, Vector2 normal, float halfWidth, Color color)
    {
        Vector2[] quad = { from - normal * halfWidth, from + normal * halfWidth,
            to + normal * halfWidth, to - normal * halfWidth };
        Vector2[] clipped = ClipToTile(quad);
        if (clipped.Length >= 3) DrawColoredPolygon(clipped, color);
    }

    private Vector2[] ClipToTile(Vector2[] polygon)
    {
        var vertices = new List<Vector2>(polygon);
        float bound = _width * .485f;
        foreach (Vector2 normal in TileNormals)
        {
            var output = new List<Vector2>();
            if (vertices.Count == 0) break;
            Vector2 previous = vertices[^1];
            bool previousInside = normal.Dot(previous) <= bound;
            foreach (Vector2 current in vertices)
            {
                bool currentInside = normal.Dot(current) <= bound;
                if (currentInside != previousInside)
                {
                    Vector2 edge = current - previous;
                    float divisor = normal.Dot(edge);
                    if (Math.Abs(divisor) > .00001f)
                        output.Add(previous + edge * ((bound - normal.Dot(previous)) / divisor));
                }
                if (currentInside) output.Add(current);
                previous = current;
                previousInside = currentInside;
            }
            vertices = output;
        }
        // A ribbon can graze a diamond edge and leave repeated vertices or a
        // zero-area sliver. Godot cannot triangulate those, even though the
        // original strip and every clip half-plane are convex.
        float epsilon = Math.Max(.025f, _width * .0005f);
        var clean = new List<Vector2>(vertices.Count);
        foreach (Vector2 point in vertices)
            if (clean.Count == 0 || clean[^1].DistanceSquaredTo(point) > epsilon * epsilon)
                clean.Add(point);
        if (clean.Count > 1 && clean[0].DistanceSquaredTo(clean[^1]) <= epsilon * epsilon)
            clean.RemoveAt(clean.Count - 1);
        bool removed;
        do
        {
            removed = false;
            if (clean.Count < 3) break;
            for (int i = 0; i < clean.Count; i++)
            {
                Vector2 before = clean[(i + clean.Count - 1) % clean.Count];
                Vector2 current = clean[i];
                Vector2 after = clean[(i + 1) % clean.Count];
                Vector2 incoming = current - before, outgoing = after - current;
                if (Math.Abs(Cross(incoming, outgoing)) > epsilon * (incoming.Length() + outgoing.Length()))
                    continue;
                clean.RemoveAt(i);
                removed = true;
                break;
            }
        } while (removed);
        if (clean.Count < 3) return Array.Empty<Vector2>();
        float doubledArea = 0;
        for (int i = 0; i < clean.Count; i++)
            doubledArea += Cross(clean[i], clean[(i + 1) % clean.Count]);
        if (Math.Abs(doubledArea) < Math.Max(1, _width * _width * .00004f))
            return Array.Empty<Vector2>();
        return clean.ToArray();
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * .8f;
        float radius = _width * (.08f + _fade * .24f);
        DrawArc(Vector2.Zero, radius, 0, MathF.Tau, 30,
            new Color(_tint, alpha * (1 - _fade)), Math.Max(1, _width * .01f), true);
        for (int i = 0; i < 10; i++)
        {
            float a = i * MathF.Tau / 10 + Hash(i + 121) * .26f;
            Vector2 axis = new(MathF.Cos(a), MathF.Sin(a) * .6f);
            float end = _width * (.13f + Hash(i + 135) * .17f) * (1 + _fade * .4f);
            DrawLine(axis * _width * .035f, axis * end,
                new Color(.88f, 1, 1, alpha * .73f), Math.Max(1, _width * .006f), true);
        }
    }

    private Vector2 InsideDiamond(Vector2 point)
    {
        float extent = Math.Abs(point.X) / (_width * .47f) + Math.Abs(point.Y) / (_width * .23f);
        return extent <= 1 ? point : point / extent * .98f;
    }

    private float Hash(int n)
    {
        uint h = (uint)(_seed * 37 + n * 7919);
        h ^= h >> 16;
        h *= 0x7feb352d;
        h ^= h >> 15;
        return (h & 0xffff) / 65535f;
    }
}
