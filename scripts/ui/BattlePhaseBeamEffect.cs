using System;
using Godot;

internal enum BattlePhaseBeamEffectKind { Caster, Band, Barrier }

// Thin coherent phase bands with offset afterimages. Unlike projectile or
// burst effects, the beam exists briefly across committed cells, then its
// frequencies peel apart sideways and disappear.
internal partial class BattlePhaseBeamEffect : Node2D
{
    private BattlePhaseBeamEffectKind _kind;
    private float _width, _length, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed, _bandIndex, _bandCount;
    private BattlePhaseBeamCarrier _carrier;

    internal void Configure(BattlePhaseBeamEffectKind kind, float width, float length,
        Color tint, int seed, int bandIndex, int bandCount, ShaderMaterial phaseMaterial = null)
    {
        _kind = kind;
        _width = width;
        _length = Math.Max(length, width * .10f);
        _seed = seed;
        _bandIndex = bandIndex;
        _bandCount = Math.Max(1, bandCount);
        if (kind != BattlePhaseBeamEffectKind.Band || phaseMaterial == null) return;
        _carrier = new BattlePhaseBeamCarrier { Name = "CoherentBand", Material = phaseMaterial };
        _carrier.Configure(_width, _length, tint, seed, bandIndex, _bandCount, phaseMaterial);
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
        if (_kind == BattlePhaseBeamEffectKind.Caster) DrawCaster();
        else if (_kind == BattlePhaseBeamEffectKind.Band) DrawBand();
        else DrawBarrier();
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        float coherence = MathF.Pow(_gather, 1.7f);
        for (int echo = 0; echo < 5; echo++)
        {
            float phase = _time * (2.4f + echo * .27f) + echo * 1.37f;
            float y = MathF.Sin(phase) * _width * (.045f - coherence * .032f);
            float length = _width * (.12f + coherence * (.28f + echo * .018f));
            Color color = echo % 3 == 0
                ? new Color(.47f, .22f, 1.24f, alpha * .38f)
                : echo % 3 == 1
                    ? new Color(1.17f, .69f, 1.27f, alpha * .42f)
                    : new Color(.63f, 1.14f, 1.30f, alpha * .38f);
            DrawLine(new Vector2(-length * .30f, y), new Vector2(length, y * .20f), color,
                Math.Max(1, _width * (.004f + echo * .001f)), true);
        }
        DrawCircle(new Vector2(_width * .055f, 0), _width * .018f,
            new Color(1.30f, 1.22f, 1.38f, alpha));
    }

    private void DrawBand()
    {
        float formed = _released ? Smooth(Math.Min(1, _travel * 4.5f)) : 0;
        float alpha = formed * (1 - _fade);
        if (alpha <= .001f) return;
        float split = _contact ? Smooth(Math.Clamp(_impact * 1.9f, 0, 1)) : 0;
        float phaseJitter = MathF.Sin(_time * 31 + _seed) * _width * .003f * (1 - split);
        Color[] colors =
        {
            new Color(.56f, .20f, 1.25f, alpha * .42f),
            new Color(1.15f, .72f, 1.31f, alpha * .48f),
            new Color(.52f, 1.13f, 1.32f, alpha * .40f),
        };
        for (int lane = 0; lane < colors.Length; lane++)
        {
            float side = (lane - 1) * _width * (.015f + split * .12f)
                + phaseJitter * (lane - 1);
            float retreat = split * _length * (.04f + lane * .025f);
            DrawLine(new Vector2(-_length * .5f + retreat, side),
                new Vector2(_length * .5f - retreat, side), colors[lane],
                Math.Max(1, _width * (lane == 1 ? .008f : .005f)), true);
        }
        DrawLine(new Vector2(-_length * .48f, phaseJitter),
            new Vector2(_length * .48f, phaseJitter),
            new Color(1.34f, 1.28f, 1.42f, alpha * (1 - split) * .94f),
            Math.Max(1, _width * .0035f), true);
        if (_contact) DrawFrequencyFragments(alpha, split);
    }

    private void DrawFrequencyFragments(float alpha, float split)
    {
        for (int fragment = 0; fragment < 10; fragment++)
        {
            float x = (Hash(fragment + 71) - .5f) * _length;
            float sign = fragment % 2 == 0 ? 1 : -1;
            float y = sign * _width * split * (.04f + Hash(fragment + 89) * .24f);
            float fragmentLength = _width * (.035f + Hash(fragment + 107) * .10f)
                * (1 - split * .42f);
            DrawLine(new Vector2(x - fragmentLength, y), new Vector2(x + fragmentLength, y),
                fragment % 3 == 0
                    ? new Color(.48f, .96f, 1.30f, alpha * (1 - split) * .62f)
                    : new Color(.94f, .43f, 1.24f, alpha * (1 - split) * .58f),
                Math.Max(1, _width * .0035f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float split = Smooth(Math.Clamp(_impact * 1.7f, 0, 1));
        float alpha = (1 - _fade) * (1 - split * .58f);
        for (int band = 0; band < 7; band++)
        {
            float side = (band - 3) * _width * .040f;
            float angle = (band - 3) * .08f;
            Vector2 direction = Vector2.Left.Rotated(angle);
            Vector2 start = new(0, side);
            Vector2 end = start + direction * _width * (.12f + split * (.12f + Hash(band + 149) * .18f));
            DrawLine(start, end, band % 2 == 0
                ? new Color(.75f, .32f, 1.27f, alpha * .72f)
                : new Color(.54f, 1.09f, 1.32f, alpha * .64f),
                Math.Max(1, _width * .005f), true);
        }
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private float Hash(int salt)
    {
        uint value = (uint)(_seed * 43 + salt * 8209);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}

internal partial class BattlePhaseBeamCarrier : Node2D
{
    private float _width, _length, _travel, _fade;
    private bool _released;
    private ShaderMaterial _material;

    internal void Configure(float width, float length, Color tint, int seed,
        int bandIndex, int bandCount, ShaderMaterial material)
    {
        _width = width;
        _length = length;
        _material = material;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("band_index", (float)bandIndex);
        material.SetShaderParameter("band_count", (float)Math.Max(1, bandCount));
        material.SetShaderParameter("tint", new Vector3(
            Math.Max(tint.R, .57f), Math.Max(tint.G, .36f), Math.Max(tint.B, .94f)));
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
        float visible = _released ? Smooth(Math.Min(1, _travel * 4.5f)) : 0;
        float alpha = visible * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float halfHeight = _width * .20f;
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
