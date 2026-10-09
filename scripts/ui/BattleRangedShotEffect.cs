using System;
using Godot;

// Draw-only marks: a tightening sight, a physical shaft, and a short contact accent.
internal partial class BattleRangedShotEffect : Node2D
{
    internal enum Phase { Aim, Flight, Impact, Miss }
    private Phase _phase;
    private Vector2 _from, _to, _direction;
    private float _progress, _size;
    private Color _tint;
    private bool _shield, _critical;
    internal bool UsesArrow { get; init; } = true;
    internal BattleRangedShotControl ControlAttempt { get; init; }
    internal BattleRangedShotControl ControlApplied { get; init; }
    internal bool ArmorBreakAttempt { get; init; }
    internal int ArmorBreakPenalty { get; init; }

    internal void Configure(Vector2 from, Vector2 to, float size, Color tint, bool shield, bool critical)
    {
        _from = from; _to = to; _size = size; _tint = tint; _shield = shield; _critical = critical;
        _direction = (to - from).Normalized();
        if (_direction == Vector2.Zero) _direction = Vector2.Right;
    }

    internal void Seek(Phase phase, float progress)
    {
        _phase = phase; _progress = Mathf.Clamp(progress, 0, 1); QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 normal = new(-_direction.Y, _direction.X);
        if (_phase == Phase.Aim)
        {
            float alpha = Math.Min(1, _progress * 4) * 0.8f;
            float radius = _size * Mathf.Lerp(0.34f, 0.14f, Mathf.SmoothStep(0, 1, _progress));
            Color ink = _tint with { A = alpha };
            if (ArmorBreakAttempt)
            {
                // Two narrow sight marks close on the chest seam, not the feet.
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector2 corner = _to + Vector2.Right * sign * radius;
                    var mark = new[] { corner + new Vector2(-sign * radius * .35f, -radius * .5f),
                        corner, corner + new Vector2(-sign * radius * .35f, radius * .5f) };
                    DrawPolyline(mark, new Color(.08f, .12f, .16f, alpha), Math.Max(3, _size * .032f), true);
                    DrawPolyline(mark, ink, Math.Max(1.2f, _size * .013f), true);
                }
                DrawLine(_to + Vector2.Up * radius * .32f, _to + Vector2.Down * radius * .32f,
                    ink, _size * .014f, true);
                return;
            }
            if (ControlAttempt != BattleRangedShotControl.None)
            {
                // Low, ground-aligned brackets make the selected contact point clear.
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector2 corner = _to + new Vector2(sign * radius, 0);
                    DrawPolyline(new[] { corner + new Vector2(-sign * radius * .4f, -radius * .35f),
                        corner, corner + new Vector2(-sign * radius * .4f, radius * .35f) },
                        new Color(.1f, .08f, .04f, alpha * .8f), Math.Max(3, _size * .032f), true);
                    DrawPolyline(new[] { corner + new Vector2(-sign * radius * .4f, -radius * .35f),
                        corner, corner + new Vector2(-sign * radius * .4f, radius * .35f) }, ink, Math.Max(1.2f, _size * .014f), true);
                }
                DrawLine(_to + Vector2.Up * radius * .45f, _to, ink, _size * .025f, true);
                return;
            }
            for (int i = 0; i < 4; i++)
            {
                float angle = i * MathF.PI * 0.5f + 0.2f;
                DrawArc(_to, radius, angle, angle + 0.75f, 12,
                    new Color(0.1f, 0.13f, 0.1f, alpha * 0.85f), Math.Max(3.5f, _size * 0.043f), true);
                DrawArc(_to, radius, angle, angle + 0.75f, 12, ink, Math.Max(1.2f, _size * 0.018f), true);
            }
            DrawCircle(_to, _size * 0.034f, new Color(0.1f, 0.13f, 0.1f, alpha * 0.85f));
            DrawCircle(_to, _size * 0.018f, ink);
            return;
        }
        if (_phase is Phase.Flight or Phase.Miss)
        {
            Vector2 tip = _from.Lerp(_to, _progress);
            float alpha = _phase == Phase.Miss ? 1 - _progress : 1;
            float length = _size * 0.34f;
            for (int i = 4; i > 0; i--)
                DrawLine(tip - _direction * (length + i * _size * 0.15f), tip - _direction * length,
                    _tint with { A = alpha * (0.1f - i * 0.014f) }, _size * 0.012f * i, true);
            if (!UsesArrow)
            {
                DrawLine(tip - _direction * length * 0.7f, tip, _tint with { A = alpha }, _size * 0.045f, true);
                DrawCircle(tip, _size * 0.03f, new Color(1, 1, 0.9f, alpha));
                return;
            }
            DrawArrow(tip, alpha);
            return;
        }
        float fade = MathF.Pow(1 - _progress, 2);
        if (ControlApplied != BattleRangedShotControl.None) DrawControlContact();
        if (ArmorBreakPenalty > 0) DrawArmorBreakContact();
        Color color = (_shield ? new Color(0.55f, 0.82f, 1) : _tint) with { A = fade };
        if (_shield)
            DrawArc(_to, _size * (0.12f + _progress * 0.3f), 0, MathF.Tau, 32, color, _size * 0.025f, true);
        else
        {
            float span = _size * (_critical ? 0.5f : 0.3f) * (0.4f + _progress);
            DrawLine(_to - _direction * span, _to + _direction * span, color, _size * 0.04f * fade, true);
            DrawLine(_to - normal * span * 0.5f, _to + normal * span * 0.5f, color, _size * 0.025f * fade, true);
        }
        for (int i = 0; i < 6; i++)
        {
            Vector2 ray = Vector2.FromAngle(i * MathF.Tau / 6 + 0.3f);
            Vector2 start = _to + ray * _size * (0.05f + _progress * 0.35f);
            DrawLine(start, start + ray * _size * 0.055f * fade, color, Math.Max(1, _size * 0.018f), true);
        }
    }

    private void DrawArrow(Vector2 tip, float alpha)
    {
        float length = _size * .34f;
        Vector2 normal = new(-_direction.Y, _direction.X);
        DrawLine(tip - _direction * length, tip, new Color(.25f, .16f, .07f, alpha), _size * .024f, true);
        DrawLine(tip - _direction * length, tip, _tint with { A = alpha }, _size * .009f, true);
        float headLength = _size * (ArmorBreakAttempt ? .11f : .075f);
        DrawColoredPolygon(new[] { tip, tip - _direction * headLength + normal * _size * .022f,
            tip - _direction * headLength - normal * _size * .022f }, new Color(.94f, .96f, .91f, alpha));
        if (ArmorBreakAttempt)
            DrawLine(tip - _direction * headLength, tip, new Color(.55f, .7f, .8f, alpha), _size * .008f, true);
        for (int sign = -1; sign <= 1; sign += 2)
            DrawLine(tip - _direction * length, tip - _direction * (length * .78f) + normal * sign * _size * .024f,
                new Color(.62f, .69f, .43f, alpha), _size * .014f, true);
    }

    private void DrawArmorBreakContact()
    {
        float fade = 1 - Mathf.SmoothStep(.25f, 1, _progress);
        float force = ArmorBreakPenalty >= 4 ? 1.2f : 1;
        float separation = _size * (.018f + _progress * .22f) * force;
        float plateSize = _size * .14f;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector2 offset = _to + new Vector2(sign * separation, _progress * _progress * _size * .24f);
            var plate = new[] {
                offset + new Vector2(sign * plateSize * .08f, -plateSize),
                offset + new Vector2(sign * plateSize * .72f, -plateSize * .65f),
                offset + new Vector2(sign * plateSize * .6f, plateSize * .5f),
                offset + new Vector2(sign * plateSize * .12f, plateSize),
                offset + new Vector2(-sign * plateSize * .13f, plateSize * .2f),
                offset + new Vector2(sign * plateSize * .2f, -plateSize * .3f),
            };
            DrawColoredPolygon(plate, new Color(.24f, .34f, .42f, fade * .6f));
            DrawPolyline(new[] { plate[0], plate[1], plate[2], plate[3] },
                _tint with { A = fade }, _size * .012f, true);
            DrawPolyline(new[] { plate[3], plate[4], plate[5], plate[0] },
                new Color(1, .93f, .7f, fade), _size * .015f, true);
        }
        int chips = ArmorBreakPenalty >= 4 ? 8 : 5;
        for (int i = 0; i < chips; i++)
        {
            Vector2 ray = Vector2.FromAngle(i * MathF.Tau / chips + .4f);
            Vector2 at = _to + ray * _size * (.10f + _progress * .42f) * force
                + Vector2.Down * _size * _progress * _progress * .18f;
            Vector2 side = new(-ray.Y, ray.X);
            float length = _size * (.027f + i % 2 * .018f);
            DrawColoredPolygon(new[] { at + ray * length, at - ray * length + side * length * .5f,
                at - side * length * .5f }, new Color(.74f, .82f, .86f, fade * .9f));
        }
    }

    private void DrawControlContact()
    {
        float opacity = 1 - Mathf.SmoothStep(.65f, 1, _progress);
        Color ink = _tint with { A = opacity };
        float settle = MathF.Sin(Math.Min(1, _progress * 5) * MathF.PI) * .035f;
        Vector2 tip = _to + Vector2.Down * _size * settle;
        if (ControlApplied == BattleRangedShotControl.Pin)
        {
            // The incoming shaft remains planted at the foot while the dust settles.
            DrawArrow(tip, opacity);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector2 peg = tip + Vector2.Right * sign * _size * .16f;
                DrawLine(peg + Vector2.Left * _size * .06f, peg + new Vector2(_size * .04f, _size * .025f),
                    new Color(.3f, .2f, .1f, opacity * .7f), _size * .016f, true);
            }
        }
        else
        {
            // Broken arcs, rather than an anchored shaft, accompany the loss of balance.
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector2 start = tip + new Vector2(sign * _size * (.16f + _progress * .12f), 0);
                DrawPolyline(new[] { start + Vector2.Up * _size * .06f, start,
                    start + new Vector2(sign * _size * .07f, _size * .035f) }, ink, _size * .014f, true);
            }
        }
        var rim = new Vector2[25];
        float radius = _size * (.14f + Math.Min(_progress * 3, 1) * .17f);
        for (int i = 0; i < rim.Length; i++)
            rim[i] = tip + Vector2.FromAngle(i * MathF.Tau / (rim.Length - 1)) * new Vector2(radius, radius * .4f);
        DrawPolyline(rim, ink with { A = opacity * .6f }, _size * .014f, true);
    }
}
