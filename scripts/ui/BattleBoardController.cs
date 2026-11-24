using System;
using System.Collections.Generic;
using Godot;

public sealed partial class BattleBoardController : IDisposable
{
    public sealed class TileSetCacheEntry
    {
        public TileSet TileSet { get; init; }
        public Dictionary<StringName, List<int>> SourceIds { get; init; } = new();
    }

    private const int MIN_RENDER_HEIGHT = BattleBoardRenderProfile.MinimumHeight;
    private const int MAX_RENDER_HEIGHT = BattleBoardRenderProfile.MaximumHeight;
    private const int TOP_LAYER_Z_BASE = 0;
    private const int LAYER_Z_STRIDE = 10;
    private const int EDGE_DROP_EAST_LAYER_Z_OFFSET = -4;
    private const int EDGE_DROP_SOUTH_LAYER_Z_OFFSET = -3;
    private const int WALL_EAST_LAYER_Z_OFFSET = -2;
    private const int WALL_SOUTH_LAYER_Z_OFFSET = -1;
    private const int OVERLAY_LAYER_Z_OFFSET = 6;
    private const int MARKER_LAYER_Z_OFFSET = OVERLAY_LAYER_Z_OFFSET + 1;
    internal const int DYNAMIC_LAYER_Z_OFFSET = MARKER_LAYER_Z_OFFSET + 1;

    // 同格内绘制段（LAYER_Z_STRIDE = 10，基准 D = GetCellDrawDepth(coord)）：
    //   D - 1 : 当前行岩壁 (PaintFace)
    //   D + 0 : 地面 (PaintTop)
    //   D + 1 : 岩缘高光 (RockLip)
    //   D + 2 : 树影 / 局部光照 / 贴地持续效果填充 (TreeShadow, EquipmentLight, LocalMoonlight, ConcealmentSmoke, EquipmentArea)
    //   D + 3 : 贴地叠加 / 持续地形控制场 / 贴地效果描边 (PaintOverlay, SandField, RimeField, ConcealmentSmokeOutline, EquipmentAreaOutline)
    //   D + 4 : 战术格线 (TacticalGrid)
    //   D + 5 : 地面标记 / 阻挡边 / 临时墙 / 贴地目标高亮与干扰预览 (PaintMarker, BlockedEdge, RaisedWall, TargetHighlight, SandInterferencePreview)
    //   D + 6 : 树木与灌木 (PaintedOak, RimScrub)
    //   D + 7 : 单位脚底装饰 (UnitDecoration, token ZIndex - 1)
    //   D + 8 : 单位与道具 (UnitToken, BattleBoardProp, DYNAMIC_LAYER_Z_OFFSET)
    //   D + 9 : 前一行岩壁 (PaintFaceR{R+1})
    internal const int GROUND_OVERLAY_FILL_Z_OFFSET = 2;
    internal const int GROUND_OVERLAY_DETAIL_Z_OFFSET = 3;
    internal const int GROUND_HIGHLIGHT_Z_OFFSET = 5;

    // 单位身上的信息层(血条、名字、蓄力格、命中率徽标、浮字)采用分级绝对 Z(ZAsRelative=false)避免被 y-sort 扁平化吃掉：
    //   4090 : 血条与文字棋子 (UNIT_HEALTH_BAR_ABSOLUTE_Z)
    //   4091 : 当前行动单位血条金冠描边 (UNIT_ACTIVE_CROWN_ABSOLUTE_Z)
    //   4092 : 蓄力格与蓄力状态标签 (UNIT_WINDUP_ABSOLUTE_Z)
    //   4094 : 44pt 飘字伤害 (BattleDamageCaption)
    //   4095 : 目标命中率徽标 (TARGET_HIT_BADGE_ABSOLUTE_Z)
    private const int UNIT_HEALTH_BAR_ABSOLUTE_Z = 4090;
    private const int UNIT_ACTIVE_CROWN_ABSOLUTE_Z = 4091;
    private const int UNIT_WINDUP_ABSOLUTE_Z = 4092;
    private const int UNIT_OVERLAY_ABSOLUTE_Z = UNIT_HEALTH_BAR_ABSOLUTE_Z;
    private const int PROP_LAYER_Z = 0;
    private const int UNIT_LAYER_Z = 0;
    private const int TARGET_HIGHLIGHT_LAYER_Z = 0;
    private const int TARGET_HIT_BADGE_ABSOLUTE_Z = 4095;
    private const float TARGET_HIGHLIGHT_TILE_HALF_RATIO = 0.92f;
    private const float TARGET_HIGHLIGHT_MAX_TILE_HALF_RATIO = 0.98f;
    private const float EFFECT_PREVIEW_TILE_HALF_RATIO = 0.94f;
    private static readonly Vector2 UNIT_GLYPH_LABEL_SIZE = new(64.0f, 56.0f);
    private const float UNIT_SPRITE_TILE_WIDTH_RATIO = 0.95f;
    private const float UNIT_SPRITE_MAX_HEIGHT_TO_TILE_WIDTH = 0.8f;
    private static readonly Vector2 UNIT_HEALTH_BAR_SIZE = new(96.0f, 24.0f);
    private const float UNIT_HEALTH_BAR_Y_OFFSET = -82.0f;

    // 贴图单位的血条要落在贴图实际顶部之上(贴图很高,固定 -50 会压在身体中部)。
    private const float UNIT_SPRITE_OVERLAY_GAP = 4.0f;
    private const float HIT_BADGE_OVERHEAD_GAP = 8.0f;
    private static readonly Color ALLY_HEALTH_BAR_BG_COLOR = new(0.06f, 0.11f, 0.09f, 0.93f);
    private static readonly Color ALLY_HEALTH_BAR_BORDER_COLOR = new(0.84f, 0.75f, 0.48f, 0.94f);
    private static readonly Color ALLY_HEALTH_BAR_SHIELD_BORDER_COLOR = new(0.52f, 0.90f, 0.98f, 0.96f);
    private static readonly Color ALLY_HEALTH_BAR_HIGH_COLOR = new(0.22f, 0.78f, 0.52f, 0.96f);
    private static readonly Color ALLY_HEALTH_BAR_MID_COLOR = new(0.74f, 0.74f, 0.24f, 0.96f);
    private static readonly Color ALLY_HEALTH_BAR_LOW_COLOR = new(0.86f, 0.44f, 0.20f, 0.96f);
    private static readonly Color ENEMY_HEALTH_BAR_BG_COLOR = new(0.14f, 0.05f, 0.05f, 0.94f);
    private static readonly Color ENEMY_HEALTH_BAR_BORDER_COLOR = new(0.82f, 0.30f, 0.24f, 0.94f);
    private static readonly Color ENEMY_HEALTH_BAR_SHIELD_BORDER_COLOR = new(0.56f, 0.84f, 0.98f, 0.96f);
    private static readonly Color ENEMY_HEALTH_BAR_HIGH_COLOR = new(0.84f, 0.20f, 0.19f, 0.96f);
    private static readonly Color ENEMY_HEALTH_BAR_MID_COLOR = new(0.88f, 0.36f, 0.18f, 0.96f);
    private static readonly Color ENEMY_HEALTH_BAR_LOW_COLOR = new(0.62f, 0.12f, 0.14f, 0.98f);
    private static readonly Color NEUTRAL_HEALTH_BAR_BG_COLOR = new(0.12f, 0.10f, 0.08f, 0.92f);
    private static readonly Color NEUTRAL_HEALTH_BAR_BORDER_COLOR = new(0.76f, 0.76f, 0.80f, 0.92f);
    private static readonly Color NEUTRAL_HEALTH_BAR_SHIELD_BORDER_COLOR = new(0.46f, 0.88f, 1.0f, 0.95f);
    private static readonly Color NEUTRAL_HEALTH_BAR_HIGH_COLOR = new(0.34f, 0.76f, 0.62f, 0.96f);
    private static readonly Color NEUTRAL_HEALTH_BAR_MID_COLOR = new(0.86f, 0.74f, 0.28f, 0.96f);
    private static readonly Color NEUTRAL_HEALTH_BAR_LOW_COLOR = new(0.84f, 0.34f, 0.24f, 0.96f);
    private static readonly Color UNIT_HEALTH_BAR_SHIELD_COLOR = new(0.34f, 0.84f, 0.96f, 0.95f);
    private static readonly Color UNIT_HEALTH_BAR_SHIELD_RIM_COLOR = new(0.86f, 0.97f, 1.0f, 0.98f);
    private static readonly Color UNIT_HEALTH_BAR_SHIELD_DIVIDER_COLOR = new(0.06f, 0.12f, 0.16f, 0.95f);
    private static readonly Color CONCEALED_BODY_TINT = new(0.68f, 0.76f, 0.96f, 0.48f);
    private static readonly Color LOCATED_INVISIBLE_BODY_TINT = new(0.54f, 0.94f, 0.98f, 0.38f);
    private static readonly Color ACTIVE_SELECTED_MARKER_COLOR = new(0.22f, 0.58f, 0.86f, 0.42f);
    private static readonly Color MOVE_REACHABLE_MARKER_COLOR_DARK = new(0.14f, 0.37f, 0.5f, 1.0f);
    private static readonly Color MOVE_REACHABLE_MARKER_COLOR_LIGHT = new(
        0.46f,
        0.72f,
        0.84f,
        1.0f
    );
    private static readonly Color OBJECTIVE_EXIT_MARKER_COLOR = new(
        0.18f,
        0.88f,
        0.64f,
        1.0f
    );
    private static readonly Color VALID_TARGET_HIGHLIGHT_COLOR = new(0.92f, 0.12f, 0.08f, 0.42f);
    private static readonly Color EFFECT_PREVIEW_HIGHLIGHT_COLOR = new(1.0f, 0.48f, 0.1f, 0.34f);
    private static readonly Color LOCKED_TARGET_HIGHLIGHT_COLOR = new(0.96f, 0.82f, 0.28f, 0.54f);
    private static readonly Color CONFIRM_READY_TARGET_HIGHLIGHT_COLOR = new(
        0.28f,
        0.8f,
        0.5f,
        0.5f
    );
    private static readonly Color CONFIRM_READY_FOCUS_HALO_COLOR = new(0.98f, 0.9f, 0.34f, 0.35f);
    private static readonly Color COORDINATED_ACTOR_HIGHLIGHT_COLOR = new(
        0.28f,
        0.72f,
        1.0f,
        0.2f
    );
    private static readonly Color COORDINATED_ACTOR_HIGHLIGHT_EDGE_COLOR = new(
        0.38f,
        0.88f,
        1.0f,
        0.92f
    );
    private static readonly Vector2 HIT_BADGE_SIZE = new(82.0f, 26.0f);
    private static readonly Color HIT_BADGE_BG_COLOR = new(0.08f, 0.04f, 0.02f, 0.9f);
    private static readonly Color HIT_BADGE_EDGE_COLOR = new(1.0f, 0.84f, 0.42f, 0.95f);
    private static readonly Color HIT_BADGE_TEXT_COLOR = new(1.0f, 0.95f, 0.82f, 1.0f);

    private static readonly StringName TERRAIN_LAND = "land";
    private static readonly StringName TERRAIN_FOREST = "forest";
    private static readonly StringName TERRAIN_WATER = "water";
    private static readonly StringName TERRAIN_SHALLOW_WATER = "shallow_water";
    private static readonly StringName TERRAIN_FLOWING_WATER = "flowing_water";
    private static readonly StringName TERRAIN_DEEP_WATER = "deep_water";
    private static readonly StringName TERRAIN_MUD = "mud";
    private static readonly StringName TERRAIN_SPIKE = "spike";

    private static readonly StringName SOURCE_LAND = "land";
    private static readonly StringName SOURCE_FOREST = "forest_ground";
    private static readonly StringName SOURCE_FOREST_TREE = "forest_tree";
    private static readonly StringName SOURCE_WATER = "water";
    private static readonly StringName SOURCE_MUD = "mud";
    private static readonly StringName SOURCE_EDGE_DROP_EAST = "edge_drop_east";
    private static readonly StringName SOURCE_EDGE_DROP_SOUTH = "edge_drop_south";
    private static readonly StringName SOURCE_WALL_EAST = "wall_east";
    private static readonly StringName SOURCE_WALL_SOUTH = "wall_south";
    private static readonly StringName SOURCE_SCRUB = "scrub";
    private static readonly StringName SOURCE_RUBBLE = "rubble";
    private static readonly StringName SOURCE_SELECTED = "selected";
    private static readonly StringName SOURCE_ACTIVE_SELECTED = "active_selected";
    private static readonly StringName SOURCE_MOVE_REACHABLE = "move_reachable";
    private static readonly StringName SOURCE_OBJECTIVE_EXIT = "objective_exit";
    private static readonly StringName SOURCE_PREVIEW = "preview";
    private static readonly StringName SOURCE_LOCAL_MOONLIGHT = "local_moonlight";
    private static readonly StringName SOURCE_PHOENIX_FIRE_STEP = "phoenix_rebirth_fire_step";
    private static readonly StringName SOURCE_PHOENIX_FLAME_CHARGE_TRAIL =
        "phoenix_rebirth_flame_charge_trail";
    private static readonly StringName SOURCE_TRIPWIRE_LINE = "tripwire_line";
    private static readonly StringName SOURCE_MOUNTAINBREAKER_BROKEN_GROUND =
        "mountainbreaker_broken_ground";
    private static readonly StringName SOURCE_PLAGUE_CLOUD = "plague_cloud";
    private static readonly Vector2I INVALID_OPTION_COORD = new(-999999, -999999);
    private static readonly StringName PROP_SPIKE_BARRICADE = "spike_barricade";
    private const string BattleBoardPropScenePath =
        "res://scenes/common/battle_board_prop.tscn";

    public TileMapLayer _input_layer;
    public readonly List<TileMapLayer> _top_layers = new();
    public readonly List<TileMapLayer> _edge_drop_east_layers = new();
    public readonly List<TileMapLayer> _edge_drop_south_layers = new();
    public readonly List<TileMapLayer> _wall_east_layers = new();
    public readonly List<TileMapLayer> _wall_south_layers = new();
    public readonly List<TileMapLayer> _overlay_layers = new();
    public readonly List<TileMapLayer> _marker_layers = new();
    public Node2D _prop_layer;
    public Node2D _unit_layer;
    public Node2D _target_highlight_layer;
    public TileSet _tile_set;
    public readonly Dictionary<StringName, List<int>> _source_ids = new();
    public StringName _tile_profile_id = "";
    public BattleBoardRenderProfile _render_profile;
    public readonly Dictionary<string, Texture2D> _texture_cache = new();
    public readonly Dictionary<StringName, TileSetCacheEntry> _tileset_cache = new();
    private StyleBoxFlat _allyHealthBarStyle;
    private StyleBoxFlat _allyHealthBarShieldStyle;
    private StyleBoxFlat _enemyHealthBarStyle;
    private StyleBoxFlat _enemyHealthBarShieldStyle;
    private StyleBoxFlat _neutralHealthBarStyle;
    private StyleBoxFlat _neutralHealthBarShieldStyle;
    private StyleBoxFlat _hitBadgeStyle;
    private StyleBoxFlat _movePathCostBadgeStyle;
    private NativeLeaseScope _renderLease;
    private bool _disposed;
    private readonly Dictionary<StringName, Node2D> _unitNodesById = new();
    private readonly Dictionary<Texture2D, Rect2I> _unitSpriteVisibleRects =
        new(GodotWrapperReferenceComparer.Instance);
    internal BattleBoardRenderSnapshot _snapshot;
    public Vector2I _selected_coord = new(-1, -1);
    public readonly List<Vector2I> _preview_target_coords = new();
    public readonly List<Vector2I> _valid_target_coords = new();
    public readonly List<Vector2I> _effect_preview_coords = new();
    public readonly List<StringName> _coordinated_preview_actor_unit_ids = new();
    public StringName _target_selection_mode = "single_unit";
    public int _target_min_count = 1;
    public int _target_max_count = 1;
    public readonly Dictionary<Vector2I, string> _target_hit_badges = new();

    public void BindLayers(
        TileMapLayer input_layer,
        IEnumerable<TileMapLayer> top_layers,
        IEnumerable<TileMapLayer> edge_drop_east_layers,
        IEnumerable<TileMapLayer> edge_drop_south_layers,
        IEnumerable<TileMapLayer> wall_east_layers,
        IEnumerable<TileMapLayer> wall_south_layers,
        IEnumerable<TileMapLayer> overlay_layers,
        IEnumerable<TileMapLayer> marker_layers,
        Node2D prop_layer,
        Node2D unit_layer,
        Node2D target_highlight_layer
    )
    {
        ThrowIfDisposed();
        if (_renderLease != null || _input_layer != null || _top_layers.Count > 0)
            ClearCore();
        _input_layer = input_layer;
        ReplaceLayers(_top_layers, top_layers);
        ReplaceLayers(_edge_drop_east_layers, edge_drop_east_layers);
        ReplaceLayers(_edge_drop_south_layers, edge_drop_south_layers);
        ReplaceLayers(_wall_east_layers, wall_east_layers);
        ReplaceLayers(_wall_south_layers, wall_south_layers);
        ReplaceLayers(_overlay_layers, overlay_layers);
        ReplaceLayers(_marker_layers, marker_layers);
        _prop_layer = prop_layer;
        _unit_layer = unit_layer;
        _target_highlight_layer = target_highlight_layer;
        try
        {
            _ensure_tileset(BattleBoardRenderProfile.TERRAIN_PROFILE_DEFAULT());
            _apply_tileset_to_layers();
            _apply_layer_offsets();
            _apply_layer_draw_order();
            InitializeTerrainArt();
        }
        catch (Exception constructionFailure)
        {
            try
            {
                ClearCore();
            }
            catch (Exception cleanupFailure)
            {
                throw new AggregateException(
                    "BattleBoardController bind failed and cleanup reported failures.",
                    constructionFailure,
                    cleanupFailure
                );
            }
            throw;
        }
    }

    public void Configure(
        BattleBoardRenderSnapshot snapshot,
        Vector2I selected_coord,
        IEnumerable<Vector2I> preview_target_coords,
        StringName target_selection_mode,
        int min_target_count,
        int max_target_count,
        IReadOnlyDictionary<Vector2I, string> target_hit_badges,
        IEnumerable<StringName> coordinated_preview_actor_unit_ids = null,
        IEnumerable<Vector2I> effect_preview_coords = null
    )
    {
        ThrowIfDisposed();
        List<BattleBoardUnitSnapshot> releasedLocks = CollectReleasedFacingLocks(_snapshot, snapshot);
        _snapshot = snapshot;
        _selected_coord = selected_coord;
        ReplaceCoords(_preview_target_coords, preview_target_coords);
        ReplaceCoords(_effect_preview_coords, effect_preview_coords);
        ReplaceUnitIds(
            _coordinated_preview_actor_unit_ids,
            coordinated_preview_actor_unit_ids
        );
        _target_selection_mode =
            target_selection_mode == "" ? new StringName("single_unit") : target_selection_mode;
        _target_min_count = Mathf.Max(min_target_count, 1);
        _target_max_count = Mathf.Max(max_target_count, _target_min_count);
        _set_target_hit_badges(target_hit_badges);
        _refresh_tileset_profile();
        _redraw();
        ShowReleasedFacingLocks(releasedLocks);
    }

    public void UpdateMarkers(
        Vector2I selected_coord,
        IEnumerable<Vector2I> preview_target_coords,
        IEnumerable<Vector2I> valid_target_coords,
        StringName target_selection_mode,
        int min_target_count,
        int max_target_count,
        IReadOnlyDictionary<Vector2I, string> target_hit_badges,
        IEnumerable<StringName> coordinated_preview_actor_unit_ids = null,
        IEnumerable<Vector2I> effect_preview_coords = null
    )
    {
        ThrowIfDisposed();
        _selected_coord = selected_coord;
        ReplaceCoords(_preview_target_coords, preview_target_coords);
        ReplaceCoords(_valid_target_coords, valid_target_coords);
        ReplaceCoords(_effect_preview_coords, effect_preview_coords);
        ReplaceUnitIds(
            _coordinated_preview_actor_unit_ids,
            coordinated_preview_actor_unit_ids
        );
        _target_selection_mode =
            target_selection_mode == "" ? new StringName("single_unit") : target_selection_mode;
        _target_min_count = Mathf.Max(min_target_count, 1);
        _target_max_count = Mathf.Max(max_target_count, _target_min_count);
        _set_target_hit_badges(target_hit_badges);
        _draw_marker_layer();
        _draw_target_highlights();
    }

    public void RefreshUnits(
        BattleBoardRenderSnapshot snapshot,
        IEnumerable<StringName> requested_unit_ids
    )
    {
        ThrowIfDisposed();
        CancelPresentation();
        if (_unit_layer == null || snapshot == null || requested_unit_ids == null)
            return;

        List<BattleBoardUnitSnapshot> releasedLocks = CollectReleasedFacingLocks(_snapshot, snapshot);
        bool illuminationChanged = false;
        foreach (var cell in snapshot.Cells.Values)
        {
            BattleBoardCellSnapshot previous = _snapshot?.GetCell(cell.Coord);
            if (
                previous?.LocalIllumination.Kind != cell.LocalIllumination.Kind
                || previous?.IlluminationKind != cell.IlluminationKind
            )
            {
                illuminationChanged = true;
                break;
            }
        }
        _snapshot = snapshot;
        if (illuminationChanged)
        {
            _redraw();
            ShowReleasedFacingLocks(releasedLocks);
            return;
        }
        var requestedUnitIds = new HashSet<StringName>();
        foreach (StringName unitId in requested_unit_ids)
        {
            if (unitId != "")
                requestedUnitIds.Add(unitId);
        }
        if (requestedUnitIds.Count == 0)
        {
            foreach (StringName unitId in _unitNodesById.Keys)
                requestedUnitIds.Add(unitId);
            foreach (
                (StringName unitId, BattleBoardUnitSnapshot _) in snapshot.Units
            )
            {
                if (unitId != "")
                    requestedUnitIds.Add(unitId);
            }
        }

        foreach (StringName unitId in requestedUnitIds)
        {
            ClearWindupVisual(unitId);
            if (_unitNodesById.Remove(unitId, out Node2D existingNode))
            {
                if (GodotObject.IsInstanceValid(existingNode))
                {
                    if (existingNode.GetParent() == _unit_layer)
                        _unit_layer.RemoveChild(existingNode);
                    existingNode.Free();
                }
            }

            BattleBoardUnitSnapshot unitState = _snapshot.GetUnit(unitId);
            if (unitState == null || !unitState.IsAlive)
                continue;
            Node2D unitNode = _create_unit_token(unitState);
            if (unitNode == null)
                continue;
            _unit_layer.AddChild(unitNode);
            _unitNodesById[unitId] = unitNode;
        }
        SyncBarrierVisuals();
        SyncTerrainFieldVisuals();
        _draw_target_highlights();
        ShowReleasedFacingLocks(releasedLocks);
    }

    public void Clear()
    {
        ThrowIfDisposed();
        ClearCore();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ClearCore();
    }

    private void ClearCore()
    {
        CancelPresentation();
        NativeLeaseScope renderLease = _renderLease;
        _renderLease = null;
        var failures = new List<Exception>();
        TryCleanup(() => _clear_tile_layers(failures), failures);
        TryCleanup(() => _detach_tilesets_from_layers(failures), failures);
        TryCleanup(() => _clear_dynamic_nodes(failures), failures);
        TryCleanup(() => _detach_sources_from_cached_tilesets(failures), failures);
        TryCleanup(ClearBorrowedFields, failures);
        if (renderLease != null)
            TryCleanup(renderLease.Dispose, failures);
        if (failures.Count > 0)
        {
            throw new AggregateException(
                "BattleBoardController render generation cleanup failed.",
                failures
            );
        }
    }

    private static void TryCleanup(Action cleanup, List<Exception> failures)
    {
        try
        {
            cleanup();
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }
    }

    private void ClearBorrowedFields()
    {
        ResetHoverOverlayState();
        ClearTerrainFieldVisuals();
        ClearTerrainArtResources();
        _snapshot = null;
        _tile_set = null;
        _render_profile = null;
        _tile_profile_id = "";
        _selected_coord = new Vector2I(-1, -1);
        _preview_target_coords.Clear();
        _valid_target_coords.Clear();
        _effect_preview_coords.Clear();
        _coordinated_preview_actor_unit_ids.Clear();
        _target_hit_badges.Clear();
        _source_ids.Clear();
        _allyHealthBarStyle = null;
        _allyHealthBarShieldStyle = null;
        _enemyHealthBarStyle = null;
        _enemyHealthBarShieldStyle = null;
        _neutralHealthBarStyle = null;
        _neutralHealthBarShieldStyle = null;
        _hitBadgeStyle = null;
        _movePathCostBadgeStyle = null;
        _texture_cache.Clear();
        _tileset_cache.Clear();
        _unitNodesById.Clear();
        _unitSpriteVisibleRects.Clear();
        _unitSpriteHitMasks.Clear();
        _facingSpriteDimensions.Clear();
        _attackArtFrames.Clear();
        _whirlArtFrames.Clear();
        _input_layer = null;
        _top_layers.Clear();
        _edge_drop_east_layers.Clear();
        _edge_drop_south_layers.Clear();
        _wall_east_layers.Clear();
        _wall_south_layers.Clear();
        _overlay_layers.Clear();
        _marker_layers.Clear();
        _prop_layer = null;
        _unit_layer = null;
        _target_highlight_layer = null;
    }

    private void _detach_sources_from_cached_tilesets(List<Exception> failures)
    {
        var visited = new HashSet<TileSet>(GodotWrapperReferenceComparer.Instance);
        foreach (TileSetCacheEntry entry in _tileset_cache.Values)
        {
            TileSet tileSet = entry?.TileSet;
            if (tileSet == null || !visited.Add(tileSet))
                continue;
            DetachTileSetSources(tileSet, failures);
        }
        if (_tile_set != null && visited.Add(_tile_set))
            DetachTileSetSources(_tile_set, failures);
    }

    private static void DetachTileSetSources(TileSet tileSet, List<Exception> failures)
    {
        var sourceIds = new List<int>();
        int sourceCount = 0;
        bool sourceCountRead = false;
        ExecuteCleanup(
            () =>
            {
                sourceCount = tileSet.GetSourceCount();
                sourceCountRead = true;
            },
            failures
        );
        if (!sourceCountRead)
            return;

        for (int sourceIndex = 0; sourceIndex < sourceCount; sourceIndex++)
        {
            int sourceId = 0;
            bool sourceIdRead = false;
            int capturedIndex = sourceIndex;
            ExecuteCleanup(
                () =>
                {
                    sourceId = tileSet.GetSourceId(capturedIndex);
                    sourceIdRead = true;
                },
                failures
            );
            if (sourceIdRead)
                sourceIds.Add(sourceId);
        }
        for (int sourceIndex = sourceIds.Count - 1; sourceIndex >= 0; sourceIndex--)
        {
            int sourceId = sourceIds[sourceIndex];
            ExecuteCleanup(() => tileSet.RemoveSource(sourceId), failures);
        }
    }

    public void _refresh_tileset_profile()
    {
        ThrowIfDisposed();
        StringName desiredProfile = _resolve_tile_profile_id();
        if (desiredProfile == _tile_profile_id && _tile_set != null)
            return;
        _ensure_tileset(desiredProfile);
        _apply_tileset_to_layers();
        _apply_layer_offsets();
    }

    public bool HasLayersBound() =>
        _input_layer != null && _marker_layers.Count > 0 && _tile_set != null;

    public bool IsRenderContentReady()
    {
        if (!HasLayersBound())
            return false;
        if (
            _snapshot == null
            || _snapshot.IsEmpty
            || _snapshot.MapSize == Vector2I.Zero
        )
            return false;
        if (_count_rendered_top_cells() < _count_expected_drawable_cells())
            return false;
        if (PaintedSurfaceCount != _count_expected_drawable_cells())
            return false;
        if (_count_rendered_units() != _count_expected_rendered_units())
            return false;
        if (_count_rendered_props() != _count_expected_rendered_props())
            return false;
        return true;
    }

    private void _redraw()
    {
        CancelPresentation();
        _clear_tile_layers();
        _clear_dynamic_nodes();
        if (
            _snapshot == null
            || _snapshot.IsEmpty
            || _snapshot.MapSize == Vector2I.Zero
        )
            return;
        List<BattleBoardCellSnapshot> cells = _collect_cells();
        _draw_terrain_layers(cells);
        _draw_marker_layer();
        _draw_props(cells);
        _draw_units();
        SyncBarrierVisuals();
        SyncTerrainFieldVisuals();
        _draw_target_highlights();
        RedrawHoverOverlays();
    }

    private void _draw_terrain_layers(List<BattleBoardCellSnapshot> cells)
    {
        foreach (BattleBoardCellSnapshot cellState in cells)
        {
            if (cellState == null)
                continue;
            Vector2I coord = cellState.Coord;
            if (!_is_cell_inside_battle(coord))
                continue;
            int heightIndex = _height_to_layer_index(cellState.Height);
            int topSourceId = _get_top_source_id(cellState.BaseTerrain.ToString(), coord);
            if (topSourceId >= 0 && heightIndex < _top_layers.Count)
                _top_layers[heightIndex].SetCell(coord, topSourceId, Vector2I.Zero, 0);
            int overlaySourceId = _get_overlay_source_id(cellState);
            if (overlaySourceId >= 0 && heightIndex < _overlay_layers.Count)
                _overlay_layers[heightIndex].SetCell(coord, overlaySourceId, Vector2I.Zero, 0);
        }
        _draw_edge_faces();
        DrawTerrainArt(cells);
    }

    private void _draw_edge_faces()
    {
        if (_snapshot == null)
            return;
        foreach (BattleBoardEdgeSnapshot edgeFace in _snapshot.Edges)
        {
            if (edgeFace == null || (!edgeFace.HasDropFace && !edgeFace.HasFeatureFace))
                continue;
            _draw_drop_face(edgeFace);
            _draw_feature_face(edgeFace);
        }
    }

    private void _draw_drop_face(BattleBoardEdgeSnapshot edge_face)
    {
        if (edge_face == null || !edge_face.HasDropFace)
            return;
        IReadOnlyList<TileMapLayer> layers =
            edge_face.Direction == Vector2I.Right
                ? _edge_drop_east_layers
                : _edge_drop_south_layers;
        StringName sourceKey =
            edge_face.Direction == Vector2I.Right ? SOURCE_EDGE_DROP_EAST : SOURCE_EDGE_DROP_SOUTH;
        Vector2I renderCoord = _get_edge_render_coord(edge_face);
        foreach (int renderHeight in edge_face.DropFaceLayerHeights)
        {
            int layerIndex = renderHeight - MIN_RENDER_HEIGHT - 1;
            if (layerIndex < 0 || layerIndex >= layers.Count)
                continue;
            layers[layerIndex]
                .SetCell(
                    renderCoord,
                    _get_source_id(sourceKey, edge_face.OriginCoord, layerIndex),
                    Vector2I.Zero,
                    0
                );
        }
    }

    private void _draw_feature_face(BattleBoardEdgeSnapshot edge_face)
    {
        if (edge_face == null || !edge_face.HasFeatureFace)
            return;
        if (edge_face.FeatureRenderKind != BattleEdgeRenderKind.Wall)
            return;
        IReadOnlyList<TileMapLayer> layers =
            edge_face.Direction == Vector2I.Right ? _wall_east_layers : _wall_south_layers;
        StringName sourceKey =
            edge_face.Direction == Vector2I.Right ? SOURCE_WALL_EAST : SOURCE_WALL_SOUTH;
        Vector2I renderCoord = _get_edge_render_coord(edge_face);
        for (int layerOffset = 0; layerOffset < edge_face.FeatureLayers; layerOffset++)
        {
            int layerIndex = _height_to_layer_index(edge_face.FromHeight - layerOffset);
            if (layerIndex < 0 || layerIndex >= layers.Count)
                continue;
            layers[layerIndex]
                .SetCell(
                    renderCoord,
                    _get_source_id(sourceKey, edge_face.OriginCoord, layerIndex),
                    Vector2I.Zero,
                    0
                );
        }
    }

    private Vector2I _get_edge_render_coord(BattleBoardEdgeSnapshot edge_face)
    {
        if (edge_face == null)
            return Vector2I.Zero;
        if (edge_face.Direction == Vector2I.Right || edge_face.Direction == Vector2I.Down)
            return edge_face.NeighborCoord;
        return edge_face.OriginCoord;
    }

    private void _draw_marker_layer()
    {
        if (_marker_layers.Count == 0)
            return;
        _clear_marker_layers();
        _draw_objective_exit_markers();
        if (_selected_coord != new Vector2I(-1, -1) && _is_cell_inside_battle(_selected_coord))
            _set_marker_cell(_selected_coord, _get_selected_marker_source_id(_selected_coord));
        if (
            _target_selection_mode == "movement"
            || _target_selection_mode == "source_retreat_direction"
            || _target_selection_mode == "forced_move_destination"
        )
        {
            foreach (Vector2I reachableCoord in _valid_target_coords)
            {
                if (reachableCoord == _selected_coord || !_is_cell_inside_battle(reachableCoord))
                    continue;
                _set_marker_cell(reachableCoord, _get_move_reachable_marker_source_id());
            }
            return;
        }
        foreach (Vector2I previewCoord in _preview_target_coords)
        {
            if (previewCoord == _selected_coord || !_is_cell_inside_battle(previewCoord))
                continue;
            _set_marker_cell(previewCoord, _get_source_id(SOURCE_PREVIEW));
        }
    }

    private void _draw_objective_exit_markers()
    {
        IReadOnlyList<Vector2I> markerCoords = _snapshot?.ObjectiveMarkerCoords;
        if (markerCoords == null)
            return;
        int sourceId = _get_source_id(SOURCE_OBJECTIVE_EXIT);
        if (sourceId < 0)
            return;
        foreach (Vector2I exitCoord in markerCoords)
        {
            if (_is_cell_inside_battle(exitCoord))
                _set_marker_cell(exitCoord, sourceId);
        }
    }

    private void _draw_props(List<BattleBoardCellSnapshot> cells)
    {
        if (_prop_layer == null || _snapshot == null)
            return;
        foreach (BattleBoardCellSnapshot cellState in cells)
        {
            if (cellState == null || !_is_cell_inside_battle(cellState.Coord))
                continue;
            List<StringName> propIds = _collect_prop_ids_for_cell(cellState);
            for (int index = 0; index < propIds.Count; index++)
            {
                BattleBoardProp propNode = _create_prop_node(cellState, propIds[index], index);
                if (propNode != null)
                    _prop_layer.AddChild(propNode);
            }
        }
    }

    private void _draw_units()
    {
        if (_unit_layer == null || _snapshot == null)
            return;
        var unitIds = new List<StringName>();
        foreach ((StringName unitId, BattleBoardUnitSnapshot _) in _snapshot.Units)
        {
            if (unitId != "")
                unitIds.Add(unitId);
        }
        unitIds.Sort(
            (a, b) =>
            {
                BattleBoardUnitSnapshot leftUnit = _snapshot.GetUnit(a);
                BattleBoardUnitSnapshot rightUnit = _snapshot.GetUnit(b);
                if (leftUnit == null)
                    return 1;
                if (rightUnit == null)
                    return -1;
                return _get_unit_sort_key(leftUnit).CompareTo(_get_unit_sort_key(rightUnit));
            }
        );
        foreach (StringName unitIdValue in unitIds)
        {
            BattleBoardUnitSnapshot unitState = _snapshot.GetUnit(unitIdValue);
            if (unitState == null || !unitState.IsAlive)
                continue;
            Node2D unitNode = _create_unit_token(unitState);
            if (unitNode != null)
            {
                _unit_layer.AddChild(unitNode);
                _unitNodesById[unitIdValue] = unitNode;
            }
        }
    }

    private Node2D _create_unit_token(BattleBoardUnitSnapshot unit_state)
    {
        if (unit_state == null)
            return null;
        Vector2 anchor = _get_unit_anchor_position(unit_state);
        int renderDepth = _get_unit_render_depth(unit_state);
        bool isActive = unit_state.UnitId == _snapshot?.ActiveUnitId;
        var token = new Node2D
        {
            Name = unit_state.UnitId.ToString(),
            Position = anchor + _get_unit_anchor_bias(),
            ZIndex = renderDepth,
            Modulate = Colors.White,
        };
        token.SetMeta("sort_anchor_y", anchor.Y);
        token.SetMeta("sort_depth", renderDepth);
        token.SetMeta("board_coord", unit_state.AnchorCoord);
        token.SetMeta("facing", (int)unit_state.Facing);
        Texture2D spriteTexture = _resolve_unit_sprite_texture(unit_state);
        BattleUnitSpriteTexture artwork = spriteTexture as BattleUnitSpriteTexture;
        Vector2 groundAnchor = new(0, -_get_unit_anchor_bias().Y);
        Vector2 gridAnchor = _input_layer.MapToLocal(unit_state.AnchorCoord);
        Vector2 groundEast = _input_layer.MapToLocal(unit_state.AnchorCoord + Vector2I.Right) - gridAnchor;
        Vector2 groundSouth = _input_layer.MapToLocal(unit_state.AnchorCoord + Vector2I.Down) - gridAnchor;
        (
            List<Vector2[]> footprintCells,
            List<(Vector2 A, Vector2 B)> footprintEdges,
            float footprintScale,
            Vector2 footprintGroundCenter
        ) = BuildUnitFootprintGeometry(unit_state, token.Position, groundEast, groundSouth, groundAnchor);
        token.SetMeta("footprint_span_scale", footprintScale);
        token.SetMeta("footprint_ground_center", footprintGroundCenter);
        float contactScale = artwork != null ? GetUnitSpriteScale(artwork) : 0;
        var decoration = new BattleUnitTokenDecoration
        {
            Name = BattleUnitTokenParts.DecorationName,
            FactionColor = _get_unit_color(unit_state),
            GroundAnchor = footprintGroundCenter,
            IsActive = isActive,
            ShowMedallion = spriteTexture == null,
            ShowFootContacts = artwork != null,
            IsLocatedInvisible = unit_state.LocatedInvisible,
            IsConcealed = unit_state.Concealed && !unit_state.LocatedInvisible,
            LeftFootContact = artwork != null
                ? groundAnchor + (artwork.LeftFootContact - artwork.GroundAnchor) * contactScale : Vector2.Zero,
            RightFootContact = artwork != null
                ? groundAnchor + (artwork.RightFootContact - artwork.GroundAnchor) * contactScale : Vector2.Zero,
            GroundEast = groundEast,
            GroundSouth = groundSouth,
            FootprintScale = footprintScale,
            FootprintCellPolygons = footprintCells,
            FootprintOutlineSegments = footprintEdges,
            ZIndex = -1,
        };
        decoration.ConfigureDirectionMarker(
            groundEast,
            groundSouth,
            unit_state.Facing,
            unit_state.FacingLocked,
            ComputeDirectionOutward(unit_state.OccupiedCoords, unit_state.Facing)
        );
        token.AddChild(decoration);
        Color bodyTint = unit_state.LocatedInvisible
            ? LOCATED_INVISIBLE_BODY_TINT
            : unit_state.Concealed
                ? CONCEALED_BODY_TINT
                : Colors.White;
        if (spriteTexture != null)
        {
            _attach_unit_sprite_visuals(token, unit_state, spriteTexture, bodyTint);
        }
        var label = new Label
        {
            Name = BattleUnitTokenParts.GlyphName,
            Text = _build_unit_short_name(unit_state),
            Position = new Vector2(
                -UNIT_GLYPH_LABEL_SIZE.X * 0.5f,
                -UNIT_GLYPH_LABEL_SIZE.Y * 0.5f
            ),
            Size = UNIT_GLYPH_LABEL_SIZE,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = UNIT_OVERLAY_ABSOLUTE_Z,
            ZAsRelative = false,
            SelfModulate = bodyTint,
        };
        label.Visible = spriteTexture == null;
        label.AddThemeFontSizeOverride("font_size", 30);
        label.AddThemeColorOverride("font_color", new Color(0.98f, 0.96f, 0.9f, 0.98f));
        label.AddThemeColorOverride("font_shadow_color", new Color(0.16f, 0.1f, 0.06f, 0.92f));
        label.AddThemeConstantOverride("shadow_offset_x", 1);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        token.AddChild(label);
        Control healthBar = _create_unit_health_bar(unit_state);
        if (healthBar != null)
        {
            healthBar.ZIndex = UNIT_HEALTH_BAR_ABSOLUTE_Z;
            healthBar.ZAsRelative = false;
            if (spriteTexture != null)
            {
                // 高贴图:把血条抬到贴图顶部之上,而不是落在身体中部
                float barTop = _get_unit_sprite_top_y(spriteTexture)
                    - UNIT_SPRITE_OVERLAY_GAP
                    - UNIT_HEALTH_BAR_SIZE.Y;
                healthBar.Position = new Vector2(healthBar.Position.X, barTop);
            }
            token.AddChild(healthBar);
            if (isActive)
            {
                var crown = new BattleActiveUnitCrown
                {
                    Name = "ActiveUnitCrown",
                    Position = healthBar.Position,
                    ZIndex = UNIT_ACTIVE_CROWN_ABSOLUTE_Z,
                    ZAsRelative = false,
                };
                crown.Configure(healthBar.Size);
                token.AddChild(crown);
            }
            if (unit_state.LocatedInvisible)
            {
                var sonarTag = new Label
                {
                    Name = "LocatedInvisibleTag",
                    Text = "感知",
                    Position = new Vector2(-28.0f, healthBar.Position.Y + healthBar.Size.Y + 2.0f),
                    Size = new Vector2(56.0f, 16.0f),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    ZIndex = UNIT_ACTIVE_CROWN_ABSOLUTE_Z,
                    ZAsRelative = false,
                };
                sonarTag.AddThemeFontSizeOverride("font_size", 11);
                sonarTag.AddThemeColorOverride("font_color", new Color(0.76f, 0.96f, 1.0f, 0.98f));
                sonarTag.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.08f, 0.12f, 0.95f));
                sonarTag.AddThemeConstantOverride("outline_size", 3);
                token.AddChild(sonarTag);
            }
        }
        AttachWindupVisual(token, unit_state);
        SetOrbitVisual(token, unit_state.StatusVisuals);
        SetFrostVisual(token, unit_state.IsAlive ? unit_state.StatusVisuals : null);
        SetFearVisual(token, unit_state.IsAlive ? unit_state.StatusVisuals : null);
        return token;
    }

    private void _attach_unit_sprite_visuals(
        Node2D token,
        BattleBoardUnitSnapshot unit_state,
        Texture2D spriteTexture,
        Color bodyTint
    )
    {
        if (token == null || unit_state == null || spriteTexture == null)
            return;
        float groundY = -_get_unit_anchor_bias().Y;
        Vector2 textureSize = spriteTexture.GetSize();
        if (textureSize.X <= 0.0f || textureSize.Y <= 0.0f)
            return;
        float spriteScale = GetUnitSpriteScale(spriteTexture);
        Vector2 groundAnchor = GetUnitSpriteGroundAnchor(spriteTexture);
        var sprite = new Sprite2D
        {
            Name = BattleUnitTokenParts.BodyName,
            Texture = spriteTexture,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            Centered = true,
            Scale = Vector2.One * spriteScale,
            Position = new Vector2(0, groundY)
                + (textureSize * 0.5f - groundAnchor) * spriteScale,
            SelfModulate = bodyTint,
            ZIndex = 0,
        };
        token.AddChild(sprite);
    }

    private static void SyncActiveUnitCrownPosition(Node2D token, Control healthBar)
    {
        if (token == null || healthBar == null)
            return;
        if (token.GetNodeOrNull<BattleActiveUnitCrown>("ActiveUnitCrown") is { } crown)
            crown.Position = healthBar.Position;
        if (token.GetNodeOrNull<Label>("LocatedInvisibleTag") is { } sonarTag)
            sonarTag.Position = new Vector2(-28.0f, healthBar.Position.Y + healthBar.Size.Y + 2.0f);
    }

    private (
        List<Vector2[]> CellPolygons,
        List<(Vector2 A, Vector2 B)> OutlineSegments,
        float SpanScale,
        Vector2 GroundCenter
    ) BuildUnitFootprintGeometry(
        BattleBoardUnitSnapshot unitState,
        Vector2 tokenPosition,
        Vector2 groundEast,
        Vector2 groundSouth,
        Vector2 defaultGroundAnchor
    )
    {
        IReadOnlyList<Vector2I> occupied = unitState?.OccupiedCoords;
        if (occupied == null || occupied.Count <= 1 || _input_layer == null || _snapshot == null)
            return (null, null, 1.0f, defaultGroundAnchor);

        var occupiedSet = new HashSet<Vector2I>(occupied);
        var cellPolygons = new List<Vector2[]>(occupied.Count);
        var outlineSegments = new List<(Vector2 A, Vector2 B)>();
        float minLocalX = float.MaxValue;
        float maxLocalX = float.MinValue;
        Vector2 sumCenter = Vector2.Zero;
        int validCount = 0;

        foreach (Vector2I coord in occupied)
        {
            Vector2 cellLocalCenter =
                _get_cell_anchor_position(coord, _get_cell_height(coord)) - tokenPosition;
            sumCenter += cellLocalCenter;
            validCount++;
            Vector2 c0 = cellLocalCenter + (-groundEast - groundSouth) * 0.47f;
            Vector2 c1 = cellLocalCenter + (groundEast - groundSouth) * 0.47f;
            Vector2 c2 = cellLocalCenter + (groundEast + groundSouth) * 0.47f;
            Vector2 c3 = cellLocalCenter + (-groundEast + groundSouth) * 0.47f;
            cellPolygons.Add(new[] { c0, c1, c2, c3 });

            // Full-extent corners for continuous outer perimeter edges across adjacent cells.
            Vector2 e0 = cellLocalCenter + (-groundEast - groundSouth) * 0.485f;
            Vector2 e1 = cellLocalCenter + (groundEast - groundSouth) * 0.485f;
            Vector2 e2 = cellLocalCenter + (groundEast + groundSouth) * 0.485f;
            Vector2 e3 = cellLocalCenter + (-groundEast + groundSouth) * 0.485f;
            minLocalX = Mathf.Min(minLocalX, Mathf.Min(Mathf.Min(e0.X, e1.X), Mathf.Min(e2.X, e3.X)));
            maxLocalX = Mathf.Max(maxLocalX, Mathf.Max(Mathf.Max(e0.X, e1.X), Mathf.Max(e2.X, e3.X)));

            if (!occupiedSet.Contains(coord + Vector2I.Up))
                outlineSegments.Add((e0, e1));
            if (!occupiedSet.Contains(coord + Vector2I.Right))
                outlineSegments.Add((e1, e2));
            if (!occupiedSet.Contains(coord + Vector2I.Down))
                outlineSegments.Add((e2, e3));
            if (!occupiedSet.Contains(coord + Vector2I.Left))
                outlineSegments.Add((e3, e0));
        }

        Vector2 groundCenter = validCount > 0 ? sumCenter / validCount : defaultGroundAnchor;
        float tileWidth = Mathf.Max(_get_board_tile_size().X, 1.0f);
        float spanRatio = maxLocalX > minLocalX ? (maxLocalX - minLocalX) / tileWidth : 1.0f;
        float spanScale = Mathf.Clamp(spanRatio * 0.88f, 1.0f, 2.8f);
        return (cellPolygons, outlineSegments, spanScale, groundCenter);
    }

    private void UpdateTokenFootprintMetadata(Node2D token, BattleBoardUnitSnapshot unitState)
    {
        if (token == null || unitState == null || _input_layer == null)
            return;
        Vector2 groundAnchor = new(0, -_get_unit_anchor_bias().Y);
        Vector2 gridAnchor = _input_layer.MapToLocal(unitState.AnchorCoord);
        Vector2 groundEast = _input_layer.MapToLocal(unitState.AnchorCoord + Vector2I.Right) - gridAnchor;
        Vector2 groundSouth = _input_layer.MapToLocal(unitState.AnchorCoord + Vector2I.Down) - gridAnchor;
        (_, _, float spanScale, Vector2 groundCenter) = BuildUnitFootprintGeometry(
            unitState,
            token.Position,
            groundEast,
            groundSouth,
            groundAnchor
        );
        token.SetMeta("footprint_span_scale", spanScale);
        token.SetMeta("footprint_ground_center", groundCenter);
    }

    private static float ComputeDirectionOutward(IReadOnlyList<Vector2I> occupiedCoords, BattleFacing facing)
    {
        if (occupiedCoords == null || occupiedCoords.Count <= 1)
            return 0.42f;
        int minX = int.MaxValue;
        int maxX = int.MinValue;
        int minY = int.MaxValue;
        int maxY = int.MinValue;
        foreach (Vector2I coord in occupiedCoords)
        {
            if (coord.X < minX) minX = coord.X;
            if (coord.X > maxX) maxX = coord.X;
            if (coord.Y < minY) minY = coord.Y;
            if (coord.Y > maxY) maxY = coord.Y;
        }
        int spanX = maxX - minX + 1;
        int spanY = maxY - minY + 1;
        Vector2I dir = BattleFacingRules.Direction(facing);
        int spanAlongFacing = dir.X != 0 ? spanX : spanY;
        return spanAlongFacing * 0.5f - 0.08f;
    }

    private float GetTokenFootprintSpanScale(Node2D token) =>
        token != null && token.HasMeta("footprint_span_scale")
            ? Mathf.Max(token.GetMeta("footprint_span_scale").AsSingle(), 1.0f)
            : 1.0f;

    private Vector2 GetTokenFootprintGroundCenter(Node2D token) =>
        token != null && token.HasMeta("footprint_ground_center")
            ? token.GetMeta("footprint_ground_center").AsVector2()
            : PresentationGroundBias;

    private Texture2D _resolve_unit_sprite_texture(BattleBoardUnitSnapshot unitState)
    {
        return ResolveFacingTexture(unitState, unitState?.Facing ?? BattleFacing.East);
    }

    private Vector2 GetUnitSpriteGroundAnchor(Texture2D texture)
    {
        if (texture is BattleUnitSpriteTexture artwork)
            return artwork.GroundAnchor;
        Rect2I bounds = GetUnitSpriteVisibleRect(texture);
        return new Vector2(bounds.Position.X + bounds.Size.X * 0.5f, bounds.End.Y);
    }

    private Rect2I GetUnitSpriteVisibleRect(Texture2D texture)
    {
        if (_unitSpriteVisibleRects.TryGetValue(texture, out Rect2I cached))
            return cached;
        using var scope = new NativeLeaseScope("BattleBoardController.sprite-visible-rect", LifetimeDomain.Request);
        Image image = scope.Own(texture.GetImage(), "sprite alpha bounds");
        if (image.IsCompressed() && image.Decompress() != Error.Ok)
            throw new InvalidOperationException($"Cannot read battle sprite alpha: {texture.ResourcePath}");
        // Ignore the faint antialiasing/shadow fringe when placing feet. A
        // nonzero-alpha bound makes soft PNG shadows look like empty padding.
        image.Convert(Image.Format.Rgba8);
        byte[] pixels = image.GetData();
        int width = image.GetWidth();
        int height = image.GetHeight();
        int minX = width, minY = height, maxX = -1, maxY = -1;
        var opaquePixels = new System.Collections.BitArray(width * height);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            if (pixels[(y * width + x) * 4 + 3] < 128)
                continue;
            opaquePixels[y * width + x] = true;
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }
        Rect2I bounds = maxX >= minX
            ? new Rect2I(minX, minY, maxX - minX + 1, maxY - minY + 1)
            : image.GetUsedRect();
        if (!bounds.HasArea())
            bounds = new Rect2I(Vector2I.Zero, (Vector2I)texture.GetSize());
        else if (texture is AtlasTexture atlas)
        {
            // AtlasTexture.GetImage() exposes the cropped region without its
            // logical margin. Sprite2D draws with that margin, so align feet
            // and health bars in the same logical texture coordinates.
            bounds.Position += new Vector2I(Mathf.RoundToInt(atlas.Margin.Position.X),
                Mathf.RoundToInt(atlas.Margin.Position.Y));
        }
        _unitSpriteVisibleRects[texture] = bounds;
        Vector2I margin = texture is AtlasTexture sourceAtlas
            ? new Vector2I(Mathf.RoundToInt(sourceAtlas.Margin.Position.X),
                Mathf.RoundToInt(sourceAtlas.Margin.Position.Y)) : Vector2I.Zero;
        _unitSpriteHitMasks[texture] = new(new(width, height), margin, opaquePixels);
        return bounds;
    }

    // 贴图顶部在 token 本地坐标的 Y(脚底锚点为基准,向上为负)。
    private float _get_unit_sprite_top_y(Texture2D spriteTexture)
    {
        float groundY = -_get_unit_anchor_bias().Y;
        float spriteScale = GetUnitSpriteScale(spriteTexture);
        return groundY + (GetUnitSpriteVisibleRect(spriteTexture).Position.Y
            - GetUnitSpriteGroundAnchor(spriteTexture).Y) * spriteScale;
    }

    private float GetUnitSpriteScale(Texture2D texture)
    {
        float tileWidth = _get_board_tile_size().X;
        if (_facingSpriteDimensions.TryGetValue(texture, out Vector2 dimensions))
            return Mathf.Min(tileWidth * UNIT_SPRITE_TILE_WIDTH_RATIO / dimensions.X,
                tileWidth * UNIT_SPRITE_MAX_HEIGHT_TO_TILE_WIDTH / dimensions.Y);
        // Portrait sprites must not tower across several rows just because
        // their canvas is taller than the existing animal sprite canvases.
        return Mathf.Min(tileWidth * UNIT_SPRITE_TILE_WIDTH_RATIO / texture.GetWidth(),
            tileWidth * UNIT_SPRITE_MAX_HEIGHT_TO_TILE_WIDTH / GetUnitSpriteVisibleRect(texture).Size.Y);
    }

    private Control _create_unit_health_bar(BattleBoardUnitSnapshot unit_state)
    {
        if (unit_state == null)
            return null;
        int hpMax = _get_unit_hp_max(unit_state);
        var healthBar = new Panel
        {
            Name = BattleUnitTokenParts.HealthBarName,
            Position = new Vector2(-UNIT_HEALTH_BAR_SIZE.X * 0.5f, UNIT_HEALTH_BAR_Y_OFFSET),
            Size = UNIT_HEALTH_BAR_SIZE,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
        };
        float innerHeight = Mathf.Max(UNIT_HEALTH_BAR_SIZE.Y - 2.0f, 0.0f);
        var fill = new ColorRect
        {
            Name = BattleUnitTokenParts.HealthFillName,
            Position = Vector2.One,
            Size = new Vector2(0.0f, innerHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        healthBar.AddChild(fill);
        var valueLabel = new Label
        {
            Name = BattleUnitTokenParts.HealthTextName,
            Position = Vector2.Zero,
            Size = UNIT_HEALTH_BAR_SIZE,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        valueLabel.AddThemeFontSizeOverride("font_size", 16);
        valueLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.97f, 0.94f, 1.0f));
        valueLabel.AddThemeColorOverride(
            "font_shadow_color",
            new Color(0.08f, 0.05f, 0.04f, 0.94f)
        );
        valueLabel.AddThemeConstantOverride("shadow_offset_x", 1);
        valueLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        healthBar.AddChild(valueLabel);
        _apply_unit_health_bar_state(
            healthBar,
            unit_state.FactionId,
            unit_state.CurrentHp,
            hpMax,
            unit_state.CurrentShield
        );
        return healthBar;
    }

    private void _apply_unit_health_bar_state(
        Panel healthBar,
        StringName factionId,
        int currentHp,
        int maxHp,
        int currentShield
    )
    {
        if (healthBar == null || !GodotObject.IsInstanceValid(healthBar))
            return;
        int safeMaxHp = Mathf.Max(maxHp, 1);
        int clampedHp = Mathf.Clamp(currentHp, 0, safeMaxHp);
        int shieldCurrent = Mathf.Max(currentShield, 0);
        bool hasShield = shieldCurrent > 0;
        float hpRatio = Mathf.Clamp((float)clampedHp / (float)safeMaxHp, 0.0f, 1.0f);
        const float borderInset = 2.0f;
        float maxFillWidth = Mathf.Max(UNIT_HEALTH_BAR_SIZE.X - borderInset * 2.0f, 0.0f);
        float innerHeight = Mathf.Max(UNIT_HEALTH_BAR_SIZE.Y - borderInset * 2.0f, 0.0f);
        float fillWidth;
        float shieldWidth = 0.0f;
        if (hasShield)
        {
            int effectivePool = Mathf.Max(safeMaxHp + shieldCurrent, 1);
            fillWidth = maxFillWidth * ((float)clampedHp / (float)effectivePool);
            if (clampedHp > 0 && fillWidth > 0.0f && fillWidth < 1.0f)
                fillWidth = 1.0f;
            shieldWidth = maxFillWidth * ((float)shieldCurrent / (float)effectivePool);
            if (shieldWidth < 5.0f)
                shieldWidth = Mathf.Min(5.0f, maxFillWidth);
            if (fillWidth + shieldWidth > maxFillWidth)
                fillWidth = Mathf.Max(maxFillWidth - shieldWidth, 0.0f);
        }
        else
        {
            fillWidth = maxFillWidth * hpRatio;
            if (clampedHp > 0 && fillWidth > 0.0f && fillWidth < 1.0f)
                fillWidth = 1.0f;
        }

        healthBar.AddThemeStyleboxOverride("panel", _get_unit_health_bar_style(factionId, hasShield));
        if (healthBar.GetNodeOrNull<ColorRect>(BattleUnitTokenParts.HealthFillName) is { } fill)
        {
            fill.Position = new Vector2(borderInset, borderInset);
            fill.Size = new Vector2(fillWidth, innerHeight);
            fill.Color = _get_unit_health_bar_fill_color(factionId, hpRatio);
        }

        ColorRect shieldFill = healthBar.GetNodeOrNull<ColorRect>("HealthBarShieldFill");
        ColorRect shieldRim = healthBar.GetNodeOrNull<ColorRect>("HealthBarShieldRim");
        ColorRect shieldDivider = healthBar.GetNodeOrNull<ColorRect>("HealthBarShieldDivider");
        if (hasShield)
        {
            if (shieldFill == null)
            {
                shieldFill = new ColorRect
                {
                    Name = "HealthBarShieldFill",
                    Color = UNIT_HEALTH_BAR_SHIELD_COLOR,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                healthBar.AddChild(shieldFill);
            }
            shieldFill.Position = new Vector2(borderInset + fillWidth, borderInset);
            shieldFill.Size = new Vector2(shieldWidth, innerHeight);
            shieldFill.Color = UNIT_HEALTH_BAR_SHIELD_COLOR;

            if (shieldRim == null)
            {
                shieldRim = new ColorRect
                {
                    Name = "HealthBarShieldRim",
                    Color = UNIT_HEALTH_BAR_SHIELD_RIM_COLOR,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                healthBar.AddChild(shieldRim);
            }
            shieldRim.Position = new Vector2(borderInset + fillWidth, borderInset);
            shieldRim.Size = new Vector2(shieldWidth, Mathf.Min(3.0f, innerHeight));
            shieldRim.Color = UNIT_HEALTH_BAR_SHIELD_RIM_COLOR;

            if (fillWidth > 1.0f && shieldWidth > 1.0f)
            {
                if (shieldDivider == null)
                {
                    shieldDivider = new ColorRect
                    {
                        Name = "HealthBarShieldDivider",
                        Color = UNIT_HEALTH_BAR_SHIELD_DIVIDER_COLOR,
                        MouseFilter = Control.MouseFilterEnum.Ignore,
                    };
                    healthBar.AddChild(shieldDivider);
                }
                shieldDivider.Position = new Vector2(borderInset + fillWidth - 1.0f, borderInset);
                shieldDivider.Size = new Vector2(2.0f, innerHeight);
            }
            else if (shieldDivider != null)
            {
                healthBar.RemoveChild(shieldDivider);
                shieldDivider.Free();
            }
        }
        else
        {
            if (shieldFill != null) { healthBar.RemoveChild(shieldFill); shieldFill.Free(); }
            if (shieldRim != null) { healthBar.RemoveChild(shieldRim); shieldRim.Free(); }
            if (shieldDivider != null) { healthBar.RemoveChild(shieldDivider); shieldDivider.Free(); }
        }

        if (healthBar.GetNodeOrNull<Label>(BattleUnitTokenParts.HealthTextName) is { } valueLabel)
        {
            valueLabel.Text = $"{clampedHp}/{safeMaxHp}";
            healthBar.MoveChild(valueLabel, healthBar.GetChildCount() - 1);
        }
    }

    private Vector2 _get_unit_anchor_position(BattleBoardUnitSnapshot unit_state)
    {
        if (unit_state == null || _input_layer == null || _snapshot == null)
            return Vector2.Zero;
        Vector2 total = Vector2.Zero;
        int count = 0;
        foreach (Vector2I occupiedCoord in unit_state.OccupiedCoords)
        {
            BattleBoardCellSnapshot cell = _snapshot.GetCell(occupiedCoord);
            if (cell == null)
                continue;
            total += _get_cell_anchor_position(occupiedCoord, cell.Height);
            count += 1;
        }
        return count <= 0
            ? _get_cell_anchor_position(unit_state.AnchorCoord, 0)
            : total / (float)count;
    }

    private int _get_unit_render_depth(BattleBoardUnitSnapshot unit_state)
    {
        if (unit_state == null || _input_layer == null || _snapshot == null)
            return 0;
        int bestDepth = int.MinValue;
        foreach (Vector2I occupiedCoord in unit_state.OccupiedCoords)
        {
            BattleBoardCellSnapshot cell = _snapshot.GetCell(occupiedCoord);
            int heightValue =
                cell != null ? Mathf.Clamp(cell.Height, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT) : 0;
            bestDepth = Mathf.Max(bestDepth, _get_cell_render_depth(occupiedCoord, heightValue));
        }
        return bestDepth == int.MinValue
            ? _get_cell_render_depth(unit_state.AnchorCoord, 0)
            : bestDepth;
    }

    private float _get_unit_sort_key(BattleBoardUnitSnapshot unit_state)
    {
        if (unit_state == null)
            return 0.0f;
        float bestKey =
            (float)unit_state.AnchorCoord.Y * 1000.0f
            + (float)unit_state.AnchorCoord.X;
        foreach (Vector2I occupiedCoord in unit_state.OccupiedCoords)
        {
            BattleBoardCellSnapshot cell = _snapshot.GetCell(occupiedCoord);
            float heightValue =
                cell != null
                    ? (float)Mathf.Clamp(cell.Height, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT)
                    : 0.0f;
            bestKey = Mathf.Max(
                bestKey,
                (float)occupiedCoord.Y * 1000.0f + (float)occupiedCoord.X + heightValue * 0.01f
            );
        }
        return bestKey;
    }

    private void _clear_tile_layers() => _clear_tile_layers(null);

    private void _clear_tile_layers(List<Exception> failures)
    {
        ExecuteCleanup(ClearTerrainArtNodes, failures);
        ClearLayers(_top_layers, failures);
        ClearLayers(_edge_drop_east_layers, failures);
        ClearLayers(_edge_drop_south_layers, failures);
        ClearLayers(_wall_east_layers, failures);
        ClearLayers(_wall_south_layers, failures);
        ClearLayers(_overlay_layers, failures);
        ClearLayers(_marker_layers, failures);
    }

    private void _clear_marker_layers()
    {
        ClearPaintedMarkers();
        ClearLayers(_marker_layers, null);
    }

    private void _detach_tilesets_from_layers(List<Exception> failures)
    {
        ClearTileSets(_top_layers, failures);
        ClearTileSets(_edge_drop_east_layers, failures);
        ClearTileSets(_edge_drop_south_layers, failures);
        ClearTileSets(_wall_east_layers, failures);
        ClearTileSets(_wall_south_layers, failures);
        ClearTileSets(_overlay_layers, failures);
        ClearTileSets(_marker_layers, failures);
        ExecuteCleanup(
            () =>
            {
                if (_input_layer != null)
                    _input_layer.TileSet = null;
            },
            failures
        );
    }

    private void _clear_dynamic_nodes() => _clear_dynamic_nodes(null);

    private void _clear_dynamic_nodes(List<Exception> failures)
    {
        ExecuteCleanup(DisposeHoverOverlayVisuals, failures);
        ClearWindupVisuals();
        ClearBarrierVisuals();
        _clear_child_nodes(_prop_layer, failures);
        _unitNodesById.Clear();
        _clear_child_nodes(_unit_layer, failures);
        _clear_child_nodes(_target_highlight_layer, failures);
    }

    private void _draw_target_highlights()
    {
        if (_target_highlight_layer == null)
            return;
        _clear_child_nodes(_target_highlight_layer);
        foreach (Vector2I coord in _effect_preview_coords)
        {
            if (!_is_cell_inside_battle(coord)) continue;
            Polygon2D highlight = _create_target_highlight(coord, EFFECT_PREVIEW_HIGHLIGHT_COLOR, 1.0f, 0.0f);
            if (highlight == null) continue;
            highlight.Polygon = _build_tile_diamond_polygon(EFFECT_PREVIEW_TILE_HALF_RATIO);
            highlight.Name = $"EffectPreview_{coord.X}_{coord.Y}";
            _target_highlight_layer.AddChild(highlight);
        }
        _draw_coordinated_preview_actor_highlights();
        if (
            _target_selection_mode == "movement"
            || _target_selection_mode == "source_retreat_direction"
            || _target_selection_mode == "forced_move_destination"
        )
            return;
        var previewCoordSet = new HashSet<Vector2I>();
        bool isMultiUnitSelection = _target_selection_mode == "multi_unit";
        if (isMultiUnitSelection)
        {
            foreach (Vector2I previewCoord in _preview_target_coords)
            {
                previewCoordSet.Add(previewCoord);
                Polygon2D lockedHighlight = _create_target_highlight(
                    previewCoord,
                    LOCKED_TARGET_HIGHLIGHT_COLOR,
                    0.88f,
                    0.68f
                );
                if (lockedHighlight != null)
                {
                    lockedHighlight.Name = $"LockedTarget_{previewCoord.X}_{previewCoord.Y}";
                    _target_highlight_layer.AddChild(lockedHighlight);
                }
            }
        }
        else
        {
            foreach (Vector2I previewCoord in _preview_target_coords)
                previewCoordSet.Add(previewCoord);
        }
        bool isMultiUnitConfirmReady =
            isMultiUnitSelection
            && _preview_target_coords.Count >= _target_min_count
            && _preview_target_coords.Count < _target_max_count;
        foreach (Vector2I targetCoord in _valid_target_coords)
        {
            if (previewCoordSet.Contains(targetCoord) || !_is_cell_inside_battle(targetCoord))
                continue;
            Color targetColor = isMultiUnitConfirmReady
                ? CONFIRM_READY_TARGET_HIGHLIGHT_COLOR
                : VALID_TARGET_HIGHLIGHT_COLOR;
            float targetScale = isMultiUnitConfirmReady ? 0.92f : 0.88f;
            Polygon2D highlight = _create_target_highlight(
                targetCoord,
                targetColor,
                targetScale,
                0.0f
            );
            if (highlight == null)
                continue;
            highlight.Name = $"ValidTarget_{targetCoord.X}_{targetCoord.Y}";
            _target_highlight_layer.AddChild(highlight);
        }
        Vector2I confirmFocusCoord = isMultiUnitConfirmReady
            ? _resolve_multi_unit_confirm_focus_coord()
            : new Vector2I(-1, -1);
        if (isMultiUnitConfirmReady && _is_cell_inside_battle(confirmFocusCoord))
        {
            Polygon2D confirmHalo = _create_target_highlight(
                confirmFocusCoord,
                CONFIRM_READY_FOCUS_HALO_COLOR,
                1.14f,
                0.0f
            );
            if (confirmHalo != null)
            {
                confirmHalo.Name = $"ConfirmReady_{confirmFocusCoord.X}_{confirmFocusCoord.Y}";
                _target_highlight_layer.AddChild(confirmHalo);
            }
        }
        _draw_target_hit_badges();
    }

    private void _draw_coordinated_preview_actor_highlights()
    {
        if (_target_highlight_layer == null || _snapshot == null)
            return;
        var highlightedCoords = new HashSet<Vector2I>();
        foreach (StringName actorUnitId in _coordinated_preview_actor_unit_ids)
        {
            BattleBoardUnitSnapshot actor = _snapshot.GetUnit(actorUnitId);
            if (actor?.IsAlive != true)
                continue;
            foreach (Vector2I occupiedCoord in actor.OccupiedCoords)
            {
                if (!highlightedCoords.Add(occupiedCoord))
                    continue;
                Polygon2D highlight = _create_coordinated_actor_highlight(occupiedCoord);
                if (highlight == null)
                    continue;
                highlight.Name =
                    $"CoordinatedActor_{actorUnitId}_{occupiedCoord.X}_{occupiedCoord.Y}";
                highlight.SetMeta("coordinated_actor_unit_id", actorUnitId);
                _target_highlight_layer.AddChild(highlight);
                Line2D outline = _create_coordinated_actor_highlight_outline(
                    occupiedCoord
                );
                if (outline != null)
                {
                    outline.Name =
                        $"CoordinatedActorOutline_{actorUnitId}_{occupiedCoord.X}_{occupiedCoord.Y}";
                    _target_highlight_layer.AddChild(outline);
                }
            }
        }
    }

    private Polygon2D _create_coordinated_actor_highlight(Vector2I coord)
    {
        if (!_is_cell_inside_battle(coord))
            return null;
        var highlight = new Polygon2D
        {
            Position = _get_cell_anchor_position(coord, _get_cell_height(coord)),
            Polygon = _build_coordinated_actor_highlight_polygon(),
            Color = COORDINATED_ACTOR_HIGHLIGHT_COLOR,
            Antialiased = true,
            ZIndex = GetGroundHighlightDrawDepth(coord),
            ZAsRelative = true,
        };
        highlight.SetMeta("board_coord", coord);
        return highlight;
    }

    private Line2D _create_coordinated_actor_highlight_outline(Vector2I coord)
    {
        if (!_is_cell_inside_battle(coord))
            return null;
        Vector2I tileSize = _get_board_tile_size();
        return new Line2D
        {
            Position = _get_cell_anchor_position(coord, _get_cell_height(coord)),
            Points = _build_coordinated_actor_highlight_polygon(),
            Width = Mathf.Max(tileSize.Y * 0.028f, 2.0f),
            DefaultColor = COORDINATED_ACTOR_HIGHLIGHT_EDGE_COLOR,
            Closed = true,
            Antialiased = true,
            ZIndex = GetGroundHighlightDrawDepth(coord),
            ZAsRelative = true,
        };
    }

    private Vector2[] _build_coordinated_actor_highlight_polygon() =>
        _build_tile_diamond_polygon(EFFECT_PREVIEW_TILE_HALF_RATIO);

    private void _set_target_hit_badges(IReadOnlyDictionary<Vector2I, string> target_hit_badges)
    {
        _target_hit_badges.Clear();
        if (target_hit_badges == null)
            return;
        foreach ((Vector2I coord, string badgeText) in target_hit_badges)
        {
            if (!string.IsNullOrEmpty(badgeText))
                _target_hit_badges[coord] = badgeText;
        }
    }

    private void _draw_target_hit_badges()
    {
        if (_target_highlight_layer == null || _target_hit_badges.Count == 0)
            return;
        foreach ((Vector2I coord, string badgeText) in _target_hit_badges)
        {
            if (!_is_cell_inside_battle(coord))
                continue;
            Control badge = _create_target_hit_badge(coord, badgeText);
            if (badge == null)
                continue;
            badge.Name = $"HitBadge_{coord.X}_{coord.Y}";
            _target_highlight_layer.AddChild(badge);
        }
    }

    private Control _create_target_hit_badge(Vector2I target_coord, string badge_text)
    {
        if (string.IsNullOrEmpty(badge_text) || !_is_cell_inside_battle(target_coord))
            return null;
        var badge = new PanelContainer
        {
            CustomMinimumSize = HIT_BADGE_SIZE,
            Size = HIT_BADGE_SIZE,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = TARGET_HIT_BADGE_ABSOLUTE_Z,
            ZAsRelative = false,
        };
        badge.AddThemeStyleboxOverride("panel", _get_hit_badge_style());
        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 8);
        margin.AddThemeConstantOverride("margin_top", 3);
        margin.AddThemeConstantOverride("margin_right", 8);
        margin.AddThemeConstantOverride("margin_bottom", 3);
        badge.AddChild(margin);
        var label = new Label
        {
            Text = badge_text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 12);
        label.AddThemeColorOverride("font_color", HIT_BADGE_TEXT_COLOR);
        margin.AddChild(label);
        Vector2 minSize = badge.GetCombinedMinimumSize();
        Vector2 effectiveSize = new(
            Mathf.Max(HIT_BADGE_SIZE.X, minSize.X),
            Mathf.Max(HIT_BADGE_SIZE.Y, minSize.Y)
        );
        badge.Size = effectiveSize;
        badge.Position = _resolve_hit_badge_position(target_coord, effectiveSize);
        return badge;
    }

    private Vector2 _resolve_hit_badge_position(Vector2I targetCoord, Vector2 badgeSize)
    {
        if (_snapshot != null)
        {
            foreach ((StringName unitId, BattleBoardUnitSnapshot unit) in _snapshot.Units)
            {
                if (unit == null || !unit.IsAlive || !unit.OccupiesCoord(targetCoord))
                    continue;
                if (
                    !_unitNodesById.TryGetValue(unitId, out Node2D token)
                    || !GodotObject.IsInstanceValid(token)
                )
                    continue;
                if (token.TokenHealthBar() is { } healthBar)
                {
                    float overheadTopY = healthBar.Position.Y;
                    if (token.GetNodeOrNull<BattleWindupIndicator>("WindupIndicator") is { } windup)
                    {
                        if (
                            windup.GetNodeOrNull<Control>("WindupCells") is { Visible: true } cells
                            && cells.Size.Y > 0.0f
                        )
                        {
                            overheadTopY = Mathf.Min(
                                overheadTopY,
                                windup.Position.Y + cells.Position.Y
                            );
                        }
                        if (windup.GetNodeOrNull<Label>("WindupLabel") is { Visible: true } wLabel)
                        {
                            overheadTopY = Mathf.Min(
                                overheadTopY,
                                windup.Position.Y + wLabel.Position.Y
                            );
                        }
                    }
                    float centerX = token.Position.X + healthBar.Position.X + healthBar.Size.X * 0.5f;
                    float topY = token.Position.Y + overheadTopY - HIT_BADGE_OVERHEAD_GAP - badgeSize.Y;
                    return new Vector2(centerX - badgeSize.X * 0.5f, topY);
                }
            }
        }
        Vector2 cellAnchor = _get_cell_anchor_position(targetCoord, _get_cell_height(targetCoord));
        return cellAnchor
            + new Vector2(
                -badgeSize.X * 0.5f,
                -_get_tile_half_size().Y * 0.85f - badgeSize.Y
            );
    }

    private void _ensure_unit_health_bar_styles()
    {
        _allyHealthBarStyle ??= BuildHealthBarStyle(
            ALLY_HEALTH_BAR_BG_COLOR,
            ALLY_HEALTH_BAR_BORDER_COLOR,
            "ally_health_bar_style"
        );
        _allyHealthBarShieldStyle ??= BuildHealthBarStyle(
            ALLY_HEALTH_BAR_BG_COLOR,
            ALLY_HEALTH_BAR_SHIELD_BORDER_COLOR,
            "ally_health_bar_shield_style"
        );
        _enemyHealthBarStyle ??= BuildHealthBarStyle(
            ENEMY_HEALTH_BAR_BG_COLOR,
            ENEMY_HEALTH_BAR_BORDER_COLOR,
            "enemy_health_bar_style"
        );
        _enemyHealthBarShieldStyle ??= BuildHealthBarStyle(
            ENEMY_HEALTH_BAR_BG_COLOR,
            ENEMY_HEALTH_BAR_SHIELD_BORDER_COLOR,
            "enemy_health_bar_shield_style"
        );
        _neutralHealthBarStyle ??= BuildHealthBarStyle(
            NEUTRAL_HEALTH_BAR_BG_COLOR,
            NEUTRAL_HEALTH_BAR_BORDER_COLOR,
            "neutral_health_bar_style"
        );
        _neutralHealthBarShieldStyle ??= BuildHealthBarStyle(
            NEUTRAL_HEALTH_BAR_BG_COLOR,
            NEUTRAL_HEALTH_BAR_SHIELD_BORDER_COLOR,
            "neutral_health_bar_shield_style"
        );
    }

    private StyleBoxFlat _get_unit_health_bar_style(StringName factionId, bool hasShield)
    {
        _ensure_unit_health_bar_styles();
        if (_is_ally_faction(factionId))
            return hasShield ? _allyHealthBarShieldStyle : _allyHealthBarStyle;
        if (_is_hostile_faction(factionId))
            return hasShield ? _enemyHealthBarShieldStyle : _enemyHealthBarStyle;
        return hasShield ? _neutralHealthBarShieldStyle : _neutralHealthBarStyle;
    }

    private StyleBoxFlat BuildHealthBarStyle(Color bgColor, Color borderColor, string reason) =>
        OwnRenderResource(
            new StyleBoxFlat
            {
                BgColor = bgColor,
                BorderColor = borderColor,
                BorderWidthLeft = 2,
                BorderWidthTop = 2,
                BorderWidthRight = 2,
                BorderWidthBottom = 2,
                CornerRadiusTopLeft = 2,
                CornerRadiusTopRight = 2,
                CornerRadiusBottomRight = 2,
                CornerRadiusBottomLeft = 2,
            },
            reason
        );

    private StyleBoxFlat _get_move_path_cost_badge_style()
    {
        return _movePathCostBadgeStyle ??= OwnRenderResource(
            new StyleBoxFlat
            {
                BgColor = new Color(0.06f, 0.09f, 0.14f, 0.92f),
                BorderColor = new Color(0.46f, 0.88f, 1.0f, 0.95f),
                BorderWidthLeft = 1,
                BorderWidthTop = 1,
                BorderWidthRight = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 5,
                CornerRadiusTopRight = 5,
                CornerRadiusBottomRight = 5,
                CornerRadiusBottomLeft = 5,
            },
            "move_path_cost_badge_style"
        );
    }

    private StyleBoxFlat _get_hit_badge_style()
    {
        return _hitBadgeStyle ??= OwnRenderResource(
            new StyleBoxFlat
            {
                BgColor = HIT_BADGE_BG_COLOR,
                BorderColor = HIT_BADGE_EDGE_COLOR,
                BorderWidthLeft = 1,
                BorderWidthTop = 1,
                BorderWidthRight = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 5,
                CornerRadiusTopRight = 5,
                CornerRadiusBottomRight = 5,
                CornerRadiusBottomLeft = 5,
            },
            "target_hit_badge_style"
        );
    }

    private Vector2I _resolve_multi_unit_confirm_focus_coord()
    {
        if (_snapshot != null)
        {
            BattleBoardUnitSnapshot activeUnit = _snapshot.GetUnit(_snapshot.ActiveUnitId);
            if (
                activeUnit != null
                && activeUnit.IsAlive
                && _is_cell_inside_battle(activeUnit.AnchorCoord)
            )
                return activeUnit.AnchorCoord;
        }
        return _selected_coord;
    }

    private Polygon2D _create_target_highlight(
        Vector2I target_coord,
        Color color,
        float scale,
        float alpha_scale
    )
    {
        if (!_is_cell_inside_battle(target_coord))
            return null;
        Color finalColor =
            alpha_scale > 0.0f
                ? new Color(color.R, color.G, color.B, color.A * alpha_scale)
                : color;
        var highlight = new Polygon2D
        {
            Position = _get_cell_anchor_position(
                target_coord,
                _get_cell_height(target_coord)
            ),
            Polygon = _build_target_highlight_polygon(scale),
            Color = finalColor,
            Antialiased = true,
            ZIndex = GetGroundHighlightDrawDepth(target_coord),
            ZAsRelative = true,
        };
        highlight.SetMeta("board_coord", target_coord);
        return highlight;
    }

    private void _set_marker_cell(Vector2I coord, int source_id)
    {
        if (source_id < 0)
            return;
        int heightIndex = _height_to_layer_index(_get_cell_height(coord));
        if (heightIndex < 0 || heightIndex >= _marker_layers.Count)
            return;
        _marker_layers[heightIndex]?.SetCell(coord, source_id, Vector2I.Zero, 0);
        SetPaintedMarker(coord, source_id);
    }

    private Vector2[] _build_target_highlight_polygon(float scale)
    {
        float safeScale = Mathf.Max(scale, 0.2f);
        float ratio = Mathf.Min(
            TARGET_HIGHLIGHT_TILE_HALF_RATIO * safeScale,
            TARGET_HIGHLIGHT_MAX_TILE_HALF_RATIO
        );
        return _build_tile_diamond_polygon(ratio);
    }

    private Vector2[] _build_tile_diamond_polygon(float halfSizeRatio)
    {
        Vector2 half = _get_tile_half_size() * halfSizeRatio;
        return new[]
        {
            new Vector2(0.0f, -half.Y),
            new Vector2(half.X, 0.0f),
            new Vector2(0.0f, half.Y),
            new Vector2(-half.X, 0.0f),
        };
    }

    private void _clear_child_nodes(Node container) => _clear_child_nodes(container, null);

    private void _clear_child_nodes(Node container, List<Exception> failures)
    {
        if (container == null)
            return;

        var children = new List<Node>();
        ExecuteCleanup(
            () =>
            {
                foreach (Node child in container.GetChildren())
                    children.Add(child);
            },
            failures
        );
        foreach (Node child in children)
        {
            // A terrain redraw rebuilds unit tokens but keeps independent field
            // motion and expiration fades alive. ClearCore disposes their owner.
            if (container == _unit_layer && _terrainFieldPresentation?.Owns(child) == true)
                continue;
            ExecuteCleanup(() => container.RemoveChild(child), failures);
            ExecuteCleanup(() => child.Free(), failures);
        }
    }

    public int _count_expected_drawable_cells()
    {
        if (_snapshot == null)
            return 0;
        int count = 0;
        foreach ((Vector2I coord, BattleBoardCellSnapshot _) in _snapshot.Cells)
            if (_is_cell_inside_battle(coord))
                count += 1;
        return count;
    }

    public int _count_rendered_top_cells()
    {
        int count = 0;
        foreach (TileMapLayer layer in _top_layers)
            if (layer != null)
                count += layer.GetUsedCells().Count;
        return count;
    }

    public int _count_expected_rendered_units()
    {
        if (_snapshot == null)
            return 0;
        int count = 0;
        foreach (BattleBoardUnitSnapshot unitState in _snapshot.Units.Values)
        {
            if (unitState != null && unitState.IsAlive)
                count += 1;
        }
        return count;
    }

    public int _count_rendered_units()
    {
        if (_unit_layer == null) return 0;
        int count = 0;
        foreach (var token in _unitNodesById.Values)
            if (GodotObject.IsInstanceValid(token) && token.GetParent() == _unit_layer) count++;
        return count;
    }

    public int _count_expected_rendered_props()
    {
        if (_snapshot == null)
            return 0;
        int count = 0;
        foreach (BattleBoardCellSnapshot cellState in _snapshot.Cells.Values)
        {
            if (cellState == null || !_is_cell_inside_battle(cellState.Coord))
                continue;
            count += _collect_prop_ids_for_cell(cellState).Count;
        }
        return count;
    }

    public int _count_rendered_props() => _prop_layer != null ? _prop_layer.GetChildCount() : 0;

    private List<BattleBoardCellSnapshot> _collect_cells()
    {
        var cells = new List<BattleBoardCellSnapshot>();
        if (_snapshot == null)
            return cells;
        foreach (BattleBoardCellSnapshot cellState in _snapshot.Cells.Values)
        {
            if (cellState != null)
                cells.Add(cellState);
        }
        cells.Sort(
            (a, b) =>
                a.Coord.Y == b.Coord.Y
                    ? a.Coord.X.CompareTo(b.Coord.X)
                    : a.Coord.Y.CompareTo(b.Coord.Y)
        );
        return cells;
    }

    private void _apply_tileset_to_layers()
    {
        if (_tile_set == null)
            return;
        if (_input_layer != null)
            _input_layer.TileSet = _tile_set;
        ApplyTileSet(_top_layers);
        ApplyTileSet(_edge_drop_east_layers);
        ApplyTileSet(_edge_drop_south_layers);
        ApplyTileSet(_wall_east_layers);
        ApplyTileSet(_wall_south_layers);
        ApplyTileSet(_overlay_layers);
        ApplyTileSet(_marker_layers);
    }

    private void _apply_layer_offsets()
    {
        float heightStep = _get_visual_height_step();
        for (int index = 0; index < _top_layers.Count; index++)
            if (_top_layers[index] != null)
                _top_layers[index].Position = new Vector2(0.0f, -(float)(index + MIN_RENDER_HEIGHT) * heightStep);
        for (int index = 0; index < _edge_drop_east_layers.Count; index++)
            if (_edge_drop_east_layers[index] != null)
                _edge_drop_east_layers[index].Position = new Vector2(
                    0.0f,
                    -(float)(index + MIN_RENDER_HEIGHT + 1) * heightStep
                );
        for (int index = 0; index < _edge_drop_south_layers.Count; index++)
            if (_edge_drop_south_layers[index] != null)
                _edge_drop_south_layers[index].Position = new Vector2(
                    0.0f,
                    -(float)(index + MIN_RENDER_HEIGHT + 1) * heightStep
                );
        for (int index = 0; index < _wall_east_layers.Count; index++)
            if (_wall_east_layers[index] != null)
                _wall_east_layers[index].Position = new Vector2(0.0f, -(float)(index + MIN_RENDER_HEIGHT) * heightStep);
        for (int index = 0; index < _wall_south_layers.Count; index++)
            if (_wall_south_layers[index] != null)
                _wall_south_layers[index].Position = new Vector2(0.0f, -(float)(index + MIN_RENDER_HEIGHT) * heightStep);
        for (int index = 0; index < _overlay_layers.Count; index++)
            if (_overlay_layers[index] != null)
                _overlay_layers[index].Position = new Vector2(0.0f, -(float)(index + MIN_RENDER_HEIGHT) * heightStep);
        for (int index = 0; index < _marker_layers.Count; index++)
            if (_marker_layers[index] != null)
                _marker_layers[index].Position = new Vector2(0.0f, -(float)(index + MIN_RENDER_HEIGHT) * heightStep);
    }

    private void _apply_layer_draw_order()
    {
        if (_input_layer != null)
            _input_layer.ZIndex = TOP_LAYER_Z_BASE + (MIN_RENDER_HEIGHT - 1) * LAYER_Z_STRIDE;
        for (int index = 0; index < _top_layers.Count; index++)
            if (_top_layers[index] != null)
                _top_layers[index].ZIndex = TOP_LAYER_Z_BASE + (index + MIN_RENDER_HEIGHT) * LAYER_Z_STRIDE;
        for (int index = 0; index < _edge_drop_east_layers.Count; index++)
            if (_edge_drop_east_layers[index] != null)
                _edge_drop_east_layers[index].ZIndex =
                    TOP_LAYER_Z_BASE + (index + MIN_RENDER_HEIGHT + 1) * LAYER_Z_STRIDE + EDGE_DROP_EAST_LAYER_Z_OFFSET;
        for (int index = 0; index < _edge_drop_south_layers.Count; index++)
            if (_edge_drop_south_layers[index] != null)
                _edge_drop_south_layers[index].ZIndex =
                    TOP_LAYER_Z_BASE
                    + (index + MIN_RENDER_HEIGHT + 1) * LAYER_Z_STRIDE
                    + EDGE_DROP_SOUTH_LAYER_Z_OFFSET;
        for (int index = 0; index < _wall_east_layers.Count; index++)
            if (_wall_east_layers[index] != null)
                _wall_east_layers[index].ZIndex =
                    TOP_LAYER_Z_BASE + (index + MIN_RENDER_HEIGHT) * LAYER_Z_STRIDE + WALL_EAST_LAYER_Z_OFFSET;
        for (int index = 0; index < _wall_south_layers.Count; index++)
            if (_wall_south_layers[index] != null)
                _wall_south_layers[index].ZIndex =
                    TOP_LAYER_Z_BASE + (index + MIN_RENDER_HEIGHT) * LAYER_Z_STRIDE + WALL_SOUTH_LAYER_Z_OFFSET;
        for (int index = 0; index < _overlay_layers.Count; index++)
            if (_overlay_layers[index] != null)
                _overlay_layers[index].ZIndex =
                    TOP_LAYER_Z_BASE + (index + MIN_RENDER_HEIGHT) * LAYER_Z_STRIDE + OVERLAY_LAYER_Z_OFFSET;
        for (int index = 0; index < _marker_layers.Count; index++)
            if (_marker_layers[index] != null)
                _marker_layers[index].ZIndex =
                    TOP_LAYER_Z_BASE + (index + MIN_RENDER_HEIGHT) * LAYER_Z_STRIDE + MARKER_LAYER_Z_OFFSET;
        if (_prop_layer != null)
            _prop_layer.ZIndex = PROP_LAYER_Z;
        if (_unit_layer != null)
            _unit_layer.ZIndex = UNIT_LAYER_Z;
        if (_target_highlight_layer != null)
        {
            _target_highlight_layer.ZIndex = TARGET_HIGHLIGHT_LAYER_Z;
            _target_highlight_layer.ZAsRelative = true;
        }
    }

    private BattleBoardProp _create_prop_node(
        BattleBoardCellSnapshot cell_state,
        StringName prop_id,
        int stack_index
    )
    {
        Node propInstance = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(BattleBoardPropScenePath)
            .Instantiate();
        BattleBoardProp propNode = propInstance as BattleBoardProp;
        if (propNode == null)
            return null;
        int heightValue = Mathf.Clamp(cell_state.Height, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT);
        Vector2 anchor = _get_cell_anchor_position(cell_state.Coord, heightValue);
        int renderDepth = _get_cell_render_depth(cell_state.Coord, heightValue);
        propNode.Name = $"{prop_id}_{cell_state.Coord.X}_{cell_state.Coord.Y}_{stack_index}";
        propNode.Position = anchor + _get_prop_offset(prop_id, cell_state.Coord, stack_index);
        propNode.ZIndex = renderDepth;
        propNode.SetMeta("sort_anchor_y", anchor.Y);
        propNode.SetMeta("sort_depth", renderDepth);
        propNode.SetMeta("board_coord", cell_state.Coord);
        propNode.SetMeta("prop_id", prop_id);
        propNode.Configure(
            prop_id,
            _build_coord_hash(
                cell_state.Coord,
                stack_index + BattleBoardPropCatalog.GetSortPriority(prop_id)
            ),
            BattleBoardPropCatalog.RequiresInteractionShape(prop_id)
        );
        return propNode;
    }

    private List<StringName> _collect_prop_ids_for_cell(BattleBoardCellSnapshot cell_state)
    {
        var propIds = new List<StringName>();
        if (cell_state == null)
            return propIds;
        if (cell_state.BaseTerrain == TERRAIN_SPIKE)
            propIds.Add(PROP_SPIKE_BARRICADE);
        foreach (StringName propId in cell_state.PropIds)
        {
            if (!BattleBoardPropCatalog.IsSupported(propId) || propIds.Contains(propId))
                continue;
            propIds.Add(propId);
        }
        var sorted = new List<StringName>();
        foreach (StringName propId in propIds)
            sorted.Add(propId);
        sorted.Sort(
            (a, b) =>
                BattleBoardPropCatalog
                    .GetSortPriority(a)
                    .CompareTo(BattleBoardPropCatalog.GetSortPriority(b))
        );
        propIds.Clear();
        foreach (StringName propId in sorted)
            propIds.Add(propId);
        return propIds;
    }

    private Vector2 _get_prop_offset(StringName prop_id, Vector2I coord, int stack_index)
    {
        float sideSign = _get_variant_index(coord, 2, stack_index + 1) == 0 ? 1.0f : -1.0f;
        _render_profile ??= BattleBoardRenderProfile.ForTerrainProfileId(_tile_profile_id);
        return _render_profile.GetPropAnchorBias(prop_id, sideSign);
    }

    private Vector2 _get_cell_anchor_position(Vector2I coord, int height_value)
    {
        if (_input_layer == null)
            return Vector2.Zero;
        Vector2 anchor = _get_cell_plane_position(coord);
        anchor.Y -=
            (float)Mathf.Clamp(height_value, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT) * _get_visual_height_step();
        return anchor;
    }

    private Vector2 _get_cell_plane_position(Vector2I coord) =>
        _input_layer == null ? Vector2.Zero : _input_layer.MapToLocal(coord);

    // Actors and vegetation must use the same ground-depth bands as the painted
    // terrain. Height-only Z would let a rear terrace cover foreground sprites.
    private int _get_cell_render_depth(Vector2I coord, int height_value)
    {
        return GetCellDrawDepth(coord) + DYNAMIC_LAYER_Z_OFFSET;
    }

    internal int GetGroundOverlayDrawDepth(Vector2I coord) =>
        _snapshot == null ? 0 : GetCellDrawDepth(coord) + GROUND_OVERLAY_FILL_Z_OFFSET;

    internal int GetGroundOverlayDetailDrawDepth(Vector2I coord) =>
        _snapshot == null ? 0 : GetCellDrawDepth(coord) + GROUND_OVERLAY_DETAIL_Z_OFFSET;

    internal int GetGroundHighlightDrawDepth(Vector2I coord) =>
        _snapshot == null ? 0 : GetCellDrawDepth(coord) + GROUND_HIGHLIGHT_Z_OFFSET;

    private static int _height_to_layer_index(int height) =>
        Mathf.Clamp(height, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT) - MIN_RENDER_HEIGHT;

    private int _get_cell_height(Vector2I coord)
    {
        if (_snapshot == null)
            return 0;
        BattleBoardCellSnapshot cell = _snapshot.GetCell(coord);
        return cell == null ? 0 : Mathf.Clamp(cell.Height, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT);
    }

    private void _ensure_tileset(StringName profile_id)
    {
        BattleBoardRenderProfile renderProfile = BattleBoardRenderProfile.ForTerrainProfileId(
            profile_id
        );
        StringName cacheKey = renderProfile.GetCacheKey();
        if (_tile_set != null && _tile_profile_id == renderProfile.terrain_profile_id)
        {
            _render_profile = renderProfile;
            return;
        }
        if (_tileset_cache.TryGetValue(cacheKey, out TileSetCacheEntry cachedProfile))
        {
            if (cachedProfile?.TileSet != null)
            {
                _tile_profile_id = renderProfile.terrain_profile_id;
                _render_profile = renderProfile;
                _tile_set = cachedProfile.TileSet;
                ReplaceSourceIds(cachedProfile.SourceIds);
                return;
            }
        }
        _tile_profile_id = renderProfile.terrain_profile_id;
        _render_profile = renderProfile;
        _tile_set = OwnRenderResource(
            new TileSet
            {
                TileSize = renderProfile.board_tile_size,
                TileShape = TileSet.TileShapeEnum.Isometric,
                TileLayout = TileSet.TileLayoutEnum.DiamondDown,
                TileOffsetAxis = TileSet.TileOffsetAxisEnum.Horizontal,
            },
            $"tileset:{cacheKey}"
        );
        _source_ids.Clear();
        _register_profile_textures(renderProfile);
        _ensure_unit_health_bar_styles();
        _tileset_cache[cacheKey] = new TileSetCacheEntry
        {
            TileSet = _tile_set,
            SourceIds = CloneSourceIds(_source_ids),
        };
    }

    private void _register_profile_textures(BattleBoardRenderProfile render_profile)
    {
        render_profile ??= BattleBoardRenderProfile.ForTerrainProfileId(
            BattleBoardRenderProfile.TERRAIN_PROFILE_DEFAULT()
        );
        string tileDir = render_profile.asset_dir;
        foreach (BattleBoardTileSourceSpec sourceSpec in render_profile.GetSourceSpecs())
        {
            var textures = new List<Texture2D>();
            foreach (string fileName in sourceSpec.Files)
            {
                Texture2D texture = _load_code_owned_texture_from_png(
                    $"{tileDir}/{fileName}"
                );
                if (texture == null)
                {
                    GameLog.Error($"BattleBoardController 缺少地形贴图：{tileDir}/{fileName}.", "ui.battle.missing_tile_texture", "ui");
                    continue;
                }
                textures.Add(texture);
            }
            if (textures.Count == 0 && sourceSpec.AllowGeneratedFallback)
            {
                Texture2D fallbackTexture = _build_missing_source_texture(
                    sourceSpec.Key,
                    sourceSpec
                );
                if (fallbackTexture != null)
                    textures.Add(fallbackTexture);
            }
            _register_source_options(
                sourceSpec.Key,
                textures,
                sourceSpec
            );
        }
        BattleBoardTileSourceSpec generatedMarkerSpec =
            _build_generated_marker_source_spec(render_profile);
        _register_source_options(
            SOURCE_ACTIVE_SELECTED,
            new[] { _build_active_selected_marker_texture(render_profile) },
            generatedMarkerSpec
        );
        _register_source_options(
            SOURCE_MOVE_REACHABLE,
            new[] { _build_move_reachable_marker_texture(render_profile) },
            generatedMarkerSpec
        );
        _register_source_options(
            SOURCE_OBJECTIVE_EXIT,
            new[]
            {
                _build_diamond_texture(
                    OBJECTIVE_EXIT_MARKER_COLOR,
                    0.32f,
                    render_profile.board_tile_size
                ),
            },
            generatedMarkerSpec
        );
    }

    private int _add_atlas_source(
        Texture2D texture,
        BattleBoardTileSourceSpec source_spec,
        StringName sourceKey
    )
    {
        var source = OwnRenderResource(
            new TileSetAtlasSource
            {
                Texture = texture,
                TextureRegionSize = source_spec?.AtlasRegionSize ?? _get_board_tile_size(),
                UseTexturePadding = false,
            },
            "atlas_source"
        );
        source.CreateTile(Vector2I.Zero, Vector2I.One);
        TileData tileData = source.GetTileData(Vector2I.Zero, 0);
        if (tileData != null)
        {
            tileData.TextureOrigin = source_spec?.VisualOrigin ?? source_spec?.TextureOrigin
                ?? Vector2I.Zero;
            if (source_spec?.LayerRole == BattleBoardRenderProfile.LAYER_ROLE_MARKER())
                tileData.Material = EngineAssetAccess.ResolveCodeAssetBorrowed<ShaderMaterial>(
                    _render_profile.GetMarkerMaterialPath(sourceKey));
        }
        return _tile_set.AddSource(source);
    }

    private void _register_source_options(
        StringName source_key,
        IEnumerable<Texture2D> textures,
        BattleBoardTileSourceSpec source_spec
    )
    {
        var sourceIds = new List<int>();
        foreach (Texture2D texture in textures)
        {
            if (texture != null)
                sourceIds.Add(_add_atlas_source(texture, source_spec, source_key));
        }
        _source_ids[source_key] = sourceIds;
    }

    private Texture2D _build_active_selected_marker_texture(BattleBoardRenderProfile render_profile)
    {
        string tileDir = render_profile.asset_dir;
        string cacheKey = $"__generated_active_selected__{render_profile.GetCacheKey()}";
        if (_texture_cache.TryGetValue(cacheKey, out Texture2D cachedTexture))
            return cachedTexture;
        Texture2D baseTexture =
            _load_code_owned_texture_from_png(
                $"{tileDir}/{render_profile.GetPrimaryLandFile()}"
            )
            ?? _load_code_owned_texture_from_png(
                $"{tileDir}/{render_profile.GetSelectedMarkerFile()}"
            );
        if (baseTexture == null)
            return _build_diamond_texture(
                ACTIVE_SELECTED_MARKER_COLOR,
                1.0f,
                render_profile.board_tile_size
            );
        Image image = OwnRenderResource(
            baseTexture.GetImage(),
            $"active_selected_image:{cacheKey}"
        );
        if (image == null || image.IsEmpty())
            return null;
        image.Convert(Image.Format.Rgba8);
        for (int y = 0; y < image.GetHeight(); y++)
        for (int x = 0; x < image.GetWidth(); x++)
        {
            Color pixel = image.GetPixel(x, y);
            if (pixel.A > 0.0f)
                image.SetPixel(
                    x,
                    y,
                    new Color(
                        ACTIVE_SELECTED_MARKER_COLOR.R,
                        ACTIVE_SELECTED_MARKER_COLOR.G,
                        ACTIVE_SELECTED_MARKER_COLOR.B,
                        1.0f
                    )
                );
        }
        Texture2D generatedTexture = OwnRenderResource(
            ImageTexture.CreateFromImage(image),
            $"active_selected_marker:{cacheKey}"
        );
        _texture_cache[cacheKey] = generatedTexture;
        return generatedTexture;
    }

    private Texture2D _build_move_reachable_marker_texture(BattleBoardRenderProfile render_profile)
    {
        string tileDir = render_profile.asset_dir;
        string cacheKey = $"__generated_move_reachable__{render_profile.GetCacheKey()}";
        if (_texture_cache.TryGetValue(cacheKey, out Texture2D cachedTexture))
            return cachedTexture;
        Texture2D baseTexture =
            _load_code_owned_texture_from_png(
                $"{tileDir}/{render_profile.GetPrimaryLandFile()}"
            )
            ?? _load_code_owned_texture_from_png(
                $"{tileDir}/{render_profile.GetSelectedMarkerFile()}"
            );
        if (baseTexture == null)
            return _build_diamond_texture(
                MOVE_REACHABLE_MARKER_COLOR_LIGHT,
                0.42f,
                render_profile.board_tile_size
            );
        Image image = OwnRenderResource(
            baseTexture.GetImage(),
            $"move_reachable_image:{cacheKey}"
        );
        if (image == null || image.IsEmpty())
            return null;
        image.Convert(Image.Format.Rgba8);
        for (int y = 0; y < image.GetHeight(); y++)
        for (int x = 0; x < image.GetWidth(); x++)
        {
            Color pixel = image.GetPixel(x, y);
            if (pixel.A <= 0.0f)
                continue;
            float shade = Mathf.Clamp(CalcLuminance(pixel), 0.0f, 1.0f);
            float mixRatio = Mathf.Clamp(0.25f + shade * 0.5f, 0.0f, 1.0f);
            Color tintedColor = MOVE_REACHABLE_MARKER_COLOR_DARK.Lerp(
                MOVE_REACHABLE_MARKER_COLOR_LIGHT,
                mixRatio
            );
            float alpha = Mathf.Lerp(0.3f, 0.5f, shade);
            image.SetPixel(x, y, new Color(tintedColor.R, tintedColor.G, tintedColor.B, alpha));
        }
        Texture2D generatedTexture = OwnRenderResource(
            ImageTexture.CreateFromImage(image),
            $"move_reachable_marker:{cacheKey}"
        );
        _texture_cache[cacheKey] = generatedTexture;
        return generatedTexture;
    }

    internal Texture2D _load_code_owned_texture_from_png(string codeOwnedPath) =>
        _load_texture_from_png(
            codeOwnedPath,
            EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>
        );

    private Texture2D _load_texture_from_png(
        string path,
        Func<string, Texture2D> resolvePathBackedTexture
    )
    {
        if (string.IsNullOrEmpty(path))
            return null;
        if (_texture_cache.TryGetValue(path, out Texture2D cachedTexture))
            return cachedTexture;
        Texture2D texture = null;
        if (ResourceLoader.Exists(path, "Texture2D"))
            texture = resolvePathBackedTexture(path);
        if (texture == null && FileAccess.FileExists(path))
        {
            var image = OwnRenderResource(new Image(), $"image_loader:{path}");
            Error error = image.LoadPngFromBuffer(FileAccess.GetFileAsBytes(path));
            if (error == Error.Ok)
                texture = OwnRenderResource(
                    ImageTexture.CreateFromImage(image),
                    $"image_texture:{path}"
                );
        }
        _texture_cache[path] = texture;
        return texture;
    }

    internal Texture2D _build_missing_source_texture(
        StringName source_key,
        BattleBoardTileSourceSpec source_spec
    )
    {
        Vector2I tileSize = source_spec?.BoardTileSize ?? _get_board_tile_size();
        if (source_key == SOURCE_PHOENIX_FIRE_STEP)
            return _build_semantic_overlay_texture(source_key, tileSize, SemanticOverlayPattern.FireStep);
        if (source_key == SOURCE_PHOENIX_FLAME_CHARGE_TRAIL)
            return _build_semantic_overlay_texture(source_key, tileSize, SemanticOverlayPattern.FlameTrail);
        if (source_key == SOURCE_TRIPWIRE_LINE)
            return _build_semantic_overlay_texture(source_key, tileSize, SemanticOverlayPattern.Tripwire);
        if (source_key == SOURCE_LOCAL_MOONLIGHT)
            return _build_semantic_overlay_texture(source_key, tileSize, SemanticOverlayPattern.Moonlight);
        if (source_key == SOURCE_MOUNTAINBREAKER_BROKEN_GROUND)
            return _build_semantic_overlay_texture(source_key, tileSize, SemanticOverlayPattern.BrokenGround);
        if (source_key == SOURCE_PLAGUE_CLOUD)
            return _build_semantic_overlay_texture(source_key, tileSize, SemanticOverlayPattern.PlagueCloud);
        if (source_spec?.LayerRole == BattleBoardRenderProfile.LAYER_ROLE_OVERLAY())
            return _build_semantic_overlay_texture(source_key, tileSize, SemanticOverlayPattern.GenericHazard);

        Color color = source_key switch
        {
            var key when key == SOURCE_WATER => new Color(0.24f, 0.47f, 0.66f, 0.86f),
            var key when key == SOURCE_MUD => new Color(0.43f, 0.31f, 0.18f, 0.88f),
            var key
                when key == SOURCE_EDGE_DROP_EAST
                    || key == SOURCE_EDGE_DROP_SOUTH
                    || key == SOURCE_WALL_EAST
                    || key == SOURCE_WALL_SOUTH => new Color(0.31f, 0.25f, 0.2f, 0.92f),
            var key when key == SOURCE_SCRUB => new Color(0.22f, 0.45f, 0.24f, 0.68f),
            var key when key == SOURCE_RUBBLE => new Color(0.42f, 0.39f, 0.34f, 0.72f),
            var key when key == SOURCE_SELECTED => new Color(0.98f, 0.92f, 0.42f, 0.42f),
            var key when key == SOURCE_PREVIEW => new Color(0.88f, 0.82f, 0.36f, 0.34f),
            _ => new Color(0.68f, 0.56f, 0.34f, 0.62f),
        };
        return _build_diamond_texture(color, color.A, tileSize);
    }

    private enum SemanticOverlayPattern
    {
        FireStep,
        FlameTrail,
        Tripwire,
        Moonlight,
        BrokenGround,
        PlagueCloud,
        GenericHazard,
    }

    private Texture2D _build_semantic_overlay_texture(
        StringName sourceKey,
        Vector2I tileSize,
        SemanticOverlayPattern pattern
    )
    {
        Vector2I safeTileSize = new(Mathf.Max(tileSize.X, 4), Mathf.Max(tileSize.Y, 4));
        using var scratch = new NativeLeaseScope(
            "BattleBoardController.semantic-overlay-image",
            LifetimeDomain.Request
        );
        Image image = scratch.Own(
            Image.CreateEmpty(safeTileSize.X, safeTileSize.Y, false, Image.Format.Rgba8),
            $"semantic_overlay_image:{sourceKey}"
        );
        image.Fill(new Color(0.0f, 0.0f, 0.0f, 0.0f));
        float cx = (safeTileSize.X - 1) * 0.5f;
        float cy = (safeTileSize.Y - 1) * 0.5f;
        float rx = Mathf.Max(safeTileSize.X * 0.5f, 1.0f);
        float ry = Mathf.Max(safeTileSize.Y * 0.5f, 1.0f);

        for (int y = 0; y < safeTileSize.Y; y++)
        for (int x = 0; x < safeTileSize.X; x++)
        {
            float nx = (x - cx) / rx;
            float ny = (y - cy) / ry;
            float manhattan = Mathf.Abs(nx) + Mathf.Abs(ny);
            if (manhattan > 0.96f)
                continue;
            float radial = Mathf.Sqrt(nx * nx + ny * ny);
            // Isometric grid-aligned coordinates u, v in [-1, 1] inside the diamond.
            float u = nx + ny;
            float v = nx - ny;
            Color pixel = SampleSemanticOverlayPixel(pattern, nx, ny, u, v, manhattan, radial);
            if (pixel.A > 0.005f)
                image.SetPixel(x, y, pixel);
        }
        return OwnRenderResource(
            ImageTexture.CreateFromImage(image),
            $"semantic_overlay_texture:{sourceKey}:{safeTileSize.X}x{safeTileSize.Y}"
        );
    }

    private static Color SampleSemanticOverlayPixel(
        SemanticOverlayPattern pattern,
        float nx,
        float ny,
        float u,
        float v,
        float manhattan,
        float radial
    )
    {
        bool onRim = manhattan >= 0.87f;
        switch (pattern)
        {
            case SemanticOverlayPattern.FireStep:
            {
                // Glowing scorched ember bed with hot incandescent veins and charred rim.
                float wave = Mathf.Sin(u * 9.5f + Mathf.Cos(v * 7.5f)) * 0.5f + 0.5f;
                float core = Mathf.Clamp(1.0f - radial * 0.85f, 0.0f, 1.0f);
                if (onRim)
                    return new Color(0.96f, 0.44f, 0.12f, 0.84f);
                float heat = Mathf.Clamp(core * 0.65f + wave * 0.55f, 0.0f, 1.0f);
                Color scorch = new(0.28f, 0.07f, 0.03f, 0.42f);
                Color ember = new(0.98f, 0.42f, 0.10f, 0.68f);
                Color gold = new(1.0f, 0.82f, 0.30f, 0.82f);
                return heat > 0.72f
                    ? ember.Lerp(gold, (heat - 0.72f) / 0.28f)
                    : scorch.Lerp(ember, heat / 0.72f);
            }
            case SemanticOverlayPattern.FlameTrail:
            {
                // High-intensity blazing crimson-gold charge streaks.
                float streak = Mathf.Abs(Mathf.Sin((v * 5.2f) + Mathf.Sin(u * 3.0f) * 0.4f));
                float core = Mathf.Clamp(1.0f - manhattan * 0.85f, 0.0f, 1.0f);
                if (onRim)
                    return new Color(1.0f, 0.68f, 0.18f, 0.90f);
                float intensity = Mathf.Clamp(core * 0.6f + (1.0f - streak) * 0.55f, 0.0f, 1.0f);
                Color crimson = new(0.68f, 0.12f, 0.04f, 0.50f);
                Color blaze = new(1.0f, 0.48f, 0.10f, 0.74f);
                Color flare = new(1.0f, 0.90f, 0.44f, 0.88f);
                return intensity > 0.68f
                    ? blaze.Lerp(flare, (intensity - 0.68f) / 0.32f)
                    : crimson.Lerp(blaze, intensity / 0.68f);
            }
            case SemanticOverlayPattern.Tripwire:
            {
                // Taut metallic-brass diagonal tripwires anchored by flank pegs + subtle warning border.
                float wireA = Mathf.Abs(u);
                float wireB = Mathf.Abs(v);
                float pegDistA = Mathf.Sqrt((nx - 0.52f) * (nx - 0.52f) + (ny + 0.22f) * (ny + 0.22f));
                float pegDistB = Mathf.Sqrt((nx + 0.52f) * (nx + 0.52f) + (ny - 0.22f) * (ny - 0.22f));
                if (pegDistA < 0.08f || pegDistB < 0.08f)
                    return new Color(0.84f, 0.62f, 0.24f, 0.96f);
                if (wireA < 0.045f || wireB < 0.032f)
                    return new Color(0.96f, 0.86f, 0.52f, 0.92f);
                if (wireA < 0.085f || wireB < 0.065f)
                    return new Color(0.18f, 0.12f, 0.06f, 0.72f);
                if (onRim)
                {
                    bool dash = ((int)((u + v + 4.0f) * 8.0f) & 1) == 0;
                    return dash
                        ? new Color(0.92f, 0.64f, 0.22f, 0.78f)
                        : new Color(0.18f, 0.12f, 0.07f, 0.36f);
                }
                return new Color(0.76f, 0.52f, 0.18f, 0.14f);
            }
            case SemanticOverlayPattern.Moonlight:
            {
                // Soft silvery-azure radial moonlight pool with luminous rim.
                float glow = Mathf.Clamp(1.0f - radial * 0.92f, 0.0f, 1.0f);
                if (onRim)
                    return new Color(0.74f, 0.88f, 1.0f, 0.44f);
                return new Color(0.56f, 0.78f, 1.0f, 0.12f + glow * 0.26f);
            }
            case SemanticOverlayPattern.BrokenGround:
            {
                // Fractured slate-earth fissures radiating across the tile.
                float crackA = Mathf.Abs(Mathf.Sin(u * 6.0f + v * 2.5f));
                float crackB = Mathf.Abs(Mathf.Sin(v * 6.5f - u * 2.0f));
                if (crackA < 0.10f || crackB < 0.10f)
                    return new Color(0.12f, 0.10f, 0.09f, 0.82f);
                if (onRim)
                    return new Color(0.62f, 0.56f, 0.46f, 0.72f);
                return new Color(0.36f, 0.32f, 0.27f, 0.30f);
            }
            case SemanticOverlayPattern.PlagueCloud:
            {
                // Toxic chartreuse-emerald swirling miasma puffs.
                float puff = Mathf.Sin(u * 5.0f) * Mathf.Cos(v * 5.0f) * 0.5f + 0.5f;
                float core = Mathf.Clamp(1.0f - radial * 0.8f, 0.0f, 1.0f);
                if (onRim)
                    return new Color(0.62f, 0.86f, 0.24f, 0.78f);
                return new Color(0.38f, 0.68f, 0.20f, 0.22f + (puff * 0.26f + core * 0.20f));
            }
            default:
            {
                // Clean tactical amber-ochre diagonal hatch pattern (never a flat muddy brown blob).
                if (onRim)
                    return new Color(0.92f, 0.74f, 0.32f, 0.82f);
                bool stripe = Mathf.Abs(Mathf.Sin((u + v) * 8.0f)) < 0.22f;
                return stripe
                    ? new Color(0.90f, 0.68f, 0.28f, 0.48f)
                    : new Color(0.28f, 0.20f, 0.10f, 0.24f);
            }
        }
    }

    private BattleBoardTileSourceSpec _build_generated_marker_source_spec(
        BattleBoardRenderProfile render_profile
    ) => new(
        SOURCE_ACTIVE_SELECTED,
        Array.Empty<string>(),
        BattleBoardRenderProfile.LAYER_ROLE_MARKER(),
        render_profile.board_tile_size,
        render_profile.board_tile_size,
        Vector2I.Zero,
        Vector2I.Zero,
        allowGeneratedFallback: false
    );

    private Texture2D _build_diamond_texture(Color color, float alpha, Vector2I tile_size)
    {
        Vector2I safeTileSize = new(Mathf.Max(tile_size.X, 2), Mathf.Max(tile_size.Y, 2));
        Image image = OwnRenderResource(
            Image.CreateEmpty(safeTileSize.X, safeTileSize.Y, false, Image.Format.Rgba8),
            $"diamond_image:{tile_size.X}x{tile_size.Y}:{color}"
        );
        image.Fill(new Color(0.0f, 0.0f, 0.0f, 0.0f));
        Vector2 center = new(
            (float)(safeTileSize.X - 1) * 0.5f,
            (float)(safeTileSize.Y - 1) * 0.5f
        );
        Vector2 halfSize = new(
            Mathf.Max((float)safeTileSize.X * 0.5f, 1.0f),
            Mathf.Max((float)safeTileSize.Y * 0.5f, 1.0f)
        );
        for (int y = 0; y < safeTileSize.Y; y++)
        for (int x = 0; x < safeTileSize.X; x++)
        {
            Vector2 delta = new Vector2((float)x, (float)y) - center;
            if (Mathf.Abs(delta.X) / halfSize.X + Mathf.Abs(delta.Y) / halfSize.Y <= 1.0f)
                image.SetPixel(x, y, new Color(color.R, color.G, color.B, alpha));
        }
        return OwnRenderResource(
            ImageTexture.CreateFromImage(image),
            $"diamond_texture:{tile_size.X}x{tile_size.Y}:{color}"
        );
    }

    private void ReplaceSourceIds(IReadOnlyDictionary<StringName, List<int>> sourceIds)
    {
        _source_ids.Clear();
        if (sourceIds == null)
            return;
        foreach ((StringName key, List<int> values) in sourceIds)
            _source_ids[key] = values != null ? new List<int>(values) : new List<int>();
    }

    private static Dictionary<StringName, List<int>> CloneSourceIds(
        IReadOnlyDictionary<StringName, List<int>> sourceIds
    )
    {
        var result = new Dictionary<StringName, List<int>>();
        if (sourceIds == null)
            return result;
        foreach ((StringName key, List<int> values) in sourceIds)
            result[key] = values != null ? new List<int>(values) : new List<int>();
        return result;
    }

    private T OwnRenderResource<T>(T resource, string reason)
        where T : Resource
    {
        if (resource == null)
            return null;
        // path-backed Resource 归 ResourceLoader 缓存所有，只借用不登记。
        if (!string.IsNullOrEmpty(resource.ResourcePath))
            return resource;
        if (_renderLease?.Owns(resource) == true)
            return resource;
        return EnsureRenderLease().Own(resource, reason);
    }

    private NativeLeaseScope EnsureRenderLease()
    {
        ThrowIfDisposed();
        return _renderLease ??= new NativeLeaseScope(
            "BattleBoardController.render-generation",
            LifetimeDomain.SceneTree
        );
    }

    internal int RenderOwnerCount => _renderLease?.OwnedCount ?? 0;

    internal bool OwnsRenderResource(Resource resource) =>
        resource != null && _renderLease?.Owns(resource) == true;

    internal IReadOnlyList<IDisposable> SnapshotOwnedRenderResources() =>
        _renderLease?.SnapshotOwnedWrappers() ?? Array.Empty<IDisposable>();

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(BattleBoardController));
    }

    private float _get_visual_height_step()
    {
        _render_profile ??= BattleBoardRenderProfile.ForTerrainProfileId(_tile_profile_id);
        return _render_profile.visual_height_step;
    }

    private Vector2 _get_unit_anchor_bias()
    {
        _render_profile ??= BattleBoardRenderProfile.ForTerrainProfileId(_tile_profile_id);
        return _render_profile.unit_anchor_bias;
    }

    private Vector2I _get_board_tile_size()
    {
        _render_profile ??= BattleBoardRenderProfile.ForTerrainProfileId(_tile_profile_id);
        return _render_profile.board_tile_size;
    }

    private Vector2 _get_tile_half_size()
    {
        _render_profile ??= BattleBoardRenderProfile.ForTerrainProfileId(_tile_profile_id);
        return _render_profile.tile_half_size;
    }

    private StringName _resolve_tile_profile_id() =>
        _snapshot == null
            ? BattleBoardRenderProfile.TERRAIN_PROFILE_DEFAULT()
            : BattleBoardRenderProfile.NormalizeTerrainProfileId(
                _snapshot.TerrainProfileId
            );

    public int _get_source_id(StringName source_key) =>
        _get_source_id(source_key, INVALID_OPTION_COORD, 0);

    public int _get_source_id(StringName source_key, Vector2I coord) =>
        _get_source_id(source_key, coord, 0);

    public int _get_source_id(StringName source_key, Vector2I coord, int salt)
    {
        if (_source_ids.TryGetValue(source_key, out List<int> sourceOptions))
        {
            if (sourceOptions.Count == 0)
                return -1;
            if (coord == INVALID_OPTION_COORD || sourceOptions.Count == 1)
                return sourceOptions[0];
            return sourceOptions[_get_variant_index(coord, sourceOptions.Count, salt)];
        }
        return -1;
    }

    private int _get_selected_marker_source_id(Vector2I coord)
    {
        if (_is_active_unit_coord(coord))
        {
            int activeSourceId = _get_source_id(SOURCE_ACTIVE_SELECTED);
            if (activeSourceId >= 0)
                return activeSourceId;
        }
        return _get_source_id(SOURCE_SELECTED);
    }

    private int _get_move_reachable_marker_source_id()
    {
        int moveSourceId = _get_source_id(SOURCE_MOVE_REACHABLE);
        return moveSourceId >= 0 ? moveSourceId : _get_source_id(SOURCE_SELECTED);
    }

    private bool _is_active_unit_coord(Vector2I coord)
    {
        if (_snapshot == null)
            return false;
        BattleBoardUnitSnapshot activeUnit = _snapshot.GetUnit(_snapshot.ActiveUnitId);
        if (activeUnit == null || !activeUnit.IsAlive)
            return false;
        return activeUnit.OccupiesCoord(coord);
    }

    private int _get_top_source_id(string terrain, Vector2I coord)
    {
        StringName terrainName = terrain;
        if (terrainName == TERRAIN_LAND)
            return _get_source_id(SOURCE_LAND, coord);
        if (terrainName == TERRAIN_FOREST)
            return _get_source_id(SOURCE_FOREST, coord);
        if (
            terrainName == TERRAIN_WATER
            || terrainName == TERRAIN_SHALLOW_WATER
            || terrainName == TERRAIN_FLOWING_WATER
            || terrainName == TERRAIN_DEEP_WATER
        )
            return _get_source_id(SOURCE_WATER, coord);
        if (terrainName == TERRAIN_MUD)
            return _get_source_id(SOURCE_MUD, coord);
        if (terrainName == TERRAIN_SPIKE)
            return _get_source_id(SOURCE_LAND, coord, 2);
        return _get_source_id(SOURCE_LAND, coord);
    }

    private int _get_overlay_source_id(BattleBoardCellSnapshot cell)
    {
        List<int> sources = _collect_overlay_source_ids(cell);
        return sources.Count > 0 ? sources[0] : -1;
    }

    private List<int> _collect_overlay_source_ids(BattleBoardCellSnapshot cell)
    {
        var result = new List<int>();
        if (cell == null)
            return result;
        Vector2I coord = cell.Coord;
        foreach (StringName terrainOverlayId in cell.TerrainOverlayIds)
        {
            int timedOverlaySourceId = _get_source_id(terrainOverlayId, coord);
            if (timedOverlaySourceId >= 0 && !result.Contains(timedOverlaySourceId))
                result.Add(timedOverlaySourceId);
        }
        StringName terrainName = cell.BaseTerrain;
        if (terrainName == TERRAIN_SPIKE)
        {
            int rubbleSourceId = _get_source_id(SOURCE_RUBBLE, coord);
            if (rubbleSourceId >= 0 && !result.Contains(rubbleSourceId))
                result.Add(rubbleSourceId);
        }
        return result;
    }

    internal static int GetVariantIndexForTest(int hashValue, int optionCount) =>
        GetNonNegativeVariantIndex(hashValue, optionCount);

    private int _get_variant_index(Vector2I coord, int option_count, int salt = 0) =>
        GetNonNegativeVariantIndex(_build_coord_hash(coord, salt), option_count);

    private static int GetNonNegativeVariantIndex(int hashValue, int optionCount)
    {
        if (optionCount <= 1)
            return 0;
        long remainder = (long)hashValue % optionCount;
        return (int)(remainder < 0 ? remainder + optionCount : remainder);
    }

    private int _build_coord_hash(Vector2I coord, int salt = 0)
    {
        int hashValue = coord.X * 73856093;
        hashValue += coord.Y * 19349663;
        hashValue += (int)StringExtensions.Hash(_tile_profile_id.ToString()) * 83492791;
        hashValue += salt * 1640531513;
        return Mathf.Abs(hashValue);
    }

    private string _build_unit_short_name(BattleBoardUnitSnapshot unit_state)
    {
        if (unit_state == null)
            return "?";
        if (!string.IsNullOrEmpty(unit_state.DisplayName))
            return unit_state.DisplayName.Substring(0, 1);
        string unitId = unit_state.UnitId.ToString();
        return unitId.Length > 0 ? unitId.Substring(0, 1) : "?";
    }

    private int _get_unit_hp_max(BattleBoardUnitSnapshot unit_state)
    {
        if (unit_state == null)
            return 1;
        return Mathf.Max(unit_state.MaxHp, 1);
    }

    private static bool _is_ally_faction(StringName factionId) =>
        factionId == "player" || factionId == "ally";

    private static bool _is_hostile_faction(StringName factionId) =>
        factionId == "hostile" || factionId == "enemy";

    private Color _get_unit_health_bar_fill_color(StringName factionId, float hp_ratio)
    {
        float clampedRatio = Mathf.Clamp(hp_ratio, 0.0f, 1.0f);
        Color highColor;
        Color midColor;
        Color lowColor;
        if (_is_ally_faction(factionId))
        {
            highColor = ALLY_HEALTH_BAR_HIGH_COLOR;
            midColor = ALLY_HEALTH_BAR_MID_COLOR;
            lowColor = ALLY_HEALTH_BAR_LOW_COLOR;
        }
        else if (_is_hostile_faction(factionId))
        {
            highColor = ENEMY_HEALTH_BAR_HIGH_COLOR;
            midColor = ENEMY_HEALTH_BAR_MID_COLOR;
            lowColor = ENEMY_HEALTH_BAR_LOW_COLOR;
        }
        else
        {
            highColor = NEUTRAL_HEALTH_BAR_HIGH_COLOR;
            midColor = NEUTRAL_HEALTH_BAR_MID_COLOR;
            lowColor = NEUTRAL_HEALTH_BAR_LOW_COLOR;
        }
        if (clampedRatio <= 0.35f)
            return lowColor.Lerp(midColor, Mathf.InverseLerp(0.0f, 0.35f, clampedRatio));
        if (clampedRatio <= 0.7f)
            return midColor;
        return midColor.Lerp(highColor, Mathf.InverseLerp(0.7f, 1.0f, clampedRatio));
    }

    private Color _get_unit_color(BattleBoardUnitSnapshot unit_state)
    {
        if (unit_state == null)
            return new Color(0.78f, 0.8f, 0.84f, 0.94f);
        if (_is_ally_faction(unit_state.FactionId))
            return new Color(0.32f, 0.78f, 0.62f, 1.0f);
        if (_is_hostile_faction(unit_state.FactionId))
            return new Color(0.92f, 0.30f, 0.22f, 0.96f);
        return new Color(0.7f, 0.74f, 0.78f, 0.92f);
    }

    private bool _is_cell_inside_battle(Vector2I coord) =>
        _snapshot != null
        && coord.X >= 0
        && coord.Y >= 0
        && coord.X < _snapshot.MapSize.X
        && coord.Y < _snapshot.MapSize.Y;

    private static void ReplaceLayers(
        List<TileMapLayer> destination,
        IEnumerable<TileMapLayer> values
    )
    {
        destination.Clear();
        if (values == null)
            return;
        foreach (TileMapLayer value in values)
            destination.Add(value);
    }

    private static void ReplaceCoords(List<Vector2I> destination, IEnumerable<Vector2I> values)
    {
        destination.Clear();
        if (values == null)
            return;
        destination.AddRange(values);
    }

    private static void ReplaceUnitIds(
        List<StringName> destination,
        IEnumerable<StringName> values
    )
    {
        destination.Clear();
        if (values == null)
            return;
        var seen = new HashSet<StringName>();
        foreach (StringName value in values)
        {
            if (value != null && value != "" && seen.Add(value))
                destination.Add(value);
        }
    }

    private static void ClearLayers(
        IEnumerable<TileMapLayer> layers,
        List<Exception> failures
    )
    {
        foreach (TileMapLayer layer in layers)
            ExecuteCleanup(() => layer?.Clear(), failures);
    }

    private static void ClearTileSets(
        IEnumerable<TileMapLayer> layers,
        List<Exception> failures
    )
    {
        foreach (TileMapLayer layer in layers)
        {
            ExecuteCleanup(
                () =>
                {
                    if (layer != null)
                        layer.TileSet = null;
                },
                failures
            );
        }
    }

    private static void ExecuteCleanup(Action cleanup, List<Exception> failures)
    {
        if (failures == null)
        {
            cleanup();
            return;
        }
        TryCleanup(cleanup, failures);
    }

    private void ApplyTileSet(IEnumerable<TileMapLayer> layers)
    {
        foreach (TileMapLayer layer in layers)
            if (layer != null)
                layer.TileSet = _tile_set;
    }

    private static float CalcLuminance(Color color)
    {
        return color.R * 0.2126f + color.G * 0.7152f + color.B * 0.0722f;
    }

}
