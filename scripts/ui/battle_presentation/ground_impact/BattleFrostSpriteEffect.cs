using System;
using Godot;

internal enum BattleFrostSpriteEffectKind { Caster, Cell, Barrier }

internal partial class BattleFrostSpriteEffect : Node2D
{
    private BattleFrostSpriteEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay, _prominence;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction, _tangent;
    private BattleFrostSpriteCarrier _carrier;
    private Sprite2D _apparition;
    private float _apparitionScale;

    internal void Configure(BattleFrostSpriteEffectKind kind, float width, Color tint, int seed,
        Vector2 direction, float delay = 0, ShaderMaterial material = null, float prominence = 0,
        Texture2D apparitionTexture = null)
    {
        _kind = kind; _width = width; _seed = seed; _delay = Math.Clamp(delay, 0, .68f);
        _prominence = Math.Clamp(prominence, 0, 1);
        _direction = direction.LengthSquared() > .001f ? direction.Normalized() : Vector2.Right;
        _tangent = new(-_direction.Y, _direction.X);
        if (kind != BattleFrostSpriteEffectKind.Cell || material == null) return;
        _carrier = new BattleFrostSpriteCarrier { Name = "FrostSpriteMaterial", Material = material };
        _carrier.Configure(width, tint, seed, material, _prominence); AddChild(_carrier);
        if (apparitionTexture != null) ConfigureApparition(apparitionTexture);
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _travel = travel;
        _contact = contact; _impact = impact; _fade = fade;
        UpdateApparitionFromSeek(LocalTravel());
        _carrier?.Seek(time, LocalTravel(), contact, impact, fade); QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        if (_kind == BattleFrostSpriteEffectKind.Caster) DrawCaster();
        else if (_kind == BattleFrostSpriteEffectKind.Cell) DrawCell();
        else DrawBarrier();
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade); if (alpha <= .001f) return;
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.Tau / 8 + _time * .72f;
            Vector2 p = new(MathF.Cos(angle), MathF.Sin(angle) * .52f);
            p *= _width * (.05f + .10f * (1 - _gather));
            DrawLine(p - Vector2.Up * _width * .015f, p + Vector2.Up * _width * .015f,
                new Color(.55f, 1.12f, 1.42f, alpha * .70f), Math.Max(1, _width * .007f), true);
        }
        DrawArc(Vector2.Zero, _width * (.045f + _gather * .025f), 0, MathF.Tau, 26,
            new Color(.72f, 1.18f, 1.44f, alpha * .78f), Math.Max(1, _width * .007f), true);
    }

    private void DrawCell()
    {
        float local = LocalTravel(); if (local <= .001f) return;
        ResolveCellPose(local, out float alpha, out float spiral, out float close,
            out Vector2 body, out float wingOpen);
        // The shader owns the translucent curved wings and luminous body.
        // C# contributes only sparse frost threads that break up the outline.
        DrawCircle(body - Vector2.Up * _width * .030f, _width * .010f,
            new Color(1.05f, 1.38f, 1.52f, alpha * .70f));
        for (int side = -1; side <= 1; side += 2)
        {
            int featherCount = _prominence > .8f ? 5 : 3;
            for (int feather = 0; feather < featherCount; feather++)
            {
                float lane = (feather + 1f) / (featherCount + 1f);
                float flutter = MathF.Sin(_time * (7.4f + feather * .31f)
                    + side * feather * .83f + Hash(feather + 61) * MathF.Tau);
                Vector2 root = body + new Vector2(side * _width * (.035f + lane * .045f),
                    -_width * (.018f - lane * .012f));
                Vector2 tip = body + new Vector2(side * _width * (.10f + lane * .13f) * wingOpen,
                    _width * (-.08f + lane * .15f + flutter * .014f));
                DrawLine(root, tip, new Color(.72f, 1.24f, 1.50f,
                    alpha * (.25f + (1 - lane) * .26f)),
                    Math.Max(1, _width * (.0035f + (1 - lane) * .002f)), true);
            }
        }
        if (_contact)
        {
            for (int i = 0; i < 12; i++)
            {
                float angle = Hash(i + 101) * MathF.Tau;
                Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .65f);
                Vector2 p = axis * _width * (.08f + Hash(i + 121) * .28f)
                    + Vector2.Down * _width * _impact * (.05f + Hash(i + 141) * .24f);
                DrawLine(p, p + Vector2.Down * _width * .025f,
                    new Color(.68f, 1.18f, 1.46f, alpha * (1 - _impact)),
                    Math.Max(1, _width * .006f), true);
            }
        }
    }

    private void ResolveCellPose(float local, out float alpha, out float spiral, out float close,
        out Vector2 body, out float wingOpen)
    {
        alpha = local * (1 - _fade);
        spiral = local * MathF.Tau * .86f
            + _time * (2.55f + Hash(19) * .88f) + Hash(9) * MathF.Tau;
        close = _contact ? Smooth(Math.Clamp(_impact * 4f, 0, 1)) : 0;
        body = new Vector2(MathF.Cos(spiral) * _width * .13f * (1 - close),
            -_width * (.35f + .075f * MathF.Sin(spiral * 1.25f)) + _width * .18f * close);
        wingOpen = (1 - close) * (.76f + .24f * MathF.Sin(
            _time * (8.6f + Hash(27) * 2.2f) + Hash(37) * MathF.Tau));
    }

    private void UpdateApparitionFromSeek(float local)
    {
        if (_apparition == null) return;
        if (local <= .001f)
        {
            _apparition.Visible = false;
            return;
        }
        ResolveCellPose(local, out float alpha, out float spiral, out float close,
            out Vector2 body, out float wingOpen);
        if (alpha <= .001f)
        {
            _apparition.Visible = false;
            return;
        }
        UpdateApparition(body, spiral, wingOpen, alpha, close);
    }

    private void ConfigureApparition(Texture2D texture)
    {
        Vector2 size = texture.GetSize();
        float longest = Math.Max(1, Math.Max(size.X, size.Y));
        _apparitionScale = _width * .78f / longest;
        _apparition = new Sprite2D
        {
            Name = "FrostSpriteApparition",
            Texture = texture,
            Centered = true,
            ZIndex = 1,
            Visible = false
        };
        AddChild(_apparition);
    }

    private void UpdateApparition(Vector2 body, float spiral, float wingOpen, float alpha, float close)
    {
        if (_apparition == null) return;
        float flutter = .93f + wingOpen * .10f
            + MathF.Sin(_time * 9.2f + Hash(229) * MathF.Tau) * .035f * (1 - close);
        float closingWidth = Mathf.Lerp(1, .20f, close);
        _apparition.Position = body;
        _apparition.Rotation = MathF.Sin(spiral * .47f + Hash(233) * MathF.Tau) * .16f
            * (1 - close);
        _apparition.Scale = new Vector2(_apparitionScale * flutter * closingWidth,
            _apparitionScale * (2.02f - flutter) * (1 + close * .10f));
        _apparition.Modulate = new Color(.90f, 1.04f, 1.12f,
            Math.Clamp(alpha * (.91f - close * .16f), 0, 1));
        _apparition.Visible = true;
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * 1.35f, 0, 1);
        for (int i = -3; i <= 3; i++)
        {
            Vector2 root = _tangent * i * _width * .05f;
            Vector2 tip = root - _direction * _width * (.09f + Hash(i + 190) * .18f);
            DrawLine(root, tip, new Color(.66f, 1.20f, 1.48f, alpha), Math.Max(1, _width * .007f), true);
        }
    }

    private float LocalTravel() => !_released ? 0 : Smooth(Math.Clamp(
        (_travel - _delay) / Math.Max(.08f, 1 - _delay), 0, 1));
    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
    private float Hash(int salt)
    {
        uint value = (uint)(_seed * 101 + salt * 8209); value ^= value >> 16; value *= 0x7feb352d;
        value ^= value >> 15; return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleFrostSpriteCarrier : Node2D
{
    private float _width, _alpha;
    private ShaderMaterial _material;
    internal void Configure(float width, Color tint, int seed, ShaderMaterial material, float prominence)
    {
        _width = width; _material = material;
        material.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        material.SetShaderParameter("tile_scale", Math.Max(1, width));
        material.SetShaderParameter("prominence", prominence);
        material.SetShaderParameter("tint", new Vector3(Math.Max(tint.R, .38f),
            Math.Max(tint.G, .88f), Math.Max(tint.B, 1.0f)));
    }
    internal void Seek(float time, float formation, bool contact, float impact, float fade)
    {
        _alpha = formation * (1 - fade); _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("formation", formation);
        _material.SetShaderParameter("contact", contact ? impact : 0);
        _material.SetShaderParameter("dissipation", fade); QueueRedraw();
    }
    public override void _Draw()
    {
        if (_width <= 0 || _alpha <= .001f) return; float side = _width * .84f;
        var points = new[] { new Vector2(-side, _width * .34f), new Vector2(side, _width * .34f),
            new Vector2(side, -_width * 1.04f), new Vector2(-side, -_width * 1.04f) };
        var colors = new[] { Colors.White, Colors.White, Colors.White, Colors.White };
        var uvs = new[] { Vector2.Down, Vector2.One, Vector2.Right, Vector2.Zero };
        DrawPolygon(points, colors, uvs, null);
    }
}
