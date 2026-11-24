using System;
using Godot;

internal enum BattleHailStormEffectKind { Caster, Cell, Barrier }

// Sparse, weighted hail bands around a single committed contact. The canopy
// belongs to the whole cast; these nodes supply height-aware stones and debris.
internal partial class BattleHailStormEffect : Node2D
{
    private BattleHailStormEffectKind _kind;
    private float _width, _time, _gather, _fall, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _castDirection;
    private Color _tint;
    private int _stoneCount = 1;
    private float _stoneWeight = 1;

    internal void ConfigureRainBand(Vector2I coord)
    {
        // Uneven columns connect visually into rain bands, rather than four
        // identically sized drops repeated over every ground tile.
        int lane = Math.Abs(coord.X + coord.Y / 3) % 4;
        _stoneCount = lane == 0 ? 2 : lane == 2 ? 1 : 0;
        _stoneWeight = lane == 0 ? 2.35f : 1.35f;
    }

    internal void Configure(BattleHailStormEffectKind kind, float width, Color tint,
        int seed, Vector2 castDirection)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _castDirection = castDirection.LengthSquared() > .0001f
            ? castDirection.Normalized() : Vector2.Right;
    }

    internal void Seek(float time, float gather, bool released, float fall,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _fall = fall;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleHailStormEffectKind.Caster: DrawCaster(); break;
            case BattleHailStormEffectKind.Cell: DrawCell(); break;
            case BattleHailStormEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 normal = new(-_castDirection.Y, _castDirection.X);
        float radius = _width * (.08f + _gather * .055f);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.Tau / 8 + _time * (i % 2 == 0 ? 1.8f : -1.45f);
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle));
            float distance = radius * (.85f + Hash(i) * .4f);
            Vector2 center = axis * distance;
            DrawLine(center - axis * _width * .025f, center + axis * _width * .025f,
                new Color(.78f, .96f, 1, alpha * .72f), Math.Max(1, _width * .006f), true);
        }
        Vector2[] crystal =
        {
            -_castDirection * radius, normal * radius * .48f,
            _castDirection * radius, -normal * radius * .48f,
        };
        DrawColoredPolygon(crystal, new Color(_tint, alpha * .28f));
        DrawLine(crystal[0], crystal[2], new Color(.9f, 1, 1, alpha * .92f),
            Math.Max(1, _width * .007f), true);
    }

    private void DrawCell()
    {
        if (_released && !_contact)
        {
            // Acceleration gives heavy ice a different rhythm from the steady
            // horizontal snow flow. All stones arrive on the unique contact.
            float fall = _fall * _fall;
            for (int i = 0; i < _stoneCount; i++) DrawStone(i, fall);
        }

        if (!_contact) return;
        float alpha = 1 - _fade;
        float spread = _width * (.025f + _impact * .48f);
        for (int i = 0; i < (_stoneCount > 0 ? 8 : 3); i++)
        {
            float angle = Hash(i + 90) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .54f);
            float bounce = Math.Abs(MathF.Sin(_impact * MathF.PI * (1.8f + Hash(i + 98))))
                * (1 - _impact) * _width * .11f;
            Vector2 center = axis * spread * (.45f + Hash(i + 104) * .72f)
                - new Vector2(0, bounce);
            Vector2 tangent = new Vector2(-axis.Y, axis.X).Normalized();
            float length = _width * (.026f + Hash(i + 118) * .035f) * (1 - _impact * .18f);
            Vector2[] shard =
            {
                center - axis * length,
                center + tangent * length * .34f,
                center + axis * length * 1.25f,
                center - tangent * length * .28f,
            };
            DrawColoredPolygon(shard, new Color(i % 3 == 0 ? .91f : .52f, .94f, 1,
                alpha * (_stoneCount > 0 ? .85f : .38f)));
            // Short shadows and dark facets preserve the solid weight of ice.
            DrawLine(center + new Vector2(-length, bounce),
                center + new Vector2(length, bounce), new Color(.07f, .18f, .24f, alpha * .18f),
                Math.Max(1, length * .35f), true);
            if (i % 4 == 0)
                DrawLine(shard[0], shard[2], new Color(.95f, 1, 1, alpha * .8f),
                    Math.Max(1, _width * .004f), true);
        }

        // Thin mist is recovery-only and fades completely with the action.
        float mist = MathF.Sin(MathF.PI * Math.Clamp(_impact, 0, 1)) * alpha;
        for (int i = 0; i < 2; i++)
        {
            float direction = i % 2 == 0 ? 1 : -1;
            float x = direction * _width * (.08f + _impact * (.13f + Hash(i + 140) * .11f));
            float y = -_width * (.015f + i * .012f);
            DrawArc(new Vector2(x, y), _width * (.10f + _impact * .10f),
                i % 2 == 0 ? MathF.PI : 0, i % 2 == 0 ? MathF.Tau : MathF.PI,
                16, new Color(.73f, .93f, 1, mist * .07f), Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawStone(int index, float fall)
    {
        float lateral = (Hash(index + 1) - .5f) * _width * .62f;
        float top = -_width * (1.55f + Hash(index + 12) * .44f);
        float ground = -_width * (.025f + Hash(index + 24) * .035f);
        float sway = MathF.Sin(_time * 5.2f + Hash(index + 36) * MathF.Tau) * _width * .018f;
        Vector2 center = new Vector2(lateral + sway, Mathf.Lerp(top, ground, fall));
        float size = _width * (.035f + Hash(index + 48) * .025f) * _stoneWeight;
        float lean = (Hash(index + 60) - .5f) * .55f;
        Vector2 major = new(lean, 1);
        major = major.Normalized() * size;
        Vector2 minor = new Vector2(-major.Y, major.X) * .54f;
        Vector2[] stone =
        {
            center - major, center + minor, center + major * .78f, center - minor,
        };
        DrawColoredPolygon(stone, new Color(index % 2 == 0 ? .72f : .42f, .88f, 1, .88f));
        DrawColoredPolygon(new[] { stone[0], center, stone[3] },
            new Color(.08f, .34f, .48f, .90f));
        DrawColoredPolygon(new[] { stone[0], stone[1], center },
            new Color(.87f, 1.02f, 1.07f, .84f));
        DrawLine(center - new Vector2(0, size * 1.9f), center - major,
            new Color(.60f, .86f, 1, .20f * fall), Math.Max(1, size * .25f), true);
        DrawLine(stone[0], stone[2], new Color(.94f, 1, 1, .92f),
            Math.Max(1, _width * .005f), true);
        DrawLine(stone[1], stone[3], new Color(.22f, .62f, .79f, .74f),
            Math.Max(1, _width * .0035f), true);
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = 1 - _fade;
        float radius = _width * (.07f + _impact * .23f);
        DrawArc(Vector2.Zero, radius, 0, MathF.Tau, 28,
            new Color(_tint, alpha * (1 - _impact * .45f)), Math.Max(1, _width * .009f), true);
        for (int i = 0; i < 9; i++)
        {
            float angle = i * MathF.Tau / 9 + Hash(i + 170) * .24f;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .55f);
            DrawLine(axis * _width * .025f, axis * radius * (1.15f + Hash(i + 181) * .5f),
                new Color(.88f, 1, 1, alpha * .76f), Math.Max(1, _width * .005f), true);
        }
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 37 + n * 7919);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
