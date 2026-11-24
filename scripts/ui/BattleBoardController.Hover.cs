using System;
using System.Collections;
using System.Collections.Generic;
using Godot;

public sealed partial class BattleBoardController
{
    private static readonly Vector2I InvalidBoardHoverCoord = new(-1, -1);
    private static readonly Color HOVER_CURSOR_FILL_COLOR = new(1.0f, 0.96f, 0.78f, 0.14f);
    private static readonly Color HOVER_CURSOR_OUTLINE_COLOR = new(1.0f, 0.93f, 0.62f, 0.94f);
    private static readonly Color THREAT_RANGE_FILL_COLOR = new(0.95f, 0.30f, 0.16f, 0.22f);
    private static readonly Color THREAT_RANGE_OUTLINE_COLOR = new(1.0f, 0.44f, 0.22f, 0.72f);
    private static readonly Color MOVE_PATH_LINE_COLOR = new(0.45f, 0.88f, 1.0f, 0.92f);
    private static readonly Color MOVE_PATH_MARKER_COLOR = new(0.76f, 0.96f, 1.0f, 0.95f);
    private static readonly Color MOVE_PATH_DEST_FILL_COLOR = new(0.32f, 0.82f, 0.98f, 0.22f);
    private static readonly Color MOVE_PATH_DEST_OUTLINE_COLOR = new(0.56f, 0.92f, 1.0f, 0.96f);
    private static readonly Color MOVE_PATH_BADGE_TEXT_COLOR = new(0.92f, 0.98f, 1.0f, 1.0f);
    private static readonly (float Start, float End)[] MOVE_PATH_DASHES =
    {
        (0.10f, 0.32f),
        (0.40f, 0.62f),
        (0.70f, 0.90f),
    };

    private sealed record UnitSpriteHitMask(Vector2I Size, Vector2I Margin, BitArray Pixels);
    private readonly Dictionary<Texture2D, UnitSpriteHitMask> _unitSpriteHitMasks =
        new(GodotWrapperReferenceComparer.Instance);

    private Vector2I _hover_tile_coord = InvalidBoardHoverCoord;
    private readonly List<Vector2I> _movement_path_coords = new();
    private int _movement_path_cost = -1;
    private int _movement_path_remaining = -1;
    private readonly List<Vector2I> _threat_range_coords = new();

    private BattlePresentationResources _hoverCursorVisuals;
    private BattlePresentationResources _movementPathVisuals;
    private BattlePresentationResources _threatRangeVisuals;

    public void SetHoverTileCoord(Vector2I coord)
    {
        ThrowIfDisposed();
        _hover_tile_coord = coord;
        _redraw_hover_tile_cursor();
    }

    public void SetMovementPathPreview(
        IReadOnlyList<Vector2I> pathCoords,
        int moveCost,
        int remainingMovePoints
    )
    {
        ThrowIfDisposed();
        _movement_path_coords.Clear();
        if (pathCoords != null && moveCost >= 0)
        {
            foreach (Vector2I coord in pathCoords)
                _movement_path_coords.Add(coord);
        }
        bool valid = _movement_path_coords.Count >= 2 && moveCost >= 0;
        _movement_path_cost = valid ? moveCost : -1;
        _movement_path_remaining = valid ? remainingMovePoints : -1;
        _redraw_movement_path_preview();
    }

    public void SetThreatRangeOverlay(IReadOnlyList<Vector2I> threatCoords)
    {
        ThrowIfDisposed();
        _threat_range_coords.Clear();
        if (threatCoords != null)
        {
            var seen = new HashSet<Vector2I>();
            foreach (Vector2I coord in threatCoords)
            {
                if (seen.Add(coord))
                    _threat_range_coords.Add(coord);
            }
        }
        _redraw_threat_range_overlay();
    }

    public void ClearHoverOverlays()
    {
        ThrowIfDisposed();
        ResetHoverOverlayState();
    }

    private void DisposeHoverOverlayVisuals()
    {
        _hoverCursorVisuals?.Dispose();
        _hoverCursorVisuals = null;
        _movementPathVisuals?.Dispose();
        _movementPathVisuals = null;
        _threatRangeVisuals?.Dispose();
        _threatRangeVisuals = null;
    }

    private void ResetHoverOverlayState()
    {
        DisposeHoverOverlayVisuals();
        _hover_tile_coord = InvalidBoardHoverCoord;
        _movement_path_coords.Clear();
        _movement_path_cost = -1;
        _movement_path_remaining = -1;
        _threat_range_coords.Clear();
    }

    private void RedrawHoverOverlays()
    {
        _redraw_threat_range_overlay();
        _redraw_hover_tile_cursor();
        _redraw_movement_path_preview();
    }

    private void _redraw_hover_tile_cursor()
    {
        _hoverCursorVisuals?.Dispose();
        _hoverCursorVisuals = null;
        if (_snapshot == null || _unit_layer == null || !_is_cell_inside_battle(_hover_tile_coord))
            return;

        _hoverCursorVisuals = new BattlePresentationResources(this);
        Vector2 position = _get_cell_anchor_position(
            _hover_tile_coord,
            _get_cell_height(_hover_tile_coord)
        );
        int depth = GetGroundHighlightDrawDepth(_hover_tile_coord);
        Vector2I tileSize = _get_board_tile_size();

        var fill = new Polygon2D
        {
            Name = $"HoverTileCursorFill_{_hover_tile_coord.X}_{_hover_tile_coord.Y}",
            Position = position,
            Polygon = _build_tile_diamond_polygon(0.93f),
            Color = HOVER_CURSOR_FILL_COLOR,
            Antialiased = true,
            ZIndex = depth,
            ZAsRelative = true,
        };
        fill.SetMeta("board_coord", _hover_tile_coord);
        _hoverCursorVisuals.Add(fill);

        var outline = new Line2D
        {
            Name = $"HoverTileCursorOutline_{_hover_tile_coord.X}_{_hover_tile_coord.Y}",
            Position = position,
            Points = _build_tile_diamond_polygon(0.95f),
            Width = Mathf.Max(tileSize.Y * 0.032f, 2.2f),
            DefaultColor = HOVER_CURSOR_OUTLINE_COLOR,
            Closed = true,
            Antialiased = true,
            ZIndex = depth,
            ZAsRelative = true,
        };
        outline.SetMeta("board_coord", _hover_tile_coord);
        _hoverCursorVisuals.Add(outline);
    }

    private void _redraw_threat_range_overlay()
    {
        _threatRangeVisuals?.Dispose();
        _threatRangeVisuals = null;
        if (_snapshot == null || _unit_layer == null || _threat_range_coords.Count == 0)
            return;

        _threatRangeVisuals = new BattlePresentationResources(this);
        Vector2[] fillPolygon = _build_tile_diamond_polygon(0.90f);
        Vector2[] outlinePolygon = _build_tile_diamond_polygon(0.92f);
        float outlineWidth = Mathf.Max(_get_board_tile_size().Y * 0.022f, 1.6f);

        foreach (Vector2I coord in _threat_range_coords)
        {
            if (!_is_cell_inside_battle(coord))
                continue;
            Vector2 position = _get_cell_anchor_position(coord, _get_cell_height(coord));
            int depth = GetGroundHighlightDrawDepth(coord);

            var fill = new Polygon2D
            {
                Name = $"ThreatRangeFill_{coord.X}_{coord.Y}",
                Position = position,
                Polygon = fillPolygon,
                Color = THREAT_RANGE_FILL_COLOR,
                Antialiased = true,
                ZIndex = depth,
                ZAsRelative = true,
            };
            fill.SetMeta("board_coord", coord);
            _threatRangeVisuals.Add(fill);

            var outline = new Line2D
            {
                Name = $"ThreatRangeOutline_{coord.X}_{coord.Y}",
                Position = position,
                Points = outlinePolygon,
                Width = outlineWidth,
                DefaultColor = THREAT_RANGE_OUTLINE_COLOR,
                Closed = true,
                Antialiased = true,
                ZIndex = depth,
                ZAsRelative = true,
            };
            outline.SetMeta("board_coord", coord);
            _threatRangeVisuals.Add(outline);
        }
    }

    private void _redraw_movement_path_preview()
    {
        _movementPathVisuals?.Dispose();
        _movementPathVisuals = null;
        if (
            _snapshot == null
            || _unit_layer == null
            || _movement_path_coords.Count < 2
            || _movement_path_cost < 0
        )
        {
            return;
        }
        foreach (Vector2I coord in _movement_path_coords)
        {
            if (!_is_cell_inside_battle(coord))
                return;
        }

        _movementPathVisuals = new BattlePresentationResources(this);
        Vector2I tileSize = _get_board_tile_size();
        float lineWidth = Mathf.Max(tileSize.Y * 0.036f, 2.5f);
        float arrowSize = Mathf.Max(tileSize.Y * 0.11f, 6.0f);
        Vector2[] waypointPolygon = _build_tile_diamond_polygon(0.14f);

        for (int index = 0; index < _movement_path_coords.Count - 1; index++)
        {
            Vector2I fromCoord = _movement_path_coords[index];
            Vector2I toCoord = _movement_path_coords[index + 1];
            Vector2 p0 = _get_cell_anchor_position(fromCoord, _get_cell_height(fromCoord));
            Vector2 p1 = _get_cell_anchor_position(toCoord, _get_cell_height(toCoord));
            int segDepth = Math.Max(
                GetGroundHighlightDrawDepth(fromCoord),
                GetGroundHighlightDrawDepth(toCoord)
            );

            // Three crisp ground-hugging dashes per tile transition.
            for (int dashIndex = 0; dashIndex < MOVE_PATH_DASHES.Length; dashIndex++)
            {
                var segment = new Line2D
                {
                    Name = $"MovePathSegment_{index}_{dashIndex}",
                    Points = new[]
                    {
                        p0.Lerp(p1, MOVE_PATH_DASHES[dashIndex].Start),
                        p0.Lerp(p1, MOVE_PATH_DASHES[dashIndex].End),
                    },
                    Width = lineWidth,
                    DefaultColor = MOVE_PATH_LINE_COLOR,
                    BeginCapMode = Line2D.LineCapMode.Round,
                    EndCapMode = Line2D.LineCapMode.Round,
                    Antialiased = true,
                    ZIndex = segDepth,
                    ZAsRelative = true,
                };
                _movementPathVisuals.Add(segment);
            }

            Vector2 delta = p1 - p0;
            if (delta.LengthSquared() > 0.01f)
            {
                Vector2 dir = delta.Normalized();
                Vector2 perp = new(-dir.Y, dir.X);
                Vector2 mid = p0.Lerp(p1, 0.56f);
                Vector2 tip = mid + dir * (arrowSize * 0.62f);
                Vector2 leftWing = mid - dir * (arrowSize * 0.42f) + perp * (arrowSize * 0.52f);
                Vector2 rightWing = mid - dir * (arrowSize * 0.42f) - perp * (arrowSize * 0.52f);
                var arrow = new Line2D
                {
                    Name = $"MovePathArrow_{index}",
                    Points = new[] { leftWing, tip, rightWing },
                    Width = Mathf.Max(lineWidth * 0.85f, 2.0f),
                    DefaultColor = MOVE_PATH_MARKER_COLOR,
                    JointMode = Line2D.LineJointMode.Round,
                    BeginCapMode = Line2D.LineCapMode.Round,
                    EndCapMode = Line2D.LineCapMode.Round,
                    Antialiased = true,
                    ZIndex = segDepth,
                    ZAsRelative = true,
                };
                _movementPathVisuals.Add(arrow);
            }

            if (index < _movement_path_coords.Count - 2)
            {
                var waypoint = new Polygon2D
                {
                    Name = $"MovePathWaypoint_{index}",
                    Position = p1,
                    Polygon = waypointPolygon,
                    Color = MOVE_PATH_MARKER_COLOR,
                    Antialiased = true,
                    ZIndex = GetGroundHighlightDrawDepth(toCoord),
                    ZAsRelative = true,
                };
                _movementPathVisuals.Add(waypoint);
            }
        }

        Vector2I destCoord = _movement_path_coords[^1];
        Vector2 destPos = _get_cell_anchor_position(destCoord, _get_cell_height(destCoord));
        int destDepth = GetGroundHighlightDrawDepth(destCoord);
        var destFill = new Polygon2D
        {
            Name = $"MovePathDestFill_{destCoord.X}_{destCoord.Y}",
            Position = destPos,
            Polygon = _build_tile_diamond_polygon(0.86f),
            Color = MOVE_PATH_DEST_FILL_COLOR,
            Antialiased = true,
            ZIndex = destDepth,
            ZAsRelative = true,
        };
        destFill.SetMeta("board_coord", destCoord);
        _movementPathVisuals.Add(destFill);

        var destOutline = new Line2D
        {
            Name = $"MovePathDestOutline_{destCoord.X}_{destCoord.Y}",
            Position = destPos,
            Points = _build_tile_diamond_polygon(0.88f),
            Width = Mathf.Max(tileSize.Y * 0.03f, 2.2f),
            DefaultColor = MOVE_PATH_DEST_OUTLINE_COLOR,
            Closed = true,
            Antialiased = true,
            ZIndex = destDepth,
            ZAsRelative = true,
        };
        destOutline.SetMeta("board_coord", destCoord);
        _movementPathVisuals.Add(destOutline);

        string badgeText = _movement_path_remaining >= 0
            ? $"移动 {_movement_path_cost}/{_movement_path_remaining}"
            : $"移动 {_movement_path_cost}";
        var badge = new PanelContainer
        {
            Name = "MovePathCostBadge",
            Position = destPos + new Vector2(-46.0f, -Mathf.Max(tileSize.Y * 0.58f, 34.0f)),
            CustomMinimumSize = new Vector2(92.0f, 24.0f),
            Size = new Vector2(92.0f, 24.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = TARGET_HIT_BADGE_ABSOLUTE_Z,
            ZAsRelative = false,
        };
        badge.AddThemeStyleboxOverride("panel", _get_move_path_cost_badge_style());
        var margin = new MarginContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        margin.AddThemeConstantOverride("margin_left", 8);
        margin.AddThemeConstantOverride("margin_top", 2);
        margin.AddThemeConstantOverride("margin_right", 8);
        margin.AddThemeConstantOverride("margin_bottom", 2);
        badge.AddChild(margin);
        var label = new Label
        {
            Name = "MovePathCostLabel",
            Text = badgeText,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 12);
        label.AddThemeColorOverride("font_color", MOVE_PATH_BADGE_TEXT_COLOR);
        margin.AddChild(label);
        _movementPathVisuals.Add(badge);
    }

    internal Vector2I PickHoveredUnit(Vector2 boardPosition)
    {
        Vector2I result = new(-1, -1);
        if (_snapshot == null || _input_layer == null) return result;
        int bestDepth = int.MinValue;
        bool hasRaisedWalls = HasRaisedWallInSnapshot();
        Vector2 global = ((Node2D)_input_layer.GetParent()).ToGlobal(boardPosition);
        foreach ((StringName id, Node2D token) in _unitNodesById)
        {
            BattleBoardUnitSnapshot unit = _snapshot.GetUnit(id);
            if (unit == null || !unit.IsAlive || !token.Visible || token.ZIndex < bestDepth) continue;
            Sprite2D sprite = token.TokenBody();
            bool hit;
            if (sprite?.Texture != null && _unitSpriteHitMasks.TryGetValue(sprite.Texture, out var mask))
            {
                Vector2 pixel = sprite.ToLocal(global) + sprite.Texture.GetSize() * 0.5f - mask.Margin;
                int x = Mathf.FloorToInt(pixel.X), y = Mathf.FloorToInt(pixel.Y);
                hit = x >= 0 && y >= 0 && x < mask.Size.X && y < mask.Size.Y
                    && mask.Pixels[y * mask.Size.X + x];
            }
            else
            {
                Label glyph = token.TokenGlyph();
                hit = glyph?.Visible == true && new Rect2(glyph.Position, glyph.Size).HasPoint(token.ToLocal(global));
            }
            if (!hit) continue;
            // Visible terrain and raised stone walls in front of this unit still occlude its body.
            if (IsOccludedByForegroundTerrainArt(boardPosition, token.ZIndex, hasRaisedWalls))
                continue;
            bestDepth = token.ZIndex;
            result = unit.AnchorCoord;
        }
        return result;
    }

    private bool HasRaisedWallInSnapshot()
    {
        if (_snapshot?.Edges == null)
            return false;
        foreach (BattleBoardEdgeSnapshot edge in _snapshot.Edges)
        {
            if (edge != null && edge.HasFeatureFace)
                return true;
        }
        return false;
    }

    private bool IsOccludedByForegroundTerrainArt(
        Vector2 boardPosition,
        int unitDepth,
        bool includeRaisedWalls
    )
    {
        foreach (Node2D node in _terrainArtNodes)
        {
            if (!node.Visible || node.ZIndex <= unitDepth || node is not BattleTerrainPaintLayer layer)
                continue;
            string name = layer.Name.ToString();
            if (!IsOccludingTerrainArtLayer(name, includeRaisedWalls))
                continue;
            foreach (BattleTerrainPaintLayer.Patch patch in layer.Patches)
            {
                if (Geometry2D.IsPointInPolygon(boardPosition, patch.Points))
                    return true;
            }
        }
        return false;
    }

    internal bool IsCellOccludedByForegroundRaisedWall(Vector2 boardPosition, Vector2I coord)
    {
        if (_snapshot == null || !HasRaisedWallInSnapshot())
            return false;
        int cellHighlightDepth = GetCellDrawDepth(coord) + GROUND_HIGHLIGHT_Z_OFFSET;
        foreach (Node2D node in _terrainArtNodes)
        {
            if (
                !node.Visible
                || node.ZIndex <= cellHighlightDepth
                || node is not BattleTerrainPaintLayer layer
            )
                continue;
            string name = layer.Name.ToString();
            if (!IsRaisedWallArtLayer(name))
                continue;
            foreach (BattleTerrainPaintLayer.Patch patch in layer.Patches)
            {
                if (Geometry2D.IsPointInPolygon(boardPosition, patch.Points))
                    return true;
            }
        }
        return false;
    }

    private static bool IsRaisedWallArtLayer(string name) =>
        name.StartsWith("RaisedWall_", StringComparison.Ordinal)
        || name.StartsWith("WallEnd_", StringComparison.Ordinal)
        || name.StartsWith("WallCap_", StringComparison.Ordinal);

    private static bool IsOccludingTerrainArtLayer(string name, bool includeRaisedWalls) =>
        name.StartsWith("PaintTop", StringComparison.Ordinal)
        || name.StartsWith("PaintFace", StringComparison.Ordinal)
        || (includeRaisedWalls && IsRaisedWallArtLayer(name));
}
