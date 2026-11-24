using System;
using Godot;

internal enum BattleThunderLanceEffectKind { Caster, Segment, Barrier }

// A seekable storm-forged lance. Each segment is anchored to one committed
// allowed cell; forked light and the shader body never extend into rejected cells.
internal partial class BattleThunderLanceEffect : Node2D
{
    private BattleThunderLanceEffectKind _kind;
    private float _width, _length, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed, _segmentIndex, _segmentCount;
    private BattleThunderLanceCarrier _carrier;

    internal void Configure(BattleThunderLanceEffectKind kind, float width, float length,
        Color tint, int seed, int segmentIndex, int segmentCount,
        ShaderMaterial lightningMaterial = null)
    {
        _kind = kind;
        _width = width;
        _length = Math.Max(length, width * .12f);
        _seed = seed;
        _segmentIndex = segmentIndex;
        _segmentCount = Math.Max(1, segmentCount);
        if (kind != BattleThunderLanceEffectKind.Segment || lightningMaterial == null) return;
        _carrier = new BattleThunderLanceCarrier
        {
            Name = "ThunderLanceBody",
            Material = lightningMaterial,
        };
        _carrier.Configure(_width, _length, tint, seed, segmentIndex,
            _segmentCount, lightningMaterial);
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
        if (_kind == BattleThunderLanceEffectKind.Caster) DrawCharge();
        else if (_kind == BattleThunderLanceEffectKind.Segment) DrawLance();
        else DrawBarrier();
    }

    private void DrawCharge()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        float length = _width * (.10f + _gather * .54f);
        int frame = (int)(_time * 22);
        for (int fork = 0; fork < 4; fork++)
        {
            Vector2 from = new(-length * (.08f + Hash(10 + fork) * .18f),
                (Hash(20 + fork) - .5f) * _width * (.22f - _gather * .12f));
            Vector2 to = new(length * (.72f + Hash(30 + fork) * .22f),
                (Hash(40 + fork) - .5f) * _width * .025f);
            DrawBolt(Jagged(from, to, 8, 60 + fork * 37 + frame * 733,
                _width * (.020f + Hash(50 + fork) * .014f)), alpha * (.46f + fork * .10f),
                fork == 0 ? .009f : .005f);
        }
        var tip = new[]
        {
            new Vector2(length * .68f, -_width * .025f),
            new Vector2(length, 0),
            new Vector2(length * .68f, _width * .025f),
        };
        DrawColoredPolygon(tip, new Color(.91f, .78f, 1.0f, alpha * .82f));
    }

    private void DrawLance()
    {
        float delay = _segmentIndex / Math.Max(1f, _segmentCount) * .22f;
        float local = _released
            ? Sharp(Math.Clamp((_travel - delay) / Math.Max(.09f, 1 - delay), 0, 1)) : 0;
        float extinguish = _contact ? 1 - Smooth(Math.Clamp((_impact - .08f) / .64f, 0, 1)) : 1;
        float alpha = local * (1 - _fade) * extinguish;
        if (alpha <= .001f) return;
        float head = Mathf.Lerp(-_length * .52f, _length * .54f, local);
        int frame = (int)(_time * 28);

        // The material owns the continuous body and glow. Keep the procedural
        // overlay sparse: one solid terminal spearhead and a few fork families,
        // instead of turning the silhouette back into a single saw-tooth line.
        if (_segmentIndex == _segmentCount - 1 && local > .72f)
        {
            float reveal = Smooth((local - .72f) / .28f);
            float half = _width * .105f * reveal;
            float neck = head - _width * .31f;
            var spearhead = new[]
            {
                new Vector2(neck, -half * .58f),
                new Vector2(head - _width * .07f, -half),
                new Vector2(head + _width * .035f, 0),
                new Vector2(head - _width * .07f, half),
                new Vector2(neck, half * .58f),
                new Vector2(neck + _width * .075f, 0),
            };
            DrawColoredPolygon(spearhead,
                new Color(.58f, .42f, 1.0f, alpha * .86f));
            DrawPolyline(new[]
            {
                new Vector2(neck + _width * .025f, 0),
                new Vector2(head + _width * .025f, 0),
            }, new Color(1.0f, .98f, 1.0f, alpha),
                Math.Max(1.5f, _width * .022f), true);
        }
        if (!_contact) return;
        float burst = 1 - Smooth(Math.Clamp(_impact * 1.85f, 0, 1));
        for (int branch = 0; branch < 3; branch++)
        {
            float along = (Hash(210 + branch) - .5f) * _length * .72f;
            float sign = branch % 2 == 0 ? -1 : 1;
            Vector2 from = new(along, 0);
            Vector2 elbow = from + new Vector2((Hash(220 + branch) - .5f) * _width * .30f,
                sign * _width * (.11f + Hash(230 + branch) * .12f));
            Vector2 to = elbow + new Vector2((Hash(240 + branch) - .5f) * _width * .38f,
                sign * _width * (.12f + Hash(250 + branch) * .22f));
            float branchAlpha = alpha * burst * (.58f + Hash(260 + branch) * .32f);
            DrawBolt(Jagged(from, elbow, 3, 280 + branch * 53 + frame * 617,
                _width * .010f), branchAlpha, .006f);
            DrawBolt(Jagged(elbow, to, 3, 330 + branch * 71 + frame * 443,
                _width * .015f), branchAlpha * .72f, .0035f);
        }
        for (int branch = 0; branch < 5; branch++)
        {
            float along = (Hash(410 + branch) - .5f) * _length * .88f;
            float sign = branch % 2 == 0 ? 1 : -1;
            Vector2 from = new(along, (Hash(420 + branch) - .5f) * _width * .025f);
            Vector2 to = from + new Vector2((Hash(430 + branch) - .5f) * _width * .20f,
                sign * _width * (.075f + Hash(440 + branch) * .095f));
            DrawBolt(Jagged(from, to, 2, 470 + branch * 47 + frame * 271,
                _width * .008f), alpha * burst * (.34f + Hash(450 + branch) * .26f), .0025f);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * 1.12f, 0, 1);
        int frame = (int)(_time * 24);
        for (int branch = 0; branch < 8; branch++)
        {
            Vector2 from = new(0, (Hash(310 + branch) - .5f) * _width * .42f);
            Vector2 to = from + new Vector2(-_width * (.09f + Hash(320 + branch) * .29f),
                (Hash(330 + branch) - .5f) * _width * .18f);
            DrawBolt(Jagged(from, to, 4, 350 + branch * 41 + frame * 443,
                _width * .018f), alpha * (.45f + Hash(360 + branch) * .45f), .005f);
        }
    }

    private Vector2[] Jagged(Vector2 from, Vector2 to, int segments, int salt, float spread)
    {
        var points = new Vector2[segments + 1];
        Vector2 normal = (to - from).LengthSquared() > .001f
            ? new Vector2(from.Y - to.Y, to.X - from.X).Normalized() : Vector2.Down;
        for (int i = 0; i <= segments; i++)
        {
            float p = i / (float)segments;
            float edge = MathF.Sin(p * MathF.PI);
            points[i] = from.Lerp(to, p) + normal
                * (Hash(salt + i * 67) * 2 - 1) * spread * edge;
        }
        return points;
    }

    private void DrawBolt(Vector2[] points, float alpha, float thickness)
    {
        if (alpha <= .001f) return;
        DrawPolyline(points, new Color(.13f, .015f, .42f, alpha * .55f),
            Math.Max(3, _width * thickness * 5.5f), true);
        DrawPolyline(points, new Color(.42f, .18f, 1.0f, alpha * .88f),
            Math.Max(1.5f, _width * thickness * 2.7f), true);
        DrawPolyline(points, new Color(.92f, .90f, 1.0f, alpha),
            Math.Max(1, _width * thickness), true);
    }

    private static float Smooth(float value)
    { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }

    private static float Sharp(float value)
    { value = Math.Clamp(value, 0, 1); return 1 - MathF.Pow(1 - value, 4); }

    private float Hash(int salt)
    {
        uint value = (uint)(_seed * 61 + salt * 8191);
        value ^= value >> 16; value *= 0x7feb352d; value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleThunderLanceCarrier : Node2D
{
    private float _width, _length, _travel, _fade;
    private bool _released;
    private int _segmentIndex, _segmentCount;
    private ShaderMaterial _material;

    internal void Configure(float width, float length, Color tint, int seed,
        int segmentIndex, int segmentCount, ShaderMaterial material)
    {
        _width = width; _length = length; _segmentIndex = segmentIndex;
        _segmentCount = Math.Max(1, segmentCount); _material = material;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("segment_index", (float)segmentIndex);
        material.SetShaderParameter("segment_count", (float)_segmentCount);
        material.SetShaderParameter("tint", new Vector3(
            Math.Max(tint.R, .48f), Math.Max(tint.G, .26f), Math.Max(tint.B, .98f)));
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _released = released; _travel = travel; _fade = fade;
        _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("formation", gather);
        _material.SetShaderParameter("travel", travel);
        _material.SetShaderParameter("contact", contact ? impact : 0);
        _material.SetShaderParameter("dissipation", fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float delay = _segmentIndex / Math.Max(1f, _segmentCount) * .22f;
        float visible = _released
            ? Math.Clamp((_travel - delay) / Math.Max(.09f, 1 - delay), 0, 1) : 0;
        float alpha = visible * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float h = _width * .21f;
        var points = new[] { new Vector2(-_length * .55f, -h), new Vector2(_length * .58f, -h),
            new Vector2(_length * .58f, h), new Vector2(-_length * .55f, h) };
        var color = new Color(1, 1, 1, alpha);
        DrawPolygon(points, new[] { color, color, color, color }, new[]
        { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down }, null);
    }
}
