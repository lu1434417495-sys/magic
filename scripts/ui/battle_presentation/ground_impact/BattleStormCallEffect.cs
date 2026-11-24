using System;
using Godot;

internal enum BattleStormCallEffectKind { Caster, Trunk, Cell, Barrier }

// Seekable draw-only lightning. Decorative forks never own gameplay contacts.
internal partial class BattleStormCallEffect : Node2D
{
    private BattleStormCallEffectKind _kind;
    private float _width, _time, _gather, _descent, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _castDirection, _cloudOrigin;
    private float _intensity = 1;
    private Color _tint;

    internal void Configure(BattleStormCallEffectKind kind, float width, Color tint,
        int seed, Vector2 castDirection, Vector2? cloudOrigin = null, float intensity = 1)
    {
        _kind = kind; _width = width; _tint = tint; _seed = seed;
        _castDirection = castDirection.LengthSquared() > .0001f
            ? castDirection.Normalized() : Vector2.Right;
        _cloudOrigin = cloudOrigin ?? new Vector2(0, -width * 1.03f);
        _intensity = Math.Clamp(intensity, .025f, 1);
    }

    internal void Seek(float time, float gather, bool released, float descent,
        bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _descent = descent;
        _contact = contact; _impact = impact; _fade = fade; QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        if (_kind == BattleStormCallEffectKind.Caster) DrawCaster();
        else if (_kind == BattleStormCallEffectKind.Trunk) DrawTrunk();
        else if (_kind == BattleStormCallEffectKind.Cell) DrawCell();
        else DrawBarrier();
    }

    private void DrawTrunk()
    {
        float alpha = 1 - _fade;
        if (_released && !_contact)
        {
            float leader = Smooth(Math.Clamp((_descent - .22f) / .78f, 0, 1));
            Vector2 tip = _cloudOrigin.Lerp(new Vector2(0, -_width * .03f), leader);
            float flicker = .34f + .66f * MathF.Pow(MathF.Abs(
                MathF.Sin(_time * 27 + Hash(302) * 5)), 4);
            DrawBolt(_cloudOrigin, tip, alpha * leader * flicker * .32f, false, 300, 0);
        }
        if (!_contact) return;

        float returnFlash = 1 - SmoothRange(.045f, .21f, _impact);
        float afterFlash = MathF.Exp(-MathF.Pow((_impact - .22f) / .045f, 2)) * .34f;
        float boltAlpha = alpha * Math.Clamp(returnFlash + afterFlash, 0, 1);
        if (boltAlpha > .005f)
            DrawBolt(_cloudOrigin, new Vector2(0, -_width * .012f), boltAlpha,
                true, 400, 0);

        float flash = MathF.Exp(-_impact * 18);
        DrawSetTransform(new Vector2(0, -_width * .01f), 0, new Vector2(1, .32f));
        for (int ring = 10; ring > 0; ring--)
            DrawCircle(Vector2.Zero, _width * .25f * ring / 10,
                new Color(.42f, .72f, 1.16f, alpha * flash * .034f));
        DrawSetTransform(Vector2.Zero);

        float residual = MathF.Pow(1 - Math.Clamp(_impact, 0, 1), 1.7f) * alpha;
        for (int arc = 0; arc < 3; arc++)
        {
            float angle = Hash(520 + arc) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .38f);
            Vector2 start = axis * _width * .025f;
            Vector2 end = axis * _width * (.25f + Hash(540 + arc) * .22f);
            DrawLightningPath(BuildFractal(start, end, 8, 560 + arc * 47,
                _width * .025f), residual * (.42f + Hash(580 + arc) * .42f),
                arc == 0 ? .0056f : .0038f, .08f);
        }
    }

    private void DrawCaster()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        float pulse = .78f + MathF.Sin(_time * 16) * .14f;
        float radius = _width * (.15f + _gather * .10f);
        for (int i = 0; i < 9; i++)
        {
            float angle = i * MathF.Tau / 9 + _time * (i % 2 == 0 ? 2.35f : -1.8f)
                + (Hash(i + 7) - .5f) * .5f;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle));
            Vector2 outer = axis * radius * (.72f + Hash(i) * .48f);
            Vector2 inner = axis * _width * (.018f + (1 - _gather) * .035f);
            Vector2[] filament = BuildFractal(outer, inner, 8, 20 + i * 41,
                _width * (.024f + .018f * (1 - _gather)));
            DrawLightningPath(filament, alpha * pulse * (.42f + Hash(i + 19) * .45f), .0048f);
        }
        float core = alpha * (.72f + _gather * .28f);
        DrawLine(-_castDirection * _width * .046f, _castDirection * _width * .046f,
            new Color(.82f, .94f, 1, core), Math.Max(.8f, _width * .007f), true);
        Vector2 normal = new Vector2(-_castDirection.Y, _castDirection.X);
        DrawLine(-normal * _width * .036f, normal * _width * .036f,
            new Color(.96f, .99f, 1, core), Math.Max(.7f, _width * .005f), true);
    }

    private void DrawCell()
    {
        float alpha = (1 - _fade) * _intensity;
        if (alpha <= .001f || !_contact) return;

        float returnFlash = 1 - SmoothRange(.055f, .23f, _impact);
        float pulse = MathF.Exp(-MathF.Pow((_impact - .14f) / .045f, 2)) * .24f;
        float boltAlpha = alpha * Math.Clamp(returnFlash + pulse, 0, 1);
        if (boltAlpha > .006f)
            DrawBolt(_cloudOrigin, new Vector2(0, -_width * .015f), boltAlpha,
                false, 430, 0);

        // A feathered contact glow grounds the return stroke; it has no impact event.
        float glow = MathF.Exp(-_impact * 17) * _intensity;
        if (glow > .04f)
        {
            DrawSetTransform(new Vector2(0, -_width * .012f), 0, new Vector2(1, .36f));
            for (int ring = 12; ring > 0; ring--)
                DrawCircle(Vector2.Zero, _width * .19f * ring / 12,
                    new Color(.38f, .65f, 1, glow * .028f));
            DrawSetTransform(Vector2.Zero);
        }

        float groundLife = MathF.Pow(1 - Math.Clamp(_impact, 0, 1), 1.35f) * alpha;
        int arcCount = _intensity > .8f ? 3 : 2;
        for (int i = 0; i < arcCount; i++)
        {
            float angle = i * MathF.Tau / arcCount + Hash(i + 40) * .72f;
            Vector2 axis = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .43f);
            Vector2 start = axis * _width * (.018f + Hash(i + 48) * .028f);
            Vector2 end = axis * _width * (.20f + Hash(i + 51) * .19f);
            Vector2[] groundArc = BuildFractal(start, end, 8, 520 + i * 37,
                _width * (.012f + Hash(i + 61) * .015f));
            float stagger = .42f + Hash(i + 68) * .58f;
            float arcPulse = .45f + .55f * MathF.Pow(MathF.Abs(MathF.Sin(
                _time * (21 + i * 2) + Hash(i + 75) * MathF.Tau)), 5);
            DrawLightningPath(groundArc, groundLife * _intensity * stagger * arcPulse,
                _intensity > .8f && i < 2 ? .0058f : .0034f);
        }
    }

    private void DrawBolt(Vector2 from, Vector2 to, float alpha, bool main, int seedOffset,
        int branchCount = -1)
    {
        float length = from.DistanceTo(to);
        Vector2[] trunk = BuildFractal(from, to, main ? 32 : 16, seedOffset,
            length * (main ? .15f : .105f), _width * (main ? .12f : .07f));
        DrawLightningPath(trunk, alpha, main ? .0125f : .0045f);
        int forks = branchCount >= 0 ? branchCount : main ? 5 : 2;
        for (int i = 0; i < forks; i++)
        {
            int anchorIndex = 2 + (i + 1) * (trunk.Length - 4) / (forks + 1);
            Vector2 anchor = trunk[anchorIndex];
            Vector2 tangent = (trunk[Math.Min(trunk.Length - 1, anchorIndex + 1)]
                - trunk[Math.Max(0, anchorIndex - 1)]).Normalized();
            float side = Hash(seedOffset + i * 29 + 4) > .5f ? 1 : -1;
            Vector2 forkDirection = tangent.Rotated(side * (.44f + Hash(seedOffset + i * 29 + 8) * .82f));
            float forkLength = _width * (main ? .48f : .20f)
                * (.58f + Hash(seedOffset + i * 29 + 11) * .72f);
            Vector2[] fork = BuildFractal(anchor, anchor + forkDirection * forkLength,
                8, seedOffset + 700 + i * 43, forkLength * .13f,
                _width * (main ? .014f : .008f));
            DrawLightningPath(fork, alpha * (main ? .68f : .35f) * (1 - i * .06f),
                main ? .006f : .0034f, .12f);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * .75f, 0, 1);
        float radius = _width * (.08f + _impact * .24f);
        for (int arc = 0; arc < 3; arc++)
        {
            float start = -.42f + arc * 1.92f + (Hash(770 + arc) - .5f) * .32f;
            DrawArc(Vector2.Zero, radius * (1 + arc * .07f), start,
                start + .82f + Hash(780 + arc) * .34f, 10,
                new Color(.62f, .75f, 1, alpha * (.32f + arc * .09f)),
                Math.Max(.7f, _width * (.0045f + arc * .0012f)), true);
        }
        for (int i = 0; i < 7; i++)
        {
            float angle = i * MathF.Tau / 7 + Hash(i + 110) * .3f;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .55f);
            Vector2[] spark = BuildFractal(axis * radius * .65f,
                axis * radius * (1.35f + Hash(i + 121) * .4f), 4,
                810 + i * 31, _width * .012f);
            DrawLightningPath(spark, alpha * (.42f + Hash(i + 129) * .38f), .0032f);
        }
    }

    private Vector2[] BuildFractal(Vector2 from, Vector2 to, int segments,
        int seedOffset, float displacement, float detailDisplacement = 0)
    {
        var points = new Vector2[segments + 1];
        points[0] = from;
        points[segments] = to;
        int level = 0;
        for (int span = segments; span > 1; span /= 2, level++)
        {
            int half = span / 2;
            float detail = detailDisplacement > 0 ? detailDisplacement : displacement * .22f;
            float scale = level == 0 ? displacement : detail * MathF.Pow(.58f, level - 1);
            for (int start = 0; start < segments; start += span)
            {
                int end = start + span;
                int middle = start + half;
                Vector2 segment = points[end] - points[start];
                Vector2 normal = segment.LengthSquared() > .0001f
                    ? new Vector2(-segment.Y, segment.X).Normalized() : Vector2.Right;
                float signedNoise = Hash(seedOffset + level * 173 + middle * 47) * 2 - 1;
                if (level == 0)
                    signedNoise = signedNoise >= 0 ? .55f + signedNoise * .45f
                        : -.55f + signedNoise * .45f;
                points[middle] = points[start].Lerp(points[end], .5f) + normal * signedNoise * scale;
            }
        }
        return points;
    }

    private void DrawLightningPath(Vector2[] points, float alpha, float thickness,
        float endScale = 1)
    {
        if (alpha <= .001f || points.Length < 2) return;
        if (endScale >= .99f)
        {
            DrawPolyline(points, new Color(.18f, .16f, .92f, alpha * .065f),
                Math.Max(2.2f, _width * thickness * 6.8f), true);
            DrawPolyline(points, new Color(.24f, .58f, 1, alpha * .16f),
                Math.Max(1.35f, _width * thickness * 3.2f), true);
            DrawPolyline(points, new Color(_tint, alpha * .58f),
                Math.Max(.75f, _width * thickness * 1.2f), true);
        }
        for (int i = 0; i < points.Length - 1; i++)
        {
            float t = (float)i / Math.Max(1, points.Length - 2);
            float taper = Mathf.Lerp(1, endScale, t);
            float variation = .72f + Hash(1300 + i * 37) * .42f;
            float segmentAlpha = alpha * (.54f + Hash(1500 + i * 53) * .42f);
            DrawLine(points[i], points[i + 1], new Color(.22f, .55f, 1, segmentAlpha * .20f),
                Math.Max(.75f, _width * thickness * 2.25f * taper), true);
            DrawLine(points[i], points[i + 1], new Color(_tint, segmentAlpha * .62f),
                Math.Max(.48f, _width * thickness * .92f * taper), true);
            DrawLine(points[i], points[i + 1], new Color(.90f, .97f, 1,
                    Math.Clamp(segmentAlpha * variation, 0, 1)),
                Math.Max(.24f, _width * thickness * .34f * taper * variation), true);
        }
    }

    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
    private static float SmoothRange(float start, float end, float value) =>
        Smooth((value - start) / Math.Max(.0001f, end - start));
    private float Hash(int n)
    {
        uint value = (uint)(_seed * 37 + n * 7919); value ^= value >> 16;
        value *= 0x7feb352d; value ^= value >> 15; return (value & 0xffff) / 65535f;
    }
}
