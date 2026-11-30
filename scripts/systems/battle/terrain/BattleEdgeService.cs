using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public sealed class BattleEdgeService
{
    private static readonly Vector2I DirectionEast = Vector2I.Right;
    private static readonly Vector2I DirectionSouth = Vector2I.Down;
    private const int DirectionIndexEast = 0;
    private const int DirectionIndexSouth = 1;
    private const int BoundaryRenderHeight = 0;

    private readonly struct EdgeLookup
    {
        public readonly bool Valid;
        public readonly Vector3I Key;

        public EdgeLookup(bool valid, Vector3I key)
        {
            Valid = valid;
            Key = key;
        }
    }

    private void EnsureRuntimeEdgeFaces(BattleState state)
    {
        if (state == null)
        {
            return;
        }
        bool reusedShared = state.EnsureSharedRuntimeEdgeFacesValid();
        if (!state.runtime_edges_dirty && state.RuntimeEdgeFaceCount > 0)
        {
            if (reusedShared && state.IsDetachedPreview)
                BattlePreviewCopyDiagnostics.RecordRuntimeEdgeRootReuse();
            return;
        }
        IReadOnlyDictionary<Vector2I, BattleCellState> cells = state.CellIndex;
        Dictionary<Vector3I, BattleEdgeFaceState> edgeFaces = BuildEdgeFacesForCells(
            cells,
            state.map_size
        );
        ApplyTemporaryEdgeFeatures(edgeFaces, state.GetTemporaryEdgeFeaturesForProjection());
        state.ReplaceRuntimeEdgeFaces(edgeFaces);
        state.runtime_edges_dirty = false;
        BattlePreviewCopyDiagnostics.RecordRuntimeEdgeRebuild(
            state.IsDetachedPreview,
            cells?.Count ?? 0,
            edgeFaces.Count
        );
    }

    internal void MarkRuntimeEdgeFacesDirty(BattleState state)
    {
        if (state != null)
        {
            state.MarkRuntimeEdgesDirty();
        }
    }

    internal Dictionary<Vector3I, BattleEdgeFaceState> BuildEdgeFacesForCells(
        IReadOnlyDictionary<Vector2I, BattleCellState> cells,
        Vector2I map_size,
        IReadOnlyDictionary<Vector2I, List<BattleCellState>> cell_columns = null
    )
    {
        _ = cell_columns;
        var edgeFaces = new Dictionary<Vector3I, BattleEdgeFaceState>();
        int maxY = Math.Max(map_size.Y, 0);
        int maxX = Math.Max(map_size.X, 0);
        for (int y = 0; y < maxY; y++)
        {
            for (int x = 0; x < maxX; x++)
            {
                var originCoord = new Vector2I(x, y);
                BattleCellState originCell = GetCell(cells, originCoord);
                if (originCell == null)
                {
                    continue;
                }
                edgeFaces[BuildEdgeKey(originCoord, DirectionIndexEast)] = BuildEdgeFace(
                    cells,
                    originCoord,
                    originCell,
                    DirectionEast
                );
                edgeFaces[BuildEdgeKey(originCoord, DirectionIndexSouth)] = BuildEdgeFace(
                    cells,
                    originCoord,
                    originCell,
                    DirectionSouth
                );
            }
        }
        return edgeFaces;
    }

    internal List<BattleEdgeFaceState> GetAllEdgeFaces(BattleState state)
    {
        var results = new List<BattleEdgeFaceState>();
        if (state == null)
        {
            return results;
        }
        EnsureRuntimeEdgeFaces(state);
        foreach (BattleEdgeFaceState edgeFace in state.ProjectRuntimeEdgeFaces().Values)
        {
            if (edgeFace != null)
            {
                results.Add(edgeFace);
            }
        }
        return results;
    }

    public BattleEdgeFaceState GetEdgeFace(
        BattleState state,
        Vector2I from_coord,
        Vector2I to_coord
    )
    {
        if (state == null)
        {
            return null;
        }
        EnsureRuntimeEdgeFaces(state);
        return GetEdgeFaceFromCache(state.ProjectRuntimeEdgeFaces(), from_coord, to_coord);
    }

    internal IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> GetRuntimeEdgeFacesReadOnly(
        BattleState state
    )
    {
        if (state == null)
        {
            return null;
        }
        EnsureRuntimeEdgeFaces(state);
        return state.ProjectRuntimeEdgeFaces();
    }

    internal static BattleEdgeFaceState GetEdgeFaceInCache(
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
        int fromX,
        int fromY,
        int toX,
        int toY
    )
    {
        if (edgeFaces == null)
        {
            return null;
        }
        int dx = toX - fromX;
        int dy = toY - fromY;
        Vector3I key;
        if (dx == 1 && dy == 0)
        {
            key = new Vector3I(fromX, fromY, DirectionIndexEast);
        }
        else if (dx == -1 && dy == 0)
        {
            key = new Vector3I(toX, toY, DirectionIndexEast);
        }
        else if (dx == 0 && dy == 1)
        {
            key = new Vector3I(fromX, fromY, DirectionIndexSouth);
        }
        else if (dx == 0 && dy == -1)
        {
            key = new Vector3I(toX, toY, DirectionIndexSouth);
        }
        else
        {
            return null;
        }
        if (edgeFaces is Dictionary<Vector3I, BattleEdgeFaceState> concrete)
        {
            return concrete.TryGetValue(key, out BattleEdgeFaceState concreteFace)
                ? concreteFace
                : null;
        }
        return edgeFaces.TryGetValue(key, out BattleEdgeFaceState edgeFace)
            ? edgeFace
            : null;
    }

    internal static bool IsTraversableInCache(
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
        int fromX,
        int fromY,
        int toX,
        int toY
    )
    {
        BattleEdgeFaceState edgeFace = GetEdgeFaceInCache(edgeFaces, fromX, fromY, toX, toY);
        return edgeFace != null
            && !edgeFace.feature_blocks_move
            && edgeFace.height_difference <= 1;
    }

    private BattleEdgeFaceState GetEdgeFaceFromCache(
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edge_faces,
        Vector2I from_coord,
        Vector2I to_coord
    )
    {
        EdgeLookup lookup = ResolveLookupKey(from_coord, to_coord);
        if (!lookup.Valid)
        {
            return null;
        }
        return GetEdgeFaceFromDictionary(edge_faces, lookup.Key);
    }

    internal bool IsTraversableBetween(BattleState state, Vector2I from_coord, Vector2I to_coord)
    {
        return IsEdgeFaceTraversable(GetEdgeFace(state, from_coord, to_coord));
    }

    internal bool IsTraversableInCache(
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edge_faces,
        Vector2I from_coord,
        Vector2I to_coord
    )
    {
        return IsEdgeFaceTraversable(GetEdgeFaceFromCache(edge_faces, from_coord, to_coord));
    }

    private bool IsEdgeFaceTraversable(BattleEdgeFaceState edge_face)
    {
        if (edge_face == null)
        {
            return false;
        }
        if (edge_face.BlocksMove())
        {
            return false;
        }
        return edge_face.height_difference <= 1;
    }

    internal bool BlocksOccupancyBetween(BattleState state, Vector2I from_coord, Vector2I to_coord)
    {
        return BlocksOccupancyForEdgeFace(GetEdgeFace(state, from_coord, to_coord));
    }

    internal bool BlocksOccupancyInCache(
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edge_faces,
        Vector2I from_coord,
        Vector2I to_coord
    )
    {
        return BlocksOccupancyForEdgeFace(
            GetEdgeFaceFromCache(edge_faces, from_coord, to_coord)
        );
    }

    private bool BlocksOccupancyForEdgeFace(BattleEdgeFaceState edge_face)
    {
        if (edge_face == null)
        {
            return true;
        }
        if (edge_face.BlocksOccupancy())
        {
            return true;
        }
        return edge_face.height_difference > 1;
    }

    private static BattleEdgeFaceState BuildEdgeFace(
        IReadOnlyDictionary<Vector2I, BattleCellState> cells,
        Vector2I originCoord,
        BattleCellState originCell,
        Vector2I direction
    )
    {
        var edgeFace = new BattleEdgeFaceState();
        Vector2I neighborCoord = originCoord + direction;
        BattleCellState neighborCell = GetCell(cells, neighborCoord);
        int fromHeight = GetSurfaceHeight(originCell);
        int toHeight = GetSurfaceHeight(neighborCell);
        edgeFace.origin_coord = originCoord;
        edgeFace.neighbor_coord = neighborCoord;
        edgeFace.direction = direction;
        edgeFace.from_height = fromHeight;
        edgeFace.to_height = toHeight;
        edgeFace.height_difference = Math.Abs(fromHeight - toHeight);
        edgeFace.drop_face_layer_heights = BuildExposedLayerHeights(fromHeight, toHeight);
        edgeFace.drop_layers = edgeFace.drop_face_layer_heights.Count;
        // authored 格级边特征已于 2026-08-16 移除；feature face 只来自临时边特征叠加。
        return edgeFace;
    }

    private static void ApplyFeature(
        BattleEdgeFaceState edgeFace,
        BattleEdgeFeatureState featureState
    )
    {
        if (edgeFace == null || featureState == null || featureState.IsEmpty())
        {
            return;
        }
        edgeFace.feature_kind = featureState.feature_kind;
        edgeFace.feature_render_kind = featureState.render_kind;
        edgeFace.feature_layers = Math.Max(featureState.render_layers, 0);
        edgeFace.feature_blocks_move = featureState.blocks_move;
        edgeFace.feature_blocks_occupancy = featureState.blocks_occupancy;
        edgeFace.feature_climbable = featureState.climbable;
        edgeFace.feature_blocks_los = featureState.blocks_los;
        edgeFace.feature_interaction_kind = featureState.interaction_kind;
        edgeFace.feature_state_tag = featureState.state_tag;
    }

    private static void ApplyTemporaryEdgeFeatures(
        Dictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
        IReadOnlyList<BattleTemporaryEdgeFeatureState> temporaryFeatures
    )
    {
        if (edgeFaces == null || temporaryFeatures == null || temporaryFeatures.Count == 0)
            return;
        foreach (BattleTemporaryEdgeFeatureState temporaryFeature in temporaryFeatures)
        {
            if (temporaryFeature?.IsValid != true)
                continue;
            Vector3I key = BuildEdgeKey(
                temporaryFeature.OriginCoord,
                GetDirectionIndex(temporaryFeature.Direction)
            );
            if (!edgeFaces.TryGetValue(key, out BattleEdgeFaceState edgeFace) || edgeFace == null)
                continue;
            ApplyFeature(edgeFace, temporaryFeature.Feature);
        }
    }

    private static EdgeLookup ResolveLookupKey(Vector2I fromCoord, Vector2I toCoord)
    {
        Vector2I delta = toCoord - fromCoord;
        if (delta == Vector2I.Right)
        {
            return new EdgeLookup(true, BuildEdgeKey(fromCoord, DirectionIndexEast));
        }
        if (delta == Vector2I.Left)
        {
            return new EdgeLookup(true, BuildEdgeKey(toCoord, DirectionIndexEast));
        }
        if (delta == Vector2I.Down)
        {
            return new EdgeLookup(true, BuildEdgeKey(fromCoord, DirectionIndexSouth));
        }
        if (delta == Vector2I.Up)
        {
            return new EdgeLookup(true, BuildEdgeKey(toCoord, DirectionIndexSouth));
        }
        return new EdgeLookup(false, Vector3I.Zero);
    }

    private static Vector3I BuildEdgeKey(Vector2I originCoord, int directionIndex)
    {
        return new Vector3I(originCoord.X, originCoord.Y, directionIndex);
    }

    private static int GetDirectionIndex(Vector2I direction)
    {
        if (direction == DirectionSouth)
        {
            return DirectionIndexSouth;
        }
        return DirectionIndexEast;
    }

    private static int GetSurfaceHeight(BattleCellState surfaceCell)
    {
        return surfaceCell != null ? surfaceCell.current_height : BoundaryRenderHeight;
    }

    private static List<int> BuildExposedLayerHeights(
        int fromHeight,
        int toHeight
    )
    {
        var exposedLayers = new List<int>();
        if (fromHeight <= toHeight)
        {
            return exposedLayers;
        }
        int lowestExposedHeight = toHeight + 1;
        for (int layerHeight = fromHeight; layerHeight >= lowestExposedHeight; layerHeight--)
        {
            exposedLayers.Add(layerHeight);
        }
        return exposedLayers;
    }

    private static BattleCellState GetCell(
        IReadOnlyDictionary<Vector2I, BattleCellState> cells,
        Vector2I coord
    )
    {
        return cells != null && cells.TryGetValue(coord, out BattleCellState cell) ? cell : null;
    }

    private static BattleEdgeFaceState GetEdgeFaceFromDictionary(
        IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> edgeFaces,
        Vector3I key
    )
    {
        return edgeFaces != null && edgeFaces.TryGetValue(key, out BattleEdgeFaceState edgeFace)
            ? edgeFace
            : null;
    }

}
