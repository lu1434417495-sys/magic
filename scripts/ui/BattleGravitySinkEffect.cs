using System;
using Godot;

internal enum BattleGravitySinkEffectKind { Caster, Cell, Barrier }

// Draw-only gravity collapse. The apparent pit is temporary presentation;
// committed cell height, unit position and the single contact edge stay untouched.
internal partial class BattleGravitySinkEffect : Node2D
{
    private BattleGravitySinkEffectKind _kind;
    private float _width, _time, _gather, _collapse, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _castDirection, _sinkOffset, _tileSize;
    private float _depthWeight = 1;
    private Vector4 _cornerDepths;
    private int _boundaryEdges = 15;
    private int _baseDepth, _rowDepthStride;
    private Color _tint;

    internal void Configure(BattleGravitySinkEffectKind kind, float width, Color tint,
        int seed, Vector2 castDirection, Vector2? sinkOffset = null,
        float depthWeight = 1, Vector2? tileSize = null,
        Vector4? cornerDepths = null, int boundaryEdges = 15, int rowDepthStride = 0)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _castDirection = castDirection.LengthSquared() > .0001f
            ? castDirection.Normalized() : Vector2.Right;
        _sinkOffset = sinkOffset ?? Vector2.Zero;
        _depthWeight = Math.Clamp(depthWeight, 0, 1);
        Vector2 requestedTile = tileSize ?? new Vector2(width, width * .5f);
        _tileSize = new Vector2(Math.Max(1, Math.Abs(requestedTile.X)),
            Math.Max(1, Math.Abs(requestedTile.Y)));
        float fallbackDepth = _tileSize.Y * (.22f + _depthWeight * .54f);
        _cornerDepths = cornerDepths ?? new Vector4(fallbackDepth, fallbackDepth,
            fallbackDepth, fallbackDepth);
        _cornerDepths = new Vector4(Math.Max(0, _cornerDepths.X),
            Math.Max(0, _cornerDepths.Y), Math.Max(0, _cornerDepths.Z),
            Math.Max(0, _cornerDepths.W));
        _boundaryEdges = boundaryEdges & 15;
        _baseDepth = ZIndex;
        _rowDepthStride = rowDepthStride;
    }

    internal void Seek(float time, float gather, bool released, float collapse,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _collapse = collapse;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        if (_kind == BattleGravitySinkEffectKind.Cell)
        {
            float centerDepth = (_cornerDepths.X + _cornerDepths.Y + _cornerDepths.Z + _cornerDepths.W) * .25f;
            float shift = (_sinkOffset.Y * .24f + centerDepth) * DropProgress();
            int crossedRows = (int)Math.Ceiling(Math.Max(0, shift * 2 / _tileSize.Y - .001f));
            ZIndex = _baseDepth + crossedRows * _rowDepthStride;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleGravitySinkEffectKind.Caster: DrawCaster(); break;
            case BattleGravitySinkEffectKind.Cell: DrawCell(); break;
            case BattleGravitySinkEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 normal = new(-_castDirection.Y, _castDirection.X);
        float squeeze = _released ? 1 - Smooth(_collapse) * .62f : 1;
        float radius = _width * (.15f + _gather * .07f) * squeeze;
        for (int i = 0; i < 2; i++)
        {
            float ringRadius = radius * (1 - i * .28f);
            DrawEllipse(Vector2.Zero, ringRadius, ringRadius * .34f, 24,
                new Color(_tint, alpha * (.42f - i * .12f)),
                Math.Max(1, _width * (.007f - i * .0015f)));
        }
        for (int i = 0; i < 5; i++)
        {
            float angle = i * MathF.Tau / 5 + _time * (i % 2 == 0 ? 1.7f : -1.35f);
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle));
            Vector2 center = axis * radius * (.72f + Hash(i) * .25f);
            Vector2 tangent = new(-axis.Y, axis.X);
            DrawLine(center - tangent * _width * .013f, center + tangent * _width * .013f,
                new Color(.72f, .48f, .9f, alpha * .66f), Math.Max(1, _width * .005f), true);
        }
        Vector2 focus = _castDirection * _width * .025f;
        DrawLine(-normal * radius * .48f, focus, new Color(.9f, .68f, 1, alpha * .62f),
            Math.Max(1, _width * .004f), true);
        DrawLine(normal * radius * .48f, focus, new Color(.9f, .68f, 1, alpha * .62f),
            Math.Max(1, _width * .004f), true);
    }

    private void DrawCell()
    {
        float alpha = (1 - Smooth(Math.Clamp((_fade - .45f) / .55f, 0, 1)))
            * Math.Clamp(_gather * 1.45f, 0, 1);
        if (alpha <= .001f) return;

        float compression = _released ? Smooth(_collapse) : _gather * .12f;
        float drop = DropProgress();
        Vector2[] rim = Diamond();
        Vector2[] floor = LoweredDiamond(rim, drop);
        Vector2 floorCenter = Average(floor);

        if (_contact)
        {
            DrawBoundaryWalls(rim, floor, alpha, front: false);
            DrawContinuousFloor(floor, floorCenter, alpha);
            DrawBoundaryWalls(rim, floor, alpha, front: true);
            DrawFloorCracks(floor, floorCenter, alpha, compression);
            DrawDust(rim, floor, floorCenter, alpha);
        }
        else
            DrawSurfaceCracks(rim, alpha, compression);

        for (int i = 0; i < 2; i++)
            DrawFallingStone(i, compression, floorCenter, alpha);
    }

    private float DropProgress()
    {
        float compression = _released ? Smooth(_collapse) : _gather * .12f;
        float latePressure = Smooth(Math.Clamp((compression - .74f) / .26f, 0, 1));
        return _contact ? .14f + .86f * Smooth(Math.Clamp(_impact * 9, 0, 1))
            : latePressure * .14f;
    }

    private void DrawBoundaryWalls(Vector2[] rim, Vector2[] floor, float alpha, bool front)
    {
        for (int edge = 0; edge < 4; edge++)
        {
            if ((_boundaryEdges & (1 << edge)) == 0) continue;
            bool isFront = edge is 0 or 3;
            if (front != isFront) continue;
            int next = (edge + 1) % 4;
            float depth = ((floor[edge].Y - rim[edge].Y)
                + (floor[next].Y - rim[next].Y)) * .5f;
            if (depth <= .05f) continue;
            Color lip = new(.48f, .34f, .22f, alpha);
            Color bottom = new(.13f, .09f, .12f, alpha);
            DrawWallTriangle(rim[edge], rim[next], floor[next], lip, lip, bottom);
            DrawWallTriangle(rim[edge], floor[next], floor[edge], lip, bottom, bottom);
            DrawLine(rim[edge], rim[next], new Color(.55f, .42f, .28f, alpha * .78f),
                Math.Max(1, _width * .006f), true);
            DrawLine(floor[edge], floor[next], new Color(.105f, .065f, .105f, alpha * .76f),
                Math.Max(1, _width * .004f), true);

            int strataCount = depth > _tileSize.Y * .5f ? 3 : 2;
            for (int i = 1; i <= strataCount; i++)
            {
                float t = (float)i / (strataCount + 1);
                Vector2 from = rim[edge].Lerp(floor[edge], t);
                Vector2 to = rim[next].Lerp(floor[next], t);
                DrawLine(from, to, new Color(.62f, .46f, .30f, alpha * .25f),
                    Math.Max(1, _width * .0025f), true);
            }
        }
    }

    private void DrawWallTriangle(Vector2 a, Vector2 b, Vector2 c, Color ca, Color cb, Color cc)
    {
        if (Math.Abs((b - a).Cross(c - a)) < .05f) return;
        DrawPolygon(new[] { a, b, c }, new[] { ca, cb, cc });
    }

    private void DrawContinuousFloor(Vector2[] floor, Vector2 center, float alpha)
    {
        float darkness = .08f + _depthWeight * .07f;
        Color[] faces =
        {
            new(.27f - darkness, .22f - darkness * .65f, .18f, alpha),
            new(.24f - darkness, .19f - darkness * .62f, .17f, alpha),
            new(.20f - darkness * .7f, .16f - darkness * .50f, .16f, alpha),
            new(.25f - darkness, .20f - darkness * .60f, .17f, alpha),
        };
        for (int edge = 0; edge < 4; edge++)
            DrawColoredPolygon(new[] { center, floor[edge], floor[(edge + 1) % 4] }, faces[edge]);

        // Small earthen facets break the grid without outlining individual cells.
        for (int i = 0; i < 3; i++)
        {
            Vector2 a = center.Lerp(floor[i], .28f + Hash(210 + i) * .16f);
            Vector2 b = center.Lerp(floor[(i + 1) % 4], .34f + Hash(220 + i) * .13f);
            Vector2 c = center + new Vector2((Hash(230 + i) - .5f) * _tileSize.X * .08f,
                (Hash(240 + i) - .5f) * _tileSize.Y * .07f);
            DrawColoredPolygon(new[] { a, b, c }, new Color(.37f, .29f, .21f, alpha * .13f));
        }
    }

    private void DrawSurfaceCracks(Vector2[] rim, float alpha, float compression)
    {
        if (compression <= .05f) return;
        Vector2 center = Average(rim);
        DrawFloorCracks(rim, center, alpha * (.24f + compression * .62f), compression);
    }

    private void DrawFloorCracks(Vector2[] floor, Vector2 center, float alpha, float compression)
    {
        int crackCount = Hash(260) > .46f ? 3 : 2;
        for (int i = 0; i < crackCount; i++)
        {
            int edge = (i + (int)(Hash(270) * 4)) % 4;
            Vector2 outer = center.Lerp(floor[edge], .62f + Hash(280 + i) * .24f);
            Vector2 elbow = center.Lerp(outer, .54f)
                + new Vector2((Hash(290 + i) - .5f) * _tileSize.X * .055f,
                    (Hash(300 + i) - .5f) * _tileSize.Y * .055f);
            Vector2 inner = center.Lerp(elbow, .36f + compression * .12f);
            Color crack = new(.11f, .075f, .095f, alpha * .76f);
            DrawLine(outer, elbow, crack, Math.Max(1, _width * .0045f), true);
            DrawLine(elbow, inner, crack, Math.Max(1, _width * .006f), true);
            if (i == 0)
            {
                Vector2 branch = elbow + new Vector2((Hash(310) - .5f) * _tileSize.X * .08f,
                    (Hash(311) - .5f) * _tileSize.Y * .08f);
                DrawLine(elbow, branch, crack, Math.Max(1, _width * .0035f), true);
            }
        }
    }

    private void DrawFallingStone(int index, float compression, Vector2 floorCenter, float alpha)
    {
        float angle = index * MathF.Tau / 6 + Hash(index + 70) * .52f;
        Vector2 radial = new(MathF.Cos(angle) * _tileSize.X,
            MathF.Sin(angle) * _tileSize.Y);
        Vector2 inward = _sinkOffset.LengthSquared() > 1
            ? _sinkOffset.Normalized() : -radial.Normalized();
        float orbit = _width * (.22f + Hash(index + 80) * .13f);
        Vector2 start = radial.Normalized() * orbit
            - new Vector2(0, _width * (.11f + Hash(index + 90) * .22f));
        float fall = _contact ? Math.Clamp(.74f + _impact * .52f, 0, 1)
            : Smooth(compression) * .72f;
        Vector2 destination = floorCenter + inward * _width * (.035f + Hash(index + 100) * .055f)
            + new Vector2((Hash(index + 110) - .5f) * _tileSize.X * .12f,
                -_tileSize.Y * (.03f + Hash(index + 120) * .04f));
        Vector2 center = start.Lerp(destination, fall);
        float size = _width * (.017f + Hash(index + 130) * .021f) * (1 - fall * .20f);
        Vector2 major = new(MathF.Cos(angle * .7f), MathF.Sin(angle * .7f));
        Vector2 minor = new(-major.Y, major.X);
        Vector2[] stone =
        {
            center - major * size, center + minor * size * .58f,
            center + major * size * .78f, center - minor * size * .44f,
        };
        DrawColoredPolygon(stone, new Color(index % 2 == 0 ? .34f : .43f,
            index % 2 == 0 ? .27f : .31f, .24f, alpha * (.82f - fall * .18f)));
        DrawLine(stone[0], stone[2], new Color(.65f, .48f, .34f, alpha * .56f),
            Math.Max(1, _width * .003f), true);
    }

    private void DrawDust(Vector2[] rim, Vector2[] floor, Vector2 center, float alpha)
    {
        float dustLife = MathF.Sin(MathF.PI * Math.Clamp(_impact * 1.16f, 0, 1));
        if (dustLife <= .001f) return;
        float spread = Smooth(Math.Clamp(_impact * 1.35f, 0, 1));
        for (int edge = 0; edge < 4; edge++)
        {
            if ((_boundaryEdges & (1 << edge)) == 0 || Hash(330 + edge) < .34f) continue;
            int next = (edge + 1) % 4;
            Vector2 edgeCenter = rim[edge].Lerp(rim[next], .5f);
            Vector2 outward = (edgeCenter - center).Normalized();
            Vector2 tangent = (rim[next] - rim[edge]).Normalized();
            Vector2 basePoint = floor[edge].Lerp(floor[next], .5f)
                + outward * _tileSize.X * spread * .08f;
            Vector2[] plume =
            {
                basePoint - tangent * _tileSize.X * .11f,
                basePoint - tangent * _tileSize.X * .025f - new Vector2(0, _tileSize.Y * (.045f + spread * .02f)),
                basePoint + tangent * _tileSize.X * .10f - new Vector2(0, _tileSize.Y * .012f),
                basePoint + tangent * _tileSize.X * .15f + new Vector2(0, _tileSize.Y * .014f),
            };
            DrawColoredPolygon(plume, new Color(.48f, .40f, .33f,
                alpha * dustLife * .20f));
            DrawLine(plume[0], plume[2], new Color(.64f, .54f, .43f,
                alpha * dustLife * .24f), Math.Max(1, _width * .006f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (1 - _impact * .58f);
        float radius = _width * (.09f + _impact * .20f);
        DrawEllipse(Vector2.Zero, radius, radius * .42f, 28,
            new Color(_tint, alpha * .60f), Math.Max(1, _width * .009f));
        for (int i = 0; i < 7; i++)
        {
            float angle = i * MathF.Tau / 7 + Hash(i + 170) * .25f;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .48f);
            DrawLine(axis * radius * 1.12f, axis * _width * .035f,
                new Color(.73f, .48f, .88f, alpha * .56f), Math.Max(1, _width * .0045f), true);
        }
    }

    private Vector2[] Diamond()
    {
        float halfW = Math.Max(1, _tileSize.X * .5f);
        float halfH = Math.Max(1, _tileSize.Y * .5f);
        return new[]
        {
            new Vector2(0, halfH),
            new Vector2(halfW, 0),
            new Vector2(0, -halfH),
            new Vector2(-halfW, 0),
        };
    }

    private Vector2[] LoweredDiamond(Vector2[] rim, float drop)
    {
        // One shared contraction about the impact center keeps the front of the
        // depressed floor inside the opening instead of reading as a raised slab.
        float contraction = .24f * drop;
        return new[]
        {
            rim[0].Lerp(_sinkOffset, contraction) + Vector2.Down * _cornerDepths.X * drop,
            rim[1].Lerp(_sinkOffset, contraction) + Vector2.Down * _cornerDepths.Y * drop,
            rim[2].Lerp(_sinkOffset, contraction) + Vector2.Down * _cornerDepths.Z * drop,
            rim[3].Lerp(_sinkOffset, contraction) + Vector2.Down * _cornerDepths.W * drop,
        };
    }

    private static Vector2 Average(Vector2[] points) =>
        (points[0] + points[1] + points[2] + points[3]) * .25f;

    private void DrawEllipse(Vector2 center, float radiusX, float radiusY, int segments,
        Color color, float width)
    {
        if (radiusX <= .001f || radiusY <= .001f || segments < 3 || width <= 0) return;
        Vector2 previous = center + new Vector2(radiusX, 0);
        for (int i = 1; i <= segments; i++)
        {
            float angle = i * MathF.Tau / segments;
            Vector2 current = center + new Vector2(MathF.Cos(angle) * radiusX,
                MathF.Sin(angle) * radiusY);
            DrawLine(previous, current, color, width, true);
            previous = current;
        }
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 41 + n * 7919);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
