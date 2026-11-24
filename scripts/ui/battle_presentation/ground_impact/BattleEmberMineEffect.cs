using System;
using Godot;

internal enum BattleEmberMineEffectKind { Caster, Cell, Barrier }

// A charcoal blister swells on committed ground, bursts once, and scatters
// sparks and smoke during recovery. It does not represent a waiting mine.
internal partial class BattleEmberMineEffect : Node2D
{
    private BattleEmberMineEffectKind _kind;
    private float _width, _time, _gather, _travel, _impact, _fade, _delay;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction, _tangent;
    private BattleEmberMineCarrier _carrier;

    internal void Configure(BattleEmberMineEffectKind kind, float width, Color tint,
        int seed, Vector2 direction, float delay = 0, ShaderMaterial emberMaterial = null)
    {
        _kind = kind; _width = width; _seed = seed; _delay = Math.Clamp(delay, 0, .72f);
        _direction = direction.LengthSquared() > .001f ? direction.Normalized() : Vector2.Right;
        _tangent = new(-_direction.Y, _direction.X);
        if (kind != BattleEmberMineEffectKind.Cell || emberMaterial == null) return;
        _carrier = new BattleEmberMineCarrier { Name = "EmberBlister", Material = emberMaterial };
        _carrier.Configure(width, tint, seed, emberMaterial);
        AddChild(_carrier);
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _time = time; _gather = gather; _released = released; _travel = travel;
        _contact = contact; _impact = impact; _fade = fade;
        _carrier?.Seek(time, LocalTravel(), contact, impact, fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        if (_kind == BattleEmberMineEffectKind.Caster) DrawCaster();
        else if (_kind == BattleEmberMineEffectKind.Cell) DrawCell();
        else DrawBarrier();
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        for (int i = 0; i < 9 && alpha > .001f; i++)
        {
            float angle = Hash(10 + i) * MathF.Tau;
            float orbit = _width * (.05f + Hash(20 + i) * .14f) * (1 - _gather * .62f);
            Vector2 p = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .52f) * orbit
                - Vector2.Up * _width * MathF.Sin((_time * 1.8f + Hash(30 + i)) * MathF.Tau) * .025f;
            DrawCircle(p, _width * (.006f + Hash(40 + i) * .010f),
                new Color(i % 3 == 0 ? 1.30f : .92f, i % 3 == 0 ? .72f : .16f,
                    .025f, alpha * (.48f + Hash(50 + i) * .40f)));
        }
        DrawArc(Vector2.Zero, _width * (.035f + _gather * .055f), 0, MathF.Tau, 28,
            new Color(1.20f, .28f, .025f, alpha * .58f), Math.Max(1, _width * .005f), true);
    }

    private void DrawCell()
    {
        float local = LocalTravel();
        if (local <= .001f) return;
        float alpha = local * (1 - _fade);
        float bulge = _contact ? 1 - Smooth(Math.Min(1, _impact * 1.8f))
            : .56f + local * .44f;
        DrawEmberBed(alpha, bulge);
        if (_contact)
        {
            DrawBurst(alpha);
        }
    }

    private void DrawEmberBed(float alpha, float bulge)
    {
        const int edgeCount = 14;
        var bed = new Vector2[edgeCount];
        float extent = _width * (.25f + bulge * .16f);
        for (int i = 0; i < edgeCount; i++)
        {
            float angle = i * MathF.Tau / edgeCount;
            float irregularity = .82f + Hash(70 + i) * .28f
                + MathF.Sin(angle * 3 + _seed * .17f) * .06f;
            bed[i] = new Vector2(MathF.Cos(angle) * extent * irregularity,
                MathF.Sin(angle) * extent * irregularity * .34f);
        }

        DrawColoredPolygon(bed, new Color(.045f, .014f, .008f, alpha * .22f));

        for (int chunk = 0; chunk < 6; chunk++)
        {
            float angle = Hash(100 + chunk) * MathF.Tau;
            Vector2 center = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .34f)
                * extent * (.18f + Hash(110 + chunk) * .72f);
            float rotation = angle + (Hash(120 + chunk) - .5f) * 1.2f;
            Vector2 longAxis = new Vector2(MathF.Cos(rotation), MathF.Sin(rotation) * .52f)
                * _width * (.035f + Hash(130 + chunk) * .048f);
            Vector2 shortAxis = new Vector2(-longAxis.Y, longAxis.X).Normalized()
                * _width * (.014f + Hash(140 + chunk) * .020f);
            var charcoal = new[]
            {
                center - longAxis - shortAxis,
                center + longAxis - shortAxis * .62f,
                center + longAxis * .72f + shortAxis,
                center - longAxis * .76f + shortAxis * .70f,
            };
            DrawColoredPolygon(charcoal, new Color(.095f, .033f, .018f, alpha * .56f));
            DrawLine(charcoal[2], charcoal[3], new Color(1.22f, .24f, .018f,
                alpha * (.34f + bulge * .34f)), Math.Max(1, _width * .004f), true);
        }

        for (int fissure = 0; fissure < 5; fissure++)
        {
            float angle = Hash(170 + fissure) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .34f);
            Vector2 bend = new(-axis.Y, axis.X);
            float reach = extent * (.42f + Hash(180 + fissure) * .50f);
            var points = new[]
            {
                axis * extent * .08f,
                axis * reach * .34f + bend * _width * (Hash(190 + fissure) - .5f) * .04f,
                axis * reach * .67f - bend * _width * (Hash(200 + fissure) - .5f) * .045f,
                axis * reach,
            };
            DrawPolyline(points, new Color(1.38f, .37f, .025f,
                alpha * (.42f + bulge * .36f)), Math.Max(1, _width * .005f), true);
            DrawPolyline(points, new Color(1.48f, .82f, .17f,
                alpha * (.18f + bulge * .24f)), Math.Max(.75f, _width * .002f), true);
        }
    }

    private void DrawBurst(float alpha)
    {
        float burst = Math.Max(0,
            MathF.Sin(Math.Min(1, _impact * 1.38f) * MathF.PI));
        for (int i = 0; i < 12; i++)
        {
            float angle = Hash(130 + i) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .55f);
            float distance = _width * Smooth(_impact) * (.12f + Hash(150 + i) * .38f);
            Vector2 p = axis * distance + Vector2.Up * _width
                * MathF.Sin(Math.Min(1, _impact) * MathF.PI) * (.03f + Hash(170 + i) * .22f);
            DrawLine(p - axis * _width * .05f, p,
                new Color(i % 4 == 0 ? 1.34f : .96f, i % 4 == 0 ? .88f : .20f,
                    .035f, alpha * burst * .82f), Math.Max(1, _width * .005f), true);
        }
        for (int smoke = 0; smoke < 5; smoke++)
        {
            Vector2 p = _tangent * (Hash(210 + smoke) - .5f) * _width * .38f
                + Vector2.Up * _width * Smooth(_impact) * (.08f + Hash(230 + smoke) * .30f);
            DrawSetTransform(p, 0, new Vector2(1.25f, .82f));
            float radius = _width * (.025f + Hash(250 + smoke) * .055f) * burst;
            if (radius > .001f)
                DrawCircle(Vector2.Zero, radius,
                    new Color(.16f, .10f, .09f, alpha * burst * .36f));
            DrawSetTransform(Vector2.Zero);
        }

        for (int chunk = 0; chunk < 7 && burst > .001f; chunk++)
        {
            float angle = Hash(410 + chunk) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .54f);
            Vector2 center = axis * _width * Smooth(_impact)
                * (.14f + Hash(420 + chunk) * .34f)
                + Vector2.Up * _width * burst * (.04f + Hash(430 + chunk) * .18f);
            float half = _width * (.010f + Hash(440 + chunk) * .020f) * burst;
            Vector2 along = axis.Normalized() * half * 1.55f;
            Vector2 across = new Vector2(-along.Y, along.X) * .52f;
            DrawColoredPolygon(new[]
            {
                center - along - across,
                center + along - across * .58f,
                center + along * .62f + across,
                center - along * .66f + across * .72f,
            }, new Color(.12f, .045f, .025f, alpha * burst * .86f));
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float burst = Math.Max(0,
            MathF.Sin(Math.Min(1, _impact * 1.30f) * MathF.PI)) * (1 - _fade);
        for (int i = 0; i < 9; i++)
        {
            Vector2 root = _tangent * (Hash(290 + i) - .5f) * _width * .44f;
            Vector2 p = root - _direction * _width * Smooth(_impact) * (.08f + Hash(310 + i) * .26f)
                + Vector2.Up * _width * burst * (.03f + Hash(330 + i) * .12f);
            DrawLine(root, p, new Color(1.20f, .26f, .02f, burst * .74f),
                Math.Max(1, _width * .006f), true);
        }
    }

    private float LocalTravel() => !_released ? 0 : Smooth(Math.Clamp(
        (_travel - _delay) / Math.Max(.08f, 1 - _delay), 0, 1));
    private static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
    private float Hash(int salt)
    {
        uint v = (uint)(_seed * 79 + salt * 8233); v ^= v >> 16; v *= 0x7feb352d; v ^= v >> 15;
        return (v & 0xffff) / 65535f;
    }
}

internal partial class BattleEmberMineCarrier : Node2D
{
    private float _width, _growth, _fade; private ShaderMaterial _material;
    internal void Configure(float width, Color tint, int seed, ShaderMaterial material)
    {
        _width = width; _material = material;
        material.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
        material.SetShaderParameter("tint", new Vector3(Math.Max(tint.R, .86f),
            Math.Max(tint.G, .16f), Math.Max(tint.B, .025f)));
    }
    internal void Seek(float time, float growth, bool contact, float impact, float fade)
    {
        _growth = growth; _fade = fade; _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("growth", growth);
        _material.SetShaderParameter("contact", contact ? impact : 0);
        _material.SetShaderParameter("detonated", contact ? 1f : 0f);
        _material.SetShaderParameter("dissipation", fade); QueueRedraw();
    }
    public override void _Draw()
    {
        float a = _growth * (1 - _fade); if (_width <= 0 || a <= .001f) return;
        float s = _width * .68f;
        var p = new[]
        {
            new Vector2(-s, -_width * .92f), new Vector2(s, -_width * .92f),
            new Vector2(s, _width * .18f), new Vector2(-s, _width * .18f),
        };
        var c = new Color(1, 1, 1, a); DrawPolygon(p, new[] { c, c, c, c },
            new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down }, null);
    }
}
