using System;
using Godot;

internal enum BattleFlameSpearEffectKind { Caster, Segment, Barrier }

// A seekable forged-flame lance. Segment nodes follow the projected centers of
// committed cells; the shader is their luminous body and this layer adds the
// hammered outline, fast tongues and post-contact ablation sparks.
internal partial class BattleFlameSpearEffect : Node2D
{
    private BattleFlameSpearEffectKind _kind;
    private float _width, _length, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed, _segmentIndex, _segmentCount;
    private Color _tint;
    private BattleFlameSpearCarrier _carrier;

    internal void Configure(BattleFlameSpearEffectKind kind, float width, float length,
        Color tint, int seed, int segmentIndex, int segmentCount,
        ShaderMaterial flameMaterial = null)
    {
        _kind = kind;
        _width = width;
        _length = Math.Max(length, width * .10f);
        _tint = tint;
        _seed = seed;
        _segmentIndex = segmentIndex;
        _segmentCount = Math.Max(1, segmentCount);
        if (kind != BattleFlameSpearEffectKind.Segment || flameMaterial == null) return;
        _carrier = new BattleFlameSpearCarrier { Name = "ForgedFlame", Material = flameMaterial };
        _carrier.Configure(_width, _length, tint, seed, segmentIndex, _segmentCount, flameMaterial);
        AddChild(_carrier);
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _travel = travel;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        _carrier?.Seek(time, gather, released, travel, contact, impact, fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        if (_kind == BattleFlameSpearEffectKind.Caster) DrawForge();
        else if (_kind == BattleFlameSpearEffectKind.Segment) DrawSegment();
        else DrawBarrier();
    }

    private void DrawForge()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        float forgedLength = _width * (.12f + _gather * .47f);
        float half = _width * (.018f + _gather * .010f);
        float pulse = .86f + MathF.Sin(_time * 15.0f) * .11f;
        var body = new[]
        {
            new Vector2(-forgedLength * .18f, -half),
            new Vector2(forgedLength * .75f, -half * .72f),
            new Vector2(forgedLength, 0),
            new Vector2(forgedLength * .75f, half * .72f),
            new Vector2(-forgedLength * .18f, half),
        };
        DrawColoredPolygon(body, new Color(.82f, .055f, .012f, alpha * .48f));
        DrawPolyline(body, new Color(1.28f, .54f, .08f, alpha * .88f),
            Math.Max(1, _width * .008f), true);
        DrawLine(new Vector2(-forgedLength * .12f, 0), new Vector2(forgedLength * .90f, 0),
            new Color(1.32f, 1.17f, .76f, alpha * pulse), Math.Max(1, _width * .006f), true);
        for (int tongue = 0; tongue < 5; tongue++)
        {
            float side = (tongue - 2) * _width * .020f;
            var points = new Vector2[7];
            for (int i = 0; i < points.Length; i++)
            {
                float p = i / (points.Length - 1f);
                points[i] = new Vector2(-_width * (.03f + p * (.13f + tongue * .012f)),
                    side * (1 - p) + MathF.Sin(_time * 9 + p * 7 + tongue) * _width * .012f * p);
            }
            DrawPolyline(points, tongue % 2 == 0
                ? new Color(1.24f, .42f, .045f, alpha * .55f)
                : new Color(1.08f, .10f, .018f, alpha * .45f),
                Math.Max(1, _width * .006f), true);
        }
    }

    private void DrawSegment()
    {
        float delay = _segmentIndex / Math.Max(1f, _segmentCount) * .34f;
        float localTravel = Smooth(Math.Clamp((_travel - delay) / Math.Max(.12f, 1 - delay), 0, 1));
        float alpha = (_released ? localTravel : 0) * (1 - _fade);
        if (alpha <= .001f) return;
        float head = Mathf.Lerp(-_length * .5f, _length * .5f, localTravel);
        float visibleStart = Math.Max(-_length * .5f, head - _length * (.46f + localTravel * .48f));
        float heat = _contact ? MathF.Exp(-_impact * 8.5f) : 0;
        DrawLine(new Vector2(visibleStart, 0), new Vector2(head, 0),
            new Color(1.24f, .31f, .025f, alpha * (.42f + heat * .30f)),
            Math.Max(2, _width * .033f), true);
        DrawLine(new Vector2(visibleStart, 0), new Vector2(head, 0),
            new Color(1.36f, 1.18f, .72f, alpha * (.62f + heat * .32f)),
            Math.Max(1, _width * .008f), true);
        if (!_contact) return;
        float scatter = Smooth(Math.Min(1, _impact * 1.55f));
        for (int spark = 0; spark < 9; spark++)
        {
            float along = (Hash(spark + 101) - .5f) * _length;
            float side = (Hash(spark + 119) * 2 - 1) * _width * (.06f + scatter * .22f);
            float lift = MathF.Sin(scatter * MathF.PI) * _width * (.08f + Hash(spark + 137) * .23f);
            Vector2 center = new(along + scatter * _width * (Hash(spark + 151) - .25f), side - lift);
            Vector2 tail = center - new Vector2(_width * (.05f + Hash(spark + 167) * .11f),
                -side * .16f);
            DrawLine(tail, center, spark % 3 == 0
                ? new Color(1.31f, 1.13f, .70f, alpha * (1 - scatter) * .90f)
                : new Color(1.18f, .26f, .025f, alpha * (1 - scatter) * .72f),
                Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * .62f, 0, 1);
        for (int tongue = 0; tongue < 8; tongue++)
        {
            float y = (Hash(tongue + 201) - .5f) * _width * .36f;
            Vector2 start = new(0, y);
            Vector2 end = new(-_width * (.12f + Hash(tongue + 219) * .28f),
                y + (Hash(tongue + 237) - .5f) * _width * .15f - _width * _impact * .08f);
            DrawLine(start, end, tongue % 3 == 0
                ? new Color(1.30f, .94f, .48f, alpha * .82f)
                : new Color(1.14f, .25f, .025f, alpha * .62f),
                Math.Max(1, _width * .007f), true);
        }
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private float Hash(int salt)
    {
        uint value = (uint)(_seed * 47 + salt * 7919);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleFlameSpearCarrier : Node2D
{
    private float _width, _length, _travel, _fade;
    private bool _released;
    private int _segmentIndex, _segmentCount;
    private ShaderMaterial _material;

    internal void Configure(float width, float length, Color tint, int seed,
        int segmentIndex, int segmentCount, ShaderMaterial material)
    {
        _width = width;
        _length = length;
        _segmentIndex = segmentIndex;
        _segmentCount = Math.Max(1, segmentCount);
        _material = material;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("segment_index", (float)segmentIndex);
        material.SetShaderParameter("segment_count", (float)_segmentCount);
        material.SetShaderParameter("tint", new Vector3(
            Math.Max(tint.R, .82f), Math.Max(tint.G, .22f), Math.Max(tint.B, .035f)));
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _released = released;
        _travel = travel;
        _fade = fade;
        _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("formation", gather);
        _material.SetShaderParameter("travel", travel);
        _material.SetShaderParameter("contact", contact ? impact : 0);
        _material.SetShaderParameter("dissipation", fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float delay = _segmentIndex / Math.Max(1f, _segmentCount) * .34f;
        float visible = _released
            ? Smooth(Math.Clamp((_travel - delay) / Math.Max(.12f, 1 - delay), 0, 1))
            : 0;
        float alpha = visible * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float halfHeight = _width * .15f;
        var vertices = new[]
        {
            new Vector2(-_length * .5f, -halfHeight), new Vector2(_length * .5f, -halfHeight),
            new Vector2(_length * .5f, halfHeight), new Vector2(-_length * .5f, halfHeight),
        };
        var color = new Color(1, 1, 1, alpha);
        DrawPolygon(vertices, new[] { color, color, color, color }, new[]
        {
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1),
        }, null);
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }
}
