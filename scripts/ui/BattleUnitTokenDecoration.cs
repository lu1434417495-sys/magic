using System;
using System.Collections.Generic;
using Godot;

/// <summary>Draw-only ground marker and medallion for a detached board unit.</summary>
public partial class BattleUnitTokenDecoration : Node2D
{
    private static readonly Vector2[] Shield =
    {
        new(-34, -30), new(0, -40), new(34, -30),
        new(32, 16), new(0, 34), new(-32, 16), new(-34, -30),
    };

    private static readonly Color ActiveGoldOuter = new(0.98f, 0.82f, 0.36f, 0.94f);
    private static readonly Color ActiveGoldInner = new(1.0f, 0.92f, 0.62f, 0.88f);
    private static readonly Color ActiveGoldGlow = new(0.96f, 0.78f, 0.30f, 0.14f);
    private static readonly Color ActiveInkBacking = new(0.08f, 0.05f, 0.02f, 0.82f);
    private static readonly Color LocatedCyanRing = new(0.42f, 0.92f, 1.0f, 0.76f);
    private static readonly Color LocatedAmberRing = new(0.98f, 0.76f, 0.32f, 0.88f);
    private static readonly Color LocatedGhostWash = new(0.32f, 0.86f, 0.96f, 0.14f);

    public Color FactionColor { get; init; }
    public Vector2 GroundAnchor { get; init; }
    public bool IsActive { get; init; }
    public bool ShowMedallion { get; init; }
    public bool ShowFootContacts { get; init; }
    public bool IsLocatedInvisible { get; init; }
    public bool IsConcealed { get; init; }
    public Vector2 LeftFootContact { get; set; }
    public Vector2 RightFootContact { get; set; }
    public Vector2 GroundEast { get; init; }
    public Vector2 GroundSouth { get; init; }
    public float FootprintScale { get; init; } = 1.0f;
    public IReadOnlyList<Vector2[]> FootprintCellPolygons { get; init; }
    public IReadOnlyList<(Vector2 A, Vector2 B)> FootprintOutlineSegments { get; init; }

    internal BattleDirectionMarker ConfigureDirectionMarker(Vector2 east, Vector2 south,
        BattleFacing facing, bool locked, float outward = 0.42f)
    {
        var marker = new BattleDirectionMarker
        {
            Name = BattleUnitTokenParts.DirectionMarkerName,
            ZIndex = 3,
        };
        AddChild(marker);
        // Always keep true faction hue on the facing marker; active unit gets its own
        // independent golden highlight ring & overhead crown.
        marker.Configure(GroundAnchor, facing, east, south,
            FactionColor.Lightened(0.25f),
            selected: IsActive, hovered: false, locked, drawPlate: true, outward: outward);
        return marker;
    }

    public override void _Draw()
    {
        bool isMultiCell = FootprintCellPolygons != null && FootprintCellPolygons.Count > 1;
        if (isMultiCell)
            DrawMultiCellFootprint();
        if (IsLocatedInvisible)
            DrawLocatedInvisibleSonar(isMultiCell);
        if (IsActive)
            DrawActiveHighlight(isMultiCell);

        if (ShowFootContacts)
        {
            DrawFootContact(LeftFootContact);
            DrawFootContact(RightFootContact);
        }
        else
        {
            float shadowScale = Mathf.Max(FootprintScale, 1.0f);
            DrawSetTransform(GroundAnchor + new Vector2(0, 3), 0, new Vector2(shadowScale, 0.3f * shadowScale));
            DrawCircle(Vector2.Zero, 62, new Color(0.04f, 0.035f, 0.03f, 0.12f), antialiased: true);
            DrawCircle(Vector2.Zero, 53, new Color(0.04f, 0.035f, 0.03f, 0.28f), antialiased: true);
        }
        DrawSetTransform(Vector2.Zero);
        if (!ShowMedallion)
            return;

        DrawLine(new Vector2(0, 24), GroundAnchor, new Color(0.13f, 0.14f, 0.16f), 8, true);
        DrawColoredPolygon(Shield, new Color(0.08f, 0.10f, 0.13f));
        DrawPolyline(Shield, FactionColor, 3, true);
        DrawSetTransform(new Vector2(0, -3), 0, new Vector2(0.84f, 0.83f));
        DrawPolyline(Shield, new Color(FactionColor, 0.32f), 1.5f, true);
        DrawSetTransform(Vector2.Zero);
        if (IsActive)
        {
            DrawColoredPolygon(new[]
            {
                new Vector2(-8, -50), new Vector2(8, -50), new Vector2(0, -41),
            }, ActiveGoldOuter);
        }
    }

    private void DrawMultiCellFootprint()
    {
        Color fill = new(FactionColor.R, FactionColor.G, FactionColor.B, IsActive ? 0.13f : 0.09f);
        foreach (Vector2[] cellPoly in FootprintCellPolygons)
        {
            if (cellPoly != null && cellPoly.Length >= 3)
                DrawColoredPolygon(cellPoly, fill);
        }
        if (FootprintOutlineSegments == null || FootprintOutlineSegments.Count == 0)
            return;
        Color backing = new(0.04f, 0.04f, 0.05f, 0.82f);
        Color border = new(FactionColor.Lightened(0.24f), 0.94f);
        foreach ((Vector2 a, Vector2 b) in FootprintOutlineSegments)
            DrawLine(a, b, backing, 6.0f, true);
        foreach ((Vector2 a, Vector2 b) in FootprintOutlineSegments)
            DrawLine(a, b, border, 2.8f, true);
    }

    private void DrawActiveHighlight(bool isMultiCell)
    {
        if (isMultiCell && FootprintOutlineSegments != null && FootprintOutlineSegments.Count > 0)
        {
            foreach (Vector2[] cellPoly in FootprintCellPolygons)
            {
                if (cellPoly != null && cellPoly.Length >= 3)
                    DrawColoredPolygon(cellPoly, ActiveGoldGlow);
            }
            foreach ((Vector2 a, Vector2 b) in FootprintOutlineSegments)
            {
                Vector2 insetA = a.Lerp(GroundAnchor, 0.05f);
                Vector2 insetB = b.Lerp(GroundAnchor, 0.05f);
                DrawLine(insetA, insetB, ActiveInkBacking, 5.2f, true);
                DrawLine(insetA, insetB, ActiveGoldOuter, 2.5f, true);
                DrawLine(a.Lerp(GroundAnchor, 0.02f), b.Lerp(GroundAnchor, 0.02f), ActiveGoldInner, 1.2f, true);
            }
            return;
        }

        Vector2 east = GroundEast.LengthSquared() > 1.0f ? GroundEast : new Vector2(128.0f, 64.0f);
        Vector2 south = GroundSouth.LengthSquared() > 1.0f ? GroundSouth : new Vector2(-128.0f, 64.0f);
        Vector2[] outerDiamond = BuildIsoDiamond(GroundAnchor, east, south, 0.44f);
        Vector2[] innerDiamond = BuildIsoDiamond(GroundAnchor, east, south, 0.37f);

        DrawColoredPolygon(outerDiamond, ActiveGoldGlow);
        DrawClosedPolyline(outerDiamond, ActiveInkBacking, 5.2f);
        DrawClosedPolyline(outerDiamond, ActiveGoldOuter, 2.6f);
        DrawClosedPolyline(innerDiamond, new Color(ActiveGoldInner, 0.55f), 1.3f);

        // Four subtle antique-gold corner diamond pips on the isometric vertices.
        foreach (Vector2 vertex in outerDiamond)
        {
            Vector2 inward = (GroundAnchor - vertex).Normalized();
            Vector2 side = new(-inward.Y, inward.X);
            DrawColoredPolygon(new[]
            {
                vertex - inward * 3.0f,
                vertex + side * 3.6f,
                vertex + inward * 4.2f,
                vertex - side * 3.6f,
            }, ActiveGoldInner);
        }
    }

    private void DrawLocatedInvisibleSonar(bool isMultiCell)
    {
        float scale = Mathf.Max(FootprintScale, 1.0f);
        if (isMultiCell && FootprintCellPolygons != null)
        {
            foreach (Vector2[] cellPoly in FootprintCellPolygons)
            {
                if (cellPoly != null && cellPoly.Length >= 3)
                    DrawColoredPolygon(cellPoly, LocatedGhostWash);
            }
        }
        // Concentric ghostly cyan & amber sonar ellipses on the isometric ground plane.
        DrawSetTransform(GroundAnchor, 0, new Vector2(scale, 0.48f * scale));
        DrawCircle(Vector2.Zero, 78.0f, LocatedGhostWash, antialiased: true);
        DrawArc(Vector2.Zero, 78.0f, 0, Mathf.Tau, 36, new Color(LocatedCyanRing, 0.48f), 2.0f, true);
        DrawArc(Vector2.Zero, 56.0f, 0, Mathf.Tau, 32, LocatedCyanRing, 2.2f, true);
        // Segmented outer amber detection arc (sonar ping feel).
        const int segments = 8;
        float step = Mathf.Tau / segments;
        for (int i = 0; i < segments; i++)
        {
            float start = i * step + 0.14f;
            float end = (i + 1) * step - 0.14f;
            DrawArc(Vector2.Zero, 90.0f, start, end, 8, LocatedAmberRing, 2.6f, true);
        }
        // Four cardinal acoustic ticks pointing inward toward the detected silhouette.
        for (int i = 0; i < 4; i++)
        {
            float angle = i * Mathf.Pi * 0.5f + Mathf.Pi * 0.25f;
            Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
            DrawLine(dir * 72.0f, dir * 100.0f, LocatedAmberRing, 2.4f, true);
        }
        DrawSetTransform(Vector2.Zero);
    }

    private static Vector2[] BuildIsoDiamond(Vector2 center, Vector2 east, Vector2 south, float halfRatio) =>
        new[]
        {
            center - east * halfRatio - south * halfRatio,
            center + east * halfRatio - south * halfRatio,
            center + east * halfRatio + south * halfRatio,
            center - east * halfRatio + south * halfRatio,
        };

    private void DrawClosedPolyline(Vector2[] pts, Color color, float width)
    {
        if (pts == null || pts.Length < 2) return;
        var closed = new Vector2[pts.Length + 1];
        Array.Copy(pts, closed, pts.Length);
        closed[pts.Length] = pts[0];
        DrawPolyline(closed, color, width, true);
    }

    private void DrawFootContact(Vector2 contact)
    {
        DrawSetTransform(contact, 0, new Vector2(1, 0.32f));
        DrawCircle(Vector2.Zero, 15, new Color(0.04f, 0.035f, 0.03f, 0.10f), antialiased: true);
        DrawCircle(Vector2.Zero, 10, new Color(0.04f, 0.035f, 0.03f, 0.24f), antialiased: true);
    }
}

/// <summary>Independent golden active-turn bracket & crown accent anchored to a unit's health bar.</summary>
internal sealed partial class BattleActiveUnitCrown : Node2D
{
    private static readonly Color GoldFill = new(0.98f, 0.83f, 0.38f, 0.96f);
    private static readonly Color GoldRim = new(1.0f, 0.95f, 0.72f, 0.96f);
    private static readonly Color DarkOutline = new(0.07f, 0.04f, 0.02f, 0.92f);

    private Vector2 _barSize = new(96.0f, 24.0f);

    internal void Configure(Vector2 barSize)
    {
        _barSize = barSize;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = _barSize.X;
        float h = _barSize.Y;
        float midY = h * 0.5f;

        // Flanking antique-gold chevrons on left and right sides of the HP bar.
        Vector2[] leftWing =
        {
            new(-3.0f, midY - 6.0f),
            new(-10.0f, midY),
            new(-3.0f, midY + 6.0f),
            new(-5.0f, midY),
        };
        Vector2[] rightWing =
        {
            new(w + 3.0f, midY - 6.0f),
            new(w + 10.0f, midY),
            new(w + 3.0f, midY + 6.0f),
            new(w + 5.0f, midY),
        };
        DrawColoredPolygon(leftWing, GoldFill);
        DrawPolyline(new[] { leftWing[0], leftWing[1], leftWing[2], leftWing[3], leftWing[0] }, DarkOutline, 1.2f, true);
        DrawColoredPolygon(rightWing, GoldFill);
        DrawPolyline(new[] { rightWing[0], rightWing[1], rightWing[2], rightWing[3], rightWing[0] }, DarkOutline, 1.2f, true);

        // Subtle golden top-edge crest bar + center diamond pip (fits tightly within 4px above bar so WindupCells at -6px stays clear).
        float cx = w * 0.5f;
        DrawLine(new Vector2(6.0f, -1.0f), new Vector2(w - 6.0f, -1.0f), GoldFill, 2.0f, true);
        Vector2[] gem =
        {
            new(cx, -5.0f),
            new(cx + 5.0f, -1.0f),
            new(cx, 2.0f),
            new(cx - 5.0f, -1.0f),
        };
        DrawColoredPolygon(gem, GoldRim);
        DrawPolyline(new[] { gem[0], gem[1], gem[2], gem[3], gem[0] }, DarkOutline, 1.1f, true);
    }
}
