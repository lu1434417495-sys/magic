using System;
using Godot;

internal enum BattleBallLightningEffectKind { Caster, Projectile, Cell, Barrier }

// Seekable electric decoration around one committed ground-impact contact.
// The irregular vortex and branching bolts avoid a flat ring or polygon read.
internal partial class BattleBallLightningEffect : Node2D
{
    private BattleBallLightningEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _flow;
    private float _intensity = 1;
    private BattleBallLightningPlasmaCarrier _plasma;

    internal void Configure(BattleBallLightningEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 castDirection, Vector2 mapOrigin,
        ShaderMaterial plasmaMaterial = null, float intensity = 1)
    {
        _kind = kind; _width = width; _seed = seed;
        _intensity = Math.Clamp(intensity, 0, 1);
        _flow = castDirection.LengthSquared() > .0001f
            ? castDirection.Normalized() : Vector2.Right;
        if (plasmaMaterial == null
            || kind is not (BattleBallLightningEffectKind.Projectile
                or BattleBallLightningEffectKind.Cell)) return;
        _plasma = new BattleBallLightningPlasmaCarrier
        {
            Name = kind == BattleBallLightningEffectKind.Projectile ? "PlasmaOrb" : "IonCloud",
            Material = plasmaMaterial, ZIndex = -1,
        };
        _plasma.Configure(kind, width, tileWidth, tint, seed, castDirection,
            mapOrigin, plasmaMaterial);
        AddChild(_plasma);
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _travel = travel;
        _contact = contact; _impact = impact; _fade = fade;
        _plasma?.Seek(time, gather, released, travel, contact, impact, fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleBallLightningEffectKind.Caster: DrawCaster(); break;
            case BattleBallLightningEffectKind.Projectile: DrawProjectile(); break;
            case BattleBallLightningEffectKind.Cell: DrawCell(); break;
            case BattleBallLightningEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        Vector2 tangent = new(-_flow.Y, _flow.X);
        float contraction = 1 - _gather * .67f;
        for (int strand = 0; strand < 9; strand++)
        {
            float phase = Hash(20 + strand) * MathF.Tau
                + _time * (strand % 2 == 0 ? 3.6f : -2.8f);
            Vector2 from = new Vector2(MathF.Cos(phase), MathF.Sin(phase))
                * _width * (.08f + Hash(40 + strand) * .12f) * contraction;
            Vector2 to = _flow * _width * .026f
                + tangent * (Hash(60 + strand) - .5f) * _width * .018f;
            DrawBolt(BuildFractal(from, to, 8, 80 + strand * 43,
                _width * (.014f + Hash(100 + strand) * .018f)),
                alpha * (.34f + Hash(120 + strand) * .45f), .0042f);
        }
        float breath = .84f + MathF.Sin(_time * 12.4f) * .12f;
        Glow(_flow * _width * .018f, _width * .040f * breath, alpha);
        DrawCircle(_flow * _width * .018f, _width * .012f * breath,
            new Color(.92f, 1.18f, 1.12f, alpha));
    }

    private void DrawProjectile()
    {
        if (!_released || _travel <= 0) return;
        if (_contact)
        {
            DrawCoreRupture();
            return;
        }
        float alpha = Smooth(Math.Min(1, _travel * 5)) * (1 - _fade);
        Vector2 tangent = new(-_flow.Y, _flow.X);
        int frame = (int)(_time * 18);
        for (int trail = 0; trail < 5; trail++)
        {
            float side = (Hash(180 + trail) - .5f) * _width * .075f;
            Vector2 from = -_flow * _width * (.018f + Hash(200 + trail) * .025f)
                + tangent * side;
            Vector2 to = -_flow * _width * (.20f + Hash(220 + trail) * .20f)
                + tangent * side * (.35f + Hash(240 + trail) * .50f);
            DrawBolt(BuildFractal(from, to, 8, 270 + trail * 67 + frame * 1103,
                _width * (.035f + Hash(300 + trail) * .040f)),
                alpha * (.33f + Hash(320 + trail) * .52f),
                trail == 0 ? .0062f : .0042f, .08f);
        }
        for (int spark = 0; spark < 8; spark++)
        {
            float phase = Hash(350 + spark) * MathF.Tau + _time * (5 + spark * .37f);
            Vector2 axis = new(MathF.Cos(phase), MathF.Sin(phase));
            Vector2 from = axis * _width * (.10f + Hash(380 + spark) * .055f);
            Vector2 to = from + axis.Rotated((Hash(410 + spark) - .5f) * .8f)
                * _width * (.025f + Hash(430 + spark) * .035f);
            DrawLine(from, to, new Color(.48f, 1.18f, 1.12f,
                alpha * (.36f + Hash(450 + spark) * .48f)),
                Math.Max(1, _width * .004f), true);
        }
    }

    private void DrawCoreRupture()
    {
        float life = Math.Clamp(1 - _impact, 0, 1) * (1 - _fade);
        if (life <= .001f) return;
        float flash = MathF.Exp(-_impact * 18);
        float radius = _width * (.34f + Smooth(Math.Min(1, _impact * 2.4f)) * .38f);
        for (int crack = 0; crack < 6; crack++)
        {
            float angle = Hash(470 + crack) * MathF.Tau
                + (crack % 2 == 0 ? 1 : -1) * _impact * .24f;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle));
            Vector2 start = axis * radius * (.18f + Hash(490 + crack) * .12f);
            Vector2 end = axis * radius * (.72f + Hash(510 + crack) * .38f);
            DrawBolt(BuildFractal(start, end, 8, 530 + crack * 61,
                _width * (.038f + Hash(550 + crack) * .028f)),
                life * (.34f + flash * .66f), crack < 2 ? .0068f : .0046f, .06f);
        }
        DrawSetTransform(Vector2.Zero, 0, new Vector2(1, .72f));
        for (int ring = 8; ring > 0; ring--)
            DrawCircle(Vector2.Zero, radius * ring / 8,
                new Color(.26f, .72f, 1.20f, life * flash * .026f));
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawCell()
    {
        float alpha = _contact ? (1 - _fade) * _intensity : 0;
        if (alpha <= .001f) return;
        if (_intensity >= .42f) DrawGroundReflection(alpha);
        float flash = MathF.Exp(-_impact * 12);
        float retract = Smooth(Math.Clamp((_impact - .16f) / .84f, 0, 1));
        int branchCount = _intensity >= .8f ? 5 : _intensity >= .3f ? 2 : 1;
        for (int branch = 0; branch < branchCount; branch++)
        {
            float angle = Hash(500 + branch) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .48f);
            Vector2 from = axis * _width * (.015f + Hash(520 + branch) * .045f);
            Vector2 fullEnd = axis * _width * (.26f + Hash(540 + branch) * .34f);
            Vector2 to = fullEnd.Lerp(from, retract);
            DrawBolt(BuildFractal(from, to, 8, 570 + branch * 47,
                _width * (.026f + Hash(590 + branch) * .035f)),
                alpha * (.28f + flash * .58f), .0048f, .12f);
        }
        int particleCount = _intensity >= .8f ? 7 : 2;
        for (int particle = 0; particle < particleCount; particle++)
        {
            float angle = Hash(620 + particle) * MathF.Tau;
            float scatter = Smooth(Math.Min(1, _impact * 1.65f));
            Vector2 center = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .42f)
                * _width * scatter * (.05f + Hash(650 + particle) * .27f)
                - new Vector2(0, MathF.Sin(scatter * MathF.PI) * _width
                    * (.02f + Hash(680 + particle) * .07f));
            DrawCircle(center, Math.Max(.7f, _width * (.004f + Hash(710 + particle) * .006f)),
                new Color(particle % 3 == 0 ? .92f : .18f, 1.12f,
                    particle % 3 == 0 ? 1.16f : .82f, alpha * (1 - scatter) * .84f));
        }
    }

    private void DrawGroundReflection(float alpha)
    {
        float flash = _contact ? MathF.Exp(-_impact * 13) : 0;
        var patch = new Vector2[20];
        for (int i = 0; i < patch.Length; i++)
        {
            float angle = i * MathF.Tau / patch.Length;
            float broken = .72f + Hash(740 + i) * .35f
                + MathF.Sin(angle * 5 - _time * 2.1f + _seed) * .06f;
            patch[i] = new Vector2(MathF.Cos(angle) * _width * .44f * broken,
                MathF.Sin(angle) * _width * .105f * broken);
        }
        DrawColoredPolygon(patch, new Color(.08f, .48f, 1.08f,
            alpha * (.075f + flash * .15f)));
        for (int crack = 0; crack < 5; crack++)
            DrawLine(patch[(crack * 4 + 1) % patch.Length] * .12f,
                patch[(crack * 4 + 3) % patch.Length] * .72f,
                new Color(.72f, .96f, 1.25f, alpha * (.11f + flash * .31f)),
                Math.Max(1, _width * .0027f), true);
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * .65f, 0, 1);
        Vector2 tangent = new(-_flow.Y, _flow.X);
        int frame = (int)(_time * 17);
        for (int i = 0; i < 8; i++)
        {
            Vector2 from = tangent * (Hash(800 + i) - .5f) * _width * .37f;
            Vector2 to = from - _flow * _width * (.11f + Hash(820 + i) * .25f)
                + tangent * (Hash(840 + i) - .5f) * _width * .09f;
            DrawBolt(BuildFractal(from, to, 8, 860 + i * 37 + frame * 733,
                _width * .025f), alpha * (.38f + Hash(880 + i) * .46f),
                .0045f, .10f);
        }
    }

    private void Glow(Vector2 center, float radius, float alpha)
    {
        DrawSetTransform(center, 0, new Vector2(1, .72f));
        for (int i = 9; i > 0; i--)
        {
            float t = i / 9f;
            DrawCircle(Vector2.Zero, radius * t, i > 4
                ? new Color(.24f, .06f, .56f, alpha * .065f)
                : new Color(.52f, 1.12f, 1.24f, alpha * .11f));
        }
        DrawSetTransform(Vector2.Zero);
    }

    private Vector2[] BuildFractal(Vector2 from, Vector2 to, int segments,
        int salt, float displacement)
    {
        var points = new Vector2[segments + 1]; points[0] = from; points[segments] = to;
        for (int span = segments, level = 0; span > 1; span /= 2, level++)
            for (int start = 0; start < segments; start += span)
            {
                int end = start + span, middle = start + span / 2;
                Vector2 segment = points[end] - points[start];
                Vector2 normal = segment.LengthSquared() > .0001f
                    ? new Vector2(-segment.Y, segment.X).Normalized() : Vector2.Right;
                points[middle] = points[start].Lerp(points[end], .5f) + normal
                    * (Hash(salt + level * 173 + middle * 47) * 2 - 1)
                    * displacement * MathF.Pow(.52f, level);
            }
        return points;
    }

    private void DrawBolt(Vector2[] points, float alpha, float thickness, float endScale = 1)
    {
        if (alpha <= .001f) return;
        DrawPolyline(points, new Color(.20f, .035f, .48f, alpha * .38f),
            Math.Max(3.4f, _width * thickness * 7.8f), true);
        DrawPolyline(points, new Color(.08f, .66f, 1.18f, alpha * .76f),
            Math.Max(1.8f, _width * thickness * 3.8f), true);
        for (int i = 0; i < points.Length - 1; i++)
            DrawLine(points[i], points[i + 1], new Color(.88f, 1.15f, 1.28f, alpha),
                Math.Max(1, _width * thickness * 1.18f
                    * Mathf.Lerp(1, endScale, i / Math.Max(1f, points.Length - 2))), true);
    }

    private static float Smooth(float v)
    { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }

    private float Hash(int n)
    {
        uint v = (uint)(_seed * 47 + n * 7919);
        v ^= v >> 16; v *= 0x7feb352d; v ^= v >> 15;
        return (v & 0xffff) / 65535f;
    }
}

internal partial class BattleBallLightningPlasmaCarrier : Node2D
{
    private BattleBallLightningEffectKind _kind;
    private float _width, _gather, _travel, _fade;
    private bool _released, _contact;
    private ShaderMaterial _material;
    private Vector2[] _polygon;

    internal void Configure(BattleBallLightningEffectKind kind, float width, float tileWidth,
        Color tint, int seed, Vector2 flow, Vector2 mapOrigin, ShaderMaterial material)
    {
        _kind = kind; _width = width; _material = material;
        Vector4 rect = kind == BattleBallLightningEffectKind.Projectile
            ? new Vector4(-width * .92f, -width * .92f, width * 1.84f, width * 1.84f)
            : new Vector4(-width * .55f, -width * .35f, width * 1.10f, width * .48f);
        _polygon = new[] { new Vector2(rect.X, rect.Y + rect.W),
            new Vector2(rect.X + rect.Z, rect.Y + rect.W),
            new Vector2(rect.X + rect.Z, rect.Y), new Vector2(rect.X, rect.Y) };
        material.SetShaderParameter("effect_mode",
            kind == BattleBallLightningEffectKind.Projectile ? 1f : 0f);
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("tile_scale", Math.Max(1, tileWidth));
        material.SetShaderParameter("map_origin", mapOrigin);
        material.SetShaderParameter("flow_bias", flow);
        material.SetShaderParameter("carrier_rect", rect);
        material.SetShaderParameter("tint", new Vector3(
            Math.Max(tint.R, .72f), Math.Max(tint.G, .96f), Math.Max(tint.B, .93f)));
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _gather = gather; _released = released; _travel = travel; _fade = fade;
        _contact = contact;
        _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("formation", gather);
        _material.SetShaderParameter("travel", travel);
        _material.SetShaderParameter("contact", contact ? Math.Clamp(impact * 2.2f, 0, 1) : 0);
        _material.SetShaderParameter("contact_flash", contact ? MathF.Exp(-impact * 12f) : 0);
        _material.SetShaderParameter("dissipation", fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_polygon == null || _width <= 0) return;
        float alpha = _kind == BattleBallLightningEffectKind.Projectile
            ? (_released ? Smooth(Math.Min(1, _travel * 5)) : 0)
            : (_contact ? 1 : 0);
        alpha *= 1 - _fade;
        if (alpha > .001f) DrawPolygon(_polygon, new[] { new Color(1, 1, 1, alpha) });
    }

    private static float Smooth(float v)
    { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
}
