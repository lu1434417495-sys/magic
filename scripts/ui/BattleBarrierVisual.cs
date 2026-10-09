using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Draw-only field geometry. Every base edge comes from the detached covered cells;
// membrane depth follows that edge, so foreground terrain and units still occlude it.
internal sealed partial class BattleBarrierVisual : Node2D
{
    private sealed record Edge(Vector2 A, Vector2 B, int Depth);
    private sealed class Pulse
    {
        internal BattleBarrierPresentation Fact;
        internal Vector2 Point;
        internal double At;
        internal bool Switched;
    }
    private readonly List<Edge> _edges = new();
    private readonly List<BattleBarrierVisualSlice> _slices = new();
    private readonly List<Pulse> _pulses = new();
    private readonly Vector2[] _quad = new Vector2[4];
    private readonly Vector2[] _triangle = new Vector2[3];
    private readonly Color[] _triangleColor = new Color[1];
    private BattleBarrierVisualSlice _crown;
    private IBattlePresentationStage _stage;
    private Vector2 _center;
    private float _tile, _radius, _radiusY, _height;
    private int _leftEdge, _rightEdge;
    private double _clock;
    internal BattleBarrierVisualSnapshot Snapshot { get; private set; }
    internal float Reveal { get; set; } = 1;
    internal float Opacity { get; set; } = 1;
    internal float DecorationStrength { get; set; } = 1;
    internal int RemainingLayers => Snapshot?.ActiveLayerCount ?? 0;
    internal StringName OuterLayerId => Snapshot?.OuterLayer?.LayerId ?? "";
    internal int ContactCount { get; private set; }

    internal static Color LayerColor(int order) => order switch
    {
        1 => new("ff637f"), 2 => new("ffae56"), 3 => new("ffe66c"),
        4 => new("59e7a8"), 5 => new("65ceff"), 6 => new("9c92ff"),
        7 => new("eb9cff"), _ => new("c4def9")
    };

    internal void Configure(IBattlePresentationStage stage, BattleBarrierVisualSnapshot snapshot)
    {
        _stage = stage; Snapshot = snapshot; _tile = stage.PresentationTileWidth;
        _pulses.Clear();
        _center = stage.PresentationGroundPosition(snapshot.Anchor, snapshot.AnchorHeight);
        var cells = snapshot.Cells.ToDictionary(cell => cell.Coord);
        Vector2I[] steps = { Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left };
        Vector2[] corners = { new(-.5f, -.5f), new(.5f, -.5f), new(.5f, .5f), new(-.5f, .5f) };
        _edges.Clear();
        foreach (var cell in snapshot.Cells)
            for (int side = 0; side < 4; side++)
            {
                if (cells.ContainsKey(cell.Coord + steps[side])) continue;
                Vector2 a = stage.PresentationGroundPosition((Vector2)cell.Coord + corners[side], cell.Height);
                Vector2 b = stage.PresentationGroundPosition((Vector2)cell.Coord + corners[(side + 1) % 4], cell.Height);
                _edges.Add(new(a, b, stage.PresentationDepth(cell.Coord)));
            }
        _edges.Sort((a, b) => MathF.Atan2((a.A + a.B).Y * .5f - _center.Y,
            (a.A + a.B).X * .5f - _center.X).CompareTo(MathF.Atan2((b.A + b.B).Y * .5f - _center.Y,
            (b.A + b.B).X * .5f - _center.X)));
        _radius = Math.Max(_tile * .7f, _edges.SelectMany(edge => new[] { edge.A, edge.B })
            .Select(point => MathF.Abs(point.X - _center.X)).DefaultIfEmpty(_tile).Max());
        _radiusY = _radius * .50f;
        _height = Math.Max(_tile * 1.05f, _radius * 1.08f);
        _leftEdge = _edges.FindIndex(edge => edge.A.X == _edges.Min(value => value.A.X));
        _rightEdge = _edges.FindIndex(edge => edge.A.X == _edges.Max(value => value.A.X));
        foreach (var slice in _slices) { RemoveChild(slice); slice.Free(); }
        _slices.Clear();
        for (int i = 0; i < _edges.Count; i++)
        {
            var ground = new BattleBarrierVisualSlice { OwnerVisual = this, Slice = i, Ground = true,
                ZAsRelative = false, ZIndex = _edges[i].Depth - 2 };
            var membrane = new BattleBarrierVisualSlice { OwnerVisual = this, Slice = i,
                ZAsRelative = false, ZIndex = _edges[i].Depth + 1 };
            AddChild(ground); AddChild(membrane); _slices.Add(ground); _slices.Add(membrane);
        }
        if (_crown == null)
        {
            _crown = new BattleBarrierVisualSlice { OwnerVisual = this, Slice = -1,
                ZAsRelative = false, ZIndex = 4092 };
            AddChild(_crown);
        }
        Redraw();
    }

    internal void Contact(BattleBarrierPresentation fact, Vector2? point = null)
    {
        if (fact == null) return;
        Snapshot = fact.Before ?? fact.After;
        _pulses.Add(new() { Fact = fact, At = _clock,
            Point = point ?? _stage.PresentationGroundPosition(fact.ContactCoord, fact.ContactHeight)
                + (fact.IsGroundContact ? Vector2.Zero : _stage.PresentationGroundBias)
                - new Vector2(0, fact.IsGroundContact ? 0 : _tile * .28f) });
        ContactCount++;
        Reveal = 1; Opacity = 1; Redraw();
    }

    internal void Advance(double delta)
    {
        _clock += Math.Clamp(delta, 0, .05);
        foreach (var pulse in _pulses)
            if (!pulse.Switched && _clock - pulse.At >= .22)
            { pulse.Switched = true; Snapshot = pulse.Fact.After ?? pulse.Fact.Before; }
        _pulses.RemoveAll(pulse => _clock - pulse.At > .85);
        Redraw();
    }

    private void Redraw()
    {
        foreach (var slice in _slices) slice.QueueRedraw();
        _crown?.QueueRedraw();
    }

    private Vector2 Dome(Vector2 edge, float elevation)
    {
        float angle = elevation * MathF.PI * .5f;
        Vector2 offset = edge - _center;
        Vector2 radial = new Vector2(offset.X / _radius, offset.Y / _radiusY).Normalized();
        Vector2 round = radial * new Vector2(_radius, _radiusY);
        // The feet retain the authoritative stair-step boundary. Above the feet,
        // blend into a smooth dome instead of lifting the grid's stairs into the sky.
        float smooth = Math.Clamp(elevation * 4, 0, 1);
        smooth = smooth * smooth * (3 - 2 * smooth);
        return _center + offset.Lerp(round, smooth) * MathF.Cos(angle)
            - new Vector2(0, _height * MathF.Sin(angle));
    }

    private Color Spectrum(float phase, float alpha)
    {
        var layers = Snapshot.ActiveLayers;
        if (layers.Count == 0) return Colors.Transparent;
        float index = Mathf.PosMod(phase, 1) * layers.Count;
        int lo = (int)index % layers.Count, hi = (lo + 1) % layers.Count;
        return LayerColor(layers[lo].Order).Lerp(LayerColor(layers[hi].Order), index - MathF.Floor(index)) with { A = alpha };
    }

    private Vector2 Ribbon(Vector2 edge, int ring)
    {
        Vector2 radial = edge - _center;
        float angle = MathF.Atan2(radial.Y / _radiusY, radial.X / _radius);
        float wave = .36f + ring * .27f + .075f * MathF.Sin(angle * 2
            + (float)_clock * (ring == 0 ? .58f : -.39f));
        return Dome(edge, Math.Min(wave, Reveal));
    }

    internal void DrawSlice(BattleBarrierVisualSlice node)
    {
        if (Snapshot == null || Opacity <= 0) return;
        if (node.Slice < 0) { DrawCrown(node); DrawContacts(node); return; }
        if (RemainingLayers == 0) return;
        Edge edge = _edges[node.Slice];
        float unit = _tile / 160f;
        Color primary = LayerColor(Snapshot.OuterLayer.Order);
        float visible = Math.Clamp(Reveal, 0, 1) * Opacity;
        if (node.Ground)
        {
            node.DrawLine(edge.A, edge.B, new Color(.12f, .06f, .16f, .75f * visible), 4 * unit, true);
            node.DrawLine(edge.A, edge.B, primary with { A = .5f * visible }, 7 * unit, true);
            node.DrawLine(edge.A, edge.B, primary.Lightened(.35f) with { A = .92f * visible }, 1.35f * unit, true);
            // Ground engraving is clipped to this real boundary wedge.
            Vector2 a = _center.Lerp(edge.A, .75f), b = _center.Lerp(edge.B, .75f);
            node.DrawLine(a, b, primary with { A = .24f * visible }, unit, true);
            return;
        }
        bool front = ((edge.A + edge.B) * .5f - _center).Y > 0;
        float azimuth = (float)node.Slice / Math.Max(1, _edges.Count);
        const int bands = 24;
        for (int band = 0; band < bands; band++)
        {
            float lo = (float)band / bands, hi = (float)(band + 1) / bands;
            if (lo >= Reveal) break;
            hi = Math.Min(Math.Min(hi, Reveal), .999f);
            _quad[0] = Dome(edge.A, lo); _quad[1] = Dome(edge.B, lo);
            _quad[2] = Dome(edge.B, hi); _quad[3] = Dome(edge.A, hi);
            float side = Math.Clamp(MathF.Abs(((edge.A + edge.B) * .5f - _center).X) / _radius, 0, 1);
            float curtain = MathF.Pow(Math.Max(0, MathF.Sin(azimuth * MathF.Tau * 4 + lo * 4.2f - (float)_clock * .65f)), 7);
            float alpha = (front ? .018f + side * .055f : .095f) + curtain * (front ? .05f + side * .18f : .25f);
            alpha *= MathF.Sin((lo * .78f + .12f) * MathF.PI) * Opacity * DecorationStrength;
            Color tint = Spectrum(azimuth + lo * .26f + (float)_clock * .022f, alpha);
            _triangleColor[0] = tint;
            _triangle[0] = _quad[0]; _triangle[1] = _quad[1]; _triangle[2] = _quad[2];
            node.DrawPrimitive(_triangle, _triangleColor, Array.Empty<Vector2>());
            _triangle[1] = _quad[2]; _triangle[2] = _quad[3];
            node.DrawPrimitive(_triangle, _triangleColor, Array.Empty<Vector2>());
            if (band == 0)
                GlowLine(node, _quad[0], _quad[1], primary, (front ? .4f : .6f) * visible, 1.3f * unit);
        }
        if (node.Slice == _leftEdge || node.Slice == _rightEdge)
        {
            Vector2 previous = Dome(edge.A, 0);
            for (int step = 1; step <= 40; step++)
            {
                float elevation = Math.Min(step / 40f, Reveal);
                Vector2 next = Dome(edge.A, elevation);
                node.DrawLine(previous, next, new Color(.16f, .055f, .19f, .45f * visible), 4.5f * unit, true);
                GlowLine(node, previous, next, primary, .95f * visible, 1.8f * unit);
                previous = next;
                if (elevation >= Reveal) break;
            }
        }
        // Two flowing ribbons, rotating at different speeds, on the same membrane.
        for (int ring = 0; ring < 2; ring++)
        {
            if (.36f + ring * .27f + .075f > Reveal) continue;
            Vector2 a = Ribbon(edge.A, ring), b = Ribbon(edge.B, ring);
            Color color = ring == 0 ? primary : Spectrum(azimuth - (float)_clock * .045f, 1);
            Vector2 previous = a;
            for (int step = 1; step <= 5; step++)
            {
                Vector2 next = Ribbon(edge.A.Lerp(edge.B, step / 5f), ring);
                node.DrawLine(previous, next, new Color(.13f, .045f, .19f, .21f * visible), 3.8f * unit, true);
                GlowLine(node, previous, next, color, (front ? .48f : .86f) * visible * DecorationStrength, 1.6f * unit);
                previous = next;
            }
            if (node.Slice % 2 != 0) continue;
            float glyphAt = Mathf.PosMod((float)_clock * (ring == 0 ? .18f : -.12f) + azimuth * 1.7f, 1);
            Vector2 rune = Ribbon(edge.A.Lerp(edge.B, glyphAt), ring);
            float size = 5.3f * unit;
            Color gold = new(1, .93f, .7f, (front ? .46f : .82f) * visible);
            node.DrawPolyline(Diamond(rune, size * 1.4f, true), gold, unit, true);
            node.DrawLine(rune - new Vector2(size * .75f, 0), rune + new Vector2(size * .75f, 0), gold, unit, true);
        }
        // Sparse glints. Their phases are deterministic visual time, never combat RNG.
        for (int spark = 0; spark < 2; spark++)
        {
            float height = Mathf.PosMod((float)_clock * .055f + azimuth * 2.71f + spark * .37f, .91f);
            if (height > Reveal) continue;
            float pulse = MathF.Pow(.5f + .5f * MathF.Sin((float)_clock * 1.7f + node.Slice * 3.8f + spark), 3);
            Vector2 p = Dome(edge.A.Lerp(edge.B, .28f + spark * .46f), height);
            Star(node, p, (2.4f + pulse * 2.6f) * unit, Spectrum(azimuth + spark * .4f, .68f * pulse * visible));
        }
    }

    private void DrawCrown(Node2D node)
    {
        if (RemainingLayers == 0) return;
        float appear = Math.Clamp((Reveal - .55f) / .45f, 0, 1) * Opacity;
        if (appear <= 0) return;
        float unit = _tile / 160f;
        Vector2 top = _center - new Vector2(0, _height);
        Color primary = LayerColor(Snapshot.OuterLayer.Order);
        Star(node, top + new Vector2(0, 18 * unit), 22 * unit, primary with { A = .65f * appear });
        Vector2[] square = new Vector2[5];
        for (int i = 0; i <= 4; i++)
        {
            float angle = (float)_clock * .3f + i * MathF.PI * .5f;
            square[i] = top + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 17 * unit + new Vector2(0, 18 * unit);
        }
        node.DrawPolyline(square, primary.Lightened(.55f) with { A = .7f * appear }, 1.2f * unit, true);
        int count = Snapshot.Layers.Count;
        float span = Math.Min(_radius * 1.25f, count * 29 * unit);
        for (int i = 0; i < count; i++)
        {
            var layer = Snapshot.Layers[i];
            float x = count == 1 ? 0 : ((float)i / (count - 1) - .5f) * span;
            Vector2 position = top + new Vector2(x, -17 * unit + MathF.Abs(x) * .15f);
            bool outer = layer.LayerId == Snapshot.OuterLayer.LayerId;
            float size = (outer ? 12.5f : 10) * unit;
            Color color = LayerColor(layer.Order);
            if (layer.Broken)
            {
                Vector2[] dark = Diamond(position, size * .85f);
                node.DrawColoredPolygon(dark, new Color(.08f, .09f, .13f, .62f * appear));
                node.DrawPolyline(new[] { dark[0], dark[1], dark[2] }, new Color(.6f, .62f, .7f, .35f * appear), unit, true);
                node.DrawLine(position + new Vector2(-size * .5f, size * .4f), position + new Vector2(size * .5f, -size * .4f), new Color(.65f, .67f, .74f, .6f * appear), unit, true);
            }
            else
            {
                Crystal(node, position, size, color, appear);
                if (outer)
                    node.DrawPolyline(Diamond(position, size * 1.45f, true), color.Lightened(.6f) with { A = .95f * appear }, 1.3f * unit, true);
            }
            string order = layer.Order.ToString();
            node.DrawStringOutline(ThemeDB.FallbackFont, position + new Vector2(-4, 23) * unit,
                order, HorizontalAlignment.Left, -1, Math.Max(11, (int)(13 * unit)), 3, new Color(.06f, .04f, .09f, appear));
            node.DrawString(ThemeDB.FallbackFont, position + new Vector2(-4, 23) * unit, order,
                HorizontalAlignment.Left, -1, Math.Max(11, (int)(13 * unit)), new Color(1, .96f, .88f, appear * (layer.Broken ? .42f : 1)));
        }
    }

    private void DrawContacts(Node2D node)
    {
        float unit = _tile / 160f;
        foreach (var pulse in _pulses)
        {
            float t = (float)(_clock - pulse.At);
            if (pulse.Fact.Kind == BattleBarrierPresentationKind.CreatorPassage)
            {
                float fadeOut = Math.Clamp(1 - t / .3f, 0, 1);
                node.DrawArc(pulse.Point, (18 + t * 25) * unit, -.9f, .9f, 18,
                    new Color(.84f, .92f, 1, .38f * fadeOut), unit, true);
                continue;
            }
            bool broken = pulse.Fact.Kind == BattleBarrierPresentationKind.LayerBroken;
            var layer = pulse.Fact.Before.Layers.FirstOrDefault(layer => layer.LayerId == pulse.Fact.LayerId);
            Color color = LayerColor(layer?.Order ?? 0);
            float fade = Math.Clamp(1 - t / (broken ? .8f : .48f), 0, 1);
            float radius = (12 + t * 75) * unit;
            for (int ring = 0; ring < 2; ring++)
            {
                var points = new Vector2[33];
                for (int i = 0; i < points.Length; i++)
                { float a = i * MathF.Tau / 32; points[i] = pulse.Point + new Vector2(MathF.Cos(a) * .65f, MathF.Sin(a)) * (radius + ring * 7 * unit); }
                node.DrawPolyline(points, color with { A = fade * .8f * Opacity }, (ring == 0 ? 2.3f : 1) * unit, true);
            }
            Star(node, pulse.Point, (broken ? 39 : 27) * unit * fade, color.Lightened(.65f) with { A = fade * Opacity });
            for (int i = 0; i < (broken ? 22 : 10); i++)
            {
                float angle = i * 2.399963f;
                Vector2 direction = new(MathF.Cos(angle), MathF.Sin(angle));
                Vector2 end = pulse.Point + direction * (13 + t * (80 + i % 5 * 18)) * unit;
                if (broken) Crystal(node, end, (3 + i % 3) * unit * fade, color, fade * Opacity);
                else node.DrawLine(end - direction * 12 * unit * fade, end, color.Lightened(.4f) with { A = fade * Opacity }, 1.4f * unit, true);
            }
            if (broken)
            {
                int index = pulse.Fact.Before.Layers.ToList().FindIndex(layer => layer.LayerId == pulse.Fact.LayerId);
                int count = pulse.Fact.Before.Layers.Count;
                float span = Math.Min(_radius * 1.25f, count * 29 * unit);
                float x = count == 1 ? 0 : ((float)index / (count - 1) - .5f) * span;
                Vector2 crown = _center - new Vector2(0, _height) + new Vector2(x, -17 * unit + MathF.Abs(x) * .15f);
                for (int i = 0; i < 7; i++)
                {
                    float angle = i * 2.399963f;
                    Crystal(node, crown + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * t * 64 * unit,
                        4 * unit * fade, color, fade * Opacity);
                }
            }
        }
    }

    private static Vector2[] Diamond(Vector2 p, float size, bool close = false) => close
        ? new[] { p + new Vector2(0, -size), p + new Vector2(size * .42f, 0), p + new Vector2(0, size), p + new Vector2(-size * .42f, 0), p + new Vector2(0, -size) }
        : new[] { p + new Vector2(0, -size), p + new Vector2(size * .42f, 0), p + new Vector2(0, size), p + new Vector2(-size * .42f, 0) };

    private static void Crystal(Node2D node, Vector2 p, float size, Color color, float alpha)
    {
        if (size < 1f || alpha <= .01f) return;
        for (int glow = 3; glow > 0; glow--)
            node.DrawColoredPolygon(Diamond(p, size * (1 + glow * .3f)), color with { A = alpha * .045f });
        node.DrawColoredPolygon(Diamond(p, size), color with { A = .60f * alpha });
        node.DrawPolyline(Diamond(p, size, true), color.Lightened(.65f) with { A = .92f * alpha }, Math.Max(.7f, size * .085f), true);
        node.DrawLine(p - new Vector2(0, size), p + new Vector2(0, size * .8f), Colors.White with { A = .65f * alpha }, Math.Max(.6f, size * .06f), true);
    }

    private static void Star(Node2D node, Vector2 p, float size, Color color)
    {
        if (size < 1f || color.A <= .01f) return;
        Vector2[] points = { p + new Vector2(0, -size), p + new Vector2(size * .15f, -size * .12f),
            p + new Vector2(size * .75f, 0), p + new Vector2(size * .15f, size * .12f),
            p + new Vector2(0, size), p + new Vector2(-size * .15f, size * .12f),
            p - new Vector2(size * .75f, 0), p + new Vector2(-size * .15f, -size * .12f) };
        node.DrawColoredPolygon(points, color);
    }

    private static void GlowLine(Node2D node, Vector2 a, Vector2 b, Color color, float alpha, float width)
    {
        node.DrawLine(a, b, color with { A = alpha * .12f }, width * 6, true);
        node.DrawLine(a, b, color with { A = alpha * .30f }, width * 3, true);
        node.DrawLine(a, b, color.Lightened(.25f) with { A = alpha }, width, true);
    }
}

internal sealed partial class BattleBarrierVisualSlice : Node2D
{
    internal BattleBarrierVisual OwnerVisual { get; set; }
    internal int Slice { get; set; }
    internal bool Ground { get; set; }
    public override void _Draw() => OwnerVisual.DrawSlice(this);
}
