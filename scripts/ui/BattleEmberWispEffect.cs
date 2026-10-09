using System;
using Godot;

internal enum BattleEmberWispEffectKind { Caster, Cell, Barrier }

internal partial class BattleEmberWispEffect : Node2D
{
    private BattleEmberWispEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay, _prominence;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction, _tangent;
    private BattleEmberWispCarrier _carrier;
    private Sprite2D _apparition;
    private float _apparitionScale;

    internal void Configure(BattleEmberWispEffectKind kind, float width, Color tint, int seed,
        Vector2 direction, float delay = 0, ShaderMaterial material = null, float prominence = 0,
        Texture2D apparitionTexture = null)
    {
        _kind = kind; _width = width; _seed = seed; _delay = Math.Clamp(delay, 0, .68f);
        _prominence = Math.Clamp(prominence, 0, 1);
        _direction = direction.LengthSquared() > .001f ? direction.Normalized() : Vector2.Right;
        _tangent = new(-_direction.Y, _direction.X);
        if (kind != BattleEmberWispEffectKind.Cell || material == null) return;
        _carrier = new BattleEmberWispCarrier { Name = "EmberWispMaterial", Material = material };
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
        if (_kind == BattleEmberWispEffectKind.Caster) DrawCaster();
        else if (_kind == BattleEmberWispEffectKind.Cell) DrawCell();
        else DrawBarrier();
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade); if (alpha <= .001f) return;
        for (int i = 0; i < 8; i++)
        {
            float phase = (_time * .48f + Hash(i + 11)) % 1f;
            float angle = Hash(i + 31) * MathF.Tau + _time * 1.1f;
            Vector2 p = new(MathF.Cos(angle), MathF.Sin(angle) * .48f);
            p *= _width * (.04f + phase * .12f) * (1 - _gather * .55f);
            DrawCircle(p, _width * (.005f + Hash(i + 51) * .009f),
                new Color(1.34f, .48f + Hash(i + 71) * .34f, .04f, alpha * (1 - phase) * .78f));
        }
        DrawCircle(Vector2.Zero, _width * (.018f + _gather * .024f),
            new Color(1.42f, .84f, .18f, alpha * .88f));
    }

    private void DrawCell()
    {
        float local = LocalTravel(); if (local <= .001f) return;
        ResolveCellPose(local, out float alpha, out float dive, out float loop,
            out Vector2 head, out Vector2 velocity);
        // The material owns the layered flame body and curled tail. These
        // irregular motes keep only a small amount of crisp local detail.
        DrawCircle(head - Vector2.Up * _width * .018f, _width * .012f,
            new Color(1.55f, 1.18f, .48f, alpha * .72f));
        Vector2 normal = new(-velocity.Y, velocity.X);
        int moteCount = _prominence > .8f ? 7 : 4;
        for (int i = 0; i < moteCount; i++)
        {
            float t = (i + 1) / 8f;
            float drift = MathF.Sin(loop + i * 1.71f + _time * (.56f + i * .03f));
            Vector2 point = head - velocity * _width * (.07f + t * .25f)
                + normal * drift * _width * (.018f + t * .035f);
            float radius = _width * (.0035f + Hash(i + 79) * .005f) * (1 - t * .58f);
            DrawCircle(point, radius * 2.4f,
                new Color(1.30f, .30f, .025f, alpha * (1 - t) * .10f));
            DrawCircle(point, radius,
                new Color(1.48f, .65f + Hash(i + 91) * .24f, .06f,
                    alpha * (1 - t) * .58f));
        }
        if (_contact)
        {
            float burst = MathF.Exp(-_impact * 7f);
            int sparkCount = _prominence > .8f ? 13 : 6;
            for (int i = 0; i < sparkCount; i++)
            {
                float angle = Hash(i + 101) * MathF.Tau;
                Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .58f);
                Vector2 p = axis * _width * _impact * (.12f + Hash(i + 121) * .34f);
                DrawLine(p, p - axis * _width * .045f, new Color(1.42f, .62f, .08f,
                    alpha * burst), Math.Max(1, _width * .008f), true);
            }
        }
    }

    private void ResolveCellPose(float local, out float alpha, out float dive, out float loop,
        out Vector2 head, out Vector2 velocity)
    {
        alpha = local * (1 - _fade);
        dive = _contact ? Smooth(Math.Clamp(_impact * 3.4f, 0, 1)) : 0;
        loop = local * MathF.Tau * .72f
            + _time * (3.45f + Hash(17) * 1.15f) + Hash(5) * MathF.Tau;
        head = new Vector2(MathF.Cos(loop) * _width * .16f * (1 - dive),
            -_width * (.34f - .09f * MathF.Sin(loop * 1.6f)) + _width * .34f * dive);
        velocity = new Vector2(-MathF.Sin(loop), -.72f * MathF.Cos(loop * 1.6f)).Normalized();
    }

    private void UpdateApparitionFromSeek(float local)
    {
        if (_apparition == null) return;
        if (local <= .001f)
        {
            _apparition.Visible = false;
            return;
        }
        ResolveCellPose(local, out float alpha, out float dive, out _, out Vector2 head,
            out Vector2 velocity);
        if (alpha <= .001f)
        {
            _apparition.Visible = false;
            return;
        }
        UpdateApparition(head, velocity, alpha, dive);
    }

    private void ConfigureApparition(Texture2D texture)
    {
        Vector2 size = texture.GetSize();
        float longest = Math.Max(1, Math.Max(size.X, size.Y));
        _apparitionScale = _width * .80f / longest;
        _apparition = new Sprite2D
        {
            Name = "EmberWispApparition",
            Texture = texture,
            Centered = true,
            Offset = new Vector2(-size.X * .20f, size.Y * .08f),
            ZIndex = 1,
            Visible = false
        };
        AddChild(_apparition);
    }

    private void UpdateApparition(Vector2 head, Vector2 velocity, float alpha, float dive)
    {
        if (_apparition == null) return;
        float pulse = .96f + MathF.Sin(_time * 7.1f + Hash(211) * MathF.Tau) * .045f;
        float impactCurl = 1 - dive * .18f;
        float travelRotation = velocity.Angle() + .72f
            + MathF.Sin(_time * 3.7f + Hash(223) * MathF.Tau) * .055f;
        _apparition.Position = head;
        _apparition.Rotation = Mathf.LerpAngle(travelRotation, -.15f, dive);
        _apparition.Scale = new Vector2(_apparitionScale * pulse * impactCurl,
            _apparitionScale * (2 - pulse) * (1 + dive * .08f));
        _apparition.Modulate = new Color(1.08f, .96f, .82f,
            Math.Clamp(alpha * (.94f - dive * .22f), 0, 1));
        _apparition.Visible = true;
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * 1.4f, 0, 1);
        for (int i = -3; i <= 3; i++)
        {
            Vector2 root = _tangent * i * _width * .05f;
            Vector2 tip = root - _direction * _width * (.10f + Hash(i + 190) * .22f);
            DrawLine(root, tip, new Color(1.42f, .46f, .04f, alpha), Math.Max(1, _width * .008f), true);
        }
    }

    private float LocalTravel() => !_released ? 0 : Smooth(Math.Clamp(
        (_travel - _delay) / Math.Max(.08f, 1 - _delay), 0, 1));
    private static float Smooth(float value) { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }
    private float Hash(int salt)
    {
        uint value = (uint)(_seed * 97 + salt * 8191); value ^= value >> 16; value *= 0x7feb352d;
        value ^= value >> 15; return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleEmberWispCarrier : Node2D
{
    private float _width, _alpha;
    private ShaderMaterial _material;
    internal void Configure(float width, Color tint, int seed, ShaderMaterial material, float prominence)
    {
        _width = width; _material = material;
        material.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        material.SetShaderParameter("tile_scale", Math.Max(1, width));
        material.SetShaderParameter("prominence", prominence);
        material.SetShaderParameter("tint", new Vector3(Math.Max(tint.R, .96f),
            Math.Max(tint.G, .32f), Math.Max(tint.B, .035f)));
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
        if (_width <= 0 || _alpha <= .001f) return; float side = _width * .82f;
        var points = new[] { new Vector2(-side, _width * .34f), new Vector2(side, _width * .34f),
            new Vector2(side, -_width * 1.02f), new Vector2(-side, -_width * 1.02f) };
        var colors = new[] { Colors.White, Colors.White, Colors.White, Colors.White };
        var uvs = new[] { Vector2.Down, Vector2.One, Vector2.Right, Vector2.Zero };
        DrawPolygon(points, colors, uvs, null);
    }
}
