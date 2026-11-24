using System;
using Godot;

internal enum BattleFaultLineEffectKind { Caster, Cell, Barrier }

// Draw-only fault compression, fissure light and debris. It visualizes one
// committed contact and never turns the decorative crack into terrain state.
internal partial class BattleFaultLineEffect : Node2D
{
    private BattleFaultLineEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction, _tangent;
    private Color _tint;
    private ShaderMaterial _fissureMaterial;

    internal void Configure(BattleFaultLineEffectKind kind, float width, Color tint,
        int seed, Vector2 direction, float delay = 0, ShaderMaterial fissureMaterial = null)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _delay = Math.Clamp(delay, 0, .72f);
        _direction = direction.LengthSquared() > .0001f ? direction.Normalized() : Vector2.Right;
        _tangent = new Vector2(-_direction.Y, _direction.X);
        _fissureMaterial = fissureMaterial;
        if (kind != BattleFaultLineEffectKind.Cell || fissureMaterial == null) return;

        float forward = width * .50f;
        float side = width * .34f;
        var glow = new Polygon2D
        {
            Name = "FaultGlow",
            Polygon = new[]
            {
                -_direction * forward - _tangent * side,
                _direction * forward - _tangent * side,
                _direction * forward + _tangent * side,
                -_direction * forward + _tangent * side,
            },
            Color = Colors.White,
            Material = fissureMaterial,
            ZIndex = -2,
        };
        AddChild(glow);
        fissureMaterial.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        fissureMaterial.SetShaderParameter("tile_scale", Math.Max(1, width));
        fissureMaterial.SetShaderParameter("fault_direction", _direction);
        fissureMaterial.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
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
        if (_fissureMaterial != null)
        {
            _fissureMaterial.SetShaderParameter("elapsed", time);
            _fissureMaterial.SetShaderParameter("compression", LocalTravel());
            _fissureMaterial.SetShaderParameter("contact", contact ? impact : 0f);
            _fissureMaterial.SetShaderParameter("dissipation", fade);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleFaultLineEffectKind.Caster: DrawCaster(); break;
            case BattleFaultLineEffectKind.Cell: DrawCell(); break;
            case BattleFaultLineEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        float press = MathF.Sin(Math.Clamp(_gather * 1.12f, 0, 1) * MathF.PI);
        for (int layer = 0; layer < 5; layer++)
        {
            float spread = _width * (.025f + layer * .025f) * (1 - press * .45f);
            float forward = (layer - 2) * _width * .013f;
            DrawLine(_direction * forward - _tangent * spread,
                _direction * forward + _tangent * spread,
                new Color(.36f + layer * .07f, .18f + layer * .045f,
                    .055f, alpha * (.32f + layer * .09f)),
                Math.Max(1, _width * (.007f - layer * .0006f)), true);
        }
        DrawLine(-_direction * _width * .045f, _direction * _width * .10f,
            new Color(1.42f, .72f, .12f, alpha), Math.Max(1, _width * .008f), true);
    }

    private void DrawCell()
    {
        float open = LocalTravel();
        if (open <= .001f) return;
        float alpha = open * (1 - _fade);
        DrawCompressedEarth(alpha, open);
        DrawFissure(alpha, open);
        DrawOffsetRock(alpha, open);
        if (_contact) DrawFallingDust(alpha);
    }

    private void DrawCompressedEarth(float alpha, float open)
    {
        float squeeze = MathF.Sin(Math.Min(1, open * 1.25f) * MathF.PI);
        for (int band = 0; band < 4; band++)
        {
            float side = (band - 1.5f) * _width * (.055f - squeeze * .018f);
            Vector2 begin = -_direction * _width * .42f + _tangent * side;
            Vector2 end = _direction * _width * .42f + _tangent * side;
            DrawLine(begin, end,
                new Color(.20f + band * .035f, .105f + band * .025f,
                    .035f, alpha * (.20f + squeeze * .18f)),
                Math.Max(1, _width * (.010f - band * .0012f)), true);
        }
    }

    private void DrawFissure(float alpha, float open)
    {
        var points = new Vector2[9];
        for (int i = 0; i < points.Length; i++)
        {
            float p = i / (points.Length - 1f);
            float sideways = (Hash(i + 30) - .5f) * _width * (.055f + open * .045f);
            points[i] = _direction * ((p - .5f) * _width * .92f) + _tangent * sideways;
        }
        DrawPolyline(points, new Color(1.18f, .34f, .015f, alpha * .14f),
            Math.Max(4, _width * .070f), true);
        DrawPolyline(points, new Color(1.42f, .52f, .035f, alpha * .24f),
            Math.Max(2.5f, _width * .034f), true);
        DrawPolyline(points, new Color(.055f, .025f, .012f, alpha * .98f),
            Math.Max(2, _width * .024f), true);
        DrawPolyline(points, new Color(1.48f, .59f, .055f, alpha * (.38f + open * .44f)),
            Math.Max(1.5f, _width * .011f), true);
        DrawPolyline(points, new Color(1.65f, 1.02f, .26f, alpha * .72f),
            Math.Max(.9f, _width * .0042f), true);
        for (int fork = 1; fork < points.Length - 1; fork += 2)
        {
            float side = Hash(fork + 80) < .5f ? -1 : 1;
            Vector2 branch = points[fork] + _tangent * side * _width * (.07f + Hash(fork + 90) * .13f)
                + _direction * (Hash(fork + 100) - .5f) * _width * .10f;
            DrawLine(points[fork], branch, new Color(.12f, .048f, .012f, alpha * .92f),
                Math.Max(1.2f, _width * .011f), true);
            DrawLine(points[fork], branch, new Color(1.30f, .48f, .06f, alpha * .55f),
                Math.Max(.9f, _width * .0055f), true);
            DrawCircle(points[fork], _width * (.018f + Hash(fork + 110) * .015f),
                new Color(1.42f, .68f, .10f, alpha * .12f));
        }
    }

    private void DrawOffsetRock(float alpha, float open)
    {
        int count = 5;
        for (int i = 0; i < count; i++)
        {
            float along = (Hash(i + 140) - .5f) * _width * .78f;
            float side = (Hash(i + 150) > .5f ? 1 : -1) * _width * (.07f + Hash(i + 160) * .15f);
            float lift = MathF.Sin(Math.Min(1, open * 1.15f) * MathF.PI)
                * _width * (.018f + Hash(i + 170) * .075f);
            Vector2 center = _direction * along + _tangent * side - Vector2.Up * lift;
            float major = _width * (.025f + Hash(i + 180) * .045f);
            Vector2 axis = (_direction + _tangent * (Hash(i + 190) - .5f) * .7f).Normalized();
            Vector2 normal = new(-axis.Y, axis.X);
            DrawColoredPolygon(new[]
            {
                center - axis * major - normal * major * .42f,
                center + axis * major * 1.10f - normal * major * .25f,
                center + axis * major * .72f + normal * major * .48f,
                center - axis * major * .62f + normal * major * .38f,
            }, new Color(.32f, .19f, .095f, alpha * .90f));
            DrawLine(center - axis * major, center + axis * major * 1.10f,
                new Color(.76f, .48f, .22f, alpha * .62f), Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawFallingDust(float alpha)
    {
        float fall = Smooth(_impact);
        float plume = MathF.Sin(Math.Min(1, fall * 1.35f) * MathF.PI);
        for (int i = 0; i < 10; i++)
        {
            float along = (Hash(i + 220) - .5f) * _width * .88f;
            float side = (Hash(i + 230) - .5f) * _width * .38f;
            Vector2 center = _direction * along + _tangent * side
                + Vector2.Down * _width * fall * (.015f + Hash(i + 240) * .05f);
            float radius = _width * (.012f + Hash(i + 250) * .026f) * plume;
            DrawSetTransform(center, 0, new Vector2(1.55f, .48f));
            DrawCircle(Vector2.Zero, radius,
                new Color(.58f, .37f, .18f, alpha * plume * (.18f + Hash(i + 260) * .15f)));
            DrawSetTransform(Vector2.Zero);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float strike = MathF.Sin(Math.Min(1, _impact * 1.3f) * MathF.PI);
        float alpha = strike * (1 - _fade);
        for (int i = 0; i < 8; i++)
        {
            Vector2 root = _tangent * (Hash(i + 300) - .5f) * _width * .42f;
            Vector2 rebound = (-_direction + _tangent * (Hash(i + 310) - .5f) * .9f).Normalized();
            Vector2 tip = root + rebound * _width * (.06f + Hash(i + 320) * .17f) * strike
                - Vector2.Up * _width * .04f * strike;
            DrawLine(root, tip, new Color(1.24f, .62f, .14f, alpha * .76f),
                Math.Max(1, _width * .006f), true);
        }
    }

    private float LocalTravel()
    {
        if (!_released) return 0;
        return Smooth(Math.Clamp((_travel - _delay) / Math.Max(.08f, 1 - _delay), 0, 1));
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 67 + n * 8179);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
