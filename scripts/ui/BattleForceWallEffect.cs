using System;
using System.Collections.Generic;
using Godot;

// Draw-only force-wall study. Ground points and the clock are supplied by the caller;
// this node does not imply a barrier, movement rule, or remaining TU.
internal sealed partial class BattleForceWallEffect : Node2D
{
    internal const float DurationSeconds = 3.35f;
    private Vector2[] _feet = Array.Empty<Vector2>();
    private float _tileWidth = 64;
    private float _time;

    internal void Configure(IReadOnlyList<Vector2> groundPoints, float tileWidth)
    {
        if (groundPoints == null || groundPoints.Count < 2) throw new ArgumentException("A wall needs at least two ground points.", nameof(groundPoints));
        _feet = new Vector2[groundPoints.Count];
        for (int i = 0; i < groundPoints.Count; i++) _feet[i] = groundPoints[i];
        _tileWidth = Math.Max(tileWidth, 1);
        QueueRedraw();
    }

    internal void Seek(float seconds)
    {
        _time = Mathf.Clamp(seconds, 0, DurationSeconds);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_feet.Length < 2 || _time < .28f || _time >= DurationSeconds) return;
        float spread = Smooth((_time - .28f) / .24f);
        float rise = Smooth((_time - .52f) / .43f);
        float retreat = 1 - Smooth((_time - 2.8f) / .55f);
        float half = (_feet.Length - 1) * .5f * spread * retreat;
        if (half <= .001f) return;
        float center = (_feet.Length - 1) * .5f;
        float height = _tileWidth * .78f * rise * Mathf.Min(1, retreat * 2.5f);
        float pulse = .84f + .08f * Mathf.Sin((_time - .95f) * 5.2f);
        float opacity = Mathf.Min(1, retreat * 3);
        Color baseColor = new(.28f, .74f, 1f, .18f * opacity);
        Color edge = new(.65f, .9f, 1f, .78f * opacity);
        Color white = new(.9f, .98f, 1f, .95f * opacity);
        float lineWidth = Math.Max(1.4f, _tileWidth * .024f);

        // Draw each segment separately so authored terrain heights can bend the wall foot.
        int first = Math.Max(0, (int)MathF.Floor(center - half));
        int last = Math.Min(_feet.Length - 2, (int)MathF.Ceiling(center + half));
        for (int i = first; i <= last; i++)
        {
            float a = Math.Max(i, center - half) - i;
            float b = Math.Min(i + 1, center + half) - i;
            if (b <= a) continue;
            Vector2 footA = _feet[i].Lerp(_feet[i + 1], a);
            Vector2 footB = _feet[i].Lerp(_feet[i + 1], b);
            Vector2 topA = footA + Vector2.Up * height;
            Vector2 topB = footB + Vector2.Up * height;
            if (height > 1)
            {
                DrawColoredPolygon(new[] { footA, footB, topB, topA }, baseColor);
                DrawLine(footA.Lerp(topA, .22f), footB.Lerp(topB, .22f), new Color(.52f, .84f, 1f, .17f * pulse * opacity), lineWidth);
                DrawLine(footA.Lerp(topA, .63f), footB.Lerp(topB, .63f), new Color(.75f, .92f, 1f, .12f * pulse * opacity), lineWidth);
                DrawLine(topA, topB, new Color(.7f, .93f, 1f, .45f * opacity), lineWidth);
                // Sparse quadrilateral lattice; no shards or opaque ice facets.
                if (i % 2 == 0) DrawLine(footA.Lerp(topA, .12f), footB.Lerp(topB, .84f), new Color(.68f, .88f, 1f, .1f * opacity), lineWidth * .8f);
            }
            DrawLine(footA, footB, new Color(.19f, .53f, .77f, .44f * opacity), lineWidth * 3.4f);
            DrawLine(footA, footB, white with { A = .88f * opacity }, lineWidth);
        }

        Vector2 left = Along(center - half), right = Along(center + half);
        DrawAnchor(left, height, edge, lineWidth);
        DrawAnchor(right, height, edge, lineWidth);

        if (_time >= 1.6f && _time < 2.23f && height > 1)
        {
            float impact = (_time - 1.6f) / .63f;
            Vector2 point = Along(center + MathF.Min(.8f, half * .45f)) + Vector2.Up * height * .57f;
            float radius = _tileWidth * (.08f + impact * .46f);
            Color ripple = new(.94f, .99f, 1f, (1 - impact) * .8f * opacity);
            var ring = new Vector2[33];
            for (int i = 0; i < ring.Length; i++)
            {
                float angle = i * Mathf.Tau / (ring.Length - 1);
                ring[i] = point + new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius * .64f);
            }
            DrawPolyline(ring, ripple, lineWidth * (1.5f - impact * .8f), true);
        }
    }

    private Vector2 Along(float index)
    {
        int a = Mathf.Clamp(Mathf.FloorToInt(index), 0, _feet.Length - 2);
        return _feet[a].Lerp(_feet[a + 1], Mathf.Clamp(index - a, 0, 1));
    }

    private void DrawAnchor(Vector2 foot, float height, Color edge, float width)
    {
        float size = _tileWidth * .085f;
        DrawLine(foot + new Vector2(-size, 0), foot + new Vector2(size, 0), edge, width * 1.5f);
        DrawLine(foot, foot + Vector2.Up * Math.Max(height * .2f, size), edge, width);
        DrawCircle(foot, width * 1.2f, Colors.White with { A = edge.A });
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
