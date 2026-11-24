using System;
using Godot;

internal enum BattleFrostEffectKind { Ground, Core, Focus }

// Deterministic, draw-only ice optics. The player supplies time and committed cells.
public partial class BattleFrostCollapseEffect : Node2D
{
    private BattleFrostEffectKind _kind;
    private float _width, _time, _gather, _burst, _fade, _strength;
    private int _seed;
    private bool _released;
    private Color _tint;
    internal void Configure(BattleFrostEffectKind kind, float width, Color tint, int seed, int level)
    { _kind = kind; _width = width; _tint = tint; _seed = seed; _strength = 1 + Math.Clamp(level, 0, 7) * .055f; }
    internal void Seek(float time, float gather, bool released, float burst, float fade)
    { _time = time; _gather = gather; _released = released; _burst = burst; _fade = fade; QueueRedraw(); }

    public override void _Draw()
    {
        if (_width <= 0) return;
        float alpha = (1 - _fade) * Math.Min(1, _gather * 4);
        if (alpha <= .001f) return;
        if (_kind == BattleFrostEffectKind.Ground) Ground(alpha);
        else if (_kind == BattleFrostEffectKind.Core) Core(alpha);
        else Focus(alpha);
    }

    private void Ground(float alpha)
    {
        float pulse = _released ? MathF.Exp(-_burst * 6) : .15f + _gather * .2f;
        Vector2[] tile = { new(-.47f, 0), new(0, -.235f), new(.47f, 0), new(0, .235f) };
        for (int i = 0; i < tile.Length; i++) tile[i] *= _width;
        DrawColoredPolygon(tile, new Color(.025f, .18f, .3f, (.18f + pulse * .34f) * alpha));
        var border = new[] { tile[0], tile[1], tile[2], tile[3], tile[0] };
        GlowLine(border, _width * .004f, alpha * (.13f + pulse * .28f));
        // Six branching frost veins stay on the actual projected tile.
        for (int branch = 0; branch < 6; branch++)
        {
            float a = branch * MathF.Tau / 6 + _seed * .43f;
            Vector2 axis = new(MathF.Cos(a), MathF.Sin(a) * .5f);
            float length = _width * (.21f + Hash(branch) * .12f) * Math.Min(1, _gather * 1.8f);
            Vector2 end = axis * length;
            GlowLine(new[] { Vector2.Zero, end * .5f + new Vector2(2, -1), end }, _width * .004f, alpha * (.4f + pulse * .5f));
            for (int j = 1; j <= 2; j++)
            {
                Vector2 root = end * (j * .29f);
                Vector2 wing = axis.Rotated(.62f) * length * .23f;
                DrawLine(root, root - wing, new Color(_tint, alpha * .6f), Math.Max(1, _width * .004f), true);
                DrawLine(root, root - new Vector2(-wing.X, wing.Y), new Color(_tint, alpha * .4f), Math.Max(1, _width * .003f), true);
            }
        }
        for (int i = 0; i < 7; i++)
        {
            float phase = (_time * (.6f + Hash(i + 2) * .35f) + Hash(i + 12)) % 1;
            float a = Hash(i + 37) * MathF.Tau + phase * 1.8f;
            Vector2 p = new(MathF.Cos(a) * _width * .28f, MathF.Sin(a) * _width * .12f);
            if (_released) p *= 1 + _burst * .5f;
            p.Y -= (_released ? MathF.Sin(MathF.PI * _burst) * .38f : phase * .23f) * _width;
            float size = _width * (.012f + Hash(i + 71) * .018f) * (_released ? 1.3f : .7f);
            Crystal(p, size, size * 2.8f, a + _time, alpha * MathF.Sin(phase * MathF.PI) * .75f);
        }
        if (_released)
        {
            float ring = Math.Clamp(_burst * 2.5f, 0, 1);
            Ellipse(Vector2.Zero, _width * (.06f + ring * .37f), .5f, 0, MathF.Tau, alpha * (1 - ring) * .8f, _width * .009f);
            if (Hash(183) > .35f)
            {
                float rise = MathF.Sin(MathF.PI * Math.Clamp(_burst * 1.7f, 0, 1));
                Vector2 root = new((Hash(185) - .5f) * _width * .27f, _width * .04f);
                Crystal(root - new Vector2(0, _width * .08f), _width * .044f * rise,
                    _width * (.32f + Hash(189) * .4f) * rise, (Hash(187) - .5f) * .5f, alpha * rise * .72f);
                Halo(root, _width * .24f, alpha * rise * .6f);
            }
        }
    }

    private void Core(float alpha)
    {
        Vector2 center = new(0, -_width * (.52f + MathF.Sin(_time * 4) * .015f));
        float compress = _released ? MathF.Exp(-_burst * 15) : 1 - Math.Clamp((_gather - .82f) / .18f, 0, 1) * .38f;
        float radius = _width * (.15f + _gather * .11f) * compress * _strength;
        if (!_released || _burst < .16f)
        {
            Halo(center, radius * 2.7f, alpha * .7f);
            for (int ring = 0; ring < 3; ring++)
            {
                float r = _width * (.42f + ring * .13f) * compress;
                float rotation = _time * (ring % 2 == 0 ? 1.1f : -1.35f) + ring;
                Ellipse(center, r, .36f + ring * .18f, rotation, MathF.Tau + rotation, alpha * .6f, _width * .007f);
                for (int j = 0; j < 6; j++)
                {
                    float a = rotation + j * MathF.Tau / 6;
                    Vector2 p = center + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r * (.36f + ring * .18f));
                    Crystal(p, _width * .024f, _width * (.075f + ring * .016f), a, alpha * .82f);
                }
            }
            Crystal(center, radius * .56f, radius * 1.62f, MathF.Sin(_time * 1.7f) * .12f, alpha);
            DrawCircle(center, Math.Max(1, radius * .11f), new Color(.9f, 1, 1, alpha), antialiased: true);
        }
        if (!_released)
        {
            // Long aurora trails tighten into the crystal; each trail follows the same visual clock.
            for (int ribbon = 0; ribbon < 9; ribbon++)
            {
                var trail = new Vector2[33];
                for (int j = 0; j < trail.Length; j++)
                {
                    float p = j / 32f;
                    float angle = ribbon * MathF.Tau / 9 + _time * 2.1f + p * 1.7f;
                    float r = _width * (.21f + p * .94f) * compress;
                    trail[j] = center + new Vector2(MathF.Cos(angle) * r,
                        MathF.Sin(angle) * r * .43f - MathF.Sin(p * MathF.PI) * _width * .1f);
                }
                GlowLine(trail, _width * .003f, alpha * _gather * .36f);
            }
            for (int i = 0; i < 48; i++)
            {
                float phase = (_time * (.42f + Hash(i) * .5f) + Hash(i + 50)) % 1;
                float a = i * 2.399963f + phase * 3;
                float r = _width * (.2f + (1 - phase) * .9f) * compress;
                Vector2 p = center + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r * .48f - (1 - phase) * _width * .12f);
                Vector2 q = center + (p - center).Rotated(-.07f) * 1.055f;
                GlowLine(new[] { q, p }, _width * (.002f + Hash(i + 7) * .003f), alpha * MathF.Sin(phase * MathF.PI) * .85f);
            }
        }
        else
        {
            float blast = MathF.Exp(-_burst * 7);
            Halo(center, _width * (.2f + _burst * 1.8f), alpha * blast);
            for (int ray = 0; ray < 18; ray++)
            {
                float angle = ray * MathF.Tau / 18 + .12f;
                Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .7f);
                float reach = _width * (.65f + Hash(ray + 81) * .9f) * (1 - MathF.Exp(-_burst * 30));
                GlowLine(new[] { center + axis * reach * .23f, center + axis * reach },
                    _width * .006f, alpha * blast * .7f);
            }
            for (int ring = 0; ring < 3; ring++)
            {
                float p = Math.Clamp((_burst - ring * .055f) * 2, 0, 1);
                Ellipse(center + new Vector2(0, _width * .13f), _width * (.08f + p * (1.25f + ring * .12f)), .45f,
                    0, MathF.Tau, alpha * (1 - p) * .65f, _width * (.012f - ring * .002f));
            }
            for (int i = 0; i < 42; i++)
            {
                float a = i * 2.399963f;
                float distance = _width * (.45f + Hash(i) * .9f) * (1 - MathF.Exp(-_burst * 4));
                Vector2 p = center + new Vector2(MathF.Cos(a) * distance, MathF.Sin(a) * distance * .65f + _burst * _burst * _width * .3f);
                Crystal(p, _width * (.008f + Hash(i + 4) * .022f) * (1 - _burst),
                    _width * (.04f + Hash(i + 9) * .095f) * (1 - _burst), a + _burst * 3, alpha * (1 - _burst));
            }
            // A bright needle, not a screen-wide whiteout.
            GlowLine(new[] { center - new Vector2(0, _width * .8f * blast), center + new Vector2(0, _width * .6f * blast) }, _width * .025f, blast * alpha);
        }
    }

    private void Focus(float alpha)
    {
        float fade = _released ? MathF.Exp(-_burst * 12) : 1;
        Halo(Vector2.Zero, _width * (.16f + _gather * .14f), alpha * fade * .7f);
        for (int i = 0; i < 8; i++)
        {
            float a = _time * 2 + i * MathF.Tau / 8;
            Vector2 p = new(MathF.Cos(a) * _width * .17f, MathF.Sin(a) * _width * .1f);
            Crystal(p, _width * .012f, _width * .04f, a, alpha * fade);
        }
    }

    private void Crystal(Vector2 at, float width, float height, float rotation, float alpha)
    {
        if (width <= 0 || height <= 0 || alpha <= .001f) return;
        Vector2 top = at + Vector2.Up.Rotated(rotation) * height;
        Vector2 left = at + Vector2.Left.Rotated(rotation) * width;
        Vector2 right = at + Vector2.Right.Rotated(rotation) * width;
        Vector2 bottom = at + Vector2.Down.Rotated(rotation) * height * .5f;
        DrawColoredPolygon(new[] { top, left, bottom }, new Color(.12f, .43f, .67f, alpha * .78f));
        DrawColoredPolygon(new[] { top, right, bottom }, new Color(.64f, .9f, 1, alpha * .82f));
        GlowLine(new[] { top, left, bottom, right, top }, Math.Max(1, _width * .003f), alpha * .75f);
        DrawLine(top, bottom, new Color(.9f, 1, 1, alpha * .8f), Math.Max(1, _width * .002f), true);
    }

    private void Halo(Vector2 at, float radius, float alpha)
    {
        for (int i = 10; i > 0; i--)
            DrawCircle(at, Math.Max(.1f, radius * i / 10), new Color(_tint, alpha * .065f * (1 - i / 13f)), antialiased: true);
    }
    private void Ellipse(Vector2 at, float radius, float aspect, float start, float end, float alpha, float width)
    {
        var points = new Vector2[65];
        for (int i = 0; i < points.Length; i++)
        { float a = Mathf.Lerp(start, end, i / 64f); points[i] = at + new Vector2(MathF.Cos(a), MathF.Sin(a) * aspect) * radius; }
        GlowLine(points, Math.Max(1, width), alpha);
    }
    private void GlowLine(Vector2[] points, float width, float alpha)
    {
        DrawPolyline(points, new Color(.13f, .58f, .95f, alpha * .09f), width * 5, true);
        DrawPolyline(points, new Color(_tint, alpha * .24f), width * 2.5f, true);
        DrawPolyline(points, new Color(.78f, .97f, 1, alpha), Math.Max(.6f, width), true);
    }
    private float Hash(int index) => (float)((Math.Sin((index + _seed * .17 + 1) * 127.1) * 43758.5453) % 1 + 1) % 1;
}
