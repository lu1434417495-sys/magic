using System;
using Godot;

/// <summary>Seekable full-body aura around the repeat attacker. It owns no combat state or clock.</summary>
public partial class BattleRepeatAttackAuraEffect : Node2D
{
    private float _size, _height, _width;
    private Color _tint, _edge, _core;
    private double _chargeAt, _recoveryAt, _endAt, _impactSeconds, _elapsed;
    private double _pulseAt = -1;
    private int _pulseIndex;
    private bool _pulseCritical;

    internal void Configure(float size, float bodyHeight, float bodyWidth, Color tint,
        double chargeAt, double recoveryAt, double endAt, double impactSeconds)
    {
        _size = Mathf.Max(1, size);
        _height = Mathf.Max(_size * 0.5f, bodyHeight);
        _width = Mathf.Max(_size * 0.28f, bodyWidth);
        _tint = tint;
        _edge = tint.Lerp(new Color(1f, 0.69f, 0.12f), 0.36f);
        _core = tint.Lerp(Colors.White, 0.88f);
        _chargeAt = Math.Max(0.001, chargeAt);
        _recoveryAt = Math.Max(_chargeAt, recoveryAt);
        _endAt = Math.Max(_recoveryAt + 0.001, endAt);
        _impactSeconds = Math.Max(0.08, impactSeconds);
        QueueRedraw();
    }

    internal void Pulse(double at, int stageIndex, bool critical = false)
    {
        _pulseAt = at;
        _pulseIndex = stageIndex;
        _pulseCritical = critical;
        QueueRedraw();
    }

    internal void Seek(double elapsed)
    {
        _elapsed = Math.Clamp(elapsed, 0, _endAt);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float charge = Progress(0, _chargeAt);
        float fade = _elapsed < _recoveryAt ? 1 : 1 - Progress(_recoveryAt, _endAt);
        float presence = Mathf.SmoothStep(0, 1, charge) * fade;
        if (presence <= 0.001f) return;
        float burstAge = (float)(_elapsed - _chargeAt);
        float burst = burstAge >= 0 && burstAge < 0.26f ? 1 - burstAge / 0.26f : 0;
        DrawGroundRing(presence, charge, burst);
        DrawFullBodyFlames(presence, charge, burst);
        DrawRisingMotes(presence, charge);
        DrawReleaseBurst(presence, burst);
        DrawPulse(presence);
    }

    private void DrawGroundRing(float presence, float charge, float burst)
    {
        float expansion = 0.78f + charge * 0.16f + burst * 0.26f;
        Ellipse(Vector2.Zero, _width * 0.72f * expansion, _size * 0.075f * expansion,
            _tint with { A = presence * (0.17f + burst * 0.18f) },
            Math.Max(1, _size * (0.036f + burst * 0.012f)));
        Ellipse(Vector2.Zero, _width * 0.62f * expansion, _size * 0.052f * expansion,
            _core with { A = presence * (0.54f + burst * 0.30f) }, Math.Max(1, _size * 0.009f));
    }

    private void DrawFullBodyFlames(float presence, float charge, float burst)
    {
        float flow = (float)_elapsed * 5.2f;
        Vector2[] center =
        {
            new(-_width * 0.24f, -_height * 0.02f), new(-_width * 0.34f, -_height * 0.38f),
            new(-_width * 0.18f, -_height * 0.73f), new(-_width * 0.06f, -_height * 1.02f),
            new(0, -_height * (1.08f + burst * 0.04f)), new(_width * 0.07f, -_height * 1.01f),
            new(_width * 0.20f, -_height * 0.70f), new(_width * 0.35f, -_height * 0.36f),
            new(_width * 0.25f, -_height * 0.02f),
        };
        DrawColoredPolygon(center, _tint with { A = presence * (0.055f + charge * 0.035f + burst * 0.05f) });

        for (int side = -1; side <= 1; side += 2)
        for (int lane = 0; lane < 3; lane++)
        {
            float phase = flow + lane * 1.47f + side * 0.61f;
            float outer = 0.46f + lane * 0.13f;
            float tipHeight = 0.72f + lane * 0.13f + MathF.Sin(phase) * 0.035f
                + burst * (0.08f + lane * 0.025f);
            Vector2[] flame =
            {
                new(side * _width * (0.05f + lane * 0.07f), -_height * 0.01f),
                new(side * _width * (outer + 0.09f), -_height * 0.15f),
                new(side * _width * (outer + 0.16f + MathF.Sin(phase + 0.9f) * 0.04f), -_height * 0.43f),
                new(side * _width * (0.30f + lane * 0.06f + MathF.Sin(phase) * 0.05f), -_height * tipHeight),
                new(side * _width * (0.20f + lane * 0.045f), -_height * (0.57f + lane * 0.08f)),
                new(side * _width * (0.18f + lane * 0.04f), -_height * 0.29f),
            };
            float laneAlpha = 1 - lane * 0.15f;
            DrawColoredPolygon(flame, _tint with { A = presence * (0.13f + burst * 0.08f) * laneAlpha });
            DrawOutline(flame, _edge with { A = presence * (0.56f + burst * 0.24f) * laneAlpha },
                Math.Max(1, _size * (0.010f - lane * 0.0015f)));
            DrawLine(flame[0].Lerp(flame[1], 0.35f), flame[3].Lerp(flame[4], 0.38f),
                _core with { A = presence * (0.42f + burst * 0.28f) * laneAlpha },
                Math.Max(1, _size * 0.0045f), true);
        }
    }

    private void DrawRisingMotes(float presence, float charge)
    {
        for (int i = 0; i < 14; i++)
        {
            float speed = 0.48f + i % 4 * 0.08f;
            float rise = ((float)_elapsed * speed + i * 0.173f) % 1;
            float side = i % 2 == 0 ? -1 : 1;
            float x = side * _width * (0.24f + (i % 5) * 0.085f)
                + MathF.Sin((float)_elapsed * 4.1f + i) * _width * 0.055f;
            Vector2 point = new(x, -_height * (0.10f + rise * 0.93f));
            float alpha = presence * MathF.Sin(rise * MathF.PI) * (0.48f + charge * 0.28f);
            DrawCircle(point, Math.Max(1.2f, _size * (0.006f + i % 3 * 0.0025f)),
                (i % 3 == 0 ? _core : _edge) with { A = alpha });
        }
    }

    private void DrawReleaseBurst(float presence, float burst)
    {
        if (burst <= 0) return;
        float p = 1 - burst;
        Vector2 center = new(0, -_height * 0.48f);
        float radiusX = _width * (0.34f + p * 0.72f);
        float radiusY = _height * (0.20f + p * 0.43f);
        Ellipse(center, radiusX, radiusY, _edge with { A = presence * burst * 0.46f },
            Math.Max(1, _size * 0.013f));
        Ellipse(center, radiusX * 0.88f, radiusY * 0.88f, _core with { A = presence * burst * 0.72f },
            Math.Max(1, _size * 0.0055f));
    }

    private void DrawPulse(float presence)
    {
        double age = _elapsed - _pulseAt;
        if (_pulseAt < 0 || age < 0 || age >= _impactSeconds) return;
        float p = (float)(age / _impactSeconds);
        float pulse = MathF.Pow(1 - p, 1.35f) * presence;
        Vector2 center = new(0, -_height * 0.46f);
        float radiusX = _width * (0.30f + p * (_pulseCritical ? 0.88f : 0.70f));
        float radiusY = _height * (0.17f + p * (_pulseCritical ? 0.48f : 0.38f));
        Ellipse(center, radiusX, radiusY, _edge with { A = pulse * 0.52f }, Math.Max(1, _size * 0.014f));
        Ellipse(center, radiusX * 0.86f, radiusY * 0.86f,
            _core with { A = pulse * 0.78f }, Math.Max(1, _size * 0.006f));
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.Tau / 8 + _pulseIndex * 0.71f;
            Vector2 ray = new(MathF.Cos(angle) * radiusX, MathF.Sin(angle) * radiusY);
            DrawLine(center + ray * 0.72f, center + ray,
                _core with { A = pulse * 0.62f }, Math.Max(1, _size * 0.007f), true);
        }
    }

    private void DrawOutline(Vector2[] points, Color color, float width)
    {
        for (int i = 0; i < points.Length; i++)
            DrawLine(points[i], points[(i + 1) % points.Length], color, width, true);
    }

    private void Ellipse(Vector2 center, float radiusX, float radiusY, Color color, float width)
    {
        const int segments = 44;
        Vector2 previous = center + new Vector2(radiusX, 0);
        for (int i = 1; i <= segments; i++)
        {
            float angle = i * MathF.Tau / segments;
            Vector2 point = center + new Vector2(MathF.Cos(angle) * radiusX, MathF.Sin(angle) * radiusY);
            DrawLine(previous, point, color, width, true);
            previous = point;
        }
    }

    private float Progress(double start, double end) =>
        (float)Math.Clamp((_elapsed - start) / Math.Max(0.001, end - start), 0, 1);
}
