using System;
using Godot;

// Paired, draw-only glyphs at the two real endpoints. No trail is drawn across the board.
public partial class BattlePositionSwapEffect : Node2D
{
    private static readonly Color Cyan = new(0.30f, 0.86f, 1.0f);
    private static readonly Color Violet = new(0.73f, 0.49f, 1.0f);
    private static readonly Color White = new(0.89f, 0.97f, 1.0f);
    private float _size, _height, _time;
    private bool _arrival, _air, _sourceEnd, _failed;

    internal void Configure(float size, float height, bool arrival, bool air, bool sourceEnd, bool failed)
    {
        _size = size;
        _height = height;
        _arrival = arrival;
        _air = air;
        _sourceEnd = sourceEnd;
        _failed = failed;
    }

    internal void Seek(double time)
    {
        _time = (float)time;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_arrival && _time < BattlePositionSwapPresentationPlayer.ArrivalAt) return;
        float alpha = Alpha();
        if (alpha <= 0.001f) return;
        float phase = _arrival
            ? Progress((float)BattlePositionSwapPresentationPlayer.ArrivalAt,
                (float)BattlePositionSwapPresentationPlayer.Duration)
            : Progress(0, _failed ? 0.82f : 0.66f);
        if (_air) DrawLattice(phase, alpha);
        else DrawSigil(phase, alpha);
    }

    private float Alpha()
    {
        if (_arrival)
        {
            float p = Progress((float)BattlePositionSwapPresentationPlayer.ArrivalAt,
                (float)BattlePositionSwapPresentationPlayer.Duration);
            return MathF.Pow(MathF.Sin(p * Mathf.Pi), 0.65f);
        }
        float fadeAt = _failed ? 0.49f : 0.32f;
        float finishAt = _failed ? 0.82f : 0.65f;
        return Smooth(0, 0.14f, _time) * (1 - Smooth(fadeAt, finishAt, _time));
    }

    private void DrawSigil(float phase, float alpha)
    {
        Color main = _sourceEnd ? Cyan : Violet;
        Color other = _sourceEnd ? Violet : Cyan;
        float shatter = _failed ? Smooth(0.43f, 0.82f, _time) : 0;
        float depart = Smooth(0.30f, 0.57f, _time);
        float radius = _size * (_arrival
            ? Mathf.Lerp(0.16f, 0.60f, EaseOut(phase))
            : _failed ? Mathf.Lerp(0.48f, 0.62f, shatter)
            : Mathf.Lerp(0.48f, 0.15f, depart));
        Ellipse(radius * 1.11f, 0, Mathf.Tau, main with { A = alpha * 0.10f }, _size * 0.075f);
        Ellipse(radius, 0, Mathf.Tau, main with { A = alpha * 0.80f }, _size * 0.022f);
        Ellipse(radius * 0.82f, 0, Mathf.Tau, White with { A = alpha * 0.68f }, _size * 0.012f);

        float spin = (_sourceEnd ? 1 : -1) * (_arrival ? -1 : 1) * phase * 1.35f;
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.Tau / 8 + spin;
            float breakOffset = shatter * _size * (0.06f + i % 3 * 0.025f);
            Vector2 a = EllipsePoint(radius * 1.08f, angle) + EllipsePoint(breakOffset, angle);
            Vector2 b = EllipsePoint(radius * 1.30f, angle) + EllipsePoint(breakOffset, angle);
            Color rune = (i % 2 == 0 ? main : other) with { A = alpha * (1 - shatter * 0.45f) };
            DrawLine(a, b, rune, _size * 0.018f, true);
            Vector2 c = EllipsePoint(radius * 1.22f, angle + 0.13f) + EllipsePoint(breakOffset, angle);
            DrawLine(b, c, White with { A = alpha * 0.74f }, _size * 0.011f, true);
            Ellipse(radius * 1.04f + breakOffset, angle + 0.08f, angle + 0.48f,
                rune with { A = alpha * 0.82f }, _size * 0.014f);
        }

        // The same two crossing chords at each endpoint make the exchange legible.
        float chord = radius * 0.59f;
        DrawLine(new Vector2(-chord, -chord * 0.26f), new Vector2(chord, chord * 0.26f),
            other with { A = alpha * 0.55f }, _size * 0.012f, true);
        DrawLine(new Vector2(-chord, chord * 0.26f), new Vector2(chord, -chord * 0.26f),
            main with { A = alpha * 0.55f }, _size * 0.012f, true);
    }

    private void DrawLattice(float phase, float alpha)
    {
        Color main = _sourceEnd ? Cyan : Violet;
        Color other = _sourceEnd ? Violet : Cyan;
        float departure = Smooth(0.28f, 0.57f, _time);
        float shatter = _failed ? Smooth(0.43f, 0.82f, _time) : 0;
        float strength = _arrival ? MathF.Sin(phase * Mathf.Pi)
            : _failed ? shatter : departure;
        if (strength <= 0.001f) return;

        for (int row = 0; row < 7; row++)
            for (int col = 0; col < 5; col++)
            {
                float seed = (row * 11 + col * 7) % 13 / 13f;
                float x = (col - 2) * _size * 0.105f + (row % 2 == 0 ? 0 : _size * 0.047f);
                float y = -_height * (0.13f + row * 0.115f);
                float spread = _arrival ? (1 - phase) * 0.20f : shatter * 0.32f;
                x += (x < 0 ? -1 : 1) * _size * spread * (0.4f + seed);
                y -= _size * spread * (seed - 0.28f);
                float half = _size * (0.018f + seed * 0.012f) * (0.55f + strength * 0.6f);
                Color tint = (row + col) % 3 == 0 ? other : main;
                DrawColoredPolygon(new[]
                {
                    new Vector2(x, y - half * 1.5f), new Vector2(x + half, y),
                    new Vector2(x, y + half * 1.5f), new Vector2(x - half, y),
                }, tint with { A = alpha * strength * (0.24f + seed * 0.43f) });
            }
        float seam = _size * 0.11f * strength;
        Vector2 center = new(0, -_height * 0.51f);
        DrawLine(center + new Vector2(-seam, -_height * 0.38f),
            center + new Vector2(seam, _height * 0.38f),
            White with { A = alpha * strength * 0.34f }, _size * 0.009f, true);
    }

    private float Progress(float start, float end) => Mathf.Clamp((_time - start) / (end - start), 0, 1);
    private static float Smooth(float start, float end, float time)
    {
        float p = Mathf.Clamp((time - start) / (end - start), 0, 1);
        return p * p * (3 - 2 * p);
    }
    private static float EaseOut(float p) => 1 - (1 - p) * (1 - p);
    private static Vector2 EllipsePoint(float radius, float angle) =>
        new(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * 0.46f);

    private void Ellipse(float radius, float start, float end, Color color, float width)
    {
        const int segments = 48;
        var points = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
            points[i] = EllipsePoint(radius, Mathf.Lerp(start, end, (float)i / segments));
        DrawPolyline(points, color, width, true);
    }
}
