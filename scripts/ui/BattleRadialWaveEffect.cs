using System;
using Godot;

// Each tile receives only its clipped fragment of the wave. Missing/blocked cells
// get no node, and each fragment uses that cell's committed terrain height.
internal partial class BattleRadialWaveEffect : Node2D
{
    private static readonly Vector2[] TileNormals = { new(1, 2), new(1, -2), new(-1, 2), new(-1, -2) };
    private float _width, _reach, _time, _gather, _wave, _fade;
    private Vector2 _origin;
    private Color _tint;
    private bool _center, _released;
    internal void Configure(float width, Vector2 origin, float reach, Color tint, bool center)
    { _width = width; _origin = origin; _reach = reach; _tint = tint; _center = center; }
    internal void Seek(float time, float gather, bool released, float wave, float fade)
    { _time = time; _gather = gather; _released = released; _wave = wave; _fade = fade; QueueRedraw(); }

    public override void _Draw()
    {
        float alpha = (1 - _fade) * Math.Min(1, _gather * 3);
        if (alpha <= .001f) return;
        Vector2[] diamond = { new(-.49f, 0), new(0, -.245f), new(.49f, 0), new(0, .245f) };
        for (int i = 0; i < diamond.Length; i++) diamond[i] *= _width;
        DrawColoredPolygon(diamond, new Color(.1f, .025f, .17f, alpha * (_released ? .24f : .10f)));
        if (_released)
        {
            for (int ring = 0; ring < 3; ring++)
            {
                float p = _wave * (1 - ring * .20f);
                if (p <= 0) continue;
                float radius = _width * .07f + (_reach - _width * .07f) * p;
                float opacity = alpha * (1 - ring * .20f) * (1 - _fade * .7f);
                for (int segment = 0; segment < 112; segment++)
                {
                    float a = segment * MathF.Tau / 112, b = (segment + 1) * MathF.Tau / 112;
                    Vector2 from = _origin + new Vector2(MathF.Cos(a), MathF.Sin(a) * .5f) * radius;
                    Vector2 to = _origin + new Vector2(MathF.Cos(b), MathF.Sin(b) * .5f) * radius;
                    if (!ClipToTile(ref from, ref to)) continue;
                    DrawLine(from, to, new Color(.39f, .16f, .6f, opacity * .30f), _width * .054f, true);
                    DrawLine(from, to, new Color(_tint, opacity * .85f), Math.Max(1, _width * .011f), true);
                }
            }
        }
        if (_center)
        {
            var ring = new Vector2[65];
            for (int i = 0; i < ring.Length; i++)
            {
                float a = i * MathF.Tau / 64;
                ring[i] = new Vector2(MathF.Cos(a), MathF.Sin(a) * .5f) * _width * .33f;
            }
            DrawPolyline(ring, new Color(_tint, alpha * .5f), Math.Max(1, _width * .008f), true);
            for (int i = 0; i < 9; i++)
            {
                float a = i * MathF.Tau / 9 + _time * .8f;
                Vector2 p = new Vector2(MathF.Cos(a), MathF.Sin(a) * .5f) * _width * .32f;
                DrawLine(p, p + new Vector2(0, -_width * .035f), new Color(_tint, alpha * .5f), 1, true);
            }
        }
    }

    private bool ClipToTile(ref Vector2 a, ref Vector2 b)
    {
        Vector2 delta = b - a;
        float enter = 0, exit = 1, bound = _width * .495f;
        foreach (var normal in TileNormals)
        {
            float numerator = bound - normal.Dot(a), denominator = normal.Dot(delta);
            if (Math.Abs(denominator) < .0001f) { if (numerator < 0) return false; continue; }
            float t = numerator / denominator;
            if (denominator > 0) exit = Math.Min(exit, t); else enter = Math.Max(enter, t);
            if (enter > exit) return false;
        }
        b = a + delta * exit; a += delta * enter; return true;
    }
}

// Borrowed transparent art, deformed in rows to give the hair and veil separate
// motion. No shader lease, sprite movement, collision or simulation state.
internal partial class BattleRadialApparitionEffect : Node2D
{
    private Texture2D _texture;
    private float _width, _bottom, _scale, _time, _gather, _wave, _fade;
    private bool _released;
    private Color _tint;
    internal float BottomOffset => _bottom;
    internal void Configure(Texture2D texture, float width, float bottom, float scale, Color tint)
    { _texture = texture; _width = width; _bottom = bottom; _scale = scale; _tint = tint; }
    internal void Seek(float time, float gather, bool released, float wave, float fade)
    { _time = time; _gather = gather; _released = released; _wave = wave; _fade = fade; QueueRedraw(); }

    public override void _Draw()
    {
        if (_texture == null) return;
        float emerge = Mathf.SmoothStep(0, 1, Math.Clamp((_gather - .35f) / .65f, 0, 1));
        float alpha = emerge * (1 - _fade) * .9f;
        if (alpha <= .001f) return;
        float height = _width * 1.25f * _scale;
        float width = height * _texture.GetWidth() / _texture.GetHeight();
        float bottom = _bottom - _width * (emerge * .08f + _fade * .42f + MathF.Sin(_time * 7) * .018f);
        float rise = .75f + emerge * .25f;
        float top = bottom - height * rise;
        // Floating smoke ties the apparition to its caster without covering the body.
        for (int wisp = 0; wisp < 5; wisp++)
        {
            var points = new Vector2[25];
            for (int i = 0; i < points.Length; i++)
            {
                float p = i / 24f;
                float x = MathF.Sin(p * 5 + _time * 3 + wisp * 1.5f) * _width * (.035f + p * .045f);
                points[i] = new Vector2(x + (wisp - 2) * _width * .035f, bottom + _width * (.15f - p * .33f));
            }
            DrawPolyline(points, new Color(_tint, alpha * .20f), Math.Max(1, _width * .008f), true);
        }
        const int rows = 28;
        for (int i = 0; i < rows; i++)
        {
            float a = i / (float)rows, b = (i + 1) / (float)rows;
            float xa = Sway(a), xb = Sway(b);
            float expandA = 1 + .04f * MathF.Sin(a * 6 + _time * 5) * (_released ? 1 : .35f);
            float expandB = 1 + .04f * MathF.Sin(b * 6 + _time * 5) * (_released ? 1 : .35f);
            Vector2[] vertices = { new(-width * .5f * expandA + xa, top + a * height * rise),
                new(width * .5f * expandA + xa, top + a * height * rise),
                new(width * .5f * expandB + xb, top + b * height * rise),
                new(-width * .5f * expandB + xb, top + b * height * rise) };
            Vector2[] uv = { new(0, a), new(1, a), new(1, b), new(0, b) };
            float feather = alpha * (1 - _fade * Math.Clamp((a - .55f) * 3, 0, 1));
            Color c = new(1 + _wave * .18f, 1 + _wave * .18f, 1 + _wave * .22f, feather);
            DrawPolygon(vertices, new[] { c, c, c, c }, uv, _texture);
        }
        if (_released)
        {
            float pulse = MathF.Exp(-_wave * 3) * (1 - _fade);
            Vector2 mouth = new(0, top + height * .09f);
            for (int ring = 0; ring < 3; ring++)
            {
                float radius = _width * (.07f + _wave * (.46f + ring * .18f));
                DrawArc(mouth, radius, 0, MathF.Tau, 48, new Color(_tint, pulse * .26f), Math.Max(1, _width * .007f), true);
            }
        }
    }
    private float Sway(float v) => MathF.Sin(v * 8 - _time * 5) * _width * (.008f + MathF.Pow(v, 3) * .05f);
}
