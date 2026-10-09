using System;
using Godot;

internal enum BattleArcNetEffectKind { Caster, Cell, Barrier }

// Draw-only electric lattice for one committed ground-impact contact. The
// frozen ground fact remains the only owner of range, targets and settlement.
internal partial class BattleArcNetEffect : Node2D
{
    private BattleArcNetEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction, _tangent;
    private Color _tint;
    private ShaderMaterial _netMaterial;

    internal void Configure(BattleArcNetEffectKind kind, float width, Color tint,
        int seed, Vector2 direction, float delay = 0, ShaderMaterial netMaterial = null)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _delay = Math.Clamp(delay, 0, .72f);
        _direction = direction.LengthSquared() > .0001f ? direction.Normalized() : Vector2.Right;
        _tangent = new Vector2(-_direction.Y, _direction.X);
        _netMaterial = netMaterial;
        if (kind != BattleArcNetEffectKind.Cell || netMaterial == null) return;

        float length = width * .48f;
        float halfSpan = width * .38f;
        var glow = new Polygon2D
        {
            Name = "ArcNetGlow",
            Polygon = new[]
            {
                -_direction * length - _tangent * halfSpan,
                _direction * length - _tangent * halfSpan,
                _direction * length + _tangent * halfSpan,
                -_direction * length + _tangent * halfSpan,
            },
            Color = Colors.White,
            Material = netMaterial,
            ZIndex = -1,
        };
        AddChild(glow);
        netMaterial.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        netMaterial.SetShaderParameter("tile_scale", Math.Max(1, width));
        netMaterial.SetShaderParameter("net_direction", _direction);
        netMaterial.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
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
        if (_netMaterial != null)
        {
            _netMaterial.SetShaderParameter("elapsed", time);
            _netMaterial.SetShaderParameter("formation", LocalTravel());
            _netMaterial.SetShaderParameter("contact", contact ? impact : 0f);
            _netMaterial.SetShaderParameter("dissipation", fade);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleArcNetEffectKind.Caster: DrawCaster(); break;
            case BattleArcNetEffectKind.Cell: DrawCell(); break;
            case BattleArcNetEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        float radius = _width * (.035f + _gather * .055f);
        for (int ring = 0; ring < 3; ring++)
        {
            float phase = _time * (4.8f + ring * .7f) + ring * 2.1f;
            Vector2 center = _direction * radius * .38f;
            DrawArc(center, radius * (1 + ring * .28f), phase, phase + MathF.PI * 1.42f,
                18, ring == 1
                    ? new Color(.24f, .78f, 1.45f, alpha * .72f)
                    : new Color(1.05f, .42f, 1.42f, alpha * .62f),
                Math.Max(1, _width * (.0035f + ring * .001f)), true);
        }
        for (int i = 0; i < 5; i++)
        {
            float side = (Hash(i + 11) - .5f) * _width * .12f;
            Vector2 start = _tangent * side - _direction * _width * .045f;
            Vector2 end = start + _direction * _width * (.09f + Hash(i + 17) * .08f)
                + _tangent * (Hash(i + 23) - .5f) * _width * .035f;
            DrawLine(start, end, new Color(.58f, .88f, 1.55f, alpha * .88f),
                Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawCell()
    {
        float weave = LocalTravel();
        if (weave <= .001f) return;
        float alpha = weave * (1 - _fade);
        float breakage = _contact ? Smooth(_impact) : 0;
        DrawWildArcs(alpha, breakage);
        int strandCount = 5;
        for (int strand = 0; strand < strandCount; strand++)
        {
            float lane = (strand - (strandCount - 1) * .5f) * _width * .11f;
            var points = new Vector2[7];
            for (int point = 0; point < points.Length; point++)
            {
                float p = point / (points.Length - 1f);
                float snap = breakage > .2f && point >= 3
                    ? (Hash(strand + 91) - .5f) * _width * breakage * .18f : 0;
                points[point] = _direction * ((p - .5f) * _width * .90f + snap)
                    + _tangent * (lane + MathF.Sin(p * MathF.Tau * 1.5f
                        + strand * 1.17f + _time * 8f) * _width * .022f);
            }
            Color strandColor = strand % 2 == 0
                ? new Color(.28f, .80f, 1.65f, alpha * (.82f - breakage * .38f))
                : new Color(1.08f, .38f, 1.45f, alpha * (.70f - breakage * .28f));
            DrawPolyline(points, strandColor, Math.Max(1, _width * .0065f), true);
            DrawPolyline(points, new Color(.88f, .98f, 1.55f,
                alpha * (.72f - breakage * .48f)), Math.Max(.7f, _width * .0023f), true);
        }
        for (int cross = 0; cross < 4; cross++)
        {
            float along = (cross - 1.5f) * _width * .22f;
            float sever = Math.Clamp((breakage - cross * .08f) * 1.4f, 0, 1);
            Vector2 center = _direction * along
                + _tangent * MathF.Sin(_time * 10.5f + cross * 1.7f) * _width * .018f;
            DrawLine(center - _tangent * _width * (.23f - sever * .07f),
                center + _tangent * _width * (.23f - sever * .07f),
                new Color(.45f, .92f, 1.52f, alpha * (.62f - sever * .31f)),
                Math.Max(1, _width * .0045f), true);
        }
        DrawPulseFragments(alpha, breakage);
    }

    private void DrawWildArcs(float alpha, float breakage)
    {
        for (int arc = 0; arc < 3; arc++)
        {
            var points = new Vector2[9];
            float lane = (arc - 1) * _width * .15f
                + (Hash(arc + 300) - .5f) * _width * .055f;
            for (int point = 0; point < points.Length; point++)
            {
                float p = point / (points.Length - 1f);
                float kink = (Hash(arc * 19 + point + 320) - .5f) * _width
                    * (.045f + (point % 2) * .025f);
                float wave = MathF.Sin(p * MathF.Tau * (1.15f + arc * .18f)
                    + _time * (8.6f + arc * 1.1f) + arc * 1.7f) * _width * .028f;
                float snap = breakage > .16f && point > 4
                    ? (Hash(arc + 370) - .5f) * _width * breakage * .24f : 0;
                points[point] = _direction * ((p - .5f) * _width * .94f + snap)
                    + _tangent * (lane + kink + wave);
            }
            float weight = _width * (.010f + arc * .0025f);
            DrawPolyline(points, new Color(.08f, .28f, 1.12f,
                alpha * (.22f - breakage * .08f)), Math.Max(2, weight * 2.7f), true);
            DrawPolyline(points, arc == 1
                    ? new Color(1.12f, .35f, 1.48f, alpha * (.82f - breakage * .30f))
                    : new Color(.24f, .76f, 1.62f, alpha * (.90f - breakage * .32f)),
                Math.Max(1.4f, weight), true);
            DrawPolyline(points, new Color(.84f, .98f, 1.58f,
                alpha * (.86f - breakage * .42f)), Math.Max(.8f, weight * .28f), true);
        }
    }

    private void DrawPulseFragments(float alpha, float breakage)
    {
        if (breakage <= .001f) return;
        float burst = MathF.Sin(Math.Min(1, breakage * 1.25f) * MathF.PI);
        for (int i = 0; i < 12; i++)
        {
            Vector2 axis = (_direction * (Hash(i + 130) - .5f)
                + _tangent * (Hash(i + 150) - .5f) * 1.4f).Normalized();
            Vector2 center = axis * _width * breakage * (.10f + Hash(i + 170) * .32f);
            float length = _width * (.012f + Hash(i + 190) * .035f) * burst;
            DrawLine(center - axis * length, center + axis * length,
                new Color(i % 3 == 0 ? 1.25f : .36f, .62f, 1.55f,
                    alpha * burst * (.48f + Hash(i + 210) * .42f)),
                Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float pulse = MathF.Sin(Math.Min(1, _impact * 1.25f) * MathF.PI);
        float alpha = pulse * (1 - _fade);
        for (int i = 0; i < 9; i++)
        {
            float lane = (Hash(i + 240) - .5f) * _width * .52f;
            Vector2 origin = _tangent * lane;
            Vector2 rebound = (-_direction + _tangent * (Hash(i + 250) - .5f)).Normalized();
            DrawLine(origin, origin + rebound * _width * (.05f + Hash(i + 260) * .15f) * pulse,
                new Color(.50f, .86f, 1.52f, alpha * .85f), Math.Max(1, _width * .005f), true);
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
        uint value = (uint)(_seed * 59 + n * 7919);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
