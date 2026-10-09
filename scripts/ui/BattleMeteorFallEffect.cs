using System;
using Godot;

internal enum BattleMeteorFallEffectKind { Focus, Meteor, Cell, Barrier }

// Draw-only comet optics. The player creates Cell nodes only for committed allowed cells;
// blocked ground can receive barrier sparks but never a false "hit" fire patch.
internal partial class BattleMeteorFallEffect : Node2D
{
    private BattleMeteorFallEffectKind _kind;
    private float _width, _startHeight, _time, _gather, _flight, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _fallDirection;
    private Color _tint;

    internal void Configure(BattleMeteorFallEffectKind kind, float width, Color tint,
        int seed, Vector2 fallDirection, float startHeight = 0)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _fallDirection = fallDirection.LengthSquared() > .0001f
            ? fallDirection.Normalized() : new Vector2(.28f, 1).Normalized();
        _startHeight = Math.Max(width * 3.8f, startHeight);
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    internal void Seek(float time, float gather, bool released, float flight, bool contact, float fade)
    {
        _time = time;
        _gather = Mathf.Clamp(gather, 0, 1);
        _released = released;
        _flight = Mathf.Clamp(flight, 0, 1);
        _contact = contact;
        _fade = Mathf.Clamp(fade, 0, 1);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleMeteorFallEffectKind.Focus: DrawFocus(); break;
            case BattleMeteorFallEffectKind.Meteor: DrawMeteor(); break;
            case BattleMeteorFallEffectKind.Cell: DrawCellFire(); break;
            case BattleMeteorFallEffectKind.Barrier: DrawBarrierContact(); break;
        }
    }

    private void DrawFocus()
    {
        float alpha = (1 - _fade) * (_released ? 1 - Mathf.SmoothStep(0, .42f, _flight) : _gather);
        if (alpha <= .001f) return;
        float pulse = .84f + MathF.Sin(_time * 11) * .12f;
        float radius = _width * (.07f + _gather * .055f) * pulse;
        Color hot = new Color(1.45f, .77f, .25f, alpha);
        Color amber = _tint with { A = alpha * .82f };
        DrawCircle(Vector2.Zero, radius * .54f, new Color(1.8f, 1.12f, .46f, alpha * .54f));
        DrawArc(Vector2.Zero, radius, _time * -3.3f, _time * -3.3f + MathF.Tau * .76f,
            24, amber, Math.Max(1.5f, _width * .018f), true);
        for (int i = 0; i < 6; i++)
        {
            float angle = _time * (2.2f + i * .06f) + i * MathF.Tau / 6;
            Vector2 at = Vector2.FromAngle(angle) * radius * (1.08f + Hash(_seed + i) * .38f);
            DrawCircle(at, _width * (.010f + Hash(_seed + i * 17) * .008f), hot);
        }
    }

    private void DrawMeteor()
    {
        if (!_released) return;
        float descent = Mathf.SmoothStep(0, 1, _flight);
        Vector2 head = -_fallDirection * _startHeight * (1 - descent);
        float flightAlpha = _contact ? MathF.Exp(-_fade * 8) : Mathf.SmoothStep(0, .08f, _flight);
        if (flightAlpha > .002f)
        {
            Vector2 back = -_fallDirection;
            Vector2 normal = new(-_fallDirection.Y, _fallDirection.X);
            float wobble = MathF.Sin(_time * 18 + _seed) * _width * .015f;
            head += normal * wobble;
            float tail = _width * (.92f + .22f * MathF.Sin(_time * 14));
            Vector2 tip = head + back * tail;
            Color smoke = new(.20f, .12f, .09f, flightAlpha * .46f);
            DrawLine(head + back * _width * .12f, tip, smoke,
                Math.Max(5, _width * .18f), true);
            DrawLine(head, head + back * tail * .76f, new Color(.95f, .20f, .045f, flightAlpha * .72f),
                Math.Max(3, _width * .105f), true);
            DrawLine(head, head + back * tail * .49f, new Color(1.7f, .72f, .12f, flightAlpha),
                Math.Max(2, _width * .055f), true);
            DrawCircle(head, _width * .115f, new Color(.22f, .075f, .025f, flightAlpha));
            DrawCircle(head - normal * _width * .018f, _width * .079f,
                _tint with { A = flightAlpha });
            DrawCircle(head - normal * _width * .035f - _fallDirection * _width * .022f,
                _width * .039f, new Color(2.1f, 1.22f, .42f, flightAlpha));
            for (int i = 0; i < 7; i++)
            {
                float stagger = Hash(_seed + i * 31);
                Vector2 ember = head + back * _width * (.18f + stagger * .9f)
                    + normal * (Hash(_seed + i * 47) - .5f) * _width * .24f;
                DrawCircle(ember, _width * (.008f + stagger * .013f),
                    new Color(1.45f, .42f, .08f, flightAlpha * (1 - stagger * .42f)));
            }
        }

        if (!_contact) return;
        float life = _fade;
        float burst = 1 - Mathf.SmoothStep(.58f, 1, life);
        Color burstColor = _tint with { A = burst * .88f };
        DrawCircle(Vector2.Zero, _width * (.17f + life * .12f),
            new Color(1.85f, .66f, .12f, burst * .42f));
        DrawArc(Vector2.Zero, _width * (.18f + life * .48f), 0, MathF.Tau, 32,
            burstColor, Math.Max(2, _width * (.036f - life * .018f)), true);
        for (int i = 0; i < 12; i++)
        {
            float angle = i * MathF.Tau / 12 + Hash(_seed + i * 59) * .22f;
            Vector2 ray = new(MathF.Cos(angle), MathF.Sin(angle) * .42f - .16f);
            float travel = _width * (.22f + life * (.44f + Hash(_seed + i * 67) * .35f));
            Vector2 from = ray * _width * .10f;
            DrawLine(from, ray * travel, new Color(1.55f, .46f, .08f, burst * .72f),
                Math.Max(1, _width * .012f), true);
        }
    }

    private void DrawCellFire()
    {
        if (!_contact) return;
        float alpha = 1 - Mathf.SmoothStep(.55f, 1, _fade);
        if (alpha <= .001f) return;
        float ring = _width * (.22f + _fade * .08f);
        DrawArc(Vector2.Zero, ring, 0, MathF.Tau, 28,
            new Color(.58f, .15f, .035f, alpha * .50f), Math.Max(1.2f, _width * .012f), true);
        for (int i = 0; i < 4; i++)
        {
            float x = (Hash(_seed + i * 41) - .5f) * _width * .46f;
            float y = (Hash(_seed + i * 53) - .5f) * _width * .12f;
            float flicker = .76f + MathF.Sin(_time * (9 + i) + i * 1.7f) * .16f;
            float height = _width * (.10f + Hash(_seed + i * 71) * .12f) * flicker;
            Vector2 basePoint = new(x, y);
            Vector2[] flame = { basePoint + new Vector2(-_width * .026f, 0),
                basePoint + new Vector2(0, -height), basePoint + new Vector2(_width * .026f, 0) };
            DrawColoredPolygon(flame, new Color(1.45f, .32f, .055f, alpha * .78f));
            DrawCircle(basePoint + new Vector2(0, -height * .32f), _width * .018f,
                new Color(2.0f, .93f, .25f, alpha * .72f));
        }
        for (int i = 0; i < 5; i++)
        {
            float rise = Fract(_time * (.65f + i * .05f) + Hash(_seed + i * 23));
            Vector2 ember = new((Hash(_seed + i * 83) - .5f) * _width * .38f,
                -_width * (.05f + rise * .33f));
            DrawCircle(ember, _width * .008f,
                new Color(1.55f, .52f, .08f, alpha * (1 - rise)));
        }
    }

    private void DrawBarrierContact()
    {
        if (!_contact) return;
        float alpha = 1 - Mathf.SmoothStep(.35f, 1, _fade);
        if (alpha <= .001f) return;
        Color hot = _tint with { A = alpha * .88f };
        DrawArc(Vector2.Zero, _width * (.14f + _fade * .25f), -2.75f, .25f, 22,
            hot, Math.Max(2, _width * .024f), true);
        Vector2 normal = new(-_fallDirection.Y, _fallDirection.X);
        for (int i = -3; i <= 3; i++)
        {
            Vector2 ray = (normal * (i * .18f) - _fallDirection * (.36f + .04f * Math.Abs(i))).Normalized();
            DrawLine(ray * _width * .08f, ray * _width * (.25f + .08f * Math.Abs(i)),
                new Color(1.7f, .63f, .12f, alpha), Math.Max(1, _width * .011f), true);
        }
    }

    private static float Fract(float value) => value - MathF.Floor(value);

    private static float Hash(int value)
    {
        uint x = unchecked((uint)value);
        x ^= x >> 16;
        x *= 0x7feb352du;
        x ^= x >> 15;
        x *= 0x846ca68bu;
        x ^= x >> 16;
        return (x & 0x00ffffffu) / 16777215f;
    }
}
