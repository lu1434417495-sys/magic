using System;
using System.Collections.Generic;
using Godot;

public sealed partial class BattleBoardController
{
    private readonly List<Node2D> _terrainArtNodes = new();
    private readonly Dictionary<Vector2I, Sprite2D> _paintedMarkers = new();
    private ImageTexture _terrainArtData;
    private ShaderMaterial _terrainArtMaterial;
    private Texture2D _paintedGround;
    private Texture2D _paintedRock;
    private Texture2D _paintedTree;
    private Texture2D _paintedScrub;
    private ShaderMaterial _paintedCliffMaterial;
    private ShaderMaterial _paintedGridMaterial;
    internal int PaintedSurfaceCount { get; private set; }
    internal ulong TerrainArtGeneration { get; private set; }

    private void InitializeTerrainArt()
    {
        if (_terrainArtMaterial != null)
            return;
        string paintedArtDir = _render_profile.PaintedAssetDirectory;
        _paintedGround = EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>($"{paintedArtDir}/sandstone_ground.png");
        _paintedRock = EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>($"{paintedArtDir}/sandstone_cliff.png");
        _paintedTree = EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>($"{paintedArtDir}/canyon_oak.png");
        _paintedScrub = EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>($"{paintedArtDir}/canyon_scrub.png");
        _paintedCliffMaterial = EngineAssetAccess.ResolveCodeAssetBorrowed<ShaderMaterial>(
            "res://scenes/ui/styles/battle_painted_cliff_material.tres");
        _paintedGridMaterial = EngineAssetAccess.ResolveCodeAssetBorrowed<ShaderMaterial>(
            "res://scenes/ui/styles/battle_tactical_grid_material.tres");
        _terrainArtData = OwnRenderResource(new ImageTexture(), "painted-terrain-data");
        _terrainArtMaterial = OwnRenderResource(new ShaderMaterial
        {
            Shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_painted_ground.gdshader"),
        }, "painted-terrain-material");
        _terrainArtMaterial.SetShaderParameter("terrain_data", _terrainArtData);
    }

    private void DrawTerrainArt(List<BattleBoardCellSnapshot> cells)
    {
        if (_input_layer == null || _snapshot == null || cells.Count == 0)
            return;
        InitializeTerrainArt();
        UpdateTerrainArtData(cells);
        TerrainArtGeneration++;
        // TileMap occupancy remains the common input/debug representation. The painted
        // surface uses the exact same MapToLocal anchors and profile height step.
        foreach (TileMapLayer layer in _top_layers) layer.Visible = false;
        foreach (TileMapLayer layer in _edge_drop_east_layers) layer.Visible = false;
        foreach (TileMapLayer layer in _edge_drop_south_layers) layer.Visible = false;
        foreach (TileMapLayer layer in _wall_east_layers) layer.Visible = false;
        foreach (TileMapLayer layer in _wall_south_layers) layer.Visible = false;
        foreach (TileMapLayer layer in _overlay_layers) layer.Visible = false;
        foreach (TileMapLayer layer in _marker_layers) layer.Visible = false;

        Vector2 origin = _input_layer.MapToLocal(Vector2I.Zero);
        Vector2 axisX = _input_layer.MapToLocal(Vector2I.Right) - origin;
        Vector2 axisY = _input_layer.MapToLocal(Vector2I.Down) - origin;
        Vector2[] corners = { new(-0.5f,-0.5f), new(0.5f,-0.5f), new(0.5f,0.5f), new(-0.5f,0.5f) };
        var tops = new Dictionary<(int Row, int Height), BattleTerrainPaintLayer>();
        var grids = new Dictionary<(int Row, int Height), BattleTerrainPaintLayer>();
        var edges = new Dictionary<(int Row, int Height, bool Wall, bool Right), BattleTerrainPaintLayer>();
        // Match the original outside datum: generated terrain starts at height 4–8,
        // with its full rock body extending down to zero. Never raise the base to
        // follow the lowest surface. Only extend it downward for zero/negative terrain.
        int floor = 0;
        int minCellHeight = int.MaxValue;
        int maxCellHeight = int.MinValue;
        foreach (BattleBoardCellSnapshot cell in cells)
        {
            if (cell == null || !_is_cell_inside_battle(cell.Coord)) continue;
            floor = Math.Min(floor, cell.Height - 1);
            minCellHeight = Math.Min(minCellHeight, cell.Height);
            maxCellHeight = Math.Max(maxCellHeight, cell.Height);
        }
        bool hasElevationVariation = minCellHeight < maxCellHeight;
        DrawBattleBackground(origin, axisX, axisY, floor);
        foreach (BattleBoardCellSnapshot cell in cells)
        {
            if (!_is_cell_inside_battle(cell.Coord)) continue;
            int height = Mathf.Clamp(cell.Height, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT);
            int row = cell.Coord.X + cell.Coord.Y;
            var key = (row, height);
            int depth = GetCellDrawDepth(cell.Coord);
            if (!tops.TryGetValue(key, out BattleTerrainPaintLayer top))
            {
                top = AddTerrainPaintLayer($"PaintTopH{height}R{row}", depth,
                    _paintedGround, _terrainArtMaterial);
                tops.Add(key, top);
                // Grid lines belong to the ground. A rear terrace must never cut
                // through a tree standing in front of it, regardless of elevation.
                grids.Add(key, AddTerrainPaintLayer($"TacticalGridH{height}R{row}",
                    depth + 4, null, _paintedGridMaterial));
            }
            Vector2 anchor = _input_layer.MapToLocal(cell.Coord) - new Vector2(0, height * _get_visual_height_step());
            var points = new Vector2[4];
            var uvs = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                points[i] = anchor + axisX * corners[i].X + axisY * corners[i].Y;
                uvs[i] = (Vector2)cell.Coord + corners[i];
            }
            top.Patches.Add(new(points, uvs, Colors.White));
            grids[key].Patches.Add(new(points, uvs, Colors.White));
            PaintedSurfaceCount++;
            if (cell.IlluminationKind == BattleIlluminationKind.Dark)
                DrawDarknessCell(cell, anchor, points, axisX, axisY, depth);
            else if (cell.IlluminationKind == BattleIlluminationKind.Dim)
                DrawDimCell(cell, points, depth);
            if (cell.LocalIllumination.Kind == BattleLocalIlluminationKind.EquipmentLight)
                AddTerrainArtNode(new Polygon2D
                {
                    Name = $"EquipmentLight_{cell.Coord.X}_{cell.Coord.Y}",
                    Polygon = points,
                    Color = new Color(1f, 0.86f, 0.4f, 0.18f),
                    ZIndex = depth + 2,
                });
            if (cell.LocalIllumination.IsMoonlit)
            {
                int moonlightSource = _get_source_id(SOURCE_LOCAL_MOONLIGHT, cell.Coord);
                if (moonlightSource >= 0)
                {
                    AddTerrainArtNode(
                        CreateGroundTileSprite(
                            cell.Coord,
                            moonlightSource,
                            depth + 2,
                            $"LocalMoonlight_{cell.Coord.X}_{cell.Coord.Y}"
                        )
                    );
                }
            }
            List<int> overlaySources = _collect_overlay_source_ids(cell);
            for (int i = overlaySources.Count - 1; i >= 0; i--)
            {
                string overlayName = i == 0
                    ? $"PaintOverlay_{cell.Coord.X}_{cell.Coord.Y}"
                    : $"PaintOverlay_{cell.Coord.X}_{cell.Coord.Y}_{i}";
                AddTerrainArtNode(CreateGroundTileSprite(cell.Coord, overlaySources[i], depth + 3, overlayName));
            }
            if (hasElevationVariation)
                TryDrawElevationCue(cell, anchor, axisX, axisY, depth, maxCellHeight);
            if (cell.BaseTerrain == TERRAIN_FOREST)
                DrawPaintedTree(cell, anchor);
        }
        var decoratedCoords = new HashSet<Vector2I>();
        foreach (BattleBoardEdgeSnapshot edge in _snapshot.Edges)
        {
            foreach (int height in edge.DropFaceLayerHeights)
            {
                // The outer cutaway is drawn separately down to the visual floor.
                if (!_snapshot.ContainsCell(edge.NeighborCoord)) continue;
                DrawPaintedFace(edge, height, false, edges, axisX, axisY);
            }
            if (edge.HasFeatureFace)
                DrawRaisedWall(edge, axisX, axisY);
            if (edge.BlocksMovement)
                DrawBlockedBoundary(edge, axisX, axisY);
            BattleBoardCellSnapshot cell = _snapshot.GetCell(edge.OriginCoord);
            if (cell == null || !edge.HasDropFace) continue;
            int variant = _get_variant_index(cell.Coord, 13, 77);
            if (cell.BaseTerrain != TERRAIN_FOREST && !IsPaintedWater(cell.BaseTerrain)
                && variant >= 8 && decoratedCoords.Add(cell.Coord))
            {
                int height = Mathf.Clamp(cell.Height, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT);
                Vector2 anchor = _input_layer.MapToLocal(cell.Coord)
                    - new Vector2(0, height * _get_visual_height_step());
                Vector2 direction = edge.Direction == Vector2I.Right ? axisX : axisY;
                AddPaintedScrub(anchor + direction * 0.43f, 120 + variant * 8,
                    GetCellDrawDepth(cell.Coord) + 6, 1f, $"RimScrub_{cell.Coord.X}_{cell.Coord.Y}");
            }
        }
        // Runtime boundary faces use height zero as their outside datum. Extend the
        // decorative map cutaway to the lowest visible terrace, including depressions.
        // This is outside the playable cells and contributes no movement geometry.
        foreach (BattleBoardCellSnapshot cell in cells)
        {
            foreach (Vector2I direction in new[] { Vector2I.Right, Vector2I.Down })
            {
                if (_snapshot.ContainsCell(cell.Coord + direction)) continue;
                var boundary = new BattleBoardEdgeSnapshot(cell.Coord, cell.Coord + direction,
                    direction, Array.Empty<int>(), BattleEdgeRenderKind.None, 0, cell.Height, false);
                for (int height = cell.Height; height > floor; height--)
                    DrawPaintedFace(boundary, height, false, edges, axisX, axisY);
            }
        }
    }

    private void UpdateTerrainArtData(List<BattleBoardCellSnapshot> cells)
    {
        using var request = new NativeLeaseScope("BattleBoardController.terrain-paint-upload", LifetimeDomain.Request);
        Image data = request.Own(Image.CreateEmpty(_snapshot.MapSize.X, _snapshot.MapSize.Y,
            false, Image.Format.Rgba8), "terrain-map-image");
        data.Fill(Colors.Transparent);
        foreach (BattleBoardCellSnapshot cell in cells)
        {
            if (!_is_cell_inside_battle(cell.Coord)) continue;
            float water = cell.BaseTerrain == TERRAIN_SHALLOW_WATER || cell.BaseTerrain == TERRAIN_WATER ? 0.8f
                : cell.BaseTerrain == TERRAIN_FLOWING_WATER ? 0.9f
                : cell.BaseTerrain == TERRAIN_DEEP_WATER ? 1f : 0f;
            data.SetPixelv(cell.Coord, new Color(water, cell.BaseTerrain == TERRAIN_FOREST ? 1f : 0f,
                cell.BaseTerrain == TERRAIN_MUD ? 1f : 0f, (Mathf.Clamp(cell.Height, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT) - MIN_RENDER_HEIGHT + 1f) / 16f));
        }
        _terrainArtData.SetImage(data);
        _terrainArtMaterial.SetShaderParameter("map_size", (Vector2)_snapshot.MapSize);
    }

    private void DrawPaintedFace(BattleBoardEdgeSnapshot edge, int height, bool wall,
        Dictionary<(int Row, int Height, bool Wall, bool Right), BattleTerrainPaintLayer> layers,
        Vector2 axisX, Vector2 axisY)
    {
        if (height < MIN_RENDER_HEIGHT || height > MAX_RENDER_HEIGHT) return;
        bool right = edge.Direction == Vector2I.Right;
        int row = edge.OriginCoord.X + edge.OriginCoord.Y;
        int z = GetCellDrawDepth(edge.OriginCoord) - 1;
        var key = (row, height, wall, right);
        if (!layers.TryGetValue(key, out BattleTerrainPaintLayer layer))
        {
            layer = AddTerrainPaintLayer($"PaintFaceR{row}H{height}_{wall}_{right}", z,
                _paintedRock, _paintedCliffMaterial);
            layers.Add(key, layer);
        }
        Vector2 coord = edge.OriginCoord;
        Vector2 anchor = _input_layer.MapToLocal(edge.OriginCoord) - new Vector2(0, height * _get_visual_height_step());
        Vector2 a = anchor + (right ? (axisX - axisY) * 0.5f : (axisX + axisY) * 0.5f);
        Vector2 b = anchor + (right ? (axisX + axisY) * 0.5f : (axisY - axisX) * 0.5f);
        // Shared world UVs run through the entire face, across both tile and height seams.
        float along = right ? coord.Y : -coord.X;
        float span = 5.5f;
        Vector2[] uvs = { new(along / span, -height * 0.14f), new((along + 1) / span, -height * 0.14f),
            new((along + 1) / span, -(height - 1) * 0.14f), new(along / span, -(height - 1) * 0.14f) };
        Vector2 down = new(0, _get_visual_height_step() + 0.5f);
        float light = 0.82f + height * 0.018f;
        Color tint = right ? new Color(0.73f,0.78f,0.80f) : new Color(1.03f,0.99f,0.91f);
        layer.Patches.Add(new(new[] { a, b, b + down, a + down }, uvs, tint * new Color(light,light,light)));
        // The sun catches the lip once, not at every stacked height band.
        bool lip = wall || height == edge.FromHeight;
        if (lip)
        {
            var rim = AddTerrainPaintLayer($"RockLip_{edge.OriginCoord.X}_{edge.OriginCoord.Y}_{height}_{right}",
                GetCellDrawDepth(edge.OriginCoord) + 1, null, null);
            rim.Strokes.Add(new(new[] { a, b }, new Color(0.29f,0.23f,0.16f,0.34f), 5f));
            rim.Strokes.Add(new(new[] { a - new Vector2(0,1.5f), b - new Vector2(0,1.5f) },
                new Color(1f,0.85f,0.57f,0.5f), 1.5f));
        }
    }

    private void DrawPaintedTree(BattleBoardCellSnapshot cell, Vector2 anchor)
    {
        int variant = _get_variant_index(cell.Coord, 7, 53);
        float width = 188f + variant * 8f;
        float scale = width / _paintedTree.GetWidth();
        // Contact shadows sit on the same terrace, below trees and tactical markers.
        var shadow = AddTerrainPaintLayer($"TreeShadow_{cell.Coord.X}_{cell.Coord.Y}",
            GetCellDrawDepth(cell.Coord) + 2, null, null);
        for (int ring = 0; ring < 8; ring++)
        {
            var points = new Vector2[24];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * Mathf.Tau / points.Length;
                points[i] = anchor + new Vector2(27,9) + new Vector2(Mathf.Cos(angle)*(74-ring*4), Mathf.Sin(angle)*(29-ring*1.5f));
            }
            shadow.Patches.Add(new(points, null, new Color(0.17f,0.22f,0.17f,0.025f)));
        }
        var tree = new Sprite2D
        {
            Name = $"PaintedOak_{cell.Coord.X}_{cell.Coord.Y}",
            Texture = _paintedTree,
            Position = anchor + new Vector2((variant - 3) * 3f, -_paintedTree.GetHeight() * scale * 0.47f),
            Scale = new Vector2(scale * (0.96f + variant * 0.012f), scale),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            ZIndex = GetCellDrawDepth(cell.Coord) + 6,
            Modulate = new Color(1f - variant * 0.012f, 1f - variant * 0.009f, 1f),
        };
        AddTerrainArtNode(tree);
    }

    private void DrawBattleBackground(Vector2 origin, Vector2 axisX, Vector2 axisY, int floor)
    {
        var background = AddTerrainPaintLayer("BattleBackground", -4096, null, null);
        Vector2[] coords = { new(-50,-50), new(80,-50), new(80,80), new(-50,80) };
        var points = new Vector2[4];
        for (int i = 0; i < 4; i++)
        {
            points[i] = origin + axisX * coords[i].X + axisY * coords[i].Y - new Vector2(0, floor * _get_visual_height_step());
        }
        background.Patches.Add(new(points, null, BattleBoardRenderProfile.BackgroundColor));
    }

    private static bool IsPaintedWater(StringName terrain) => terrain == TERRAIN_WATER
        || terrain == TERRAIN_SHALLOW_WATER || terrain == TERRAIN_FLOWING_WATER || terrain == TERRAIN_DEEP_WATER;

    private void AddPaintedScrub(Vector2 anchor, float width, int z, float light, string name)
    {
        float scale = width / _paintedScrub.GetWidth();
        AddTerrainArtNode(new Sprite2D
        {
            Name = name, Texture = _paintedScrub, Scale = Vector2.One * scale,
            Position = anchor - new Vector2(0, _paintedScrub.GetHeight() * scale * 0.36f),
            ZIndex = z, Modulate = new Color(light, light, light),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        });
    }

    private BattleTerrainPaintLayer AddTerrainPaintLayer(string name, int z, Texture2D texture, Material material)
    {
        var layer = new BattleTerrainPaintLayer { Name = name, ZIndex = z, Texture = texture,
            Material = material, TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps };
        AddTerrainArtNode(layer);
        return layer;
    }

    private void AddTerrainArtNode(Node2D node)
    {
        _terrainArtNodes.Add(node);
        _input_layer.GetParent().AddChild(node);
    }

    // The isometric ground diagonal is depth; elevation only moves artwork upward.
    // Every column's faces, surface and occupants share this band, so a foreground
    // cliff can occlude a rear tree, but a rear cliff cannot erase a foreground crown.
    private int GetCellDrawDepth(Vector2I coord) =>
        (coord.X + coord.Y - (_snapshot.MapSize.X + _snapshot.MapSize.Y - 2) / 2) * LAYER_Z_STRIDE;

    private Sprite2D CreateGroundTileSprite(Vector2I coord, int sourceId, int depth, string name)
    {
        var source = (TileSetAtlasSource)_tile_set.GetSource(sourceId);
        TileData tile = source.GetTileData(Vector2I.Zero, 0);
        return new Sprite2D
        {
            Name = name,
            Texture = source.Texture,
            RegionEnabled = true,
            RegionRect = source.GetTileTextureRegion(Vector2I.Zero),
            Material = tile.Material,
            Modulate = tile.Modulate,
            Position = _get_cell_anchor_position(coord, _get_cell_height(coord)) - tile.TextureOrigin,
            ZIndex = depth,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
    }

    private void SetPaintedMarker(Vector2I coord, int sourceId)
    {
        if (_paintedMarkers.Remove(coord, out Sprite2D old)) old.Free();
        Sprite2D marker = CreateGroundTileSprite(coord, sourceId, GetCellDrawDepth(coord) + 5,
            $"PaintMarker_{coord.X}_{coord.Y}");
        _paintedMarkers.Add(coord, marker);
        _input_layer.GetParent().AddChild(marker);
    }

    private void ClearPaintedMarkers()
    {
        foreach (Sprite2D marker in _paintedMarkers.Values) marker.Free();
        _paintedMarkers.Clear();
    }

    private void ClearTerrainArtNodes()
    {
        ClearPaintedMarkers();
        foreach (Node2D node in _terrainArtNodes)
        {
            if (!GodotObject.IsInstanceValid(node)) continue;
            node.GetParent()?.RemoveChild(node);
            node.Free();
        }
        _terrainArtNodes.Clear();
        PaintedSurfaceCount = 0;
    }

    private void DrawDarknessCell(
        BattleBoardCellSnapshot cell,
        Vector2 anchor,
        Vector2[] points,
        Vector2 axisX,
        Vector2 axisY,
        int depth
    )
    {
        AddTerrainArtNode(new Polygon2D
        {
            Name = $"DarknessShade_{cell.Coord.X}_{cell.Coord.Y}",
            Polygon = points,
            Color = new Color(0.035f, 0.025f, 0.095f, 0.64f),
            ZIndex = depth + 2,
        });
        var corePoints = new Vector2[4];
        for (int i = 0; i < 4; i++)
            corePoints[i] = anchor.Lerp(points[i], 0.72f);
        AddTerrainArtNode(new Polygon2D
        {
            Name = $"DarknessCore_{cell.Coord.X}_{cell.Coord.Y}",
            Polygon = corePoints,
            Color = new Color(0.015f, 0.01f, 0.055f, 0.28f),
            ZIndex = depth + 2,
        });

        // Subtle perimeter boundary on edges adjoining non-dark cells.
        (Vector2I Dir, int StartIdx, int EndIdx)[] edges =
        {
            (Vector2I.Up, 0, 1),
            (Vector2I.Right, 1, 2),
            (Vector2I.Down, 2, 3),
            (Vector2I.Left, 3, 0),
        };
        BattleTerrainPaintLayer boundary = null;
        foreach ((Vector2I dir, int startIdx, int endIdx) in edges)
        {
            BattleBoardCellSnapshot neighbor = _snapshot.GetCell(cell.Coord + dir);
            if (neighbor != null && neighbor.IlluminationKind == BattleIlluminationKind.Dark)
                continue;
            boundary ??= AddTerrainPaintLayer(
                $"DarknessBoundary_{cell.Coord.X}_{cell.Coord.Y}",
                depth + 3,
                null,
                null
            );
            Vector2 a = points[startIdx].Lerp(anchor, 0.03f);
            Vector2 b = points[endIdx].Lerp(anchor, 0.03f);
            boundary.Strokes.Add(new(new[] { a, b }, new Color(0.05f, 0.03f, 0.14f, 0.66f), 6.2f));
            boundary.Strokes.Add(new(new[] { a, b }, new Color(0.58f, 0.44f, 0.88f, 0.80f), 2.1f));
            Vector2 mid = a.Lerp(b, 0.5f);
            Vector2 inward = (anchor - mid).Normalized();
            boundary.Strokes.Add(
                new(
                    new[] { mid, mid + inward * 6.5f },
                    new Color(0.76f, 0.64f, 0.98f, 0.74f),
                    1.6f
                )
            );
        }
    }

    private void DrawDimCell(BattleBoardCellSnapshot cell, Vector2[] points, int depth)
    {
        AddTerrainArtNode(new Polygon2D
        {
            Name = $"DimShade_{cell.Coord.X}_{cell.Coord.Y}",
            Polygon = points,
            Color = new Color(0.05f, 0.07f, 0.15f, 0.22f),
            ZIndex = depth + 2,
        });
        (Vector2I Dir, int StartIdx, int EndIdx)[] edges =
        {
            (Vector2I.Up, 0, 1),
            (Vector2I.Right, 1, 2),
            (Vector2I.Down, 2, 3),
            (Vector2I.Left, 3, 0),
        };
        BattleTerrainPaintLayer boundary = null;
        foreach ((Vector2I dir, int startIdx, int endIdx) in edges)
        {
            BattleBoardCellSnapshot neighbor = _snapshot.GetCell(cell.Coord + dir);
            if (neighbor == null || neighbor.IlluminationKind != BattleIlluminationKind.Bright)
                continue;
            boundary ??= AddTerrainPaintLayer(
                $"DimBoundary_{cell.Coord.X}_{cell.Coord.Y}",
                depth + 3,
                null,
                null
            );
            boundary.Strokes.Add(
                new(
                    new[] { points[startIdx], points[endIdx] },
                    new Color(0.76f, 0.80f, 0.92f, 0.28f),
                    1.6f
                )
            );
        }
    }

    private void TryDrawElevationCue(
        BattleBoardCellSnapshot cell,
        Vector2 anchor,
        Vector2 axisX,
        Vector2 axisY,
        int depth,
        int maxMapHeight
    )
    {
        BattleBoardCellSnapshot east = _snapshot.GetCell(cell.Coord + Vector2I.Right);
        BattleBoardCellSnapshot south = _snapshot.GetCell(cell.Coord + Vector2I.Down);
        BattleBoardCellSnapshot west = _snapshot.GetCell(cell.Coord + Vector2I.Left);
        BattleBoardCellSnapshot north = _snapshot.GetCell(cell.Coord + Vector2I.Up);

        bool dropEast = east != null && east.Height < cell.Height;
        bool dropSouth = south != null && south.Height < cell.Height;
        bool riseWest = west != null && west.Height < cell.Height;
        bool riseNorth = north != null && north.Height < cell.Height;
        bool hasHigherRim = dropEast || dropSouth || riseWest || riseNorth;

        bool isDepressionRim =
            cell.Height < 0
            && cell.Height < maxMapHeight
            && (
                (east != null && east.Height > cell.Height)
                || (south != null && south.Height > cell.Height)
                || (west != null && west.Height > cell.Height)
                || (north != null && north.Height > cell.Height)
            );

        if (!hasHigherRim && !isDepressionRim)
            return;

        // Tuck the elevation pip cleanly near the terrace rim so flat ground stays uncluttered
        // and the tile center remains clear for units and water contrast sampling.
        Vector2 offset = Vector2.Zero;
        if (dropEast) offset += axisX * 0.28f;
        if (dropSouth) offset += axisY * 0.28f;
        if (offset == Vector2.Zero)
        {
            if (riseWest) offset -= axisX * 0.28f;
            if (riseNorth) offset -= axisY * 0.28f;
        }
        if (offset == Vector2.Zero)
            offset = (axisX + axisY) * 0.24f;
        if (offset.Length() > axisX.Length() * 0.34f)
            offset = offset.Normalized() * (axisX.Length() * 0.34f);

        var badge = new BattleElevationCueBadge
        {
            Name = $"ElevationCue_{cell.Coord.X}_{cell.Coord.Y}",
            Position = anchor + offset,
            ZIndex = depth + 4,
        };
        badge.Configure(cell.Height, isDepression: cell.Height < 0);
        AddTerrainArtNode(badge);
    }

    private void ClearTerrainArtResources()
    {
        _terrainArtData = null;
        _terrainArtMaterial = null;
        _paintedGround = null;
        _paintedRock = null;
        _paintedTree = null;
        _paintedScrub = null;
        _paintedCliffMaterial = null;
        _paintedGridMaterial = null;
    }
}

/// <summary>Compact ground-plane terrace elevation pip with zero owned native resources.</summary>
internal sealed partial class BattleElevationCueBadge : Node2D
{
    private static readonly Color ElevatedBg = new(0.06f, 0.055f, 0.045f, 0.78f);
    private static readonly Color ElevatedBorder = new(0.78f, 0.66f, 0.40f, 0.80f);
    private static readonly Color ElevatedText = new(0.95f, 0.90f, 0.76f, 0.96f);
    private static readonly Color DepressionBg = new(0.05f, 0.07f, 0.10f, 0.80f);
    private static readonly Color DepressionBorder = new(0.50f, 0.70f, 0.86f, 0.82f);
    private static readonly Color DepressionText = new(0.84f, 0.92f, 0.98f, 0.96f);

    private string _label = "";
    private bool _isDepression;

    internal void Configure(int height, bool isDepression)
    {
        _label = $"H{height}";
        _isDepression = isDepression;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (string.IsNullOrEmpty(_label))
            return;
        float halfW = _label.Length >= 3 ? 17.0f : 14.0f;
        const float halfH = 9.0f;
        const float bevel = 3.0f;
        Vector2[] pill =
        {
            new(-halfW + bevel, -halfH),
            new(halfW - bevel, -halfH),
            new(halfW, -halfH + bevel),
            new(halfW, halfH - bevel),
            new(halfW - bevel, halfH),
            new(-halfW + bevel, halfH),
            new(-halfW, halfH - bevel),
            new(-halfW, -halfH + bevel),
        };
        Color bg = _isDepression ? DepressionBg : ElevatedBg;
        Color border = _isDepression ? DepressionBorder : ElevatedBorder;
        Color textColor = _isDepression ? DepressionText : ElevatedText;
        DrawColoredPolygon(pill, bg);
        var outline = new Vector2[pill.Length + 1];
        Array.Copy(pill, outline, pill.Length);
        outline[pill.Length] = pill[0];
        DrawPolyline(outline, border, 1.3f, true);

        Font font = ThemeDB.FallbackFont;
        if (font == null)
            return;
        const int fontSize = 12;
        Vector2 textSize = font.GetStringSize(_label, HorizontalAlignment.Center, -1, fontSize);
        float ascent = font.GetAscent(fontSize);
        Vector2 pos = new(-textSize.X * 0.5f, (ascent - font.GetDescent(fontSize)) * 0.5f);
        DrawStringOutline(font, pos, _label, HorizontalAlignment.Left, -1, fontSize, 3, new Color(0.02f, 0.02f, 0.02f, 0.92f));
        DrawString(font, pos, _label, HorizontalAlignment.Left, -1, fontSize, textColor);
    }
}
