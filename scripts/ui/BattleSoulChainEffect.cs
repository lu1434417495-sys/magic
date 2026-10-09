using System;
using Godot;

internal enum BattleSoulChainEffectKind { Caster, Chain, Lock, Barrier }

// Dark-green soul fire gathers inward into intermittent chain links. At the
// committed contact the lock snaps shut once, then all links lift and unravel.
internal partial class BattleSoulChainEffect : Node2D
{
    private BattleSoulChainEffectKind _kind;
    private float _width, _length, _time, _gather, _travel, _impact, _fade;
    private bool _released, _contact;
    private int _seed, _linkIndex, _linkCount;
    private BattleSoulChainCarrier _carrier;

    internal void Configure(BattleSoulChainEffectKind kind, float width, float length,
        Color tint, int seed, int linkIndex, int linkCount, ShaderMaterial soulMaterial = null)
    {
        _kind = kind;
        _width = width;
        _length = Math.Max(length, width * .10f);
        _seed = seed;
        _linkIndex = linkIndex;
        _linkCount = Math.Max(1, linkCount);
        if (kind != BattleSoulChainEffectKind.Chain || soulMaterial == null) return;
        _carrier = new BattleSoulChainCarrier { Name = "SoulFlameRibbon", Material = soulMaterial };
        _carrier.Configure(_width, _length, tint, seed, linkIndex, _linkCount, soulMaterial);
        AddChild(_carrier);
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
        _carrier?.Seek(time, gather, released, travel, contact, impact, fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleSoulChainEffectKind.Caster: DrawCaster(); break;
            case BattleSoulChainEffectKind.Chain: DrawChain(); break;
            case BattleSoulChainEffectKind.Lock: DrawLock(); break;
            case BattleSoulChainEffectKind.Barrier: DrawBarrier(); break;
        }
    }

    private void DrawCaster()
    {
        float alpha = Smooth(_gather) * (1 - _fade);
        if (alpha <= .001f) return;
        for (int wisp = 0; wisp < 6; wisp++)
        {
            float phase = _time * (.8f + Hash(wisp + 11) * 1.1f) + wisp * 1.29f;
            var points = new Vector2[9];
            for (int point = 0; point < points.Length; point++)
            {
                float p = point / (points.Length - 1f);
                float side = MathF.Sin(phase + p * MathF.PI * 1.8f) * _width * .035f * p;
                points[point] = new Vector2(_width * (.05f + p * .20f), side - _width * p * .10f);
            }
            DrawPolyline(points, wisp % 3 == 0
                ? new Color(.42f, 1.10f, .67f, alpha * .48f)
                : new Color(.07f, .47f, .26f, alpha * .42f),
                Math.Max(1, _width * .005f), true);
        }
        DrawCircle(new Vector2(_width * .045f, -_width * .012f), _width * .017f,
            new Color(.73f, 1.26f, .86f, alpha * .86f));
    }

    private void DrawChain()
    {
        float formed = _released ? Smooth(_travel) : 0;
        float alpha = formed * (1 - _fade);
        if (alpha <= .001f) return;
        float rise = _contact ? Smooth(Math.Clamp(_impact * 1.7f, 0, 1)) : 0;
        float loosen = _contact ? Smooth(Math.Clamp((_impact - .18f) / .82f, 0, 1)) : 0;
        int linkCount = 4;
        for (int link = 0; link < linkCount; link++)
        {
            float p = (link + .5f) / linkCount;
            float stagger = (Hash(link + 37) - .5f) * _width * .030f;
            Vector2 center = new(Mathf.Lerp(-_length * .46f, _length * .46f, p),
                stagger - rise * _width * (.04f + Hash(link + 53) * .18f));
            float angle = (link % 2 == 0 ? .36f : -.36f) + loosen * (link - 1.5f) * .18f;
            float rx = _width * (.055f + Hash(link + 71) * .012f);
            float ry = _width * .026f;
            DrawBrokenLink(center, angle, rx, ry, alpha * (1 - loosen * .58f), link);
        }
        if (!_contact) return;
        for (int mote = 0; mote < 8; mote++)
        {
            float x = (Hash(mote + 101) - .5f) * _length;
            float lift = rise * _width * (.10f + Hash(mote + 119) * .36f);
            float side = (Hash(mote + 137) - .5f) * _width * .12f * rise;
            Vector2 center = new(x + side, -lift);
            DrawCircle(center, Math.Max(1, _width * (.003f + Hash(mote + 151) * .005f)),
                mote % 3 == 0 ? new Color(.70f, 1.22f, .82f, alpha * (1 - rise) * .78f)
                    : new Color(.08f, .55f, .30f, alpha * (1 - rise) * .66f));
        }
    }

    private void DrawBrokenLink(Vector2 center, float angle, float radiusX, float radiusY,
        float alpha, int salt)
    {
        const int pointsPerArc = 7;
        for (int arc = 0; arc < 2; arc++)
        {
            var points = new Vector2[pointsPerArc];
            float start = arc == 0 ? .20f : MathF.PI + .20f;
            for (int point = 0; point < points.Length; point++)
            {
                float t = point / (points.Length - 1f);
                float a = start + t * (MathF.PI - .40f);
                Vector2 local = new(MathF.Cos(a) * radiusX, MathF.Sin(a) * radiusY);
                points[point] = center + local.Rotated(angle);
            }
            DrawPolyline(points, new Color(.025f, .18f, .095f, alpha * .68f),
                Math.Max(2, _width * .016f), true);
            DrawPolyline(points, salt % 3 == 0
                ? new Color(.47f, 1.06f, .63f, alpha * .82f)
                : new Color(.10f, .62f, .34f, alpha * .76f),
                Math.Max(1, _width * .006f), true);
        }
    }

    private void DrawLock()
    {
        float arrive = _released ? Smooth(_travel) : 0;
        float snap = _contact ? MathF.Exp(-_impact * 10f) : 0;
        float rise = _contact ? Smooth(Math.Clamp(_impact * 1.8f, 0, 1)) : 0;
        float alpha = arrive * (1 - _fade) * (1 - rise * .68f);
        if (alpha <= .001f) return;
        Vector2 center = new(0, -_width * (.11f + rise * .22f));
        float half = _width * (.095f - rise * .025f);
        var shackle = new Vector2[9];
        for (int i = 0; i < shackle.Length; i++)
        {
            float angle = MathF.PI + i * MathF.PI / (shackle.Length - 1);
            shackle[i] = center + new Vector2(MathF.Cos(angle) * half,
                MathF.Sin(angle) * half * .72f);
        }
        DrawPolyline(shackle, new Color(.38f, 1.05f, .59f, alpha * (.58f + snap * .34f)),
            Math.Max(1, _width * .009f), true);
        var clasp = new[]
        {
            center + new Vector2(-half * .68f, 0), center + new Vector2(half * .68f, 0),
            center + new Vector2(half * .52f, half * .66f), center + new Vector2(-half * .52f, half * .66f),
        };
        DrawPolyline(clasp, new Color(.11f, .58f, .32f, alpha * .78f),
            Math.Max(1, _width * .010f), true);
        DrawCircle(center + new Vector2(0, half * .30f), _width * .010f,
            new Color(.76f, 1.31f, .90f, alpha * (.70f + snap * .30f)));
        DrawSoulFlames(center, alpha, rise);
    }

    private void DrawSoulFlames(Vector2 center, float alpha, float rise)
    {
        for (int flame = 0; flame < 5; flame++)
        {
            float side = (flame - 2) * _width * .035f;
            var points = new Vector2[7];
            for (int point = 0; point < points.Length; point++)
            {
                float p = point / (points.Length - 1f);
                points[point] = center + new Vector2(side * (1 - p)
                    + MathF.Sin(_time * 3.2f + flame + p * 4.3f) * _width * .012f,
                    -_width * p * (.09f + rise * .22f));
            }
            DrawPolyline(points, flame % 2 == 0
                ? new Color(.38f, 1.09f, .61f, alpha * .42f)
                : new Color(.04f, .42f, .22f, alpha * .38f),
                Math.Max(1, _width * .0045f), true);
        }
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp(1 - _impact * .68f, 0, 1);
        for (int link = 0; link < 5; link++)
        {
            Vector2 center = new(-_width * _impact * (.06f + link * .025f),
                (link - 2) * _width * .068f);
            DrawBrokenLink(center, link % 2 == 0 ? .45f : -.45f,
                _width * .050f, _width * .023f, alpha, link + 200);
        }
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private float Hash(int salt)
    {
        uint value = (uint)(_seed * 53 + salt * 7919);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}

internal partial class BattleSoulChainCarrier : Node2D
{
    private float _width, _length, _travel, _fade;
    private bool _released;
    private ShaderMaterial _material;

    internal void Configure(float width, float length, Color tint, int seed,
        int linkIndex, int linkCount, ShaderMaterial material)
    {
        _width = width;
        _length = length;
        _material = material;
        material.SetShaderParameter("seed", (float)(Math.Abs(seed) % 997));
        material.SetShaderParameter("link_index", (float)linkIndex);
        material.SetShaderParameter("link_count", (float)Math.Max(1, linkCount));
        material.SetShaderParameter("tint", new Vector3(
            Math.Max(tint.R, .10f), Math.Max(tint.G, .70f), Math.Max(tint.B, .32f)));
    }

    internal void Seek(float time, float gather, bool released, float travel,
        bool contact, float impact, float fade)
    {
        _released = released;
        _travel = travel;
        _fade = fade;
        _material.SetShaderParameter("elapsed", time);
        _material.SetShaderParameter("formation", gather);
        _material.SetShaderParameter("travel", travel);
        _material.SetShaderParameter("contact", contact ? impact : 0);
        _material.SetShaderParameter("dissipation", fade);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float visible = _released ? Smooth(_travel) : 0;
        float alpha = visible * (1 - _fade);
        if (_width <= 0 || alpha <= .001f) return;
        float halfHeight = _width * .34f;
        var vertices = new[]
        {
            new Vector2(-_length * .5f, -halfHeight), new Vector2(_length * .5f, -halfHeight),
            new Vector2(_length * .5f, halfHeight), new Vector2(-_length * .5f, halfHeight),
        };
        var color = new Color(1, 1, 1, alpha);
        DrawPolygon(vertices, new[] { color, color, color, color }, new[]
        {
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1),
        }, null);
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }
}
