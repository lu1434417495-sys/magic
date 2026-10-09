using System;
using Godot;

// Transient pressure rings and contact splinters; this node has no gameplay access.
internal partial class BattleDirectionalBeamPressureEffect : Node2D
{
    private Vector2 _direction;
    private float _size, _progress, _charge;
    private Color _tint;
    private bool _ground, _shield, _released;

    internal void Configure(Vector2 direction, float size, Color tint, bool ground = false, bool shield = false)
    { _direction = direction.Normalized(); _size = size; _tint = tint; _ground = ground; _shield = shield; }

    internal void Seek(float progress, float charge = 1, bool released = true)
    { _progress = Mathf.Clamp(progress, 0, 1); _charge = charge; _released = released; QueueRedraw(); }

    public override void _Draw()
    {
        float alpha = _ground && !_released ? Mathf.SmoothStep(0, 1, _charge) : MathF.Pow(1 - _progress, 1.5f);
        if (alpha < .001f) return;
        Color white = _tint.Lerp(Colors.White, .8f);
        if (_ground)
        {
            float radius = _released ? .34f + _progress * .65f : .3f + _charge * .17f;
            for (int ring = 0; ring < 3; ring++)
            {
                var points = new Vector2[65];
                for (int i = 0; i < points.Length; i++)
                {
                    float angle = i * MathF.Tau / 64;
                    points[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .42f) * _size * (radius + ring * .05f);
                }
                DrawPolyline(points, _tint with { A = alpha * .12f }, _size * .07f, true);
                DrawPolyline(points, white with { A = alpha * (ring == 1 ? .7f : .24f) }, Math.Max(1, _size * .012f), true);
            }
            return;
        }
        Vector2 side = _direction.Orthogonal();
        float spread = .1f + MathF.Sqrt(_progress) * .5f;
        var oval = new Vector2[49];
        for (int i = 0; i < oval.Length; i++)
        {
            float angle = i * MathF.Tau / 48;
            oval[i] = side * MathF.Sin(angle) * _size * spread
                + _direction * MathF.Cos(angle) * _size * spread * .3f;
        }
        DrawPolyline(oval, _tint with { A = alpha * .14f }, _size * .065f, true);
        DrawPolyline(oval, white with { A = alpha * .85f }, Math.Max(1, _size * .018f), true);
        if (!_shield)
        {
            DrawLine(-_direction * _size * .35f, _direction * _size * (.35f + _progress * .6f),
                _tint with { A = alpha * .2f }, _size * .10f, true);
            DrawLine(-_direction * _size * .25f, _direction * _size * (.25f + _progress * .5f),
                white with { A = alpha }, Math.Max(1, _size * .025f), true);
        }
        for (int i = 0; i < 15; i++)
        {
            Vector2 ray = _shield ? Vector2.FromAngle(i * 2.4f)
                : (_direction + side * MathF.Sin(i * 2.4f) * .55f).Normalized();
            float distance = _size * (.05f + _progress * (.25f + i % 4 * .14f));
            DrawLine(ray * distance, ray * (distance + _size * .1f * alpha),
                white with { A = alpha * .85f }, Math.Max(1, _size * .012f), true);
        }
    }
}
