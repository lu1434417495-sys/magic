using System;
using Godot;

// A single force lance travels along committed presentation points. Curves,
// light and fragments are decorative; its head never leaves the frozen route.
internal partial class BattleSequentialLanceEffect : Node2D
{
    internal enum Phase { Charge, Flight, Contact, Terminal, Fizzle }

    private Vector2[] _path = Array.Empty<Vector2>();
    private float[] _lengths = Array.Empty<float>();
    private float _totalLength;
    private float _size, _progress;
    private Color _tint;
    private Phase _phase;
    private BattleSequentialLanceStop _stop;
    private BattleSequentialLanceOutcome _outcome;
    private bool _shield, _critical;

    internal void ConfigureRoute(Vector2[] path, float size, Color tint, BattleSequentialLanceStop stop)
    {
        _path = path == null ? Array.Empty<Vector2>() : (Vector2[])path.Clone();
        _size = size; _tint = tint; _stop = stop;
        _lengths = new float[_path.Length];
        _totalLength = 0;
        for (int i = 1; i < _path.Length; i++)
        {
            _totalLength += _path[i - 1].DistanceTo(_path[i]);
            _lengths[i] = _totalLength;
        }
        QueueRedraw();
    }

    internal void ConfigureContact(Vector2 point, Vector2 direction, float size, Color tint,
        BattleSequentialLanceOutcome outcome, bool shield, bool critical)
    {
        Vector2 forward = direction.LengthSquared() > 0.001f ? direction.Normalized() : Vector2.Right;
        _path = new[] { point - forward * size * 0.08f, point };
        _lengths = new[] { 0f, size * 0.08f };
        _totalLength = _lengths[1];
        _size = size; _tint = tint; _outcome = outcome; _shield = shield; _critical = critical;
    }

    internal void Seek(Phase phase, float progress)
    {
        _phase = phase;
        _progress = Mathf.Clamp(progress, 0, 1);
        QueueRedraw();
    }

    internal Vector2 Point(float progress)
    {
        if (_path.Length == 0) return Vector2.Zero;
        if (_path.Length == 1 || _totalLength < 0.001f) return _path[^1];
        float distance = Mathf.Clamp(progress, 0, 1) * _totalLength;
        int segment = 1;
        while (segment < _lengths.Length - 1 && _lengths[segment] < distance) segment++;
        float span = Math.Max(0.001f, _lengths[segment] - _lengths[segment - 1]);
        return _path[segment - 1].Lerp(_path[segment], (distance - _lengths[segment - 1]) / span);
    }

    private Vector2 Forward(float progress)
    {
        Vector2 direction = Point(Math.Min(1, progress + 0.006f)) - Point(Math.Max(0, progress - 0.006f));
        if (direction.LengthSquared() < 0.001f && _path.Length > 1) direction = _path[^1] - _path[0];
        return direction.LengthSquared() > 0.001f ? direction.Normalized() : Vector2.Right;
    }

    private Color Violet(float alpha) => _tint.Lerp(new Color(0.46f, 0.32f, 0.96f), 0.58f)
        with { A = Mathf.Clamp(alpha, 0, 1) };
    private Color Cyan(float alpha) => _tint.Lerp(new Color(0.35f, 0.88f, 1), 0.68f)
        with { A = Mathf.Clamp(alpha, 0, 1) };
    private static Color Core(float alpha) => new(0.9f, 0.98f, 1, Mathf.Clamp(alpha, 0, 1));

    public override void _Draw()
    {
        if (_path.Length == 0 || _size <= 0) return;
        switch (_phase)
        {
            case Phase.Charge: DrawCharge(); break;
            case Phase.Flight: DrawLance(_progress, 1); break;
            case Phase.Contact: DrawContact(); break;
            case Phase.Terminal: DrawTerminal(); break;
            case Phase.Fizzle: DrawFizzle(); break;
        }
    }

    private void DrawCharge()
    {
        Vector2 origin = _path[0], forward = Forward(0), side = forward.Orthogonal();
        float strength = Mathf.SmoothStep(0, 1, _progress);

        DrawOrientedArc(origin, forward, side, _size * 0.13f, _size * 0.09f,
            -0.55f + _progress * 2.2f, 4.85f + _progress * 2.2f,
            Violet(strength * 0.5f), Math.Max(1, _size * 0.012f), 28);
        DrawOrientedArc(origin, forward, side, _size * 0.2f, _size * 0.135f,
            2.2f - _progress * 1.8f, 7.15f - _progress * 1.8f,
            Cyan(strength * 0.3f), Math.Max(1, _size * 0.009f), 32);

        // A few deterministic motes move inward instead of forming a noisy cloud.
        for (int i = 0; i < 6; i++)
        {
            float arrival = Mathf.Clamp(_progress * 1.1f - i * 0.055f, 0, 1);
            float angle = i * 2.21f + _progress * 0.7f;
            float radius = _size * Mathf.Lerp(0.42f, 0.075f, arrival);
            Vector2 radial = forward * MathF.Cos(angle) + side * MathF.Sin(angle) * 0.72f;
            Vector2 point = origin + radial * radius;
            Vector2 inward = (origin - point).Normalized();
            DrawLine(point, point - inward * _size * (0.025f + arrival * 0.04f),
                i % 2 == 0 ? Cyan(strength * 0.55f) : Violet(strength * 0.45f),
                Math.Max(1, _size * 0.007f), true);
            DrawCircle(point, Math.Max(0.7f, _size * 0.006f), Core(strength * 0.52f));
        }

        float reveal = Mathf.Clamp((_progress - 0.28f) / 0.72f, 0, 1);
        Vector2 tip = origin + forward * _size * (0.08f + reveal * 0.14f);
        DrawLeaf(tip, forward, side, _size * 0.31f * reveal, _size * 0.105f * reveal,
            reveal * 0.58f);
        DrawLine(origin - forward * _size * 0.22f * reveal, tip - forward * _size * 0.04f,
            Violet(reveal * 0.24f), _size * 0.07f, true);
        DrawLine(origin - forward * _size * 0.25f * reveal, tip,
            Core(reveal * 0.86f), Math.Max(1, _size * 0.009f), true);
    }

    private void DrawLance(float progress, float alpha)
    {
        // Linear travel keeps the visible point and the player's contact clock aligned.
        float travel = Mathf.Clamp(progress, 0, 1);
        Vector2 head = Point(travel), forward = Forward(travel), side = forward.Orthogonal();
        float shaftLength = _size * 0.91f;
        Vector2 neck = head - forward * _size * 0.3f;
        Vector2 tail = head - forward * shaftLength;

        DrawTrail(travel, alpha);

        // Feathered volume reads as transparent energy under ordinary alpha blending.
        DrawLine(tail, neck, Violet(alpha * 0.055f), _size * 0.17f, true);
        DrawLine(tail - forward * _size * 0.05f, neck, Cyan(alpha * 0.1f), _size * 0.105f, true);
        DrawLine(tail - forward * _size * 0.09f, head - forward * _size * 0.055f,
            Violet(alpha * 0.24f), _size * 0.045f, true);
        DrawLine(tail - forward * _size * 0.1f, head - forward * _size * 0.018f,
            Cyan(alpha * 0.58f), Math.Max(1, _size * 0.017f), true);
        DrawLine(tail - forward * _size * 0.13f, head,
            Core(alpha * 0.92f), Math.Max(1, _size * 0.0065f), true);

        DrawLeaf(head + forward * _size * 0.035f, forward, side,
            _size * 0.39f, _size * 0.135f, alpha);
        DrawEnergyThreads(tail, neck, forward, side, travel, alpha);
        DrawBindingRings(tail, neck, forward, side, travel, alpha);
        DrawSparseMotes(tail, forward, side, travel, alpha);
    }

    private void DrawLeaf(Vector2 tip, Vector2 forward, Vector2 side, float length, float halfWidth, float alpha)
    {
        if (length < 0.5f || alpha < 0.01f) return;
        Vector2 rear = tip - forward * length;
        Vector2[] outer = Leaf(tip, rear, forward, side, halfWidth);
        DrawColoredPolygon(outer, Violet(alpha * 0.14f));
        DrawPolyline(Closed(outer), Cyan(alpha * 0.73f), Math.Max(1, _size * 0.012f), true);

        Vector2 innerTip = tip - forward * length * 0.035f;
        Vector2 innerRear = tip - forward * length * 0.82f;
        Vector2[] inner = Leaf(innerTip, innerRear, forward, side, halfWidth * 0.54f);
        DrawColoredPolygon(inner, Cyan(alpha * 0.14f));
        DrawPolyline(Closed(inner), Core(alpha * 0.58f), Math.Max(0.8f, _size * 0.006f), true);
        DrawLine(rear - forward * _size * 0.035f, tip, Core(alpha * 0.93f),
            Math.Max(1, _size * 0.0065f), true);
    }

    private static Vector2[] Leaf(Vector2 tip, Vector2 rear, Vector2 forward, Vector2 side, float width)
    {
        const int halfSamples = 8;
        var points = new Vector2[halfSamples * 2 - 2];
        for (int i = 0; i < halfSamples; i++)
        {
            float t = i / (halfSamples - 1f);
            float swell = MathF.Sin(t * MathF.PI) * (0.9f + 0.1f * t);
            float along = t * t * (3 - 2 * t);
            points[i] = tip.Lerp(rear, along) + side * width * swell;
            if (i > 0 && i < halfSamples - 1)
                points[points.Length - i] = tip.Lerp(rear, along) - side * width * swell;
        }
        return points;
    }

    private static Vector2[] Closed(Vector2[] points)
    {
        var closed = new Vector2[points.Length + 1];
        Array.Copy(points, closed, points.Length);
        closed[^1] = points[0];
        return closed;
    }

    private void DrawEnergyThreads(Vector2 tail, Vector2 neck, Vector2 forward, Vector2 side,
        float travel, float alpha)
    {
        for (int thread = 0; thread < 3; thread++)
        {
            var points = new Vector2[21];
            for (int i = 0; i < points.Length; i++)
            {
                float t = i / (points.Length - 1f);
                float envelope = MathF.Sin(t * MathF.PI) * (1 - t * 0.42f);
                float wave = MathF.Sin(t * MathF.Tau * (1.15f + thread * 0.14f)
                    + thread * 2.07f - travel * 9.5f);
                points[i] = tail.Lerp(neck, t) + side * wave * _size * (0.024f + thread * 0.008f) * envelope
                    + forward * MathF.Sin(t * MathF.PI * 2 + thread) * _size * 0.006f;
            }
            DrawPolyline(points, thread == 1 ? Cyan(alpha * 0.48f) : Violet(alpha * 0.38f),
                Math.Max(0.8f, _size * (thread == 1 ? 0.008f : 0.006f)), true);
        }
    }

    private void DrawBindingRings(Vector2 tail, Vector2 neck, Vector2 forward, Vector2 side,
        float travel, float alpha)
    {
        for (int ring = 0; ring < 3; ring++)
        {
            float along = 0.22f + ring * 0.25f;
            Vector2 center = tail.Lerp(neck, along);
            float phase = travel * 5.5f + ring * 1.7f;
            DrawOrientedArc(center, forward, side, _size * 0.028f, _size * (0.075f - ring * 0.008f),
                phase, phase + MathF.PI * 1.35f, ring == 1 ? Cyan(alpha * 0.46f) : Violet(alpha * 0.35f),
                Math.Max(0.8f, _size * 0.007f), 18);
        }
    }

    private void DrawTrail(float travel, float alpha)
    {
        if (_totalLength < 0.001f || travel <= 0) return;
        float span = Math.Min(travel, _size * 1.45f / _totalLength);
        const int pieces = 17;
        for (int strand = 0; strand < 3; strand++)
        {
            for (int i = 0; i < pieces; i++)
            {
                float u0 = i / (float)pieces, u1 = (i + 1f) / pieces;
                float p0 = travel - span * (1 - u0), p1 = travel - span * (1 - u1);
                Vector2 point0 = Point(Math.Max(0, p0)), point1 = Point(Math.Max(0, p1));
                Vector2 side0 = Forward(Math.Max(0, p0)).Orthogonal();
                Vector2 side1 = Forward(Math.Max(0, p1)).Orthogonal();
                float wave0 = MathF.Sin(u0 * 8 + strand * 2.1f - travel * 11);
                float wave1 = MathF.Sin(u1 * 8 + strand * 2.1f - travel * 11);
                float lateral = _size * (0.018f + strand * 0.014f);
                point0 += side0 * wave0 * lateral * MathF.Sin(u0 * MathF.PI);
                point1 += side1 * wave1 * lateral * MathF.Sin(u1 * MathF.PI);
                float strength = u1 * u1;
                Color color = strand == 1 ? Cyan(alpha * strength * 0.21f) : Violet(alpha * strength * 0.14f);
                DrawLine(point0, point1, color, Math.Max(0.7f, _size * (0.004f + u1 * 0.006f)), true);
            }
        }
    }

    private void DrawSparseMotes(Vector2 tail, Vector2 forward, Vector2 side, float travel, float alpha)
    {
        for (int i = 0; i < 5; i++)
        {
            float age = (travel * 1.47f + i * 0.227f) % 1;
            Vector2 point = tail - forward * _size * (0.08f + age * 0.52f)
                + side * MathF.Sin(i * 4.13f + travel * 7) * _size * (0.025f + age * 0.06f);
            float fade = (1 - age) * alpha;
            DrawLine(point, point - forward * _size * (0.035f + age * 0.055f),
                i % 2 == 0 ? Cyan(fade * 0.55f) : Violet(fade * 0.48f),
                Math.Max(0.7f, _size * 0.005f), true);
            if (i == 1 || i == 4)
                DrawCircle(point, Math.Max(0.65f, _size * 0.005f), Core(fade * 0.62f));
        }
    }

    private void DrawContact()
    {
        float fade = MathF.Pow(1 - _progress, 1.45f);
        if (fade < 0.01f) return;
        Vector2 point = _path[^1], forward = Forward(1), side = forward.Orthogonal();

        // Misses only shed glancing strands; they never create a hit flash.
        if (_outcome == BattleSequentialLanceOutcome.Miss || _outcome == BattleSequentialLanceOutcome.Fizzle)
        {
            Vector2 glance = (forward + side * 0.48f).Normalized();
            for (int i = -1; i <= 1; i++)
            {
                Vector2 start = point - forward * _size * 0.04f + side * i * _size * 0.025f;
                DrawLine(start, start + glance * _size * (0.14f + _progress * 0.33f)
                    + side * i * _size * _progress * 0.035f,
                    i == 0 ? Cyan(fade * 0.55f) : Violet(fade * 0.38f),
                    Math.Max(0.8f, _size * 0.007f), true);
            }
            return;
        }

        float power = _critical ? 1.28f : 1;
        float radius = _size * power * (0.08f + _progress * 0.22f);
        // A narrow directional puncture remains readable without bleaching the target.
        DrawLine(point - forward * _size * 0.13f, point + forward * _size * (0.18f + _progress * 0.18f),
            Violet(fade * 0.18f), _size * 0.065f * power, true);
        DrawLine(point - forward * _size * 0.09f, point + forward * _size * (0.22f + _progress * 0.2f),
            Cyan(fade * 0.7f), Math.Max(1, _size * 0.014f * power), true);
        DrawLine(point - forward * _size * 0.04f, point + forward * _size * (0.26f + _progress * 0.22f),
            Core(fade * 0.83f), Math.Max(0.8f, _size * 0.006f * power), true);

        if (_outcome == BattleSequentialLanceOutcome.Blocked)
        {
            // Barrier contact is a clipped forward crescent with backward recoil.
            DrawOrientedArc(point, forward, side, radius * 0.48f, radius * 1.08f,
                -1.36f, 1.36f, Cyan(fade * 0.78f), Math.Max(1, _size * 0.016f), 22);
            DrawOrientedArc(point - forward * _size * 0.035f, forward, side, radius * 0.33f, radius * 0.8f,
                -1.25f, 1.25f, Violet(fade * 0.48f), Math.Max(0.8f, _size * 0.009f), 18);
            DrawBackwardFragments(point, forward, side, fade, _critical ? 7 : 5, 0.3f);
            return;
        }

        // A shield hit is a complete cool oval; flesh/armor contact is a thinner pressure wave.
        if (_shield)
        {
            DrawOrientedArc(point, forward, side, radius * 0.56f, radius,
                0, MathF.Tau, Cyan(fade * 0.62f), Math.Max(1, _size * 0.014f), 30);
            DrawOrientedArc(point, forward, side, radius * 0.33f, radius * 0.65f,
                0.25f, MathF.Tau - 0.25f, Violet(fade * 0.4f), Math.Max(0.8f, _size * 0.008f), 24);
        }
        else
        {
            DrawOrientedArc(point, forward, side, radius * 0.68f, radius,
                0, MathF.Tau, Violet(fade * 0.52f), Math.Max(0.8f, _size * 0.009f), 28);
            DrawOrientedArc(point + forward * _size * 0.025f, forward, side, radius * 0.42f, radius * 0.65f,
                -1.05f, 1.05f, Cyan(fade * 0.62f), Math.Max(0.8f, _size * 0.008f), 16);
        }

        int fragments = _critical ? 7 : 4;
        for (int i = 0; i < fragments; i++)
        {
            float spread = fragments == 1 ? 0 : (i / (fragments - 1f) - 0.5f);
            Vector2 ray = (forward + side * spread * 1.35f).Normalized();
            Vector2 start = point + ray * radius * 0.42f;
            DrawLine(start, start + ray * _size * (0.08f + _progress * (_critical ? 0.32f : 0.22f)),
                i % 2 == 0 ? Cyan(fade * 0.55f) : Violet(fade * 0.43f),
                Math.Max(0.75f, _size * 0.006f), true);
        }
    }

    private void DrawTerminal()
    {
        float fade = MathF.Pow(1 - _progress, 1.25f);
        Vector2 point = _path[^1], forward = Forward(1), side = forward.Orthogonal();
        if (_stop == BattleSequentialLanceStop.NonHostile)
        {
            // Quietly unweave before a friendly unit: no ring, puncture or white flash.
            DrawUnweave(point, forward, side, fade, backward: true, spread: 0.14f);
            return;
        }
        if (_stop == BattleSequentialLanceStop.Miss)
        {
            Vector2 glance = (forward + side * 0.56f).Normalized();
            DrawUnweave(point, glance, glance.Orthogonal(), fade, backward: false, spread: 0.19f);
            return;
        }
        if (_stop == BattleSequentialLanceStop.Obstruction)
        {
            DrawOrientedArc(point, forward, side, _size * (0.07f + _progress * 0.08f),
                _size * (0.16f + _progress * 0.12f), -1.3f, 1.3f,
                Cyan(fade * 0.7f), Math.Max(1, _size * 0.014f), 22);
            DrawBackwardFragments(point, forward, side, fade, 6, 0.42f);
            return;
        }
        // Range/target-limit expiry keeps momentum and peels into forward ribbons.
        DrawUnweave(point, forward, side, fade, backward: false, spread: 0.12f);
    }

    private void DrawUnweave(Vector2 point, Vector2 forward, Vector2 side, float fade,
        bool backward, float spread)
    {
        float sign = backward ? -1 : 1;
        for (int i = -2; i <= 2; i++)
        {
            float lane = i / 2f;
            Vector2 start = point - forward * _size * (0.06f + Math.Abs(lane) * 0.05f)
                + side * lane * _size * 0.04f;
            Vector2 direction = (forward * sign + side * lane * spread).Normalized();
            Vector2 control = start + direction * _size * (0.1f + _progress * 0.12f)
                + side * lane * _size * 0.035f;
            Vector2 end = start + direction * _size * (0.16f + _progress * 0.35f)
                + side * lane * _size * 0.06f;
            DrawPolyline(Quadratic(start, control, end, 9),
                i == 0 ? Cyan(fade * 0.58f) : Violet(fade * 0.36f),
                Math.Max(0.75f, _size * (i == 0 ? 0.008f : 0.006f)), true);
        }
    }

    private void DrawBackwardFragments(Vector2 point, Vector2 forward, Vector2 side,
        float fade, int count, float distance)
    {
        for (int i = 0; i < count; i++)
        {
            float lane = count == 1 ? 0 : i / (count - 1f) - 0.5f;
            Vector2 direction = (-forward + side * lane * 1.25f).Normalized();
            Vector2 start = point - forward * _size * 0.025f + side * lane * _size * 0.08f;
            Vector2 end = start + direction * _size * (0.08f + _progress * distance * (0.72f + i % 2 * 0.2f));
            DrawLine(start, end, i % 2 == 0 ? Cyan(fade * 0.58f) : Violet(fade * 0.42f),
                Math.Max(0.75f, _size * 0.007f), true);
        }
    }

    private void DrawFizzle()
    {
        Vector2 origin = _path[0], forward = Forward(0), side = forward.Orthogonal();
        float fade = MathF.Pow(1 - _progress, 1.4f);
        DrawOrientedArc(origin, forward, side, _size * (0.12f + _progress * 0.09f),
            _size * (0.08f + _progress * 0.055f), _progress * 2.1f,
            _progress * 2.1f + MathF.PI * 1.45f, Violet(fade * 0.34f),
            Math.Max(0.8f, _size * 0.008f), 22);
        for (int i = -2; i <= 2; i++)
        {
            float lane = i / 2f;
            Vector2 start = origin - forward * _size * 0.05f + side * lane * _size * 0.035f;
            Vector2 end = start - forward * _size * (0.06f + _progress * 0.22f)
                + side * lane * _size * (0.035f + _progress * 0.055f)
                + Vector2.Up * _size * _progress * 0.055f;
            DrawLine(start, end, i == 0 ? Cyan(fade * 0.46f) : Violet(fade * 0.3f),
                Math.Max(0.75f, _size * 0.006f), true);
        }
    }

    private void DrawOrientedArc(Vector2 center, Vector2 forward, Vector2 side,
        float alongRadius, float acrossRadius, float startAngle, float endAngle,
        Color color, float width, int segments)
    {
        var points = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float angle = Mathf.Lerp(startAngle, endAngle, i / (float)segments);
            points[i] = center + forward * MathF.Cos(angle) * alongRadius
                + side * MathF.Sin(angle) * acrossRadius;
        }
        DrawPolyline(points, color, width, true);
    }

    private static Vector2[] Quadratic(Vector2 start, Vector2 control, Vector2 end, int segments)
    {
        var points = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments, inverse = 1 - t;
            points[i] = start * (inverse * inverse) + control * (2 * inverse * t) + end * (t * t);
        }
        return points;
    }
}
