using System;
using Godot;

internal enum BattleScorchWaveEffectKind { Caster, Cell, Burning, Barrier }

// Draw-only low fire front. Broad heat remains below health bars while narrow
// tongues and embers make the rolling direction readable.
internal partial class BattleScorchWaveEffect : Node2D
{
    private BattleScorchWaveEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _flow;
    private BattleScorchWaveCarrier _carrier;

    internal void Configure(BattleScorchWaveEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 flow, Vector2 mapOrigin, ShaderMaterial material = null)
    {
        _kind = kind; _width = width; _seed = seed;
        _flow = flow.LengthSquared() > .0001f ? flow.Normalized() : Vector2.Right;
        if (kind == BattleScorchWaveEffectKind.Cell && material != null)
        {
            _carrier = new BattleScorchWaveCarrier { Name = "HeatVolume", Material = material };
            _carrier.Configure(width, tileWidth, tint, seed, _flow, mapOrigin, material); AddChild(_carrier);
        }
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _travel = travel;
        _contact = contact; _impact = impact; _fade = fade;
        _carrier?.Seek(time, gather, released, travel, contact, impact, fade); QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleScorchWaveEffectKind.Caster: DrawCaster(); break;
            case BattleScorchWaveEffectKind.Cell: DrawCell(); break;
            case BattleScorchWaveEffectKind.Burning: DrawBurning(); break;
            case BattleScorchWaveEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int i = 0; i < 9; i++)
        {
            float phase = _time * (2.6f + Hash(i + 7)) + i;
            Vector2 p = tangent * (Hash(i + 19) - .5f) * _width * .09f
                + _flow * _width * (.025f + .055f * Hash(i + 29))
                - Vector2.Up * _width * (.02f + .035f * MathF.Abs(MathF.Sin(phase)));
            float r = _width * (.004f + Hash(i + 37) * .005f);
            DrawCircle(p, r * 2.4f, new Color(1.12f, .12f, .01f, alpha * .18f));
            DrawCircle(p, r, new Color(1.24f, .72f, .12f, alpha * .78f));
        }
        DrawCircle(Vector2.Zero, _width * .028f, new Color(1.25f, .88f, .32f, alpha * .72f));
    }

    private void DrawCell()
    {
        float alpha = (_released ? Smooth(_travel) : _gather * .05f) * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int tongue = 0; tongue < 7; tongue++)
        {
            float lane = (tongue - 3) * _width * .095f + (Hash(tongue + 53) - .5f) * _width * .04f;
            Vector2 root = tangent * lane + _flow * (Hash(tongue + 61) - .5f) * _width * .18f;
            float beat = .60f + .40f * MathF.Sin(_time * (8.2f + tongue * .37f) + _seed + tongue);
            Vector2 tip = root + _flow * _width * (.07f + Hash(tongue + 73) * .09f)
                - Vector2.Up * _width * (.10f + Hash(tongue + 83) * .15f) * beat;
            DrawLine(root, tip, new Color(1.16f, .18f, .015f, alpha * .62f),
                Math.Max(1.5f, _width * .026f), true);
            DrawLine(root, root.Lerp(tip, .70f), new Color(1.26f, .76f, .12f, alpha * .73f),
                Math.Max(1, _width * .010f), true);
        }
        for (int i = 0; i < 8; i++)
        {
            float life = Fract(_time * (.65f + Hash(i + 101) * .45f) + Hash(i + 113));
            Vector2 p = tangent * (Hash(i + 127) - .5f) * _width * .65f
                + _flow * (Hash(i + 139) - .5f) * _width * .30f
                - Vector2.Up * life * _width * .24f;
            DrawCircle(p, _width * (.003f + Hash(i + 149) * .004f),
                new Color(1.24f, .56f, .08f, alpha * (1 - life) * .80f));
        }
        if (_contact)
        {
            float beat = MathF.Sin(Math.Clamp(_impact * 2.4f, 0, 1) * MathF.PI);
            DrawArc(Vector2.Zero, _width * (.12f + .25f * beat), 0, MathF.Tau, 26,
                new Color(1.18f, .34f, .03f, alpha * beat * .33f), Math.Max(1, _width * .008f), true);
        }
    }

    private void DrawBurning()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (.70f + .18f * MathF.Sin(_time * 12 + _seed));
        for (int i = -1; i <= 1; i++)
        {
            Vector2 root = new(i * _width * .08f, _width * .06f);
            Vector2 tip = root + new Vector2(MathF.Sin(_time * 8 + i) * _width * .025f,
                -_width * (.13f + .045f * Hash(i + 173)));
            DrawLine(root, tip, new Color(1.20f, .16f, .01f, alpha * .72f),
                Math.Max(1.5f, _width * .025f), true);
            DrawLine(root, root.Lerp(tip, .67f), new Color(1.28f, .79f, .13f, alpha * .80f),
                Math.Max(1, _width * .009f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (1 - Math.Clamp(_impact * .48f, 0, .48f));
        Vector2 tangent = new(-_flow.Y, _flow.X);
        for (int i = 0; i < 7; i++)
        {
            Vector2 root = tangent * (i - 3) * _width * .055f;
            Vector2 tip = root - _flow * _width * (.13f + Hash(i + 191) * .20f)
                - Vector2.Up * _width * (.03f + Hash(i + 199) * .10f);
            DrawLine(root, tip, new Color(1.21f, .37f + i * .035f, .035f, alpha * .72f),
                Math.Max(1, _width * .007f), true);
        }
    }

    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
    private static float Fract(float value) => value - MathF.Floor(value);
    private float Hash(int salt)
    {
        uint value = unchecked((uint)(_seed * 71 + salt * 3571));
        value ^= value >> 16; value *= 0x7feb352d; return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleScorchWaveCarrier : Node2D
{
    private float _width, _gather, _travel, _fade; private bool _released; private ShaderMaterial _material;
    internal void Configure(float width, float tileWidth, Color tint, int seed, Vector2 flow,
        Vector2 mapOrigin, ShaderMaterial material)
    {
        _width = width; _material = material;
        float half = width * .71f, top = -width * .31f, bottom = width * .10f;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tile_scale", tileWidth); material.SetShaderParameter("map_origin", mapOrigin);
        material.SetShaderParameter("flow_direction", flow);
        material.SetShaderParameter("carrier_rect", new Vector4(-half, top, half * 2, bottom - top));
        material.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
    }
    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _gather = gather; _released = released; _travel = travel; _fade = fade;
        _material.SetShaderParameter("elapsed", time); _material.SetShaderParameter("formation", gather);
        _material.SetShaderParameter("travel", travel);
        _material.SetShaderParameter("contact", contact ? Math.Clamp(impact * 2.2f, 0, 1) : 0);
        _material.SetShaderParameter("dissipation", fade); QueueRedraw();
    }
    public override void _Draw()
    {
        float alpha = (_released ? Smooth(_travel) : _gather * .05f) * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float half = _width * .71f;
        DrawPolygon(new[] { new Vector2(-half, _width * .10f), new Vector2(half, _width * .10f),
            new Vector2(half, -_width * .31f), new Vector2(-half, -_width * .31f) },
            new[] { new Color(1, 1, 1, alpha) });
    }
    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
}
