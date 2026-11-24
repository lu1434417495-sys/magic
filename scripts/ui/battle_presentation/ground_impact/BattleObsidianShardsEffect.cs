using System;
using Godot;

internal enum BattleObsidianShardsEffectKind { Caster, Cell, Barrier }

// Draw-only black-glass fragments. The player supplies one committed contact;
// the facets, grit and skid trails below never represent extra settlement.
internal partial class BattleObsidianShardsEffect : Node2D
{
    private BattleObsidianShardsEffectKind _kind;
    private float _width, _time, _gather, _sweep, _impact, _fade, _sweepDelay;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _castDirection, _groundDirection, _tangent;
    private Color _tint;
    private ShaderMaterial _surfaceMaterial;

    internal void Configure(BattleObsidianShardsEffectKind kind, float width, Color tint,
        int seed, Vector2 castDirection, float sweepDelay = 0,
        ShaderMaterial surfaceMaterial = null)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _sweepDelay = Math.Clamp(sweepDelay, 0, .64f);
        _castDirection = castDirection.LengthSquared() > .0001f
            ? castDirection.Normalized() : Vector2.Right;
        // castDirection already comes from projected battle-map ground positions.
        // Recompressing Y here would bend the sweep away from the map plane.
        _groundDirection = _castDirection;
        if (_groundDirection == Vector2.Zero) _groundDirection = Vector2.Right;
        _tangent = new Vector2(-_groundDirection.Y, _groundDirection.X);
        _surfaceMaterial = surfaceMaterial;
        if (_surfaceMaterial != null)
        {
            _surfaceMaterial.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
            _surfaceMaterial.SetShaderParameter("tile_scale", Math.Max(1, width));
            _surfaceMaterial.SetShaderParameter("sweep_dir", _groundDirection);
        }
    }

    internal void Seek(float time, float gather, bool released, float sweep,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _sweep = sweep;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        if (_surfaceMaterial != null)
        {
            _surfaceMaterial.SetShaderParameter("elapsed", time);
            _surfaceMaterial.SetShaderParameter("sweep_phase", sweep);
            _surfaceMaterial.SetShaderParameter("contact_phase", contact ? impact : 0);
            _surfaceMaterial.SetShaderParameter("dissipation", fade);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleObsidianShardsEffectKind.Caster: DrawCaster(); break;
            case BattleObsidianShardsEffectKind.Cell: DrawCell(); break;
            case BattleObsidianShardsEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        float radius = _width * (.035f + _gather * .06f);
        Vector2 center = _castDirection * radius * .32f;
        for (int i = 0; i < 7; i++)
        {
            float phase = _time * (1.25f + i * .04f) + Hash(i + 10) * MathF.Tau;
            Vector2 axis = new(MathF.Cos(phase), MathF.Sin(phase));
            Vector2 root = center + axis * radius * (.68f + Hash(i + 20) * .42f);
            Vector2 tip = root + axis * _width * (.018f + Hash(i + 30) * .018f);
            Vector2 side = new Vector2(-axis.Y, axis.X) * _width * .007f;
            DrawColoredPolygon(new[] { root - side, tip, root + side,
                root - axis * _width * .009f },
                new Color(.025f, .022f, .032f, alpha * .9f));
            DrawLine(root - side, tip,
                new Color(.82f, .91f, .98f, alpha * (.36f + Hash(i + 40) * .4f)),
                Math.Max(1, _width * .0025f), true);
        }
        Vector2[] sigil =
        {
            center - _castDirection * radius,
            center + _tangent * radius * .46f,
            center + _castDirection * radius * 1.24f,
            center - _tangent * radius * .46f,
        };
        DrawPolyline(sigil, new Color(_tint, alpha * .74f),
            Math.Max(1, _width * .004f), true);
    }

    private void DrawCell()
    {
        float alpha = 1 - _fade;
        float localSweep = LocalSweep();
        DrawGroundScars(alpha, localSweep);
        DrawDust(alpha, localSweep);
        if (_released && localSweep > .001f)
            DrawBladeSwarm(alpha, localSweep);
        if (_contact) DrawSettlingFragments(alpha);
    }

    private float LocalSweep()
    {
        if (!_released) return 0;
        return Smooth(Math.Clamp((_sweep - _sweepDelay) / Math.Max(.08f, 1 - _sweepDelay), 0, 1));
    }

    private void DrawGroundScars(float alpha, float localSweep)
    {
        float reveal = Math.Clamp(_gather * .62f + localSweep, 0, 1);
        if (reveal <= .001f) return;
        int scarCount = 2 + (int)(Hash(49) * 3);
        for (int i = 0; i < scarCount; i++)
        {
            float lane = (Hash(i + 50) - .5f) * _width * .58f;
            float length = _width * (.055f + Hash(i + 60) * .085f) * reveal;
            Vector2 center = _groundDirection * _width * (Hash(i + 65) - .5f) * .34f
                + _tangent * lane;
            Vector2 start = center - _groundDirection * length * .58f;
            Vector2 kink = center + _tangent * _width * (Hash(i + 70) - .5f) * .024f;
            Vector2 end = center + _groundDirection * length * .42f
                + _tangent * _width * (Hash(i + 75) - .5f) * .018f;
            DrawPolyline(new[] { start, kink, end },
                new Color(.08f, .055f, .045f, alpha * (.10f + localSweep * .16f)),
                Math.Max(.7f, _width * (.0015f + Hash(i + 80) * .0012f)), true);
            if (i == 0)
                DrawLine(kink, kink - _groundDirection * _width * .022f
                    + _tangent * _width * (Hash(i + 90) - .5f) * .038f,
                    new Color(.24f, .15f, .10f, alpha * .18f),
                    Math.Max(.65f, _width * .0014f), true);
        }
    }

    private void DrawDust(float alpha, float localSweep)
    {
        float burst = _contact ? MathF.Sin(Math.Min(1, _impact * 1.8f) * MathF.PI)
            : localSweep * (1 - localSweep) * 1.8f;
        if (burst <= .005f) return;
        for (int i = 0; i < 7; i++)
        {
            float lane = (Hash(i + 100) - .5f) * _width * .68f;
            float drift = burst * _width * (.055f + Hash(i + 110) * .13f);
            Vector2 center = _tangent * lane + _groundDirection * drift
                + Vector2.Up * _width * burst * (.015f + Hash(i + 120) * .035f);
            float longRadius = _width * burst * (.018f + Hash(i + 130) * .027f);
            float shortRadius = longRadius * (.24f + Hash(i + 140) * .22f);
            Vector2 forward = _groundDirection * longRadius;
            Vector2 side = _tangent * shortRadius;
            DrawColoredPolygon(new[]
            {
                center - forward - side * .35f,
                center - side,
                center + forward * 1.15f - side * .22f,
                center + forward * .72f + side,
                center - forward * .45f + side * .72f,
            }, new Color(.34f, .28f, .22f, alpha * burst * (.10f + Hash(i + 150) * .12f)));
        }
    }

    private void DrawBladeSwarm(float alpha, float localSweep)
    {
        int count = 3 + (int)(Hash(197) * 3);
        int[] order = { 0, 3, 1, 4, 2 };
        for (int slot = 0; slot < count; slot++)
        {
            int i = order[slot];
            float bladeDelay = slot * .038f + Hash(i + 195) * .024f;
            float growth = Sharp(Math.Clamp((localSweep - bladeDelay) / Math.Max(.08f, 1 - bladeDelay), 0, 1));
            if (growth <= .002f) continue;
            float lane = (Hash(i + 200) - .5f) * _width * .76f;
            float travel = _width * (-.34f + localSweep * .61f
                + (Hash(i + 210) - .5f) * .18f);
            Vector2 root = _groundDirection * travel + _tangent * lane;
            float length = _width * (.14f + Hash(i + 220) * .21f) * growth;
            float lift = _width * (.025f + Hash(i + 230) * .085f)
                * MathF.Sin(Math.Min(1, growth) * MathF.PI * .72f);
            float halfWidth = _width * (.035f + Hash(i + 240) * .055f) * growth;
            float lean = .70f + Hash(i + 250) * .42f;
            DrawBlade(i, root, length, lift, halfWidth, lean, alpha);
        }
    }

    private void DrawBlade(int index, Vector2 root, float length, float lift,
        float halfWidth, float lean, float alpha)
    {
        Vector2 bladeAxis = (_groundDirection * (.76f + Hash(index + 252) * .32f)
            + _tangent * (Hash(index + 254) - .5f) * .82f).Normalized();
        Vector2 groundTip = root + bladeAxis * length * lean;
        Vector2 flight = bladeAxis * length * lean + Vector2.Up * lift;
        Vector2 tip = root + flight;
        Vector2 normal = new Vector2(-flight.Y, flight.X).Normalized();
        Vector2 groundNormal = new Vector2(-bladeAxis.Y, bladeAxis.X);
        Vector2 shadowOffset = Vector2.Down * _width * .012f;
        for (int layer = 2; layer >= 0; layer--)
        {
            float spread = halfWidth * (1.25f + layer * .65f);
            DrawColoredPolygon(new[]
            {
                root - groundNormal * spread + shadowOffset,
                groundTip - groundNormal * spread * .34f + shadowOffset,
                groundTip + groundNormal * spread * .34f + shadowOffset,
                root + groundNormal * spread + shadowOffset,
            }, new Color(.018f, .014f, .014f, alpha * (.15f - layer * .035f)));
        }

        Vector2 baseLeft = root - normal * halfWidth * (.86f + Hash(index + 256) * .30f);
        Vector2 baseRight = root + normal * halfWidth * (.82f + Hash(index + 258) * .34f);
        Vector2 leftNotch = root + flight * (.45f + Hash(index + 260) * .10f)
            - normal * halfWidth * (.92f + Hash(index + 262) * .20f);
        Vector2 leftShoulder = root + flight * (.70f + Hash(index + 264) * .09f)
            - normal * halfWidth * (.42f + Hash(index + 266) * .18f);
        Vector2 rightShoulder = root + flight * (.67f + Hash(index + 268) * .10f)
            + normal * halfWidth * (.35f + Hash(index + 270) * .22f);
        Vector2 rightNotch = root + flight * (.38f + Hash(index + 272) * .13f)
            + normal * halfWidth * (.72f + Hash(index + 274) * .34f);
        Vector2 ridgeBase = root + normal * halfWidth * (Hash(index + 276) - .5f) * .16f;
        Vector2 ridgeMid = root + flight * (.53f + Hash(index + 278) * .08f)
            + normal * halfWidth * (Hash(index + 280) - .5f) * .18f;

        Color soot = new(.012f, .013f, .019f, alpha * .99f);
        Color smoke = new(.045f, .052f, .066f, alpha * .97f);
        Color glass = new(.09f, .105f, .125f, alpha * .95f);
        Color brown = new(.13f, .074f, .043f, alpha * .88f);
        Color cool = new(.12f, .16f, .19f, alpha * .88f);
        DrawPolygon(new[] { baseLeft, leftNotch, leftShoulder, tip, ridgeMid, ridgeBase },
            new[] { soot, smoke, glass, cool, smoke, soot });
        DrawPolygon(new[] { ridgeBase, ridgeMid, tip, rightShoulder, rightNotch, baseRight },
            new[] { soot, glass, new Color(.14f, .18f, .21f, alpha), brown, smoke, soot });
        DrawPolygon(new[] { leftNotch, ridgeMid, rightNotch, ridgeBase },
            new[] { smoke, new Color(.18f, .20f, .21f, alpha * .84f), brown, soot });

        float edge = Math.Max(.8f, _width * .0024f);
        float glint = .38f + .62f * MathF.Max(0,
            MathF.Sin(_time * 5.8f + Hash(index + 282) * MathF.Tau));
        DrawLine(leftShoulder, tip,
            new Color(.76f, .82f, .86f, alpha * (.24f + glint * .28f)), edge, true);
        DrawLine(tip, rightShoulder,
            new Color(_tint.Lightened(.34f), alpha * (.14f + glint * .20f)),
            Math.Max(.7f, edge * .68f), true);
        DrawLine(baseRight, rightNotch,
            new Color(.34f, .20f, .13f, alpha * .34f), Math.Max(.7f, edge * .58f), true);

        Vector2 shellCenter = root + flight * (.24f + Hash(index + 284) * .08f);
        float shellSide = Hash(index + 286) < .5f ? -1 : 1;
        for (int band = 0; band < 2; band++)
        {
            var shell = new Vector2[5];
            for (int point = 0; point < shell.Length; point++)
            {
                float t = point / (shell.Length - 1f);
                shell[point] = shellCenter + flight * (.05f + band * .055f + t * .16f)
                    + normal * shellSide * halfWidth * MathF.Sin(t * MathF.PI)
                        * (.28f + band * .18f);
            }
            DrawPolyline(shell, new Color(.48f, .50f, .50f,
                alpha * (.20f - band * .045f)), Math.Max(.65f, edge * .42f), true);
        }
        DrawLine(shellCenter, shellCenter + flight * .22f
                - normal * shellSide * halfWidth * .24f,
            new Color(.38f, .40f, .41f, alpha * .18f), Math.Max(.65f, edge * .38f), true);

        Vector2 inclusion = root.Lerp(tip, .40f + Hash(index + 300) * .28f);
        DrawLine(inclusion - normal * halfWidth * .18f,
            inclusion + normal * halfWidth * (.30f + Hash(index + 302) * .22f),
            new Color(.42f, .22f, .11f, alpha * .42f), Math.Max(.7f, edge * .55f), true);
    }

    private void DrawSettlingFragments(float alpha)
    {
        float scatter = Smooth(_impact);
        for (int i = 0; i < 7; i++)
        {
            float lane = (Hash(i + 320) - .5f) * _width * .78f;
            float forward = _width * scatter * (.08f + Hash(i + 330) * .28f);
            float hop = _width * MathF.Sin(scatter * MathF.PI) * (.018f + Hash(i + 340) * .08f);
            Vector2 center = _groundDirection * forward + _tangent * lane + Vector2.Up * hop;
            float size = _width * (.008f + Hash(i + 350) * .017f) * (1 - scatter * .24f);
            Vector2 axis = (_groundDirection + _tangent * (Hash(i + 360) - .5f)).Normalized();
            Vector2 side = new Vector2(-axis.Y, axis.X) * size;
            DrawColoredPolygon(new[]
            {
                center - axis * size - side * .34f,
                center + axis * size * 2.1f,
                center + side,
                center - axis * size * .42f + side * .38f,
            }, new Color(i % 4 == 0 ? .17f : .035f,
                i % 4 == 0 ? .11f : .04f, i % 4 == 0 ? .075f : .055f,
                alpha * (.64f - scatter * .18f)));
            if (i % 4 == 0)
                DrawLine(center, center + axis * size * 1.8f,
                    new Color(.66f, .70f, .72f, alpha * .34f),
                    Math.Max(.7f, _width * .0018f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = 1 - _fade;
        float scatter = Smooth(_impact);
        for (int i = 0; i < 10; i++)
        {
            float lane = (Hash(i + 400) - .5f) * _width * .42f;
            float rebound = _width * scatter * (.07f + Hash(i + 410) * .22f);
            Vector2 axis = (-_groundDirection + _tangent * (Hash(i + 420) - .5f) * .9f).Normalized();
            Vector2 center = _tangent * lane + axis * rebound
                + Vector2.Up * _width * MathF.Sin(scatter * MathF.PI) * (.02f + Hash(i + 430) * .07f);
            float size = _width * (.009f + Hash(i + 440) * .018f);
            Vector2 side = new Vector2(-axis.Y, axis.X) * size * .48f;
            DrawColoredPolygon(new[] { center - side, center + axis * size * 2.2f,
                center + side, center - axis * size * .4f },
                new Color(.025f, .025f, .04f, alpha * .84f));
            DrawLine(center - side, center + axis * size * 2.2f,
                new Color(_tint.Lightened(.50f), alpha * .75f),
                Math.Max(1, _width * .0026f), true);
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
        return 1 - MathF.Pow(1 - value, 4);
    }

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 43 + n * 8191);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
