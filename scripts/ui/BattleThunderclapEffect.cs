using System;
using Godot;

internal enum BattleThunderclapEffectKind { Caster, GroundCore, Cell, Barrier, ShockedStatus }

// Draw-only, seekable thunderhead decoration around one committed ground contact.
internal partial class BattleThunderclapEffect : Node2D
{
    private BattleThunderclapEffectKind _kind;
    private float _width, _time, _charge, _descent, _impact, _fade;
    private bool _released, _contact;
    private int _seed, _ringIndex, _maxRing;
    private Vector2 _direction;
    private Color _tint;
    private ShaderMaterial _cloudMaterial;

    internal bool UsesCloudMaterial => _cloudMaterial != null;

    internal void Configure(BattleThunderclapEffectKind kind, float width, Color tint,
        int seed, Vector2 direction, Vector2? mapOrigin = null,
        ShaderMaterial cloudMaterial = null, int ringIndex = 0, int maxRing = 1)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _direction = direction.LengthSquared() > .0001f ? direction.Normalized() : Vector2.Right;
        _ringIndex = Math.Max(0, ringIndex);
        _maxRing = Math.Max(1, maxRing);
        _cloudMaterial = cloudMaterial;
        if (kind != BattleThunderclapEffectKind.Cell || cloudMaterial == null) return;
        var cloud = new Polygon2D
        {
            Name = "PressureCloud",
            Polygon = new[]
            {
                new Vector2(-width * .49f, -width * .24f),
                new Vector2(width * .49f, -width * .24f),
                new Vector2(width * .49f, width * .20f),
                new Vector2(-width * .49f, width * .20f),
            },
            Color = Colors.White,
            Material = cloudMaterial,
            ZIndex = -1,
        };
        AddChild(cloud);
        cloudMaterial.SetShaderParameter("seed", Hash(701) * 97f);
        cloudMaterial.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
        cloudMaterial.SetShaderParameter("flow_dir", _direction);
        cloudMaterial.SetShaderParameter("map_origin", mapOrigin ?? Vector2.Zero);
        cloudMaterial.SetShaderParameter("tile_scale", Math.Max(1, width));
    }

    internal void Seek(float time, float charge, bool released, float descent,
        bool contact, float impact, float fade)
    {
        _time = time; _charge = charge; _released = released; _descent = descent;
        _contact = contact; _impact = impact; _fade = fade;
        if (_cloudMaterial != null)
        {
            _cloudMaterial.SetShaderParameter("elapsed", time);
            _cloudMaterial.SetShaderParameter("formation", charge);
            _cloudMaterial.SetShaderParameter("descent", descent);
            _cloudMaterial.SetShaderParameter("shell", LocalShell());
            _cloudMaterial.SetShaderParameter("contact", contact ? impact : 0f);
            _cloudMaterial.SetShaderParameter("dissipation", fade);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleThunderclapEffectKind.Caster: DrawCaster(); break;
            case BattleThunderclapEffectKind.GroundCore: DrawGroundCore(); break;
            case BattleThunderclapEffectKind.Cell: DrawCell(); break;
            case BattleThunderclapEffectKind.Barrier: DrawBarrier(); break;
            case BattleThunderclapEffectKind.ShockedStatus: DrawShocked(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = _charge * (1 - _fade);
        Vector2 tangent = new(-_direction.Y, _direction.X);
        for (int i = 0; i < 13; i++)
        {
            float angle = Hash(20 + i) * MathF.Tau + _time * (i % 2 == 0 ? 3.2f : -2.5f);
            Vector2 from = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .62f)
                * _width * (.045f + Hash(40 + i) * .10f) * (1 - _charge * .42f);
            Vector2 to = tangent * (Hash(60 + i) - .5f) * _width * .035f;
            DrawBolt(from, to, 4, 80 + i * 31, alpha * .55f, .006f);
        }
        Glow(Vector2.Zero, _width * (.035f + _charge * .055f), alpha);
    }

    private void DrawGroundCore()
    {
        if (!_released && _charge <= .001f) return;
        float collapse = _charge * (1 - _charge);
        float expansion = Smooth(_descent);
        float flash = _contact ? MathF.Exp(-_impact * 18) : 0;
        float pressurePulse = _contact
            ? MathF.Exp(-_impact * 22)
            : MathF.Exp(-MathF.Pow((_descent - .78f) * 3.5f, 2));
        float alpha = (collapse * .24f + pressurePulse + flash * .45f) * (1 - _fade);
        float radius = _width * (.08f + expansion * .58f);

        DrawSetTransform(Vector2.Zero, 0, new Vector2(1, .30f));
        for (int layer = 12; layer > 0; layer--)
        {
            float t = layer / 12f;
            float edge = 1 - MathF.Abs(t - .76f);
            DrawCircle(Vector2.Zero, radius * t,
                new Color(.82f, .90f, .98f, alpha * (.010f + edge * .018f)));
        }
        DrawArc(Vector2.Zero, radius, 0, MathF.Tau, 44,
            new Color(.93f, .97f, 1.04f, alpha * (.34f + flash * .24f)),
            Math.Max(.9f, _width * .006f), true);
        DrawSetTransform(Vector2.Zero);

        if (!_contact) return;
        for (int i = 0; i < 14; i++)
        {
            float angle = Hash(610 + i) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .30f);
            float travel = Smooth(Math.Min(1, _impact * 2.5f));
            Vector2 center = axis * _width * travel * (.18f + Hash(630 + i) * .42f);
            float size = Math.Max(.7f, _width * (.006f + Hash(650 + i) * .009f));
            Color dust = i % 4 == 0
                ? new Color(.66f, .72f, .79f, alpha * (1 - travel) * .46f)
                : new Color(.34f, .35f, .39f, alpha * (1 - travel) * .48f);
            DrawCircle(center, size, dust);
        }
    }

    private void DrawCell()
    {
        float shell = LocalShell();
        float residue = _contact ? MathF.Exp(-_impact * 10) * .18f
            : Smooth(_descent) * .16f;
        float alpha = (_released ? Math.Max(shell, residue) : _charge * .025f) * (1 - _fade);
        if (alpha <= .001f) return;
        float flash = _contact ? MathF.Exp(-_impact * 15) : 0;
        Vector2 tangent = new(-_direction.Y, _direction.X);

        // These clipped tangential fragments support the single core pressure
        // shell; they stay low and brief instead of becoming one thundercloud
        // or vertical lightning trunk per affected cell.
        for (int i = 0; i < 3; i++)
        {
            Vector2 patch = new((Hash(230 + i) - .5f) * _width * .54f,
                (Hash(250 + i) - .5f) * _width * .09f);
            Glow(patch, _width * (.030f + Hash(270 + i) * .038f),
                alpha * (.08f + flash * .22f));
        }
        if (_contact)
        {
            int crackCount = _ringIndex <= 1 && Hash(281) > .46f ? 2 : 0;
            for (int crack = 0; crack < crackCount; crack++)
            {
                float side = (Hash(286 + crack) - .5f) * .70f;
                Vector2 from = tangent * side * _width * .18f;
                Vector2 to = from + _direction * _width * (.13f + Hash(298 + crack) * .16f)
                    + tangent * _width * (Hash(306 + crack) - .5f) * .16f;
                DrawGroundCrack(from, to, 5, 320 + crack * 37,
                    alpha * (.30f + flash * .44f));
            }
            for (int i = 0; i < 7; i++)
            {
                float a = Hash(310 + i) * MathF.Tau;
                float travel = Smooth(Math.Min(1, _impact * 1.8f));
                Vector2 p = new Vector2(MathF.Cos(a), MathF.Sin(a) * .34f) * _width
                    * travel * (.06f + Hash(330 + i) * .24f);
                DrawCircle(p, Math.Max(.7f, _width * .006f),
                    new Color(.45f, .49f, .56f, alpha * (1 - travel) * .62f));
            }
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact, 0, 1);
        Vector2 tangent = new(-_direction.Y, _direction.X);
        for (int i = 0; i < 6; i++)
        {
            Vector2 from = tangent * (Hash(400 + i) - .5f) * _width * .35f;
            DrawBolt(from, from - _direction * _width * (.12f + Hash(420 + i) * .18f),
                4, 450 + i * 29, alpha * .62f, .005f);
        }
    }

    private void DrawShocked()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (.45f + .55f * MathF.Pow(MathF.Abs(MathF.Sin(_time * 25)), 5));
        for (int i = 0; i < 5; i++)
        {
            float a = Hash(500 + i) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(a), MathF.Sin(a));
            DrawBolt(axis * _width * .07f, axis * _width * (.18f + Hash(520 + i) * .08f),
                4, 550 + i * 37, alpha * .7f, .004f);
        }
    }

    private void Glow(Vector2 center, float radius, float alpha)
    {
        DrawSetTransform(center, 0, new Vector2(1, .34f));
        for (int i = 9; i > 0; i--)
        {
            float t = i / 9f;
            Color c = i > 4 ? new Color(.10f, .38f, 1.15f, alpha * .06f)
                : new Color(.78f, .96f, 1.25f, alpha * .11f);
            DrawCircle(Vector2.Zero, radius * t, c);
        }
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawBolt(Vector2 from, Vector2 to, int segments, int salt,
        float alpha, float thickness)
    {
        var points = new Vector2[segments + 1];
        Vector2 axis = to - from;
        Vector2 normal = axis.LengthSquared() > .001f
            ? new Vector2(-axis.Y, axis.X).Normalized() : Vector2.Right;
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float envelope = MathF.Sin(t * MathF.PI);
            points[i] = from.Lerp(to, t) + normal * (Hash(salt + i * 17) - .5f)
                * _width * .15f * envelope;
        }
        DrawPolyline(points, new Color(.18f, .07f, .78f, alpha * .30f),
            Math.Max(4, _width * thickness * 7), true);
        DrawPolyline(points, new Color(.26f, .58f, 1.25f, alpha * .78f),
            Math.Max(2, _width * thickness * 3.5f), true);
        DrawPolyline(points, new Color(.94f, 1.05f, 1.25f, alpha),
            Math.Max(1.1f, _width * thickness), true);
    }

    private void DrawGroundCrack(Vector2 from, Vector2 to, int segments, int salt,
        float alpha)
    {
        var points = new Vector2[segments + 1];
        Vector2 axis = to - from;
        Vector2 normal = axis.LengthSquared() > .001f
            ? new Vector2(-axis.Y, axis.X).Normalized() : Vector2.Right;
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            points[i] = from.Lerp(to, t) + normal * (Hash(salt + i * 17) - .5f)
                * _width * .055f * MathF.Sin(t * MathF.PI);
        }
        DrawPolyline(points, new Color(.16f, .18f, .23f, alpha * .58f),
            Math.Max(1.3f, _width * .008f), true);
        DrawPolyline(points, new Color(.86f, .91f, .96f, alpha * .64f),
            Math.Max(.55f, _width * .0026f), true);
    }

    private static float Smooth(float value)
    { value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value); }

    private float LocalShell()
    {
        if (!_released) return 0;
        float leadingEdge = _descent * _maxRing;
        float distance = Math.Abs(leadingEdge - _ringIndex);
        float front = 1 - Smooth(Math.Clamp(distance / .82f, 0, 1));
        return _contact ? front * MathF.Exp(-_impact * 24) : front;
    }

    private float Hash(int n)
    {
        uint v = (uint)(_seed * 47 + n * 7919); v ^= v >> 16; v *= 0x7feb352d; v ^= v >> 15;
        return (v & 0xffff) / 65535f;
    }
}
