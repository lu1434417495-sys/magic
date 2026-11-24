using System;
using Godot;

internal enum BattleArrowRainEffectKind { Launch, Cell, Barrier }

// Draw-only physical arrows. Cell nodes are created only for committed allowed cells;
// their multiple shafts are decorative and share the player's single contact edge.
internal partial class BattleArrowRainEffect : Node2D
{
    private BattleArrowRainEffectKind _kind;
    private float _width, _time, _gather, _flight, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _castDirection, _fallDirection;
    private Color _tint;

    internal void Configure(BattleArrowRainEffectKind kind, float width, Color tint,
        int seed, Vector2 castDirection)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _castDirection = castDirection.LengthSquared() > .0001f ? castDirection.Normalized() : Vector2.Right;
        float slant = Math.Abs(_castDirection.X) > .12f ? Math.Sign(_castDirection.X) : Math.Sign(_castDirection.Y);
        if (slant == 0) slant = 1;
        _fallDirection = new Vector2(slant * .28f, 1).Normalized();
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
            case BattleArrowRainEffectKind.Launch: DrawLaunch(); break;
            case BattleArrowRainEffectKind.Cell: DrawCell(); break;
            case BattleArrowRainEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawLaunch()
    {
        float alpha = (1 - _fade) * (_released ? 1 - Mathf.SmoothStep(.56f, 1, _flight) : _gather);
        if (alpha <= .001f) return;
        Vector2 up = new(_castDirection.X * .22f, -1);
        up = up.Normalized();
        Vector2 side = new(-up.Y, up.X);
        for (int i = 0; i < 3; i++)
        {
            float lane = (i - 1) * _width * .045f
                + MathF.Sin(_time * 8.5f + i * 1.7f) * _width * .006f * (_released ? 1 : _gather);
            float travel = _released ? Mathf.SmoothStep(0, 1, Math.Min(1, _flight * 1.7f)) : 0;
            Vector2 tip = side * lane + up * _width * (.08f + travel * (.72f + i * .08f));
            DrawArrow(tip, up, alpha * (1 - i * .12f), .86f - i * .08f);
        }
        if (!_released)
        {
            Color stringColor = new(.57f, .36f, .18f, alpha * .52f);
            float pull = _width * (.07f + .055f * _gather);
            DrawLine(side * -pull + up * _width * .03f, Vector2.Zero, stringColor,
                Math.Max(1, _width * .009f), true);
            DrawLine(Vector2.Zero, side * pull + up * _width * .03f, stringColor,
                Math.Max(1, _width * .009f), true);
        }
    }

    private void DrawCell()
    {
        if (!_released) return;
        const float rainStart = .26f;
        float rain = Mathf.Clamp((_flight - rainStart) / (1 - rainStart), 0, 1);
        float visible = Mathf.SmoothStep(0, .12f, rain) * (1 - _fade);
        if (rain <= .001f || visible <= .001f) return;
        for (int i = 0; i < 3; i++)
        {
            float lane = (Hash(_seed + i * 43) - .5f) * _width * .58f;
            float depth = (Hash(_seed + i * 71) - .5f) * _width * .17f;
            Vector2 impact = new(lane, depth);
            float start = rainStart + i * .025f + Hash(_seed + i * 101) * .025f;
            float descent = Mathf.Clamp((_flight - start) / Math.Max(.001f, 1 - start), 0, 1);
            // Gravity reads as acceleration and still puts every decorative shaft
            // on the ground at the one authoritative contact edge.
            float fall = descent * descent;
            float height = _width * (1.18f + .16f * i);
            Vector2 tip = impact - _fallDirection * height * (1 - fall);
            float arrowAlpha = visible * Math.Min(1f, descent * 4)
                * (_contact ? 1 - _fade * .72f : 1);
            DrawArrow(tip, _fallDirection, arrowAlpha * (1 - i * .08f), .82f - i * .07f);
            if (_contact)
                DrawDust(impact, i, visible);
        }

        if (_contact)
        {
            float settle = MathF.Exp(-_fade * 5.5f);
            DrawArc(Vector2.Zero, _width * (.12f + _fade * .20f), 0, MathF.Tau, 20,
                new Color(.40f, .27f, .16f, visible * settle * .32f),
                Math.Max(1, _width * .008f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_released) return;
        const float rainStart = .26f;
        float rain = Mathf.Clamp((_flight - rainStart) / (1 - rainStart), 0, 1);
        float alpha = Mathf.SmoothStep(0, .12f, rain) * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tip = _contact ? Vector2.Zero : -_fallDirection * _width * .86f * (1 - rain * rain);
        Vector2 deflect = _contact ? new Vector2(-_fallDirection.Y, _fallDirection.X).Normalized() : _fallDirection;
        DrawArrow(tip, deflect, alpha, .88f);
        if (!_contact) return;
        Color metal = new(.74f, .68f, .57f, alpha * MathF.Exp(-_fade * 5));
        DrawArc(Vector2.Zero, _width * (.15f + _fade * .12f), -2.7f, .3f, 18,
            metal, Math.Max(1.3f, _width * .014f), true);
        for (int i = 0; i < 4; i++)
        {
            Vector2 ray = Vector2.FromAngle(-2.45f + i * .63f);
            DrawLine(ray * _width * .12f, ray * _width * (.22f + Hash(_seed + i) * .08f),
                metal, Math.Max(1, _width * .009f), true);
        }
    }

    private void DrawArrow(Vector2 tip, Vector2 direction, float alpha, float scale)
    {
        if (alpha <= .001f) return;
        direction = direction.LengthSquared() > .0001f ? direction.Normalized() : Vector2.Down;
        Vector2 normal = new(-direction.Y, direction.X);
        float length = _width * .39f * scale;
        Vector2 tail = tip - direction * length;
        Color wood = new(.30f, .17f, .075f, alpha);
        Color copper = new Color(.66f, .34f, .14f, alpha).Lerp(_tint with { A = alpha }, .18f);
        DrawLine(tail, tip, wood, Math.Max(1.8f, _width * .024f * scale), true);
        DrawLine(tail, tip, copper, Math.Max(.8f, _width * .008f * scale), true);
        float headLength = _width * .082f * scale;
        float headWidth = _width * .025f * scale;
        DrawColoredPolygon(new[] { tip, tip - direction * headLength + normal * headWidth,
            tip - direction * headLength - normal * headWidth }, new Color(.68f, .70f, .68f, alpha));
        Color feather = new(.63f, .46f, .29f, alpha);
        for (int sign = -1; sign <= 1; sign += 2)
            DrawColoredPolygon(new[] { tail, tail + direction * _width * .085f * scale,
                tail + direction * _width * .055f * scale + normal * sign * _width * .032f * scale }, feather);
    }

    private void DrawDust(Vector2 impact, int index, float alpha)
    {
        float life = Mathf.Clamp(_fade * 2.2f + index * .06f, 0, 1);
        float opacity = alpha * (1 - life) * .42f;
        for (int i = 0; i < 3; i++)
        {
            float angle = -.18f + i * 1.66f + Hash(_seed + index * 29 + i * 11) * .42f;
            Vector2 ray = Vector2.FromAngle(angle);
            Vector2 at = impact + ray * _width * (.035f + life * (.12f + i * .018f));
            DrawCircle(at, _width * (.022f + .012f * (1 - life)),
                new Color(.43f, .31f, .20f, opacity));
        }
    }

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
