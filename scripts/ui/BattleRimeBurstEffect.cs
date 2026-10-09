using System;
using Godot;

internal enum BattleRimeBurstEffectKind { Caster, Cell, Barrier }

// Draw-only ground fog and frost. The player drives every visual through the
// single committed ground-impact contact; decorative curls never imply hits.
internal partial class BattleRimeBurstEffect : Node2D
{
    private BattleRimeBurstEffectKind _kind;
    private float _width, _time, _gather, _surge, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _castDirection;
    private Color _tint;
    private Polygon2D _fog;
    private ShaderMaterial _fogMaterial;

    internal void Configure(BattleRimeBurstEffectKind kind, float width, Color tint,
        int seed, Vector2 castDirection, ShaderMaterial fogMaterial = null)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _castDirection = castDirection.LengthSquared() > .0001f
            ? castDirection.Normalized() : Vector2.Right;
        _fogMaterial = fogMaterial;
        if (kind == BattleRimeBurstEffectKind.Cell && fogMaterial != null)
        {
            float halfWidth = width * .76f;
            float top = -width * .44f;
            float bottom = width * .07f;
            _fog = new Polygon2D
            {
                Name = "FogVolume",
                Polygon = new[]
                {
                    new Vector2(-halfWidth, top), new Vector2(halfWidth, top),
                    new Vector2(halfWidth, bottom), new Vector2(-halfWidth, bottom),
                },
                UV = new[]
                {
                    Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down,
                },
                Color = Colors.White,
                Material = fogMaterial,
                ZIndex = 1,
            };
            AddChild(_fog);
            fogMaterial.SetShaderParameter("seed", Hash(603) * 97.0f);
            fogMaterial.SetShaderParameter("fog_rect",
                new Vector4(-halfWidth, top, halfWidth * 2, bottom - top));
            fogMaterial.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
            fogMaterial.SetShaderParameter("flow_bias", _castDirection);
        }
    }

    internal void Seek(float time, float gather, bool released, float surge,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _surge = surge;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        if (_fogMaterial != null)
        {
            _fogMaterial.SetShaderParameter("elapsed", time);
            _fogMaterial.SetShaderParameter("formation", gather);
            _fogMaterial.SetShaderParameter("expansion", released ? surge : 0f);
            _fogMaterial.SetShaderParameter("contact", contact ? impact : 0f);
            _fogMaterial.SetShaderParameter("dissipation", fade);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleRimeBurstEffectKind.Caster: DrawCaster(); break;
            case BattleRimeBurstEffectKind.Cell: DrawCell(); break;
            case BattleRimeBurstEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_castDirection.Y, _castDirection.X);
        float reach = _width * (.075f + _gather * .065f);
        for (int i = 0; i < 7; i++)
        {
            float phase = Hash(i + 11) * MathF.Tau + _time * (i % 2 == 0 ? 1.7f : -1.25f);
            Vector2 axis = new(MathF.Cos(phase), MathF.Sin(phase));
            Vector2 center = axis * reach * (.6f + Hash(i + 23) * .65f);
            float length = _width * (.018f + Hash(i + 37) * .025f);
            DrawLine(center - axis * length, center + axis * length,
                new Color(.76f, .96f, 1.06f, alpha * (.48f + Hash(i + 47) * .3f)),
                Math.Max(1, _width * .0045f), true);
        }
        Vector2 tip = _castDirection * reach * 1.12f;
        Vector2[] wisp =
        {
            -_castDirection * reach * .8f,
            tangent * reach * .34f,
            tip,
            -tangent * reach * .34f,
        };
        DrawColoredPolygon(wisp, new Color(_tint, alpha * .12f));
        DrawPolyline(wisp, new Color(.83f, .98f, 1.05f, alpha * .66f),
            Math.Max(1, _width * .004f), true);
    }

    private void DrawCell()
    {
        float alpha = 1 - _fade;
        float frostReveal = _released ? Smooth(_surge) : _gather * .26f;
        if (frostReveal > .001f) DrawFrostPatches(frostReveal, alpha);
        if (frostReveal > .001f) DrawFrostBranches(frostReveal, alpha);
        if (_released) DrawGroundWisps(alpha);
        if (_contact) DrawIceGrit(alpha);
    }

    private void DrawFrostPatches(float reveal, float alpha)
    {
        for (int patch = 0; patch < 7; patch++)
        {
            float angle = Hash(patch + 510) * MathF.Tau;
            float distance = _width * (.035f + Hash(patch + 522) * .22f) * reveal;
            Vector2 center = new(MathF.Cos(angle) * distance,
                MathF.Sin(angle) * distance * .43f);
            float radiusX = _width * (.055f + Hash(patch + 534) * .075f) * reveal;
            float radiusY = radiusX * (.22f + Hash(patch + 546) * .17f);
            var points = new Vector2[12];
            for (int i = 0; i < points.Length; i++)
            {
                float phase = i * MathF.Tau / points.Length;
                float rough = .78f + Hash(patch * 17 + i + 558) * .38f;
                points[i] = center + new Vector2(MathF.Cos(phase) * radiusX * rough,
                    MathF.Sin(phase) * radiusY * rough);
            }
            DrawColoredPolygon(points, new Color(.61f, .83f, .90f,
                alpha * reveal * (.06f + Hash(patch + 590) * .08f)));
            DrawPolyline(points, new Color(.78f, .94f, 1.0f,
                alpha * reveal * (.08f + Hash(patch + 602) * .07f)),
                Math.Max(1, _width * .0024f), true);
        }
    }

    private void DrawFrostBranches(float reveal, float alpha)
    {
        for (int arm = 0; arm < 5; arm++)
        {
            float angle = Hash(arm + 70) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .46f);
            Vector2 normal = new Vector2(-axis.Y, axis.X).Normalized();
            float length = _width * (.12f + Hash(arm + 82) * .24f) * reveal;
            Vector2 root = axis * _width * (.015f + Hash(arm + 91) * .035f);
            Vector2 elbow = root + axis * length * (.43f + Hash(arm + 103) * .16f)
                + normal * _width * (Hash(arm + 111) - .5f) * .045f;
            Vector2 tip = root + axis * length
                + normal * _width * (Hash(arm + 123) - .5f) * .035f;
            float armAlpha = alpha * reveal * (.12f + Hash(arm + 132) * .16f);
            DrawPolyline(new[] { root, elbow, tip },
                new Color(.63f, .91f, 1.03f, armAlpha),
                Math.Max(1, _width * .0028f), true);
            float along = .52f + (Hash(arm * 3 + 145) - .5f) * .10f;
            Vector2 stem = elbow.Lerp(tip, along);
            float side = arm % 2 == 0 ? 1 : -1;
            Vector2 twig = (axis + normal * side * (.65f + Hash(arm + 157) * .35f))
                .Normalized() * length * (.15f + Hash(arm * 5 + 169) * .08f);
            DrawLine(stem, stem + twig, new Color(.76f, .96f, 1.06f, armAlpha * .62f),
                Math.Max(1, _width * .0022f), true);
        }
    }

    private void DrawGroundWisps(float alpha)
    {
        float expand = Sharp(_surge);
        float tail = _contact ? Math.Clamp(1 - _impact * .78f, 0, 1) : 1;
        for (int i = 0; i < 6; i++)
        {
            float side = i % 2 == 0 ? 1 : -1;
            float y = -_width * (.015f + i * .012f);
            float startX = side * _width * (.025f + Hash(i + 210) * .055f);
            float reach = _width * (.12f + Hash(i + 220) * .22f) * expand;
            float curl = MathF.Sin(_time * (1.8f + i * .13f) + Hash(i + 230) * MathF.Tau);
            Vector2[] points = new Vector2[8];
            for (int p = 0; p < points.Length; p++)
            {
                float t = p / (points.Length - 1f);
                points[p] = new Vector2(startX + side * reach * t,
                    y - _width * (.018f + Hash(i + 240) * .018f)
                    * MathF.Sin(t * MathF.PI) * (curl * .35f + .65f));
            }
            DrawPolyline(points, new Color(.70f, .92f, 1.0f,
                alpha * tail * (.10f + Hash(i + 250) * .10f)),
                Math.Max(1, _width * (.008f + Hash(i + 260) * .006f)), true);
        }
    }

    private void DrawIceGrit(float alpha)
    {
        float scatter = Smooth(_impact);
        for (int i = 0; i < 14; i++)
        {
            float angle = Hash(i + 300) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .48f);
            Vector2 center = axis * _width * (.08f + Hash(i + 312) * .27f) * scatter
                - new Vector2(0, _width * MathF.Sin(scatter * MathF.PI) * (.015f + Hash(i + 324) * .045f));
            float size = _width * (.007f + Hash(i + 336) * .014f) * (1 - scatter * .28f);
            Vector2 tangent = new(-axis.Y, axis.X);
            DrawColoredPolygon(new[]
            {
                center - axis * size, center + tangent * size * .55f,
                center + axis * size * 1.45f, center - tangent * size * .4f,
            }, new Color(i % 3 == 0 ? .91f : .58f, .94f, 1.04f,
                alpha * (.62f - scatter * .19f)));
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = 1 - _fade;
        float spread = _width * (.05f + Smooth(_impact) * .27f);
        for (int i = 0; i < 8; i++)
        {
            float angle = Hash(i + 400) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .52f);
            Vector2 normal = new Vector2(-axis.Y, axis.X).Normalized();
            Vector2 root = axis * _width * .018f;
            Vector2 elbow = axis * spread * .55f + normal * _width * (Hash(i + 411) - .5f) * .045f;
            Vector2 tip = axis * spread * (1.0f + Hash(i + 423) * .45f);
            DrawPolyline(new[] { root, elbow, tip },
                new Color(i % 3 == 0 ? .91f : _tint.R, .95f, 1.04f, alpha * .7f),
                Math.Max(1, _width * .005f), true);
        }
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private static float Sharp(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return 1 - MathF.Pow(1 - value, 3);
    }

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 43 + n * 7919);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
