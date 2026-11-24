using System;
using Godot;

internal enum BattleCrystalPikeEffectKind { Caster, Cell, Barrier }

// Draw-only crystal growth. Every cluster is decorative and follows the one
// committed ground-impact contact edge supplied by the player.
internal partial class BattleCrystalPikeEffect : Node2D
{
    private BattleCrystalPikeEffectKind _kind;
    private float _width, _time, _gather, _rise, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private int[] _clusterOrder = Array.Empty<int>();
    private Vector2 _castDirection;
    private Color _tint;

    internal void Configure(BattleCrystalPikeEffectKind kind, float width, Color tint,
        int seed, Vector2 castDirection)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _castDirection = castDirection.LengthSquared() > .0001f
            ? castDirection.Normalized() : Vector2.Right;
        _clusterOrder = new int[15];
        for (int i = 0; i < _clusterOrder.Length; i++) _clusterOrder[i] = i;
        Array.Sort(_clusterOrder, (left, right) =>
            CrystalRoot(left).Y.CompareTo(CrystalRoot(right).Y));
    }

    internal void Seek(float time, float gather, bool released, float rise,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _rise = rise;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleCrystalPikeEffectKind.Caster: DrawCaster(); break;
            case BattleCrystalPikeEffectKind.Cell: DrawCell(); break;
            case BattleCrystalPikeEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_castDirection.Y, _castDirection.X);
        float radius = _width * (.07f + _gather * .07f);
        Vector2 tip = _castDirection * radius * 1.25f;
        Vector2[] rune =
        {
            -_castDirection * radius * .78f,
            tangent * radius * .55f,
            tip,
            -tangent * radius * .55f,
        };
        DrawColoredPolygon(rune, new Color(_tint, alpha * .24f));
        DrawPolyline(rune, new Color(.88f, .73f, 1, alpha * .92f),
            Math.Max(1, _width * .006f), true);
        for (int i = 0; i < 5; i++)
        {
            float phase = _time * (1.7f + i * .08f) + Hash(i) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(phase), MathF.Sin(phase));
            Vector2 center = axis * radius * (.8f + Hash(i + 10) * .5f);
            DrawCircle(center, _width * .009f, new Color(.72f, .42f, 1, alpha * .75f));
        }
    }

    private void DrawCell()
    {
        float alpha = 1 - _fade;
        DrawCracks(alpha);
        float growth = _contact ? 1 : (_released ? Sharp(_rise) : 0);
        if (growth > .001f) DrawCluster(growth, alpha);
        if (_contact) DrawFragments(alpha);
    }

    private void DrawCracks(float alpha)
    {
        float reveal = Math.Clamp(_gather * 1.35f, 0, 1)
            * (_contact ? Math.Clamp(1 - _impact * 2.8f, 0, 1) : 1);
        if (reveal <= .001f) return;
        for (int arm = 0; arm < 7; arm++)
        {
            float angle = arm * MathF.Tau / 7 + (Hash(arm + 20) - .5f) * .42f;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .48f);
            float length = _width * (.10f + Hash(arm + 30) * .16f) * reveal;
            Vector2 elbow = axis * length * .58f
                + new Vector2(-axis.Y, axis.X) * _width * (Hash(arm + 40) - .5f) * .025f;
            DrawPolyline(new[] { Vector2.Zero, elbow, axis * length },
                new Color(.46f, .20f, .72f, alpha * reveal * .72f),
                Math.Max(1, _width * .005f), true);
        }
        float pulse = .7f + MathF.Sin(_time * 13 + Hash(55) * MathF.Tau) * .3f;
        DrawEllipse(Vector2.Zero, _width * .13f * reveal, _width * .055f * reveal,
            new Color(_tint, alpha * reveal * pulse * .15f));
    }

    private void DrawCluster(float growth, float alpha)
    {
        DrawRootShards(growth, alpha);
        foreach (int i in _clusterOrder)
        {
            float heightRatio = i < 3 ? .76f + Hash(i + 70) * .13f
                : i < 7 ? .34f + Hash(i + 70) * .22f
                : .15f + Hash(i + 70) * .25f;
            float widthRatio = i < 3 ? .054f + Hash(i + 80) * .020f
                : i < 7 ? .036f + Hash(i + 80) * .017f
                : .021f + Hash(i + 80) * .017f;
            Vector2 root = CrystalRoot(i);
            float outward = Math.Sign(root.X) * (.07f + Hash(i + 90) * .09f);
            float randomLean = (Hash(i + 100) - .5f) * .18f;
            DrawCrystal(i, root, _width * heightRatio * growth,
                _width * widthRatio * growth, outward + randomLean, alpha);
        }
    }

    private Vector2 CrystalRoot(int index)
    {
        if (index < 3)
        {
            // Keep the tallest silhouettes behind or beside the occupied cell
            // center so the target body, health bar, and caption remain readable.
            float jitter = (Hash(index + 205) - .5f) * _width * .035f;
            return index switch
            {
                0 => new Vector2(-_width * .14f + jitter, -_width * .070f),
                1 => new Vector2(_width * .13f + jitter, -_width * .052f),
                _ => new Vector2((Hash(index + 206) < .5f ? -.24f : .24f) * _width + jitter,
                    -_width * .012f),
            };
        }
        float angle = Hash(index + 200) * MathF.Tau;
        float radius = _width * (.09f + Hash(index + 210) * .24f);
        return new Vector2(MathF.Cos(angle) * radius,
            MathF.Sin(angle) * radius * .34f - _width * .008f);
    }

    private void DrawCrystal(int index, Vector2 root, float height, float halfWidth,
        float leanRatio, float alpha)
    {
        if (height < 1.5f || halfWidth < .5f || alpha <= .001f) return;
        Vector2 fullAxis = new(height * leanRatio, -height);
        float capRatio = .17f + Hash(index + 220) * .08f;
        Vector2 shoulder = root + fullAxis * (1 - capRatio);
        Vector2 tip = root + fullAxis;
        Vector2 axis = fullAxis.Normalized();
        Vector2 normal = new(-axis.Y, axis.X);

        Vector2 b0 = root - normal * halfWidth;
        Vector2 b1 = root - normal * halfWidth * .30f;
        Vector2 b2 = root + normal * halfWidth * .34f;
        Vector2 b3 = root + normal * halfWidth;
        float topWidth = halfWidth * (.76f + Hash(index + 230) * .10f);
        Vector2 s0 = shoulder - normal * topWidth;
        Vector2 s1 = shoulder - normal * topWidth * .30f;
        Vector2 s2 = shoulder + normal * topWidth * .34f;
        Vector2 s3 = shoulder + normal * topWidth;

        float bodyAlpha = alpha * (index < 3 ? .58f : index < 7 ? .50f : .42f);
        Color deep = new(.055f, .22f, .38f, bodyAlpha * .94f);
        Color cyan = new(.22f, .75f, .91f, bodyAlpha);
        Color glass = new(.62f, .94f, 1.08f, bodyAlpha * .78f);
        Color violet = new(_tint, bodyAlpha * .86f);
        Color refract = index % 4 == 0 ? violet : cyan;

        DrawFacet(new[] { b0, b1, s1, s0 }, deep,
            new Color(.13f, .48f, .67f, bodyAlpha));
        DrawFacet(new[] { b1, b2, s2, s1 }, cyan, glass);
        DrawFacet(new[] { b2, b3, s3, s2 },
            new Color(refract, bodyAlpha * .76f),
            new Color(.18f, .39f, .70f, bodyAlpha * .92f));

        Color capLight = new(.70f, .96f, 1.12f, alpha * .72f);
        Color capMid = new(index % 3 == 0 ? .64f : .30f, .48f, 1.0f, alpha * .68f);
        Color capDark = new(.12f, .18f, .48f, alpha * .67f);
        DrawFacet(new[] { s0, s1, tip }, new Color(.28f, .66f, .86f, alpha * .62f), capLight);
        DrawFacet(new[] { s1, s2, tip }, glass with { A = alpha * .66f }, capMid);
        DrawFacet(new[] { s2, s3, tip }, capMid, capDark);

        float edge = Math.Max(1, _width * (index < 3 ? .0045f : .0032f));
        DrawLine(b0, s0, new Color(.42f, .87f, 1, alpha * .52f), edge, true);
        DrawLine(s0, tip, new Color(.82f, .97f, 1.12f, alpha * .92f), edge, true);
        DrawLine(s2, tip, new Color(.92f, .70f, 1.08f, alpha * .74f), edge, true);
        if (index < 3 || index % 3 == 0)
        {
            float bandOffset = halfWidth * (-.04f + Hash(index + 240) * .14f);
            float bandWidth = Math.Max(.55f, halfWidth * .10f);
            Vector2 bandStart = root + fullAxis * .18f + normal * bandOffset;
            Vector2 bandEnd = root + fullAxis * .77f + normal * bandOffset;
            DrawColoredPolygon(new[]
            {
                bandStart - normal * bandWidth, bandStart + normal * bandWidth,
                bandEnd + normal * bandWidth * .48f, bandEnd - normal * bandWidth * .48f,
            }, new Color(.88f, 1.04f, 1.12f, alpha * .30f));
        }
        if (index < 5)
        {
            Vector2 glint = root + fullAxis * (.42f + Hash(index + 250) * .22f);
            float glintSize = Math.Max(1, halfWidth * .26f);
            DrawColoredPolygon(new[]
            {
                glint - axis * glintSize * 1.8f,
                glint + normal * glintSize,
                glint + axis * glintSize * 1.8f,
                glint - normal * glintSize,
            }, new Color(index % 2 == 0 ? .72f : .90f, .72f, 1.15f, alpha * .50f));
        }
    }

    private void DrawFacet(Vector2[] points, Color bottom, Color top)
    {
        if (points.Length == 3)
            DrawPolygon(points, new[] { bottom, bottom, top });
        else
            DrawPolygon(points, new[] { bottom, bottom, top, top });
    }

    private void DrawRootShards(float growth, float alpha)
    {
        if (_width * growth < 1.5f) return;
        for (int i = 0; i < 10; i++)
        {
            float angle = Hash(i + 270) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .40f);
            float radius = _width * (.10f + Hash(i + 280) * .22f);
            Vector2 center = axis * radius;
            float length = _width * (.035f + Hash(i + 290) * .07f) * growth;
            float width = Math.Max(.55f, length * .20f);
            Vector2 tangent = new Vector2(-axis.Y, axis.X).Normalized();
            DrawColoredPolygon(new[]
            {
                center - tangent * width,
                center + axis * length,
                center + tangent * width,
                center - axis * length * .28f,
            }, new Color(i % 3 == 0 ? .52f : .20f, .54f, .92f,
                alpha * (i % 2 == 0 ? .36f : .25f)));
            if (i % 3 == 0)
                DrawLine(center, center + axis * length,
                    new Color(.72f, .91f, 1, alpha * .48f),
                    Math.Max(1, _width * .0025f), true);
        }
    }

    private void DrawFragments(float alpha)
    {
        float scatter = Smooth(_impact);
        for (int i = 0; i < 12; i++)
        {
            float angle = Hash(i + 110) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .52f);
            Vector2 center = axis * _width * scatter * (.08f + Hash(i + 120) * .30f)
                - new Vector2(0, _width * MathF.Sin(scatter * MathF.PI) * (.08f + Hash(i + 130) * .18f));
            float size = _width * (.011f + Hash(i + 140) * .022f) * (1 - scatter * .35f);
            Vector2 tangent = new(-axis.Y, axis.X);
            Vector2[] shard = { center + axis * size * 1.7f, center + tangent * size, center - axis * size };
            DrawColoredPolygon(shard, new Color(i % 3 == 0 ? .78f : .42f,
                .44f + (i % 2) * .28f, 1, alpha * (.72f - scatter * .25f)));
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = 1 - _fade;
        float radius = _width * (.06f + Smooth(_impact) * .25f);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.Tau / 8 + Hash(i + 160) * .2f;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .52f);
            Vector2 tangent = new(-axis.Y, axis.X);
            float length = radius * (1 + Hash(i + 170) * .5f);
            Vector2 tip = axis * length;
            Vector2[] shard = { axis * _width * .025f - tangent * _width * .018f,
                axis * _width * .025f + tangent * _width * .018f, tip };
            DrawColoredPolygon(shard, new Color(_tint, alpha * .42f));
            DrawLine(shard[0], tip, new Color(.91f, .76f, 1, alpha * .84f),
                Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawEllipse(Vector2 center, float xRadius, float yRadius, Color color)
    {
        // Early anticipation can produce sub-pixel radii. Feeding that nearly
        // collinear polygon (especially with a repeated closing point) to Godot
        // makes triangulation fail, so wait until the ellipse has real area.
        if (xRadius < .5f || yRadius < .5f || color.A <= .001f) return;
        var points = new Vector2[24];
        for (int i = 0; i < points.Length; i++)
        {
            float angle = i * MathF.Tau / points.Length;
            points[i] = center + new Vector2(MathF.Cos(angle) * xRadius, MathF.Sin(angle) * yRadius);
        }
        DrawColoredPolygon(points, color);
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private static float Sharp(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return 1 - MathF.Pow(1 - value, 4);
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
