using System;
using Godot;

internal enum BattleTerraPulseEffectKind { Caster, Cell, Barrier, MarkedStatus }

// Draw-only earth strata around one committed ground-impact contact.
internal partial class BattleTerraPulseEffect : Node2D
{
    private BattleTerraPulseEffectKind _kind;
    private float _width, _time, _gather, _spread, _impact, _fade;
    private bool _released, _contact;
    private int _seed, _ringIndex, _maxRing;
    private Vector2 _radial;
    private ShaderMaterial _strataMaterial;

    internal int RingIndex => _ringIndex;
    internal bool UsesStrataMaterial => _strataMaterial != null;

    internal void Configure(BattleTerraPulseEffectKind kind, float width, Color tint,
        int seed, Vector2 radialDirection, int ringIndex = 0, int maxRing = 1,
        Vector2? mapOrigin = null, ShaderMaterial strataMaterial = null)
    {
        _kind = kind; _width = width; _seed = seed;
        _radial = radialDirection.LengthSquared() > .0001f
            ? radialDirection.Normalized() : Vector2.Right;
        _ringIndex = Math.Max(0, ringIndex); _maxRing = Math.Max(1, maxRing);
        _strataMaterial = strataMaterial;
        if (kind != BattleTerraPulseEffectKind.Cell || strataMaterial == null) return;
        float halfWidth = width * .48f, top = -width * .28f, bottom = width * .19f;
        AddChild(new Polygon2D
        {
            Name = "LitStrata",
            Polygon = new[] { new Vector2(-halfWidth, top), new Vector2(halfWidth, top),
                new Vector2(halfWidth, bottom), new Vector2(-halfWidth, bottom) },
            Color = Colors.White, Material = strataMaterial, ZIndex = -2,
        });
        strataMaterial.SetShaderParameter("seed", Hash(701) * 89f);
        strataMaterial.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
        strataMaterial.SetShaderParameter("radial_dir", _radial);
        strataMaterial.SetShaderParameter("map_origin", mapOrigin ?? Vector2.Zero);
        strataMaterial.SetShaderParameter("tile_scale", Math.Max(1, width));
    }

    internal void Seek(float time, float gather, bool released, float spread,
        bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _spread = spread;
        _contact = contact; _impact = impact; _fade = fade;
        if (_strataMaterial != null)
        {
            _strataMaterial.SetShaderParameter("elapsed", time);
            _strataMaterial.SetShaderParameter("formation", gather);
            _strataMaterial.SetShaderParameter("wave", LocalWave());
            _strataMaterial.SetShaderParameter("contact", contact ? impact : 0f);
            _strataMaterial.SetShaderParameter("dissipation", fade);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleTerraPulseEffectKind.Caster: DrawCaster(); break;
            case BattleTerraPulseEffectKind.Cell: DrawCell(); break;
            case BattleTerraPulseEffectKind.Barrier: DrawBarrier(); break;
            case BattleTerraPulseEffectKind.MarkedStatus: DrawMarkedStatus(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_radial.Y, _radial.X);
        float press = MathF.Sin(Math.Clamp(_gather * 1.15f, 0, 1) * MathF.PI);
        for (int layer = 0; layer < 5; layer++)
        {
            float y = _width * (.015f + layer * .012f);
            float span = _width * (.05f + layer * .024f) * (.65f + press * .35f);
            DrawLine(-tangent * span + Vector2.Down * y, tangent * span + Vector2.Down * y,
                new Color(.28f + layer * .055f, .17f + layer * .035f,
                    .09f + layer * .018f, alpha * (.32f + layer * .08f)),
                Math.Max(1, _width * (.008f - layer * .0006f)), true);
        }
        for (int crystal = 0; crystal < 4; crystal++)
            DrawCrystal(tangent * ((crystal - 1.5f) * _width * .035f)
                + _radial * _width * .025f,
                _width * (.035f + Hash(40 + crystal) * .045f) * press,
                alpha * .72f, crystal);
        DrawLine(-_radial * _width * .055f, _radial * _width * .085f,
            new Color(1.35f, .79f, .19f, alpha), Math.Max(1, _width * .009f), true);
    }

    private void DrawCell()
    {
        float wave = LocalWave(), alpha = wave * (1 - _fade);
        if (alpha <= .001f) return;
        Vector2 tangent = new(-_radial.Y, _radial.X);
        DrawFissures(tangent, alpha, wave);
        float flip = MathF.Sin(Math.Clamp(wave * 1.18f, 0, 1) * MathF.PI);
        int chipCount = 2 + (int)(Hash(181) * 3);
        for (int chip = 0; chip < chipCount; chip++) DrawRockChip(chip, tangent, flip, alpha);
        if (Hash(276) > .56f)
        {
            int crystalCount = Hash(277) > .79f ? 2 : 1;
            for (int crystal = 0; crystal < crystalCount; crystal++)
                DrawCrystal(tangent * (Hash(280 + crystal) - .5f) * _width * .42f
                    + _radial * (Hash(290 + crystal) - .5f) * _width * .15f
                    + Vector2.Down * _width * .015f,
                    _width * (.028f + Hash(300 + crystal) * .045f) * Smooth(wave),
                    alpha * (.36f + Hash(310 + crystal) * .30f), crystal);
        }
        DrawDustFront(tangent, alpha, wave);
    }

    private void DrawFissures(Vector2 tangent, float alpha, float wave)
    {
        float hot = Smooth(Math.Clamp(wave * 1.35f, 0, 1));
        int branchCount = 2 + (int)(Hash(132) * 3);
        Vector2 origin = tangent * (Hash(133) - .5f) * _width * .09f
            + _radial * (Hash(134) - .5f) * _width * .045f;
        for (int i = 0; i < branchCount; i++)
        {
            float angle = Hash(140 + i) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .48f);
            float length = _width * (.08f + Hash(145 + i) * .17f);
            Vector2 elbow = origin + axis * length * .48f
                + tangent * (Hash(150 + i) - .5f) * _width * .035f;
            Vector2 tip = origin + axis * length;
            var points = new[] { origin, elbow, tip };
            DrawPolyline(points, new Color(.18f, .08f, .025f, alpha * .92f),
                Math.Max(1.4f, _width * .012f), true);
            DrawPolyline(points, new Color(1.36f, .64f + hot * .32f, .08f,
                alpha * (.38f + hot * .34f)), Math.Max(.75f, _width * .004f), true);
            if (i < 2 && Hash(160 + i) > .42f)
            {
                Vector2 fork = elbow + axis.Rotated(Hash(165 + i) > .5f ? .72f : -.72f)
                    * length * (.24f + Hash(170 + i) * .17f);
                DrawLine(elbow, fork, new Color(.13f, .055f, .02f, alpha * .86f),
                    Math.Max(1.2f, _width * .009f), true);
                DrawLine(elbow, fork, new Color(1.22f, .59f, .10f, alpha * .48f),
                    Math.Max(.7f, _width * .0035f), true);
            }
        }
    }

    private void DrawRockChip(int i, Vector2 tangent, float flip, float alpha)
    {
        Vector2 center = tangent * (Hash(190 + i) - .5f) * _width * .68f
            + _radial * (Hash(200 + i) - .5f) * _width * .30f
            + Vector2.Up * _width * flip * (.02f + Hash(210 + i) * .12f);
        float size = _width * (.022f + Hash(220 + i) * .035f);
        Vector2 major = tangent.Rotated((Hash(230 + i) - .5f) * .8f);
        Vector2 minor = new Vector2(-major.Y, major.X) * (.18f + MathF.Abs(MathF.Cos(
            _time * (4.4f + i * .17f) + Hash(240 + i) * 5)) * .52f);
        DrawColoredPolygon(new[] { center - major * size, center + minor * size,
            center + major * size * .82f, center - minor * size * .78f },
            new Color(.48f, .30f, .16f, alpha * (.68f - _impact * .18f)));
        DrawLine(center - major * size, center + major * size * .82f,
            new Color(.80f, .54f, .28f, alpha * .56f), Math.Max(1, _width * .004f), true);
    }

    private void DrawCrystal(Vector2 basePoint, float height, float alpha, int index)
    {
        if (height <= .2f) return;
        float half = height * (.22f + Hash(330 + index) * .14f);
        Vector2 tip = basePoint + Vector2.Up * height;
        DrawColoredPolygon(new[] { basePoint - Vector2.Right * half, tip,
            basePoint + Vector2.Right * half }, new Color(.08f, .48f, .40f, alpha * .58f));
        DrawColoredPolygon(new[] { basePoint - Vector2.Right * half, tip, basePoint },
            new Color(.22f, 1.12f, .82f, alpha * .62f));
        DrawLine(tip, basePoint + Vector2.Right * half,
            new Color(.60f, 1.28f, 1.02f, alpha * .72f), Math.Max(1, _width * .004f), true);
    }

    private void DrawDustFront(Vector2 tangent, float alpha, float wave)
    {
        float life = _contact ? MathF.Sin(Math.Clamp(_impact * 1.35f, 0, 1) * MathF.PI)
            : MathF.Sin(Math.Clamp(wave, 0, 1) * MathF.PI) * .32f;
        for (int i = 0; i < 8 && life > .001f; i++)
        {
            Vector2 root = tangent * (Hash(390 + i) - .5f) * _width * .80f
                + _radial * _width * (.22f + life * .16f);
            float radius = _width * (.025f + Hash(400 + i) * .045f) * life;
            DrawSetTransform(root, 0, new Vector2(1.35f, .45f));
            DrawCircle(Vector2.Zero, radius, new Color(.60f, .45f, .30f, alpha * life * .16f));
            DrawSetTransform(Vector2.Zero);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * .68f, 0, 1);
        Vector2 tangent = new(-_radial.Y, _radial.X);
        for (int i = 0; i < 7; i++)
        {
            Vector2 root = tangent * (Hash(470 + i) - .5f) * _width * .42f;
            Vector2 tip = root - _radial * _width * (.09f + Hash(480 + i) * .19f)
                + Vector2.Up * _width * (.01f + Hash(490 + i) * .08f);
            DrawLine(root, tip, new Color(.98f, .58f, .16f, alpha * .72f),
                Math.Max(1, _width * .008f), true);
            DrawCircle(tip, Math.Max(1, _width * .012f),
                new Color(.35f, .91f, .72f, alpha * .54f));
        }
    }

    private void DrawMarkedStatus()
    {
        if (!_contact) return;
        float life = (1 - _fade) * Math.Clamp(1 - _impact * .62f, 0, 1);
        float pulse = .68f + .32f * MathF.Sin(_time * 9 + Hash(520));
        DrawSetTransform(Vector2.Zero, 0, new Vector2(1, .42f));
        DrawArc(Vector2.Zero, _width * (.13f + _impact * .035f), 0, MathF.Tau, 28,
            new Color(1.20f, .68f, .16f, life * pulse), Math.Max(1, _width * .008f), true);
        DrawSetTransform(Vector2.Zero);
        for (int i = 0; i < 3; i++)
            DrawLine(new Vector2((i - 1) * _width * .035f - _width * .016f, -_width * .12f),
                new Vector2((i - 1) * _width * .035f + _width * .012f, -_width * .20f),
                new Color(.32f, 1.08f, .82f, life * .72f), Math.Max(1, _width * .005f), true);
    }

    private float LocalWave()
    {
        if (!_released) return _ringIndex == 0 ? _gather * .16f : 0;
        return Smooth(Math.Clamp(_spread * (_maxRing + 1.28f) - _ringIndex + .50f, 0, 1));
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1); return value * value * (3 - 2 * value);
    }

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 53 + n * 7919); value ^= value >> 16;
        value *= 0x7feb352d; value ^= value >> 15; return (value & 0xffff) / 65535f;
    }
}
