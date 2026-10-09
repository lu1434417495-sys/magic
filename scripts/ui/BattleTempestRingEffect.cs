using System;
using Godot;

internal enum BattleTempestRingEffectKind { Caster, Cell, Barrier, ShockedStatus }

// Seekable draw-only plasma and lightning. Every branch is decoration around
// the one committed ground-impact contact supplied by the presentation fact.
internal partial class BattleTempestRingEffect : Node2D
{
    private BattleTempestRingEffectKind _kind;
    private float _width, _time, _gather, _spread, _impact, _fade;
    private bool _released, _contact;
    private int _seed, _ringIndex, _maxRing;
    private Vector2 _radialDirection;
    private Color _tint;
    private ShaderMaterial _plasmaMaterial;

    internal int RingIndex => _ringIndex;
    internal bool UsesPlasmaMaterial => _plasmaMaterial != null;

    internal void Configure(BattleTempestRingEffectKind kind, float width, Color tint,
        int seed, Vector2 radialDirection, int ringIndex = 0, int maxRing = 1,
        Vector2? mapOrigin = null, ShaderMaterial plasmaMaterial = null, float tileWidth = 0)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _radialDirection = radialDirection.LengthSquared() > .0001f
            ? radialDirection.Normalized() : Vector2.Right;
        _ringIndex = Math.Max(0, ringIndex);
        _maxRing = Math.Max(1, maxRing);
        _plasmaMaterial = plasmaMaterial;
        if (kind != BattleTempestRingEffectKind.Cell || plasmaMaterial == null) return;

        float cellWidth = tileWidth > 0 ? tileWidth : width;
        float halfWidth = cellWidth * .5f;
        float halfHeight = cellWidth * .25f;
        AddChild(new Polygon2D
        {
            Name = "IonMist",
            Polygon = new[]
            {
                new Vector2(-halfWidth, 0), new Vector2(0, -halfHeight),
                new Vector2(halfWidth, 0), new Vector2(0, halfHeight),
            },
            Color = Colors.White,
            Material = plasmaMaterial,
            ZIndex = -1,
        });
        plasmaMaterial.SetShaderParameter("seed", 41.75f);
        plasmaMaterial.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
        plasmaMaterial.SetShaderParameter("radial_dir", _radialDirection);
        plasmaMaterial.SetShaderParameter("map_origin", mapOrigin ?? Vector2.Zero);
        plasmaMaterial.SetShaderParameter("tile_scale", Math.Max(1, cellWidth));
        plasmaMaterial.SetShaderParameter("max_ring", _maxRing);
    }

    internal void Seek(float time, float gather, bool released, float spread,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _spread = spread;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        if (_plasmaMaterial != null)
        {
            _plasmaMaterial.SetShaderParameter("elapsed", time);
            _plasmaMaterial.SetShaderParameter("formation", gather);
            _plasmaMaterial.SetShaderParameter("wave", LocalWave());
            _plasmaMaterial.SetShaderParameter("front", LocalFront());
            _plasmaMaterial.SetShaderParameter("spread", _released ? _spread : 0f);
            _plasmaMaterial.SetShaderParameter("released", _released);
            _plasmaMaterial.SetShaderParameter("contact", contact ? impact : 0f);
            _plasmaMaterial.SetShaderParameter("dissipation", fade);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleTempestRingEffectKind.Caster: DrawCaster(); break;
            case BattleTempestRingEffectKind.Cell: DrawCell(); break;
            case BattleTempestRingEffectKind.Barrier: DrawBarrier(); break;
            case BattleTempestRingEffectKind.ShockedStatus: DrawShockedStatus(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_radialDirection.Y, _radialDirection.X);
        float compression = 1 - _gather * .48f;
        for (int i = 0; i < 11; i++)
        {
            float phase = Hash(i + 12) * MathF.Tau
                + _time * (i % 2 == 0 ? 2.8f : -2.15f);
            Vector2 axis = new(MathF.Cos(phase), MathF.Sin(phase));
            float radius = _width * (.10f + Hash(i + 28) * .10f) * compression;
            Vector2 outer = axis * radius;
            Vector2 inner = tangent * (Hash(i + 39) - .5f) * _width * .025f;
            DrawLightningPath(BuildFractal(outer, inner, 8, 80 + i * 43,
                _width * (.016f + Hash(i + 50) * .016f)),
                alpha * (.34f + Hash(i + 61) * .46f), .0044f);
        }
        float core = alpha * (.62f + .38f * MathF.Pow(_gather, 2));
        DrawIonGlow(Vector2.Zero, _width * (.040f + _gather * .032f), core);
        DrawLine(-_radialDirection * _width * .055f,
            _radialDirection * _width * .065f,
            new Color(.91f, .98f, 1.12f, core), Math.Max(.8f, _width * .006f), true);
        DrawLine(-tangent * _width * .035f, tangent * _width * .035f,
            new Color(.66f, .48f, 1.08f, core * .84f), Math.Max(.7f, _width * .004f), true);
    }

    private void DrawCell()
    {
        float wave = LocalWave();
        float front = LocalFront();
        float alpha = wave * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_radialDirection.Y, _radialDirection.X);

        // Each allowed cell contributes a clipped section of one rotating
        // tangential band. The shared front/ring phase makes those sections
        // read as one outward wave instead of a grid of cloned lightning
        // nodes. Lower-energy shed filaments remain after the front so the
        // complete committed square is visibly energized.
        // The shader owns the broad, continuous band. Programmatic lines are
        // deliberately sparse hairline shedding so cell diamonds never become
        // the dominant silhouette.
        float shed = Math.Clamp(wave - front * .22f, 0, 1) * (1 - _fade);
        int dischargeFrame = (int)(_time * 14);
        int shedCount = Hash(204) > .58f ? 1 : 0;
        for (int i = 0; i < shedCount; i++)
        {
            float travel = (_time * (.72f + i * .11f) + Hash(210 + i)) % 1f;
            float lane = Mathf.Lerp(-.42f, .28f, travel) * _width;
            Vector2 root = tangent * lane
                - _radialDirection * _width * (.02f + Hash(225 + i) * .08f);
            Vector2 tip = root + tangent * _width * (.12f + Hash(240 + i) * .15f)
                + _radialDirection * _width * (Hash(255 + i) - .5f) * .09f;
            Vector2[] filament = BuildFractal(root, tip, 8,
                310 + i * 47 + dischargeFrame * 1301,
                _width * (.025f + Hash(270 + i) * .022f));
            ClipToCellFootprint(filament);
            DrawFineFilament(filament, shed * (.20f + Hash(285 + i) * .18f));

            if (i == 0 && front > .35f && Hash(301) > .34f)
            {
                int branchAt = 4;
                Vector2 anchor = filament[Math.Min(branchAt, filament.Length - 2)];
                Vector2 branchTip = anchor - _radialDirection * _width * .12f
                    + tangent * _width * (Hash(315) - .5f) * .08f;
                Vector2[] sideBranch = BuildFractal(anchor, branchTip, 4, 520,
                    _width * .028f);
                ClipToCellFootprint(sideBranch);
                DrawFineFilament(sideBranch, front * .24f);
            }
        }

        float contactFlash = _contact ? MathF.Exp(-_impact * 13) : 0;
        float glow = alpha * (.31f + front * .42f + contactFlash * .94f);
        for (int patch = 0; patch < 2; patch++)
        {
            float angle = Hash(patch + 310) * MathF.Tau;
            Vector2 center = new(MathF.Cos(angle) * _width * (.02f + Hash(patch + 321) * .19f),
                MathF.Sin(angle) * _width * (.01f + Hash(patch + 332) * .075f));
            DrawIonGlow(center, _width * (.055f + Hash(patch + 343) * .075f),
                glow * (.32f + Hash(patch + 354) * .28f));
        }

        if (_contact) DrawHotParticles(alpha);
    }

    private void ClipToCellFootprint(Vector2[] points)
    {
        // Lightning crawls along the ground. Keep its horizontal projection
        // inside this allowed diamond, including fractal side branches.
        for (int i = 0; i < points.Length; i++)
        {
            float extent = Math.Abs(points[i].X) / (_width * .45f)
                + Math.Abs(points[i].Y) / (_width * .225f);
            if (extent > 1) points[i] /= extent;
        }
    }

    private void DrawHotParticles(float alpha)
    {
        float scatter = Smooth(Math.Min(1, _impact * 1.65f));
        for (int i = 0; i < 10; i++)
        {
            float angle = Hash(i + 410) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .52f);
            Vector2 center = axis * _width * scatter * (.05f + Hash(i + 423) * .25f)
                - new Vector2(0, MathF.Sin(scatter * MathF.PI) * _width
                    * (.025f + Hash(i + 436) * .075f));
            float radius = Math.Max(.55f, _width * (.004f + Hash(i + 449) * .006f));
            Color color = i % 3 == 0
                ? new Color(.98f, .99f, 1.12f, alpha * (.74f - scatter * .31f))
                : new Color(.55f, .42f, 1.08f, alpha * (.56f - scatter * .23f));
            DrawCircle(center, radius, color);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * .62f, 0, 1);
        Vector2 tangent = new(-_radialDirection.Y, _radialDirection.X);
        for (int i = 0; i < 8; i++)
        {
            float lane = (Hash(i + 510) - .5f) * _width * .40f;
            Vector2 root = -_radialDirection * _width * .05f + tangent * lane * .38f;
            Vector2 tip = root - _radialDirection * _width * (.10f + Hash(i + 522) * .22f)
                + tangent * lane;
            DrawLightningPath(BuildFractal(root, tip, 8, 610 + i * 37,
                _width * (.011f + Hash(i + 534) * .014f)),
                alpha * (.42f + Hash(i + 546) * .46f), .0040f, .12f);
        }
    }

    private void DrawShockedStatus()
    {
        if (!_contact) return;
        float life = (1 - _fade) * Math.Clamp(1 - _impact * .68f, 0, 1);
        float pulse = .40f + .60f * MathF.Pow(MathF.Abs(MathF.Sin(_time * 24 + Hash(620) * 6)), 5);
        for (int i = 0; i < 6; i++)
        {
            float angle = Hash(i + 630) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle));
            Vector2 root = axis * _width * (.08f + Hash(i + 642) * .08f);
            Vector2 tip = axis * _width * (.19f + Hash(i + 654) * .11f)
                + new Vector2(-axis.Y, axis.X) * _width * (Hash(i + 666) - .5f) * .07f;
            DrawLightningPath(BuildFractal(root, tip, 4, 730 + i * 31, _width * .012f),
                life * pulse * (.42f + Hash(i + 678) * .42f), .0035f, .10f);
        }
    }

    private void DrawIonGlow(Vector2 center, float radius, float alpha)
    {
        if (radius < .5f || alpha <= .001f) return;
        DrawSetTransform(center, 0, new Vector2(1, .36f));
        for (int layer = 10; layer > 0; layer--)
        {
            float t = layer / 10f;
            Color color = layer > 5
                ? new Color(.17f, .32f, .96f, alpha * .055f)
                : new Color(.56f, .30f, 1.12f, alpha * .085f);
            DrawCircle(Vector2.Zero, radius * t, color);
        }
        DrawSetTransform(Vector2.Zero);
    }

    private Vector2[] BuildFractal(Vector2 from, Vector2 to, int segments,
        int seedOffset, float displacement)
    {
        var points = new Vector2[segments + 1];
        points[0] = from;
        points[segments] = to;
        for (int span = segments, level = 0; span > 1; span /= 2, level++)
        {
            int half = span / 2;
            float scale = displacement * MathF.Pow(.53f, level);
            for (int start = 0; start < segments; start += span)
            {
                int end = start + span;
                int middle = start + half;
                Vector2 segment = points[end] - points[start];
                Vector2 normal = segment.LengthSquared() > .0001f
                    ? new Vector2(-segment.Y, segment.X).Normalized() : Vector2.Right;
                float noise = Hash(seedOffset + level * 173 + middle * 47) * 2 - 1;
                if (level == 0)
                    noise = noise >= 0 ? .52f + noise * .48f : -.52f + noise * .48f;
                points[middle] = points[start].Lerp(points[end], .5f) + normal * noise * scale;
            }
        }
        return points;
    }

    private void DrawLightningPath(Vector2[] points, float alpha, float thickness,
        float endScale = 1)
    {
        if (alpha <= .001f || points.Length < 2) return;
        // Three weighted passes provide an unmistakable violet shadow, blue
        // body and white-hot core after the board camera scales the effect.
        DrawPolyline(points, new Color(.22f, .10f, .86f, alpha * .30f),
            Math.Max(3.8f, _width * thickness * 8.6f), true);
        Color blueBody = new Color(
            Mathf.Lerp(.18f, _tint.R, .55f),
            Mathf.Lerp(.52f, _tint.G, .55f),
            Mathf.Lerp(1.16f, _tint.B, .38f),
            alpha * .76f);
        DrawPolyline(points, blueBody,
            Math.Max(1.9f, _width * thickness * 4.6f), true);
        for (int i = 0; i < points.Length - 1; i++)
        {
            float t = i / Math.Max(1f, points.Length - 2);
            float taper = Mathf.Lerp(1, endScale, t);
            float flicker = .70f + Hash(810 + i * 37) * .42f;
            DrawLine(points[i], points[i + 1],
                new Color(.92f, .99f, 1.18f, Math.Clamp(alpha * flicker, 0, 1)),
                Math.Max(1.15f, _width * thickness * 1.42f * taper), true);
        }
    }

    private void DrawFineFilament(Vector2[] points, float alpha)
    {
        if (alpha <= .001f || points.Length < 2) return;
        DrawPolyline(points, new Color(.22f, .34f, .92f, alpha * .22f),
            Math.Max(1.15f, _width * .010f), true);
        DrawPolyline(points, new Color(.84f, .96f, 1.15f, alpha * .72f),
            Math.Max(.55f, _width * .0028f), true);
    }

    private float LocalWave()
    {
        if (!_released) return _ringIndex == 0 ? _gather * .18f : 0;
        float leadingEdge = _spread * _maxRing;
        return Smooth(Math.Clamp(leadingEdge - _ringIndex + 1f, 0, 1));
    }

    private float LocalFront()
    {
        if (!_released) return 0;
        float leadingEdge = _spread * _maxRing;
        float distance = Math.Abs(leadingEdge - _ringIndex);
        return 1 - Smooth(Math.Clamp(distance / .88f, 0, 1));
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 47 + n * 7919);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
