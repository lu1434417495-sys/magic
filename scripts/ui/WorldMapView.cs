using System;
using System.Collections.Generic;
using Godot;

internal enum SettlementQuestBadgeKind
{
    None = 0,
    Available = 1,
    Claimable = 2,
}

[GlobalClass]
public partial class WorldMapView : Control
{
    [Signal]
    public delegate void cell_clickedEventHandler(Vector2I coord);

    [Signal]
    public delegate void cell_right_clickedEventHandler(Vector2I coord);

    [Export(PropertyHint.Range, "24,128,1")]
    public int cell_size = 96;

    [Export(PropertyHint.Range, "0,8,1")]
    public int viewport_padding_cells = 2;

    [Export]
    public Texture2D cell_background_texture;

    [Export]
    public Texture2D player_texture;

    [Export]
    public Texture2D village_settlement_texture;

    [Export]
    public Texture2D town_settlement_texture;

    [Export]
    public Texture2D city_settlement_texture;

    [Export]
    public Texture2D capital_settlement_texture;

    [Export]
    public Texture2D world_stronghold_settlement_texture;

    [Export]
    public Texture2D metropolis_settlement_texture;

    [Export]
    public Texture2D farm_resource_texture;

    [Export]
    public Texture2D herb_resource_texture;

    [Export]
    public Texture2D mine_resource_texture;

    [Export(PropertyHint.Range, "16,256,1")]
    public int player_texture_draw_size = 128;

    [Export(PropertyHint.Range, "0,256,1")]
    public int cell_background_trim = 0;

    [Export(PropertyHint.Range, "0.0,1.0,0.05")]
    public float explored_fog_darkness = 0.45f;

    [Export]
    public Color selection_outline_color = new(0.92f, 0.77f, 0.44f, 0.96f);

    [Export]
    public Color world_event_marker_fill_color = new(0.88f, 0.71f, 0.34f, 0.96f);

    [Export]
    public Color world_event_marker_outline_color = new(0.16f, 0.10f, 0.04f, 1.0f);

    [Export]
    public Color world_event_marker_center_color = new(0.10f, 0.06f, 0.04f, 1.0f);

    [Export]
    public Color farm_resource_marker_color = new(0.76f, 0.64f, 0.32f, 0.95f);

    [Export]
    public Color herb_resource_marker_color = new(0.32f, 0.68f, 0.48f, 0.95f);

    [Export]
    public Color mine_resource_marker_color = new(0.56f, 0.62f, 0.70f, 0.95f);

    [Export]
    public Color resource_marker_outline_color = new(0.06f, 0.05f, 0.04f, 0.96f);

    [Export]
    public Color encounter_marker_outer_color = new(0.78f, 0.24f, 0.20f, 0.96f);

    [Export]
    public Color encounter_marker_inner_color = new(0.10f, 0.03f, 0.03f, 0.96f);

    [Export]
    public Color npc_marker_body_color = new(0.34f, 0.64f, 0.74f, 0.96f);

    [Export]
    public Color npc_marker_head_color = new(0.92f, 0.89f, 0.82f, 1.0f);

    [Export]
    public Color village_tier_color = new(0.54f, 0.64f, 0.42f, 1.0f);

    [Export]
    public Color town_tier_color = new(0.46f, 0.60f, 0.72f, 1.0f);

    [Export]
    public Color city_tier_color = new(0.76f, 0.60f, 0.36f, 1.0f);

    [Export]
    public Color capital_tier_color = new(0.66f, 0.46f, 0.68f, 1.0f);

    [Export]
    public Color world_stronghold_tier_color = new(0.80f, 0.38f, 0.26f, 1.0f);

    [Export]
    public Color metropolis_tier_color = new(0.90f, 0.75f, 0.38f, 1.0f);

    [Export]
    public Color fallback_tier_color = new(0.46f, 0.44f, 0.40f, 1.0f);

    private const int BackgroundMacroTileCells = 4;
    private const float LeftDragThresholdPx = 6.0f;

    internal static readonly int[] ZoomCellSizes = { 48, 72, 96, 128 };

    internal event Action<Vector2I?, Vector2> HoverStateChanged;
    internal event Action<Vector2I> QuestEdgeArrowClicked;
    internal event Action CameraTransformChanged;

    private static readonly Color UnexploredInkColor = new(0.012f, 0.010f, 0.010f, 1.0f);
    private static readonly Color UnexploredFeatherOpaque = new(0.012f, 0.010f, 0.010f, 0.94f);
    private static readonly Color UnexploredFeatherClear = new(0.012f, 0.010f, 0.010f, 0.0f);
    private static readonly Color ExploredVeilTransitionWarm = new(0.94f, 0.79f, 0.48f, 0.09f);
    private static readonly Color ExploredVeilTransitionClear = new(0.94f, 0.79f, 0.48f, 0.0f);
    private static readonly Color VisionGlowInnerColor = new(0.95f, 0.78f, 0.42f, 0.10f);
    private static readonly Color VisionGlowClearColor = new(0.95f, 0.78f, 0.42f, 0.0f);
    private static readonly Color VisionContourOuterColor = new(0.94f, 0.78f, 0.44f, 0.34f);
    private static readonly Color VisionContourInnerColor = new(0.94f, 0.78f, 0.44f, 0.14f);
    private static readonly Color VisibleGridLineColor = new(0.57f, 0.46f, 0.29f, 0.14f);
    private static readonly Color ExploredGridLineColor = new(0.57f, 0.46f, 0.29f, 0.08f);
    private static readonly Color ExploredFogModulate = new(0.72f, 0.68f, 0.60f, 0.94f);
    private static readonly Color ExploredAfterimageTextureModulate = new(0.68f, 0.61f, 0.50f, 0.54f);
    private static readonly Color ExploredParchmentVeil = new(0.06f, 0.05f, 0.035f, 0.15f);
    private static readonly Color PlaqueBackgroundColor = new(0.037f, 0.044f, 0.052f, 0.90f);
    private static readonly Color PlaqueBorderColor = new(0.65f, 0.52f, 0.31f, 0.82f);
    private static readonly Color PlaqueTopHighlightColor = new(0.94f, 0.79f, 0.46f, 0.95f);
    private static readonly Color PlaqueTextColor = new(0.96f, 0.92f, 0.84f, 1.0f);
    private static readonly Color UnvisitedPlaqueBorderColor = new(0.48f, 0.47f, 0.44f, 0.68f);
    private static readonly Color UnvisitedPlaqueTopHighlightColor = new(0.62f, 0.59f, 0.52f, 0.58f);
    private static readonly Color UnvisitedPlaqueTextColor = new(0.84f, 0.82f, 0.76f, 0.92f);
    private static readonly Color SettlementPerimeterColor = new(0.84f, 0.68f, 0.38f, 0.86f);
    private static readonly Color SettlementCornerAccentColor = new(0.92f, 0.77f, 0.44f, 0.94f);
    private static readonly Color SettlementUnvisitedPerimeterColor = new(0.54f, 0.56f, 0.58f, 0.64f);
    private static readonly Color SettlementUnvisitedCornerColor = new(0.58f, 0.56f, 0.52f, 0.74f);
    private static readonly Color HoverFillColor = new(0.95f, 0.90f, 0.78f, 0.09f);
    private static readonly Color HoverBorderColor = new(0.84f, 0.70f, 0.42f, 0.58f);
    private static readonly Color HoverCornerTickColor = new(0.96f, 0.87f, 0.62f, 0.86f);
    private static readonly Color RiskLowRingColor = new(0.42f, 0.76f, 0.48f, 0.96f);
    private static readonly Color RiskModerateRingColor = new(0.92f, 0.72f, 0.30f, 0.96f);
    private static readonly Color RiskHighRingColor = new(0.94f, 0.42f, 0.22f, 0.96f);
    private static readonly Color RiskDeadlyRingColor = new(0.88f, 0.16f, 0.20f, 0.98f);

    private WorldMapGridSystem _gridSystem;
    private WorldMapFogSystem _fogSystem;
    private WorldRuntimeData _worldData = WorldRuntimeData.Empty();
    private Vector2I _playerCoord = Vector2I.Zero;
    private Vector2I _selectedCoord = Vector2I.Zero;
    private bool _playerVisibleOnMap = true;
    private string _playerFactionId = "player";
    private IReadOnlyDictionary<StringName, SettlementQuestBadgeKind> _settlementQuestBadges;
    private int _worldStep;
    private IReadOnlySet<StringName> _activeQuestEncounterAnchorIds;
    private IReadOnlyDictionary<StringName, WorldHoverRiskLevel> _encounterRiskLevels;
    private Vector2I? _focusHighlightCoord;

    private float _safeInsetLeft;
    private float _safeInsetTop;
    private float _safeInsetRight;
    private float _safeInsetBottom;

    private bool _isCameraFreePan;
    private Vector2 _freeCameraOriginCells = Vector2.Zero;
    private bool _isMiddleDragging;
    private bool _isLeftPressed;
    private bool _isLeftDragging;
    private Vector2 _leftPressPos = Vector2.Zero;
    private Vector2 _lastDragPos = Vector2.Zero;

    private Vector2I? _hoveredCoord;
    private Vector2 _lastMouseLocalPos = Vector2.Zero;

    private readonly List<Vector2I> _previewPathCoords = new();
    private bool _previewPathIsActiveWalk;

    private Vector2I? _trackedQuestTargetCoord;
    private string _trackedQuestLabel = "";
    private bool _trackedQuestClaimable;
    private Rect2? _lastQuestArrowRect;
    private bool _isQuestArrowHovered;
    private Rect2? _questToastExclusionRect;

    internal int GetCurrentCellSize() => cell_size;

    internal Vector2I? GetFocusHighlightCoord() => _focusHighlightCoord;

    internal bool IsCameraFreePanned => _isCameraFreePan;

    internal string TrackedQuestLabel => _trackedQuestLabel;

    internal bool SetZoomCellSize(int targetCellSize, Vector2? anchorLocalPos = null)
    {
        int snappedSize = _snap_to_zoom_step(targetCellSize);
        if (snappedSize == cell_size)
            return false;

        if (_isCameraFreePan && _gridSystem != null)
        {
            float oldCellSize = Mathf.Max(cell_size, 1);
            Vector2 oldOrigin = _get_camera_origin_cells();
            Vector2 anchor = anchorLocalPos ?? _get_safe_viewport_center();
            Vector2 worldCoordAtAnchor = oldOrigin + anchor / oldCellSize;
            cell_size = snappedSize;
            Vector2 newOrigin = worldCoordAtAnchor - anchor / Mathf.Max(cell_size, 1);
            _freeCameraOriginCells = _clamp_camera_origin_cells(newOrigin);
        }
        else
        {
            cell_size = snappedSize;
        }

        if (_hoveredCoord.HasValue && _gridSystem != null && !_isMiddleDragging && !_isLeftDragging)
        {
            Vector2 hoverPos = anchorLocalPos ?? _lastMouseLocalPos;
            _update_hover_from_local_pos(hoverPos);
        }

        QueueRedraw();
        CameraTransformChanged?.Invoke();
        return true;
    }

    internal bool ZoomStep(int deltaSteps, Vector2? anchorLocalPos = null)
    {
        if (deltaSteps == 0)
            return false;

        int exactIndex = Array.IndexOf(ZoomCellSizes, cell_size);
        int targetIndex;
        if (exactIndex >= 0)
        {
            targetIndex = Mathf.Clamp(exactIndex + deltaSteps, 0, ZoomCellSizes.Length - 1);
        }
        else if (deltaSteps > 0)
        {
            int nextHigher = ZoomCellSizes.Length - 1;
            for (int i = 0; i < ZoomCellSizes.Length; i++)
            {
                if (ZoomCellSizes[i] > cell_size)
                {
                    nextHigher = i;
                    break;
                }
            }
            targetIndex = Mathf.Clamp(nextHigher + deltaSteps - 1, 0, ZoomCellSizes.Length - 1);
        }
        else
        {
            int nextLower = 0;
            for (int i = ZoomCellSizes.Length - 1; i >= 0; i--)
            {
                if (ZoomCellSizes[i] < cell_size)
                {
                    nextLower = i;
                    break;
                }
            }
            targetIndex = Mathf.Clamp(nextLower + deltaSteps + 1, 0, ZoomCellSizes.Length - 1);
        }

        return SetZoomCellSize(ZoomCellSizes[targetIndex], anchorLocalPos);
    }

    internal void SetCameraSafeInsets(float left, float top, float right, float bottom)
    {
        float clampedLeft = Mathf.Max(left, 0.0f);
        float clampedTop = Mathf.Max(top, 0.0f);
        float clampedRight = Mathf.Max(right, 0.0f);
        float clampedBottom = Mathf.Max(bottom, 0.0f);
        if (
            Mathf.IsEqualApprox(_safeInsetLeft, clampedLeft)
            && Mathf.IsEqualApprox(_safeInsetTop, clampedTop)
            && Mathf.IsEqualApprox(_safeInsetRight, clampedRight)
            && Mathf.IsEqualApprox(_safeInsetBottom, clampedBottom)
        )
        {
            return;
        }

        _safeInsetLeft = clampedLeft;
        _safeInsetTop = clampedTop;
        _safeInsetRight = clampedRight;
        _safeInsetBottom = clampedBottom;
        QueueRedraw();
        CameraTransformChanged?.Invoke();
    }

    internal void RecenterOnPlayer()
    {
        _isCameraFreePan = false;
        _focusHighlightCoord = null;
        QueueRedraw();
        CameraTransformChanged?.Invoke();
    }

    internal Vector2 GetCameraOriginCells()
    {
        return _get_camera_origin_cells();
    }

    internal Rect2 GetVisibleCameraRectCells()
    {
        if (_gridSystem == null)
            return new Rect2(Vector2.Zero, Vector2.Zero);
        return new Rect2(_get_camera_origin_cells(), _get_viewport_cell_span());
    }

    internal bool IsCoordVisibleInSafeViewport(Vector2I coord)
    {
        if (_gridSystem == null || !_gridSystem.IsCellInsideWorld(coord))
            return false;
        Vector2 cameraOrigin = _get_camera_origin_cells();
        if (Size.X <= 0.0f || Size.Y <= 0.0f)
            return _is_coord_visible_in_viewport(coord, cameraOrigin);
        Vector2 cellCenterPx =
            (ToVector2(coord) + Vector2.One * 0.5f - cameraOrigin) * Mathf.Max(cell_size, 1);
        return _get_safe_viewport_rect().HasPoint(cellCenterPx);
    }

    internal void SetPreviewPath(IReadOnlyList<Vector2I> pathCoords, bool isActiveWalk = false)
    {
        _previewPathCoords.Clear();
        if (pathCoords != null)
        {
            for (int i = 0; i < pathCoords.Count; i++)
                _previewPathCoords.Add(pathCoords[i]);
        }
        _previewPathIsActiveWalk = isActiveWalk && _previewPathCoords.Count > 0;
        QueueRedraw();
    }

    internal void ClearPreviewPath()
    {
        if (_previewPathCoords.Count == 0 && !_previewPathIsActiveWalk)
            return;
        _previewPathCoords.Clear();
        _previewPathIsActiveWalk = false;
        QueueRedraw();
    }

    internal void SetTrackedQuestTarget(Vector2I? coord, string label, bool isClaimable)
    {
        _trackedQuestTargetCoord = coord;
        _trackedQuestLabel = label ?? "";
        _trackedQuestClaimable = isClaimable;
        if (!coord.HasValue)
        {
            _lastQuestArrowRect = null;
            _isQuestArrowHovered = false;
        }
        QueueRedraw();
    }

    internal void SetQuestToastExclusionRect(Rect2? toastRect)
    {
        if (
            _questToastExclusionRect.HasValue == toastRect.HasValue
            && (
                !toastRect.HasValue
                || (
                    _questToastExclusionRect.Value.Position.IsEqualApprox(toastRect.Value.Position)
                    && _questToastExclusionRect.Value.Size.IsEqualApprox(toastRect.Value.Size)
                )
            )
        )
        {
            return;
        }
        _questToastExclusionRect = toastRect;
        QueueRedraw();
    }

    internal void ClearHover()
    {
        bool hadHover = _hoveredCoord.HasValue;
        bool hadArrowHover = _isQuestArrowHovered;
        if (!hadHover && !hadArrowHover)
            return;
        _hoveredCoord = null;
        _isQuestArrowHovered = false;
        QueueRedraw();
        if (hadHover)
            HoverStateChanged?.Invoke(null, _lastMouseLocalPos);
    }

    internal void Configure(
        WorldMapGridSystem grid_system,
        WorldMapFogSystem fog_system,
        WorldRuntimeData world_data,
        Vector2I player_coord,
        Vector2I selected_coord,
        bool player_visible_on_map,
        string player_faction_id
    )
    {
        _gridSystem = grid_system;
        _fogSystem = fog_system;
        _set_world_data(world_data);
        _playerCoord = player_coord;
        _selectedCoord = selected_coord;
        _playerVisibleOnMap = player_visible_on_map;
        _playerFactionId = player_faction_id;
        _focusHighlightCoord = null;
        _isCameraFreePan = false;
        _freeCameraOriginCells = Vector2.Zero;
        _isMiddleDragging = false;
        _isLeftPressed = false;
        _isLeftDragging = false;
        _previewPathCoords.Clear();
        _previewPathIsActiveWalk = false;
        _lastQuestArrowRect = null;
        ClearHover();
        QueueRedraw();
        CameraTransformChanged?.Invoke();
    }

    public void SetRuntimeState(
        Vector2I player_coord,
        Vector2I selected_coord,
        bool player_visible_on_map = true
    )
    {
        bool playerMoved = player_coord != _playerCoord;
        if (playerMoved)
        {
            _focusHighlightCoord = null;
            _isCameraFreePan = false;
        }
        _playerCoord = player_coord;
        _selectedCoord = selected_coord;
        _playerVisibleOnMap = player_visible_on_map;
        QueueRedraw();
        if (playerMoved)
            CameraTransformChanged?.Invoke();
    }

    internal void SetSettlementQuestBadges(
        IReadOnlyDictionary<StringName, SettlementQuestBadgeKind> badges
    )
    {
        _settlementQuestBadges = badges;
        QueueRedraw();
    }

    internal void SetWorldRenderMetadata(
        int worldStep,
        IReadOnlySet<StringName> activeQuestEncounterAnchorIds,
        IReadOnlyDictionary<StringName, WorldHoverRiskLevel> encounterRiskLevels = null
    )
    {
        _worldStep = Math.Max(worldStep, 0);
        _activeQuestEncounterAnchorIds = activeQuestEncounterAnchorIds;
        _encounterRiskLevels = encounterRiskLevels;
        QueueRedraw();
    }

    internal WorldMapRenderSnapshot BuildRenderSnapshotForTest()
    {
        if (_gridSystem == null || _fogSystem == null)
            return null;
        return _build_render_snapshot();
    }

    private WorldMapRenderSnapshot _build_render_snapshot()
    {
        return WorldMapRenderSnapshot.Capture(
            _gridSystem,
            _fogSystem,
            _worldData,
            _playerCoord,
            _selectedCoord,
            _playerVisibleOnMap,
            _playerFactionId,
            _worldStep,
            _activeQuestEncounterAnchorIds,
            _settlementQuestBadges,
            _encounterRiskLevels,
            _trackedQuestTargetCoord,
            _trackedQuestLabel,
            _trackedQuestClaimable
        );
    }

    internal void FocusOnCoord(Vector2I coord)
    {
        if (_gridSystem != null && !_gridSystem.IsCellInsideWorld(coord))
            return;
        _isCameraFreePan = false;
        _focusHighlightCoord = coord;
        QueueRedraw();
        CameraTransformChanged?.Invoke();
    }

    internal void RefreshWorld(WorldRuntimeData world_data)
    {
        _set_world_data(world_data);
        QueueRedraw();
    }

    private void _set_world_data(WorldRuntimeData world_data)
    {
        _worldData = world_data ?? WorldRuntimeData.Empty();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
        {
            QueueRedraw();
            if (_gridSystem != null)
                CameraTransformChanged?.Invoke();
        }
        else if (what == NotificationMouseExit)
        {
            ClearHover();
        }
        else if (what == NotificationVisibilityChanged)
        {
            if (!IsVisibleInTree())
            {
                _isMiddleDragging = false;
                _isLeftPressed = false;
                _isLeftDragging = false;
                ClearHover();
            }
        }
    }

    public override void _ExitTree()
    {
        _isMiddleDragging = false;
        _isLeftPressed = false;
        _isLeftDragging = false;
        _hoveredCoord = null;
        _lastQuestArrowRect = null;
        _isQuestArrowHovered = false;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motionEvent)
        {
            _lastMouseLocalPos = motionEvent.Position;
            if (_gridSystem == null)
                return;

            if (_isMiddleDragging)
            {
                Vector2 delta = motionEvent.Position - _lastDragPos;
                _lastDragPos = motionEvent.Position;
                _pan_by_local_delta(delta);
                AcceptEvent();
                return;
            }

            if (_isLeftPressed)
            {
                if (!_isLeftDragging)
                {
                    if (motionEvent.Position.DistanceTo(_leftPressPos) >= LeftDragThresholdPx)
                    {
                        _isLeftDragging = true;
                        bool enteredFreePan = _enter_free_pan_from_current_camera();
                        ClearHover();
                        Vector2 delta = motionEvent.Position - _leftPressPos;
                        _lastDragPos = motionEvent.Position;
                        bool panned = _pan_by_local_delta(delta);
                        if (enteredFreePan && !panned)
                            CameraTransformChanged?.Invoke();
                        AcceptEvent();
                        return;
                    }
                    return;
                }

                Vector2 dragDelta = motionEvent.Position - _lastDragPos;
                _lastDragPos = motionEvent.Position;
                _pan_by_local_delta(dragDelta);
                AcceptEvent();
                return;
            }

            _update_hover_from_local_pos(motionEvent.Position);
            return;
        }

        if (@event is not InputEventMouseButton mouseEvent)
            return;

        if (mouseEvent.ButtonIndex == MouseButton.Middle)
        {
            if (mouseEvent.Pressed)
            {
                if (_gridSystem == null)
                    return;
                _isMiddleDragging = true;
                _lastDragPos = mouseEvent.Position;
                if (_enter_free_pan_from_current_camera())
                    CameraTransformChanged?.Invoke();
                ClearHover();
                AcceptEvent();
            }
            else if (_isMiddleDragging)
            {
                _isMiddleDragging = false;
                _update_hover_from_local_pos(mouseEvent.Position);
                AcceptEvent();
            }
            return;
        }

        if (mouseEvent.ButtonIndex == MouseButton.Left)
        {
            if (mouseEvent.Pressed)
            {
                if (_gridSystem == null)
                    return;
                _isLeftPressed = true;
                _isLeftDragging = false;
                _leftPressPos = mouseEvent.Position;
                _lastDragPos = mouseEvent.Position;
                AcceptEvent();
                return;
            }

            bool wasPressed = _isLeftPressed;
            bool wasDragging = _isLeftDragging;
            _isLeftPressed = false;
            _isLeftDragging = false;
            if (!wasPressed)
                return;

            if (wasDragging)
            {
                _update_hover_from_local_pos(mouseEvent.Position);
                AcceptEvent();
                return;
            }

            if (
                _lastQuestArrowRect.HasValue
                && _trackedQuestTargetCoord.HasValue
                && _lastQuestArrowRect.Value.HasPoint(mouseEvent.Position)
            )
            {
                QuestEdgeArrowClicked?.Invoke(_trackedQuestTargetCoord.Value);
                AcceptEvent();
                return;
            }

            if (_gridSystem == null)
                return;

            Vector2I leftCoord = _local_to_cell(mouseEvent.Position);
            if (_gridSystem.IsCellInsideWorld(leftCoord))
            {
                EmitSignal(SignalName.cell_clicked, leftCoord);
                AcceptEvent();
            }
            return;
        }

        if (!mouseEvent.Pressed)
            return;

        if (mouseEvent.ButtonIndex == MouseButton.WheelUp)
        {
            ZoomStep(1, mouseEvent.Position);
            AcceptEvent();
            return;
        }

        if (mouseEvent.ButtonIndex == MouseButton.WheelDown)
        {
            ZoomStep(-1, mouseEvent.Position);
            AcceptEvent();
            return;
        }

        if (_gridSystem == null)
            return;

        if (mouseEvent.ButtonIndex == MouseButton.Right)
        {
            Vector2I rightCoord = _local_to_cell(mouseEvent.Position);
            if (!_gridSystem.IsCellInsideWorld(rightCoord))
                return;
            EmitSignal(SignalName.cell_right_clicked, rightCoord);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        if (_gridSystem == null || _fogSystem == null)
        {
            _lastQuestArrowRect = null;
            return;
        }
        WorldMapRenderSnapshot snapshot = _build_render_snapshot();
        Vector2 cameraOrigin = _get_camera_origin_cells();
        Rect2I visibleRect = _get_visible_world_rect(cameraOrigin);
        _draw_cells(snapshot, cameraOrigin, visibleRect);
        _draw_settlement_bodies(snapshot, cameraOrigin, visibleRect);
        _draw_explored_memory_entities(snapshot, cameraOrigin, visibleRect);
        _draw_fog_atmosphere(snapshot, cameraOrigin, visibleRect);
        _draw_visible_entities(snapshot, cameraOrigin, visibleRect);
        _draw_preview_path(cameraOrigin);
        _draw_player(cameraOrigin);
        _draw_settlement_overlays(snapshot, cameraOrigin, visibleRect);
        _draw_selection(cameraOrigin);
        _draw_offscreen_quest_arrow(snapshot, cameraOrigin);
    }

    private static Color ApplyFogTint(
        Color color,
        WorldMapFogStateKind fogState,
        bool preserveAlpha = false
    )
    {
        if (fogState != WorldMapFogStateKind.Explored)
            return color;
        return new Color(
            color.R * ExploredFogModulate.R,
            color.G * ExploredFogModulate.G,
            color.B * ExploredFogModulate.B,
            preserveAlpha ? color.A : color.A * ExploredFogModulate.A
        );
    }

    private static Color ApplyExploredAfterimageTint(Color color, float alphaScale = 0.54f)
    {
        float luma = color.R * 0.299f + color.G * 0.587f + color.B * 0.114f;
        float sepR = Mathf.Lerp(color.R, luma * 0.86f + 0.04f, 0.68f) * 0.80f;
        float sepG = Mathf.Lerp(color.G, luma * 0.76f + 0.03f, 0.68f) * 0.76f;
        float sepB = Mathf.Lerp(color.B, luma * 0.60f + 0.02f, 0.68f) * 0.68f;
        return new Color(sepR, sepG, sepB, color.A * alphaScale);
    }

    private static Color ApplyEntityFogTint(
        Color color,
        WorldMapFogStateKind fogState,
        float exploredAlphaScale = 0.54f
    )
    {
        return fogState == WorldMapFogStateKind.Explored
            ? ApplyExploredAfterimageTint(color, exploredAlphaScale)
            : color;
    }

    private static int PosMod(int value, int modulus)
    {
        int remainder = value % modulus;
        return remainder < 0 ? remainder + modulus : remainder;
    }

    private void _draw_cells(
        WorldMapRenderSnapshot snapshot,
        Vector2 cameraOrigin,
        Rect2I visibleRect
    )
    {
        for (int y = visibleRect.Position.Y; y < visibleRect.End.Y; y++)
        {
            for (int x = visibleRect.Position.X; x < visibleRect.End.X; x++)
            {
                var coord = new Vector2I(x, y);
                Rect2 rect = _get_cell_rect_for_origin(coord, cameraOrigin);
                WorldMapFogStateKind fogState = snapshot.GetFogState(coord);
                if (fogState == WorldMapFogStateKind.Unexplored)
                {
                    DrawRect(rect, UnexploredInkColor);
                    continue;
                }

                _draw_cell_background(rect, coord, fogState);
                if (fogState == WorldMapFogStateKind.Explored)
                    DrawRect(rect, ExploredParchmentVeil);

                Color gridColor =
                    fogState == WorldMapFogStateKind.Visible
                        ? VisibleGridLineColor
                        : ExploredGridLineColor;
                DrawRect(rect, gridColor, false, 1.0f);
            }
        }
    }

    private void _draw_cell_background(Rect2 rect, Vector2I coord, WorldMapFogStateKind fogState)
    {
        Color groundModulate = ApplyFogTint(Colors.White, fogState, preserveAlpha: true);
        if (cell_background_texture == null)
        {
            DrawRect(
                rect,
                ApplyFogTint(new Color(0.11f, 0.14f, 0.18f, 1.0f), fogState, preserveAlpha: true)
            );
            return;
        }

        Vector2 textureSize = cell_background_texture.GetSize();
        if (textureSize.X <= 0.0f || textureSize.Y <= 0.0f)
        {
            DrawTextureRect(cell_background_texture, rect, false, groundModulate);
            return;
        }

        float trim =
            cell_background_trim > 0
                ? Mathf.Min(cell_background_trim, Mathf.Min(textureSize.X, textureSize.Y) * 0.45f)
                : 0.0f;
        Vector2 usableSize = textureSize - new Vector2(trim * 2.0f, trim * 2.0f);
        if (usableSize.X <= 0.0f || usableSize.Y <= 0.0f)
        {
            DrawTextureRect(cell_background_texture, rect, false, groundModulate);
            return;
        }

        int tileX = PosMod(coord.X, BackgroundMacroTileCells);
        int tileY = PosMod(coord.Y, BackgroundMacroTileCells);
        float tileW = usableSize.X / BackgroundMacroTileCells;
        float tileH = usableSize.Y / BackgroundMacroTileCells;
        float srcX0 = trim + tileX * tileW;
        float srcY0 = trim + tileY * tileH;
        float srcX1 = trim + (tileX + 1) * tileW;
        float srcY1 = trim + (tileY + 1) * tileH;
        var sourceRect = new Rect2(srcX0, srcY0, srcX1 - srcX0, srcY1 - srcY0);

        DrawTextureRectRegion(
            cell_background_texture,
            rect,
            sourceRect,
            groundModulate,
            false
        );
    }

    private void _draw_settlement_bodies(
        WorldMapRenderSnapshot snapshot,
        Vector2 cameraOrigin,
        Rect2I visibleRect
    )
    {
        foreach (WorldMapSettlementRecordData settlement in snapshot.WorldData.Settlements)
        {
            if (settlement == null)
                continue;
            Vector2I origin = settlement.Origin;
            Vector2I footprintSize = new(
                Mathf.Max(settlement.FootprintSize.X, 1),
                Mathf.Max(settlement.FootprintSize.Y, 1)
            );
            if (!new Rect2I(origin, footprintSize).Intersects(visibleRect))
                continue;
            if (
                !_try_get_settlement_discovered_overlay_bounds(
                    snapshot,
                    origin,
                    footprintSize,
                    out Rect2I discoveredCellBounds,
                    out WorldMapFogStateKind overlayFogState
                )
            )
            {
                continue;
            }
            int tier = settlement.Tier;
            Color color = _get_settlement_color(tier);
            int drawnCells = _draw_settlement_footprint_cells(
                snapshot,
                origin,
                footprintSize,
                discoveredCellBounds,
                cameraOrigin,
                visibleRect,
                tier,
                color
            );
            if (drawnCells > 0)
            {
                bool isVisited = snapshot.IsSettlementVisited(settlement);
                _draw_settlement_territory_frame(
                    discoveredCellBounds,
                    cameraOrigin,
                    overlayFogState,
                    isVisited
                );
            }
        }
    }

    private void _draw_settlement_territory_frame(
        Rect2I discoveredCellBounds,
        Vector2 cameraOrigin,
        WorldMapFogStateKind overlayFogState,
        bool isVisited
    )
    {
        Rect2 outerRect = new Rect2(
            (ToVector2(discoveredCellBounds.Position) - cameraOrigin) * cell_size,
            ToVector2(discoveredCellBounds.Size) * cell_size
        ).Grow(-_scale_px(2.0f, 1.0f));
        if (outerRect.Size.X <= 4.0f || outerRect.Size.Y <= 4.0f)
            return;

        int maxSpan = Mathf.Max(discoveredCellBounds.Size.X, discoveredCellBounds.Size.Y);
        float wallShadowWidth = _scale_px(4.8f, 2.4f);
        float rampartBaseWidth = _scale_px(3.0f, 1.6f);
        float outerTrimWidth = _scale_px(1.5f, 1.0f);
        float innerTrimInset = _scale_px(4.5f, 2.2f);
        Rect2 innerRect = outerRect.Grow(-innerTrimInset);

        // Subtle territory wash distinguishing visited warm-gold sanctum vs unvisited weathered frontier
        Color washColor = isVisited
            ? new Color(0.90f, 0.74f, 0.40f, 0.065f)
            : new Color(0.32f, 0.36f, 0.42f, 0.045f);
        DrawRect(outerRect, ApplyFogTint(washColor, overlayFogState));

        // Soft outer drop shadow along the wall footprint
        Color shadowColor = isVisited
            ? new Color(0.015f, 0.012f, 0.010f, 0.62f)
            : new Color(0.015f, 0.016f, 0.020f, 0.50f);
        DrawRect(
            new Rect2(outerRect.Position + new Vector2(0.0f, _scale_px(1.6f, 0.8f)), outerRect.Size),
            ApplyFogTint(shadowColor, overlayFogState),
            false,
            wallShadowWidth
        );

        if (isVisited)
        {
            // Stepped double rampart border in antique bronze & warm gold
            DrawRect(
                outerRect,
                ApplyFogTint(new Color(0.24f, 0.19f, 0.13f, 0.88f), overlayFogState),
                false,
                rampartBaseWidth
            );
            DrawRect(
                outerRect,
                ApplyFogTint(SettlementPerimeterColor, overlayFogState),
                false,
                outerTrimWidth
            );
            if (innerRect.Size.X > 6.0f && innerRect.Size.Y > 6.0f)
            {
                DrawRect(
                    innerRect,
                    ApplyFogTint(new Color(0.76f, 0.62f, 0.35f, 0.44f), overlayFogState),
                    false,
                    _scale_px(1.0f, 0.8f)
                );
            }
        }
        else
        {
            // Unvisited weathered iron-ash dashed outer territory line + dim slate-bronze inner trim
            float dashLen = _scale_px(9.0f, 4.5f);
            float gapLen = _scale_px(5.5f, 3.0f);
            Color dashedColor = ApplyFogTint(SettlementUnvisitedPerimeterColor, overlayFogState);
            float dashWidth = _scale_px(1.6f, 1.0f);
            Vector2 tl = outerRect.Position;
            Vector2 tr = new(outerRect.End.X, outerRect.Position.Y);
            Vector2 br = outerRect.End;
            Vector2 bl = new(outerRect.Position.X, outerRect.End.Y);
            _draw_dashed_line(tl, tr, dashedColor, dashWidth, dashLen, gapLen);
            _draw_dashed_line(tr, br, dashedColor, dashWidth, dashLen, gapLen);
            _draw_dashed_line(br, bl, dashedColor, dashWidth, dashLen, gapLen);
            _draw_dashed_line(bl, tl, dashedColor, dashWidth, dashLen, gapLen);

            if (innerRect.Size.X > 6.0f && innerRect.Size.Y > 6.0f)
            {
                DrawRect(
                    innerRect,
                    ApplyFogTint(new Color(0.46f, 0.44f, 0.40f, 0.34f), overlayFogState),
                    false,
                    _scale_px(1.0f, 0.8f)
                );
            }
        }

        // Mid-wall crenellation / battlement notches on longer edges (span >= 3)
        float bastionRadius = _scale_px(Mathf.Clamp(5.0f + maxSpan * 0.65f, 5.5f, 8.2f), 3.2f);
        float clearCorner = bastionRadius + _scale_px(7.0f, 3.5f);
        Color merlonFill = ApplyFogTint(
            isVisited
                ? new Color(0.84f, 0.69f, 0.38f, 0.82f)
                : new Color(0.46f, 0.47f, 0.48f, 0.56f),
            overlayFogState
        );
        Color merlonShadow = ApplyFogTint(new Color(0.02f, 0.02f, 0.02f, 0.68f), overlayFogState);
        float merlonLen = _scale_px(5.2f, 2.6f);
        float merlonThick = _scale_px(2.4f, 1.2f);

        if (discoveredCellBounds.Size.X >= 3)
        {
            int notchCount = discoveredCellBounds.Size.X - 1;
            float spanWidth = outerRect.Size.X - clearCorner * 2.0f;
            if (spanWidth > merlonLen * 2.0f)
            {
                for (int i = 1; i <= notchCount; i++)
                {
                    float t = i / (float)(notchCount + 1);
                    float cx = outerRect.Position.X + clearCorner + spanWidth * t;
                    Rect2 topNotch = new(
                        cx - merlonLen * 0.5f,
                        outerRect.Position.Y - merlonThick * 0.5f,
                        merlonLen,
                        merlonThick
                    );
                    Rect2 botNotch = new(
                        cx - merlonLen * 0.5f,
                        outerRect.End.Y - merlonThick * 0.5f,
                        merlonLen,
                        merlonThick
                    );
                    DrawRect(topNotch.Grow(_scale_px(0.8f, 0.4f)), merlonShadow);
                    DrawRect(topNotch, merlonFill);
                    DrawRect(botNotch.Grow(_scale_px(0.8f, 0.4f)), merlonShadow);
                    DrawRect(botNotch, merlonFill);
                }
            }
        }
        if (discoveredCellBounds.Size.Y >= 3)
        {
            int notchCount = discoveredCellBounds.Size.Y - 1;
            float spanHeight = outerRect.Size.Y - clearCorner * 2.0f;
            if (spanHeight > merlonLen * 2.0f)
            {
                for (int i = 1; i <= notchCount; i++)
                {
                    float t = i / (float)(notchCount + 1);
                    float cy = outerRect.Position.Y + clearCorner + spanHeight * t;
                    Rect2 leftNotch = new(
                        outerRect.Position.X - merlonThick * 0.5f,
                        cy - merlonLen * 0.5f,
                        merlonThick,
                        merlonLen
                    );
                    Rect2 rightNotch = new(
                        outerRect.End.X - merlonThick * 0.5f,
                        cy - merlonLen * 0.5f,
                        merlonThick,
                        merlonLen
                    );
                    DrawRect(leftNotch.Grow(_scale_px(0.8f, 0.4f)), merlonShadow);
                    DrawRect(leftNotch, merlonFill);
                    DrawRect(rightNotch.Grow(_scale_px(0.8f, 0.4f)), merlonShadow);
                    DrawRect(rightNotch, merlonFill);
                }
            }
        }

        // Corner bastion towers (chamfered octagonal turrets at the 4 corners)
        Vector2[] corners =
        {
            outerRect.Position,
            new(outerRect.End.X, outerRect.Position.Y),
            outerRect.End,
            new(outerRect.Position.X, outerRect.End.Y),
        };
        Color turretFill = ApplyFogTint(
            isVisited
                ? new Color(0.14f, 0.11f, 0.08f, 0.96f)
                : new Color(0.10f, 0.11f, 0.13f, 0.90f),
            overlayFogState
        );
        Color turretRim = ApplyFogTint(
            isVisited ? SettlementCornerAccentColor : SettlementUnvisitedCornerColor,
            overlayFogState
        );
        Color turretCore = ApplyFogTint(
            isVisited
                ? new Color(0.96f, 0.84f, 0.50f, 0.92f)
                : new Color(0.46f, 0.48f, 0.50f, 0.58f),
            overlayFogState
        );
        float turretRimWidth = _scale_px(1.5f, 1.0f);
        float turretRadius = isVisited ? bastionRadius : bastionRadius * 0.85f;
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 c = corners[i];
            _draw_octagon(
                c + new Vector2(0.0f, _scale_px(1.2f, 0.6f)),
                turretRadius + _scale_px(1.2f, 0.6f),
                ApplyFogTint(new Color(0.01f, 0.01f, 0.01f, 0.56f), overlayFogState)
            );
            _draw_octagon(c, turretRadius, turretFill);
            _draw_octagon_outline(c, turretRadius, turretRim, turretRimWidth);
            if (isVisited)
            {
                _draw_diamond(c, turretRadius * 0.36f, turretCore);
            }
            else
            {
                _draw_diamond_outline(c, turretRadius * 0.36f, turretCore, _scale_px(1.0f, 0.8f));
            }
        }
    }

    private void _draw_settlement_overlays(
        WorldMapRenderSnapshot snapshot,
        Vector2 cameraOrigin,
        Rect2I visibleRect
    )
    {
        Font font = GetThemeDefaultFont();
        if (font == null)
            return;

        foreach (WorldMapSettlementRecordData settlement in snapshot.WorldData.Settlements)
        {
            if (settlement == null)
                continue;
            Vector2I origin = settlement.Origin;
            Vector2I footprintSize = new(
                Mathf.Max(settlement.FootprintSize.X, 1),
                Mathf.Max(settlement.FootprintSize.Y, 1)
            );
            if (!new Rect2I(origin, footprintSize).Intersects(visibleRect))
                continue;

            if (
                !_try_get_settlement_discovered_overlay_bounds(
                    snapshot,
                    origin,
                    footprintSize,
                    out Rect2I discoveredCellBounds,
                    out WorldMapFogStateKind overlayFogState
                )
            )
            {
                continue;
            }

            Rect2 footprintRect = new Rect2(
                (ToVector2(discoveredCellBounds.Position) - cameraOrigin) * cell_size,
                ToVector2(discoveredCellBounds.Size) * cell_size
            ).Grow(-_scale_px(3.0f, 1.5f));
            int spanScale = Mathf.Min(discoveredCellBounds.Size.X, discoveredCellBounds.Size.Y);
            bool isVisited = snapshot.IsSettlementVisited(settlement);

            string label = string.IsNullOrEmpty(settlement.DisplayName)
                ? "据点"
                : settlement.DisplayName;
            _draw_settlement_nameplate(
                font,
                label,
                footprintRect,
                spanScale,
                overlayFogState,
                isVisited
            );
            _draw_settlement_tier_emblem(
                font,
                settlement.Tier,
                footprintRect,
                spanScale,
                overlayFogState,
                isVisited
            );
            _draw_settlement_quest_badge(
                snapshot,
                font,
                settlement,
                footprintRect,
                spanScale,
                overlayFogState
            );
        }
    }

    private bool _try_get_settlement_discovered_overlay_bounds(
        WorldMapRenderSnapshot snapshot,
        Vector2I origin,
        Vector2I footprintSize,
        out Rect2I discoveredBounds,
        out WorldMapFogStateKind overlayFogState
    )
    {
        bool anyDiscovered = false;
        bool anyVisible = false;
        int minX = int.MaxValue;
        int minY = int.MaxValue;
        int maxX = int.MinValue;
        int maxY = int.MinValue;

        for (int y = 0; y < footprintSize.Y; y++)
        {
            for (int x = 0; x < footprintSize.X; x++)
            {
                Vector2I cell = origin + new Vector2I(x, y);
                WorldMapFogStateKind cellFog = snapshot.GetFogState(cell);
                if (cellFog == WorldMapFogStateKind.Unexplored)
                    continue;
                anyDiscovered = true;
                if (cellFog == WorldMapFogStateKind.Visible)
                    anyVisible = true;
                if (cell.X < minX)
                    minX = cell.X;
                if (cell.Y < minY)
                    minY = cell.Y;
                if (cell.X > maxX)
                    maxX = cell.X;
                if (cell.Y > maxY)
                    maxY = cell.Y;
            }
        }

        if (!anyDiscovered)
        {
            discoveredBounds = default;
            overlayFogState = WorldMapFogStateKind.Unexplored;
            return false;
        }

        discoveredBounds = new Rect2I(
            new Vector2I(minX, minY),
            new Vector2I(maxX - minX + 1, maxY - minY + 1)
        );
        overlayFogState = anyVisible ? WorldMapFogStateKind.Visible : WorldMapFogStateKind.Explored;
        return true;
    }

    private static string _get_settlement_tier_roman(int tier)
    {
        return tier switch
        {
            (int)SettlementTierKind.Village => "I",
            (int)SettlementTierKind.Town => "II",
            (int)SettlementTierKind.City => "III",
            (int)SettlementTierKind.Capital => "IV",
            (int)SettlementTierKind.WorldStronghold => "V",
            (int)SettlementTierKind.Metropolis => "VI",
            _ => "?",
        };
    }

    private void _draw_settlement_tier_emblem(
        Font font,
        int tier,
        Rect2 footprintRect,
        int spanScale,
        WorldMapFogStateKind fogState,
        bool isVisited
    )
    {
        if (font == null)
            return;

        float halfW = _scale_px(spanScale >= 4 ? 12.0f : 10.5f, 6.5f);
        float halfH = _scale_px(spanScale >= 4 ? 13.5f : 12.0f, 7.5f);
        float cornerInset = _scale_px(spanScale >= 4 ? 6.0f : 4.0f, 2.0f);
        var center = new Vector2(
            footprintRect.Position.X + halfW + cornerInset,
            footprintRect.Position.Y + halfH + cornerInset
        );

        Color tierColor = _get_settlement_color(tier);
        Color effectiveTier = isVisited
            ? tierColor
            : tierColor.Lerp(new Color(0.45f, 0.45f, 0.44f, 1.0f), 0.45f);

        // Drop shadow
        _draw_heraldic_shield(
            center + new Vector2(0.0f, _scale_px(1.5f, 0.8f)),
            halfW + _scale_px(1.5f, 0.8f),
            halfH + _scale_px(1.5f, 0.8f),
            ApplyFogTint(new Color(0.01f, 0.01f, 0.01f, 0.56f), fogState)
        );

        // Obsidian crest backing
        Color shieldBase = isVisited
            ? new Color(0.055f, 0.050f, 0.044f, 0.96f)
            : new Color(0.055f, 0.060f, 0.068f, 0.88f);
        _draw_heraldic_shield(center, halfW, halfH, ApplyFogTint(shieldBase, fogState));

        if (isVisited)
        {
            // Visited: rich tier-tinted heraldic inner field + bright antique-gold rim
            Color innerFill = new(
                effectiveTier.R * 0.44f,
                effectiveTier.G * 0.44f,
                effectiveTier.B * 0.44f,
                0.94f
            );
            _draw_heraldic_shield(
                center,
                halfW * 0.82f,
                halfH * 0.82f,
                ApplyFogTint(innerFill, fogState)
            );
            _draw_heraldic_shield_outline(
                center,
                halfW * 0.82f,
                halfH * 0.82f,
                ApplyFogTint(effectiveTier, fogState),
                _scale_px(1.1f, 0.8f)
            );
            _draw_heraldic_shield_outline(
                center,
                halfW,
                halfH,
                ApplyFogTint(new Color(0.93f, 0.79f, 0.45f, 0.96f), fogState),
                _scale_px(1.6f, 1.0f)
            );
        }
        else
        {
            // Unvisited: weathered hollow/dim inner trim + tarnished slate-bronze rim
            _draw_heraldic_shield_outline(
                center,
                halfW * 0.78f,
                halfH * 0.78f,
                ApplyFogTint(
                    new Color(effectiveTier.R, effectiveTier.G, effectiveTier.B, 0.56f),
                    fogState
                ),
                _scale_px(1.0f, 0.7f)
            );
            _draw_heraldic_shield_outline(
                center,
                halfW,
                halfH,
                ApplyFogTint(SettlementUnvisitedCornerColor, fogState),
                _scale_px(1.3f, 0.9f)
            );
        }

        string roman = _get_settlement_tier_roman(tier);
        int baseFont = roman.Length >= 3 ? 11 : (spanScale >= 4 ? 13 : 12);
        int fontSize = _scale_font_size(baseFont, 8, 18);
        Vector2 glyphSizePx = font.GetStringSize(roman, HorizontalAlignment.Left, -1.0f, fontSize);
        var glyphPos = new Vector2(
            center.X - glyphSizePx.X * 0.5f,
            center.Y
                - halfH * 0.08f
                + (font.GetAscent(fontSize) - font.GetDescent(fontSize)) * 0.5f
        );
        Color glyphColor = ApplyFogTint(
            isVisited
                ? new Color(0.98f, 0.93f, 0.78f, 1.0f)
                : new Color(0.78f, 0.76f, 0.70f, 0.86f),
            fogState
        );
        DrawString(font, glyphPos, roman, HorizontalAlignment.Left, -1.0f, fontSize, glyphColor);
    }

    private void _draw_settlement_nameplate(
        Font font,
        string label,
        Rect2 footprintRect,
        int spanScale,
        WorldMapFogStateKind fogState,
        bool isVisited
    )
    {
        int baseFontSize = spanScale switch
        {
            >= 5 => 18,
            4 => 17,
            3 => 16,
            _ => 15,
        };
        int fontSize = _scale_font_size(baseFontSize, 10, 22);
        float baseDiamondRadius = spanScale switch
        {
            >= 5 => 3.6f,
            4 => 3.4f,
            3 => 3.2f,
            _ => 3.0f,
        };
        float diamondRadius = _scale_px(baseDiamondRadius, 1.8f);
        float diamondGap = _scale_px(spanScale >= 4 ? 7.0f : 6.0f, 3.0f);
        Vector2 basePadding = spanScale switch
        {
            >= 5 => new Vector2(14.0f, 5.5f),
            4 => new Vector2(12.0f, 5.0f),
            3 => new Vector2(11.0f, 4.5f),
            _ => new Vector2(10.0f, 4.0f),
        };
        var padding = new Vector2(
            _scale_px(basePadding.X, 5.0f),
            _scale_px(basePadding.Y, 2.0f)
        );
        float baseBottomMargin = spanScale switch
        {
            >= 5 => 8.0f,
            4 => 7.0f,
            3 => 6.0f,
            _ => 5.0f,
        };
        float bottomMargin = _scale_px(baseBottomMargin, 2.5f);
        float baseMinWidthCap = spanScale switch
        {
            >= 5 => 164.0f,
            4 => 136.0f,
            3 => 112.0f,
            _ => 84.0f,
        };
        float minWidthCap = _scale_px(baseMinWidthCap, 48.0f);

        Vector2 textSize = font.GetStringSize(label, HorizontalAlignment.Left, -1.0f, fontSize);
        float contentWidth = textSize.X + (diamondRadius * 2.0f + diamondGap) * 2.0f;
        float minWidth = Mathf.Min(
            Mathf.Max(footprintRect.Size.X - _scale_px(8.0f, 4.0f), 0.0f),
            minWidthCap
        );
        float plaqueWidth = Mathf.Max(contentWidth + padding.X * 2.0f, minWidth);
        float plaqueHeight = textSize.Y + padding.Y * 2.0f;
        var plaquePos = new Vector2(
            footprintRect.GetCenter().X - plaqueWidth * 0.5f,
            footprintRect.End.Y - plaqueHeight - bottomMargin
        );
        var plaqueRect = new Rect2(plaquePos, new Vector2(plaqueWidth, plaqueHeight));

        Color borderColor = isVisited ? PlaqueBorderColor : UnvisitedPlaqueBorderColor;
        Color topHighlightColor = isVisited
            ? PlaqueTopHighlightColor
            : UnvisitedPlaqueTopHighlightColor;
        Color diamondColor = ApplyFogTint(
            isVisited ? SettlementCornerAccentColor : SettlementUnvisitedCornerColor,
            fogState
        );
        Color textColor = ApplyFogTint(
            isVisited ? PlaqueTextColor : UnvisitedPlaqueTextColor,
            fogState
        );

        DrawRect(
            new Rect2(plaquePos + new Vector2(0.0f, _scale_px(2.0f, 1.0f)), plaqueRect.Size),
            ApplyFogTint(new Color(0.01f, 0.01f, 0.01f, 0.56f), fogState)
        );
        DrawRect(plaqueRect, ApplyFogTint(PlaqueBackgroundColor, fogState));
        DrawRect(plaqueRect, ApplyFogTint(borderColor, fogState), false, 1.0f);
        DrawLine(
            plaqueRect.Position,
            new Vector2(plaqueRect.End.X, plaqueRect.Position.Y),
            ApplyFogTint(topHighlightColor, fogState),
            _scale_px(isVisited ? 1.6f : 1.1f, 1.0f)
        );

        float textX = plaqueRect.GetCenter().X - textSize.X * 0.5f;
        float textY = plaquePos.Y + padding.Y + font.GetAscent(fontSize);
        float centerY = plaqueRect.GetCenter().Y;
        if (isVisited)
        {
            _draw_diamond(
                new Vector2(textX - diamondGap - diamondRadius, centerY),
                diamondRadius,
                diamondColor
            );
            _draw_diamond(
                new Vector2(textX + textSize.X + diamondGap + diamondRadius, centerY),
                diamondRadius,
                diamondColor
            );
        }
        else
        {
            _draw_diamond_outline(
                new Vector2(textX - diamondGap - diamondRadius, centerY),
                diamondRadius,
                diamondColor,
                _scale_px(1.1f, 0.8f)
            );
            _draw_diamond_outline(
                new Vector2(textX + textSize.X + diamondGap + diamondRadius, centerY),
                diamondRadius,
                diamondColor,
                _scale_px(1.1f, 0.8f)
            );
        }

        DrawString(
            font,
            new Vector2(textX, textY),
            label,
            HorizontalAlignment.Left,
            -1.0f,
            fontSize,
            textColor
        );
    }

    private void _draw_settlement_quest_badge(
        WorldMapRenderSnapshot snapshot,
        Font font,
        WorldMapSettlementRecordData settlement,
        Rect2 footprintRect,
        int spanScale,
        WorldMapFogStateKind fogState
    )
    {
        SettlementQuestBadgeKind badgeKind = snapshot.GetSettlementQuestBadge(
            settlement.SettlementId
        );
        if (font == null || badgeKind == SettlementQuestBadgeKind.None)
        {
            return;
        }

        float badgeRadius = _scale_px(spanScale >= 4 ? 13.0f : 11.5f, 7.0f);
        int glyphSize = _scale_font_size(spanScale >= 4 ? 16 : 15, 10, 22);
        float cornerInset = _scale_px(spanScale >= 4 ? 6.0f : 4.0f, 2.0f);
        var center = new Vector2(
            footprintRect.End.X - badgeRadius - cornerInset,
            footprintRect.Position.Y + badgeRadius + cornerInset
        );

        bool isClaimable = badgeKind == SettlementQuestBadgeKind.Claimable;
        Color fillColor = ApplyFogTint(
            isClaimable
                ? new Color(0.96f, 0.80f, 0.28f, 0.98f)
                : new Color(0.88f, 0.58f, 0.20f, 0.96f),
            fogState
        );
        Color outlineColor = ApplyFogTint(new Color(0.16f, 0.10f, 0.03f, 1.0f), fogState);
        Color rimColor = ApplyFogTint(new Color(0.98f, 0.89f, 0.62f, 0.85f), fogState);
        Color glyphColor = ApplyFogTint(new Color(0.08f, 0.05f, 0.02f, 1.0f), fogState);
        string glyph = isClaimable ? "?" : "!";

        DrawCircle(
            center + new Vector2(0.0f, _scale_px(1.5f, 0.8f)),
            badgeRadius + _scale_px(2.0f, 1.0f),
            ApplyFogTint(new Color(0.01f, 0.01f, 0.01f, 0.50f), fogState)
        );
        DrawCircle(center, badgeRadius + _scale_px(1.8f, 1.0f), outlineColor);
        DrawCircle(center, badgeRadius, fillColor);
        DrawArc(
            center,
            badgeRadius + _scale_px(0.5f, 0.3f),
            0.0f,
            Mathf.Tau,
            24,
            rimColor,
            _scale_px(1.2f, 1.0f),
            true
        );
        Vector2 glyphSizePx = font.GetStringSize(glyph, HorizontalAlignment.Left, -1.0f, glyphSize);
        var glyphPos = new Vector2(
            center.X - glyphSizePx.X * 0.5f,
            center.Y + (font.GetAscent(glyphSize) - font.GetDescent(glyphSize)) * 0.5f
        );
        DrawString(font, glyphPos, glyph, HorizontalAlignment.Left, -1.0f, glyphSize, glyphColor);
    }

    private int _draw_settlement_footprint_cells(
        WorldMapRenderSnapshot snapshot,
        Vector2I origin,
        Vector2I footprintSize,
        Rect2I discoveredCellBounds,
        Vector2 cameraOrigin,
        Rect2I visibleRect,
        int tier,
        Color baseColor
    )
    {
        int drawnCells = 0;
        int width = Mathf.Max(footprintSize.X, 1);
        int height = Mathf.Max(footprintSize.Y, 1);
        Texture2D settlementTexture = _get_settlement_texture(tier);
        Vector2 textureSize = settlementTexture?.GetSize() ?? Vector2.Zero;
        bool hasValidTexture =
            settlementTexture != null && textureSize.X > 0.0f && textureSize.Y > 0.0f;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Vector2I cellCoord = origin + new Vector2I(x, y);
                if (!visibleRect.HasPoint(cellCoord))
                    continue;
                WorldMapFogStateKind fogState = snapshot.GetFogState(cellCoord);
                if (fogState == WorldMapFogStateKind.Unexplored)
                    continue;
                Rect2 rawCellRect = _get_cell_rect_for_origin(cellCoord, cameraOrigin);
                if (hasValidTexture)
                {
                    float srcX0 = x * textureSize.X / width;
                    float srcY0 = y * textureSize.Y / height;
                    float srcX1 = (x + 1) * textureSize.X / width;
                    float srcY1 = (y + 1) * textureSize.Y / height;
                    var sourceRect = new Rect2(srcX0, srcY0, srcX1 - srcX0, srcY1 - srcY0);
                    Color modulate = ApplyFogTint(Colors.White, fogState, preserveAlpha: true);
                    DrawTextureRectRegion(
                        settlementTexture,
                        rawCellRect,
                        sourceRect,
                        modulate,
                        false
                    );
                }
                else
                {
                    float insetLeft = cellCoord.X == discoveredCellBounds.Position.X ? 2.5f : 0.0f;
                    float insetTop = cellCoord.Y == discoveredCellBounds.Position.Y ? 2.5f : 0.0f;
                    float insetRight = cellCoord.X == discoveredCellBounds.End.X - 1 ? 2.5f : 0.0f;
                    float insetBottom = cellCoord.Y == discoveredCellBounds.End.Y - 1 ? 2.5f : 0.0f;
                    var cellRect = new Rect2(
                        rawCellRect.Position + new Vector2(insetLeft, insetTop),
                        rawCellRect.Size
                            - new Vector2(insetLeft + insetRight, insetTop + insetBottom)
                    );
                    Color fillColor = ApplyFogTint(baseColor, fogState, preserveAlpha: true);
                    DrawRect(cellRect, fillColor);
                }
                drawnCells++;
            }
        }
        return drawnCells;
    }

    private void _draw_explored_memory_entities(
        WorldMapRenderSnapshot snapshot,
        Vector2 cameraOrigin,
        Rect2I visibleRect
    )
    {
        foreach (WorldMapEventData worldEvent in snapshot.WorldData.WorldEvents)
        {
            if (worldEvent == null || !worldEvent.IsDiscovered)
                continue;
            Vector2I eventCoord = worldEvent.WorldCoord;
            if (!visibleRect.HasPoint(eventCoord))
                continue;
            if (snapshot.GetFogState(eventCoord) != WorldMapFogStateKind.Explored)
                continue;
            _draw_world_event_marker(
                worldEvent,
                _get_cell_rect_for_origin(eventCoord, cameraOrigin).GetCenter(),
                WorldMapFogStateKind.Explored
            );
        }

        foreach (WorldMapResourceNodeData resourceNode in snapshot.WorldData.ResourceNodes)
        {
            if (resourceNode == null || !resourceNode.Exists)
                continue;
            Vector2I coord = resourceNode.WorldCoord;
            if (!visibleRect.HasPoint(coord))
                continue;
            if (snapshot.GetFogState(coord) != WorldMapFogStateKind.Explored)
                continue;
            _draw_resource_marker(
                resourceNode,
                _get_cell_rect_for_origin(coord, cameraOrigin),
                WorldMapFogStateKind.Explored
            );
        }
    }

    private void _draw_fog_atmosphere(
        WorldMapRenderSnapshot snapshot,
        Vector2 cameraOrigin,
        Rect2I visibleRect
    )
    {
        float featherWidth = cell_size * 0.28f;
        float cornerFeatherRadius = cell_size * 0.26f;
        float exploredTransitionWidth = cell_size * 0.22f;
        float visionGlowWidth = cell_size * 0.16f;
        float outerContourInset = _scale_px(1.8f, 0.9f);
        float outerContourChamfer = _scale_px(7.5f, 3.8f);
        float outerContourWidth = _scale_px(1.4f, 0.9f);
        float innerContourInset = _scale_px(5.0f, 2.5f);
        float innerContourChamfer = _scale_px(6.0f, 3.0f);
        float innerContourWidth = _scale_px(1.0f, 0.8f);

        for (int y = visibleRect.Position.Y; y < visibleRect.End.Y; y++)
        {
            for (int x = visibleRect.Position.X; x < visibleRect.End.X; x++)
            {
                var coord = new Vector2I(x, y);
                WorldMapFogStateKind fogState = snapshot.GetFogState(coord);
                if (fogState == WorldMapFogStateKind.Unexplored)
                    continue;

                Rect2 rect = _get_cell_rect_for_origin(coord, cameraOrigin);

                // Pass A: Unexplored <-> Discovered smooth vertex-color feathered edges + diagonal wedges
                int unexpCard = snapshot.GetUnexploredNeighborCardinalMask(coord);
                int unexpDiag = snapshot.GetUnexploredNeighborDiagonalMask(coord);
                if (unexpCard != 0)
                {
                    _draw_cardinal_edge_feathers(
                        rect,
                        unexpCard,
                        featherWidth,
                        UnexploredFeatherOpaque,
                        UnexploredFeatherClear
                    );
                }
                if (unexpDiag != 0)
                {
                    _draw_diagonal_corner_feathers(
                        rect,
                        unexpCard,
                        unexpDiag,
                        cornerFeatherRadius,
                        UnexploredFeatherOpaque,
                        UnexploredFeatherClear
                    );
                }

                // Pass B: Explored <-> Visible soft veil transition on Explored cells bordering Visible
                if (fogState == WorldMapFogStateKind.Explored)
                {
                    int visCard = snapshot.GetVisibleNeighborCardinalMask(coord);
                    int visDiag = snapshot.GetVisibleNeighborDiagonalMask(coord);
                    if (visCard != 0)
                    {
                        _draw_cardinal_edge_feathers(
                            rect,
                            visCard,
                            exploredTransitionWidth,
                            ExploredVeilTransitionWarm,
                            ExploredVeilTransitionClear
                        );
                    }
                    if (visDiag != 0)
                    {
                        _draw_diagonal_corner_feathers(
                            rect,
                            visCard,
                            visDiag,
                            exploredTransitionWidth * 0.9f,
                            ExploredVeilTransitionWarm,
                            ExploredVeilTransitionClear
                        );
                    }
                    continue;
                }

                // Pass C: Current Vision Boundary — warm candlelight inner glow + double warm-gold contour
                int nonVisCard = snapshot.GetNonVisibleNeighborCardinalMask(coord);
                int nonVisDiag = snapshot.GetNonVisibleNeighborDiagonalMask(coord);
                if (nonVisCard == 0 && nonVisDiag == 0)
                    continue;

                if (nonVisCard != 0)
                {
                    _draw_cardinal_edge_feathers(
                        rect,
                        nonVisCard,
                        visionGlowWidth,
                        VisionGlowInnerColor,
                        VisionGlowClearColor
                    );
                }
                _draw_vision_contour_ring(
                    rect,
                    nonVisCard,
                    nonVisDiag,
                    outerContourInset,
                    outerContourChamfer,
                    VisionContourOuterColor,
                    outerContourWidth
                );
                _draw_vision_contour_ring(
                    rect,
                    nonVisCard,
                    nonVisDiag,
                    innerContourInset,
                    innerContourChamfer,
                    VisionContourInnerColor,
                    innerContourWidth
                );
            }
        }
    }

    private void _draw_cardinal_edge_feathers(
        Rect2 rect,
        int cardinalMask,
        float depth,
        Color edgeColor,
        Color clearColor
    )
    {
        float clampedDepth = Mathf.Min(depth, Mathf.Min(rect.Size.X, rect.Size.Y) * 0.5f);
        if (clampedDepth <= 0.5f)
            return;

        float x0 = rect.Position.X;
        float y0 = rect.Position.Y;
        float x1 = rect.End.X;
        float y1 = rect.End.Y;
        Color[] colors = { edgeColor, edgeColor, clearColor, clearColor };

        if ((cardinalMask & WorldMapRenderSnapshot.CardinalNorth) != 0)
        {
            DrawPolygon(
                new[]
                {
                    new Vector2(x0, y0),
                    new Vector2(x1, y0),
                    new Vector2(x1, y0 + clampedDepth),
                    new Vector2(x0, y0 + clampedDepth),
                },
                colors
            );
        }
        if ((cardinalMask & WorldMapRenderSnapshot.CardinalSouth) != 0)
        {
            DrawPolygon(
                new[]
                {
                    new Vector2(x1, y1),
                    new Vector2(x0, y1),
                    new Vector2(x0, y1 - clampedDepth),
                    new Vector2(x1, y1 - clampedDepth),
                },
                colors
            );
        }
        if ((cardinalMask & WorldMapRenderSnapshot.CardinalWest) != 0)
        {
            DrawPolygon(
                new[]
                {
                    new Vector2(x0, y1),
                    new Vector2(x0, y0),
                    new Vector2(x0 + clampedDepth, y0),
                    new Vector2(x0 + clampedDepth, y1),
                },
                colors
            );
        }
        if ((cardinalMask & WorldMapRenderSnapshot.CardinalEast) != 0)
        {
            DrawPolygon(
                new[]
                {
                    new Vector2(x1, y0),
                    new Vector2(x1, y1),
                    new Vector2(x1 - clampedDepth, y1),
                    new Vector2(x1 - clampedDepth, y0),
                },
                colors
            );
        }
    }

    private void _draw_diagonal_corner_feathers(
        Rect2 rect,
        int cardinalMask,
        int diagonalMask,
        float radius,
        Color cornerColor,
        Color clearColor
    )
    {
        float r = Mathf.Min(radius, Mathf.Min(rect.Size.X, rect.Size.Y) * 0.48f);
        if (r <= 0.5f)
            return;

        const float DiagFactor = 0.70710678f;
        float x0 = rect.Position.X;
        float y0 = rect.Position.Y;
        float x1 = rect.End.X;
        float y1 = rect.End.Y;
        float rd = r * DiagFactor;
        Color[] wedgeColors = { cornerColor, clearColor, clearColor, clearColor };

        if (
            (diagonalMask & WorldMapRenderSnapshot.DiagonalNorthEast) != 0
            && (
                cardinalMask
                & (WorldMapRenderSnapshot.CardinalNorth | WorldMapRenderSnapshot.CardinalEast)
            ) == 0
        )
        {
            DrawPolygon(
                new[]
                {
                    new Vector2(x1, y0),
                    new Vector2(x1, y0 + r),
                    new Vector2(x1 - rd, y0 + rd),
                    new Vector2(x1 - r, y0),
                },
                wedgeColors
            );
        }
        if (
            (diagonalMask & WorldMapRenderSnapshot.DiagonalSouthEast) != 0
            && (
                cardinalMask
                & (WorldMapRenderSnapshot.CardinalSouth | WorldMapRenderSnapshot.CardinalEast)
            ) == 0
        )
        {
            DrawPolygon(
                new[]
                {
                    new Vector2(x1, y1),
                    new Vector2(x1 - r, y1),
                    new Vector2(x1 - rd, y1 - rd),
                    new Vector2(x1, y1 - r),
                },
                wedgeColors
            );
        }
        if (
            (diagonalMask & WorldMapRenderSnapshot.DiagonalSouthWest) != 0
            && (
                cardinalMask
                & (WorldMapRenderSnapshot.CardinalSouth | WorldMapRenderSnapshot.CardinalWest)
            ) == 0
        )
        {
            DrawPolygon(
                new[]
                {
                    new Vector2(x0, y1),
                    new Vector2(x0, y1 - r),
                    new Vector2(x0 + rd, y1 - rd),
                    new Vector2(x0 + r, y1),
                },
                wedgeColors
            );
        }
        if (
            (diagonalMask & WorldMapRenderSnapshot.DiagonalNorthWest) != 0
            && (
                cardinalMask
                & (WorldMapRenderSnapshot.CardinalNorth | WorldMapRenderSnapshot.CardinalWest)
            ) == 0
        )
        {
            DrawPolygon(
                new[]
                {
                    new Vector2(x0, y0),
                    new Vector2(x0 + r, y0),
                    new Vector2(x0 + rd, y0 + rd),
                    new Vector2(x0, y0 + r),
                },
                wedgeColors
            );
        }
    }

    private void _draw_vision_contour_ring(
        Rect2 rect,
        int nonVisCardinal,
        int nonVisDiagonal,
        float inset,
        float chamfer,
        Color color,
        float lineWidth
    )
    {
        float maxInset = Mathf.Min(rect.Size.X, rect.Size.Y) * 0.22f;
        float ins = Mathf.Min(inset, maxInset);
        float ch = Mathf.Min(chamfer, Mathf.Max(Mathf.Min(rect.Size.X, rect.Size.Y) * 0.5f - ins, 0.0f));

        float x0 = rect.Position.X;
        float y0 = rect.Position.Y;
        float x1 = rect.End.X;
        float y1 = rect.End.Y;
        float lx = x0 + ins;
        float rx = x1 - ins;
        float ty = y0 + ins;
        float by = y1 - ins;

        bool n = (nonVisCardinal & WorldMapRenderSnapshot.CardinalNorth) != 0;
        bool e = (nonVisCardinal & WorldMapRenderSnapshot.CardinalEast) != 0;
        bool s = (nonVisCardinal & WorldMapRenderSnapshot.CardinalSouth) != 0;
        bool w = (nonVisCardinal & WorldMapRenderSnapshot.CardinalWest) != 0;

        // Cardinal edge segments
        if (n)
        {
            float sx = w ? lx + ch : x0;
            float ex = e ? rx - ch : x1;
            if (ex > sx)
                DrawLine(new Vector2(sx, ty), new Vector2(ex, ty), color, lineWidth, true);
        }
        if (s)
        {
            float sx = w ? lx + ch : x0;
            float ex = e ? rx - ch : x1;
            if (ex > sx)
                DrawLine(new Vector2(sx, by), new Vector2(ex, by), color, lineWidth, true);
        }
        if (w)
        {
            float sy = n ? ty + ch : y0;
            float ey = s ? by - ch : y1;
            if (ey > sy)
                DrawLine(new Vector2(lx, sy), new Vector2(lx, ey), color, lineWidth, true);
        }
        if (e)
        {
            float sy = n ? ty + ch : y0;
            float ey = s ? by - ch : y1;
            if (ey > sy)
                DrawLine(new Vector2(rx, sy), new Vector2(rx, ey), color, lineWidth, true);
        }

        // Convex chamfered corners where two perpendicular exposed edges meet
        if (n && w)
            DrawLine(new Vector2(lx, ty + ch), new Vector2(lx + ch, ty), color, lineWidth, true);
        if (n && e)
            DrawLine(new Vector2(rx - ch, ty), new Vector2(rx, ty + ch), color, lineWidth, true);
        if (s && e)
            DrawLine(new Vector2(rx, by - ch), new Vector2(rx - ch, by), color, lineWidth, true);
        if (s && w)
            DrawLine(new Vector2(lx + ch, by), new Vector2(lx, by - ch), color, lineWidth, true);

        // Concave step bridges connecting adjacent visible neighbors around a non-visible diagonal
        if (!n && !e && (nonVisDiagonal & WorldMapRenderSnapshot.DiagonalNorthEast) != 0)
            DrawLine(new Vector2(rx, y0), new Vector2(x1, ty), color, lineWidth, true);
        if (!s && !e && (nonVisDiagonal & WorldMapRenderSnapshot.DiagonalSouthEast) != 0)
            DrawLine(new Vector2(x1, by), new Vector2(rx, y1), color, lineWidth, true);
        if (!s && !w && (nonVisDiagonal & WorldMapRenderSnapshot.DiagonalSouthWest) != 0)
            DrawLine(new Vector2(lx, y1), new Vector2(x0, by), color, lineWidth, true);
        if (!n && !w && (nonVisDiagonal & WorldMapRenderSnapshot.DiagonalNorthWest) != 0)
            DrawLine(new Vector2(x0, ty), new Vector2(lx, y0), color, lineWidth, true);
    }

    private void _draw_visible_entities(
        WorldMapRenderSnapshot snapshot,
        Vector2 cameraOrigin,
        Rect2I visibleRect
    )
    {
        foreach (WorldMapEventData worldEvent in snapshot.WorldData.WorldEvents)
        {
            if (worldEvent == null || !worldEvent.IsDiscovered)
                continue;
            Vector2I eventCoord = worldEvent.WorldCoord;
            if (!visibleRect.HasPoint(eventCoord) || !snapshot.IsVisible(eventCoord))
                continue;
            _draw_world_event_marker(
                worldEvent,
                _get_cell_rect_for_origin(eventCoord, cameraOrigin).GetCenter(),
                WorldMapFogStateKind.Visible
            );
        }

        foreach (WorldMapResourceNodeData resourceNode in snapshot.WorldData.ResourceNodes)
        {
            if (resourceNode == null || !resourceNode.Exists)
                continue;
            Vector2I coord = resourceNode.WorldCoord;
            if (!visibleRect.HasPoint(coord) || !snapshot.IsVisible(coord))
                continue;
            _draw_resource_marker(
                resourceNode,
                _get_cell_rect_for_origin(coord, cameraOrigin),
                WorldMapFogStateKind.Visible
            );
        }

        foreach (EncounterAnchorData encounterAnchor in snapshot.WorldData.EncounterAnchors)
        {
            if (encounterAnchor == null || encounterAnchor.is_cleared)
                continue;
            Vector2I coord = encounterAnchor.world_coord;
            if (!visibleRect.HasPoint(coord) || !snapshot.IsVisible(coord))
                continue;
            Rect2 cellRect = _get_cell_rect_for_origin(coord, cameraOrigin);
            Vector2 center = cellRect.GetCenter();
            bool isQuestEncounter = snapshot.IsEncounterQuestTarget(encounterAnchor.entity_id);
            bool isSuppressed = snapshot.IsEncounterSuppressed(encounterAnchor);
            bool isLair =
                EncounterAnchorData.ToEncounterKind(encounterAnchor.encounter_kind)
                == EncounterAnchorKind.Settlement;
            WorldHoverRiskLevel riskLevel = snapshot.GetEncounterRiskLevel(
                encounterAnchor.entity_id
            );

            if (isQuestEncounter)
            {
                _draw_quest_encounter_marker(
                    encounterAnchor,
                    cellRect,
                    center,
                    isSuppressed,
                    isLair,
                    riskLevel
                );
            }
            else if (isSuppressed)
            {
                _draw_suppressed_encounter_marker(center, isLair);
            }
            else if (isLair)
            {
                _draw_lair_encounter_marker(encounterAnchor, center, riskLevel);
            }
            else
            {
                _draw_wild_encounter_marker(center, riskLevel);
            }
        }

        foreach (WorldMapNpcData npc in snapshot.WorldData.WorldNpcs)
        {
            if (npc == null)
                continue;
            Vector2I coord = npc.Coord;
            if (!visibleRect.HasPoint(coord) || !snapshot.IsVisible(coord))
                continue;
            Vector2 center = _get_cell_rect_for_origin(coord, cameraOrigin).GetCenter();
            _draw_world_npc_marker(center);
        }
    }

    private Color _get_encounter_risk_ring_color(WorldHoverRiskLevel riskLevel)
    {
        return riskLevel switch
        {
            WorldHoverRiskLevel.Safe => RiskLowRingColor,
            WorldHoverRiskLevel.Low => RiskLowRingColor,
            WorldHoverRiskLevel.Moderate => RiskModerateRingColor,
            WorldHoverRiskLevel.High => RiskHighRingColor,
            WorldHoverRiskLevel.Deadly => RiskDeadlyRingColor,
            _ => encounter_marker_outer_color,
        };
    }

    private void _draw_deadly_cardinal_thorns(Vector2 center, float ringRadius, Color color)
    {
        float thornLen = _scale_px(5.2f, 2.8f);
        float thornHalfBase = _scale_px(2.4f, 1.3f);
        Vector2[] dirs =
        {
            new(0.0f, -1.0f),
            new(1.0f, 0.0f),
            new(0.0f, 1.0f),
            new(-1.0f, 0.0f),
        };
        for (int i = 0; i < dirs.Length; i++)
        {
            Vector2 dir = dirs[i];
            Vector2 perp = new(-dir.Y, dir.X);
            Vector2 baseCenter = center + dir * (ringRadius - _scale_px(0.6f, 0.3f));
            Vector2 tip = center + dir * (ringRadius + thornLen);
            DrawColoredPolygon(
                new[]
                {
                    tip,
                    baseCenter + perp * thornHalfBase,
                    baseCenter - perp * thornHalfBase,
                },
                color
            );
        }
    }

    private void _draw_wild_encounter_marker(Vector2 center, WorldHoverRiskLevel riskLevel)
    {
        Color ringColor = _get_encounter_risk_ring_color(riskLevel);
        float outerRadius = cell_size * 0.22f;

        // Subtle danger-tinted wax-seal aura
        DrawCircle(
            center,
            cell_size * 0.33f,
            new Color(ringColor.R, ringColor.G, ringColor.B, 0.13f)
        );
        DrawCircle(
            center,
            cell_size * 0.25f,
            new Color(ringColor.R, ringColor.G, ringColor.B, 0.22f)
        );

        // Obsidian wax-seal octagon backing + drop shadow
        _draw_octagon(
            center + new Vector2(0.0f, _scale_px(2.0f, 1.0f)),
            outerRadius + _scale_px(1.6f, 0.8f),
            new Color(0.015f, 0.010f, 0.010f, 0.58f)
        );
        _draw_octagon(center, outerRadius, new Color(0.068f, 0.048f, 0.046f, 0.96f));
        _draw_octagon(center, outerRadius * 0.78f, encounter_marker_inner_color);

        // Iron-bronze outer bevel + CR danger color ring
        _draw_octagon_outline(
            center,
            outerRadius,
            new Color(0.56f, 0.46f, 0.32f, 0.88f),
            _scale_px(1.5f, 1.0f)
        );
        DrawArc(
            center,
            outerRadius * 0.82f,
            0.0f,
            Mathf.Tau,
            28,
            ringColor,
            _scale_px(2.2f, 1.3f),
            true
        );

        if (riskLevel == WorldHoverRiskLevel.Deadly)
            _draw_deadly_cardinal_thorns(center, outerRadius * 0.98f, RiskDeadlyRingColor);

        // Etched crossed-blades / fang emblem inside the seal
        float bladeReach = cell_size * 0.095f;
        float guardOffset = cell_size * 0.055f;
        float guardHalf = cell_size * 0.032f;
        Color bladeColor = new(0.92f, 0.87f, 0.78f, 0.96f);
        Color bladeShadow = new(0.02f, 0.01f, 0.01f, 0.72f);
        float bladeWidth = _scale_px(2.1f, 1.2f);
        Vector2 d1 = new(bladeReach, bladeReach);
        Vector2 d2 = new(-bladeReach, bladeReach);

        DrawLine(center - d1, center + d1, bladeShadow, bladeWidth + _scale_px(1.2f, 0.6f), true);
        DrawLine(center - d2, center + d2, bladeShadow, bladeWidth + _scale_px(1.2f, 0.6f), true);
        DrawLine(center - d1, center + d1, bladeColor, bladeWidth, true);
        DrawLine(center - d2, center + d2, bladeColor, bladeWidth, true);

        // Cross-guards near lower hilts
        Vector2 hiltLeft = center + new Vector2(-guardOffset, guardOffset);
        Vector2 hiltRight = center + new Vector2(guardOffset, guardOffset);
        DrawLine(
            hiltLeft + new Vector2(-guardHalf, -guardHalf),
            hiltLeft + new Vector2(guardHalf, guardHalf),
            new Color(0.84f, 0.68f, 0.36f, 0.92f),
            _scale_px(1.5f, 1.0f),
            true
        );
        DrawLine(
            hiltRight + new Vector2(-guardHalf, guardHalf),
            hiltRight + new Vector2(guardHalf, -guardHalf),
            new Color(0.84f, 0.68f, 0.36f, 0.92f),
            _scale_px(1.5f, 1.0f),
            true
        );
        _draw_diamond(center, cell_size * 0.032f, ringColor);
    }

    private void _draw_lair_encounter_marker(
        EncounterAnchorData anchor,
        Vector2 center,
        WorldHoverRiskLevel riskLevel
    )
    {
        Color ringColor = _get_encounter_risk_ring_color(riskLevel);
        float outerRadius = cell_size * 0.245f;
        Vector2 sealCenter = center + new Vector2(0.0f, -cell_size * 0.035f);

        // Ember aura halo
        DrawCircle(
            sealCenter,
            cell_size * 0.36f,
            new Color(ringColor.R, ringColor.G, ringColor.B, 0.14f)
        );
        DrawCircle(
            sealCenter,
            cell_size * 0.27f,
            new Color(ringColor.R, ringColor.G, ringColor.B, 0.24f)
        );

        // Horned crest wings rising from upper-left & upper-right of the lair medallion
        float hornBaseY = sealCenter.Y - outerRadius * 0.56f;
        float hornTipY = sealCenter.Y - outerRadius * 1.24f;
        float hornInnerX = outerRadius * 0.34f;
        float hornOuterX = outerRadius * 0.88f;
        float hornTipX = outerRadius * 0.94f;
        Color hornFill = new(0.18f, 0.11f, 0.09f, 0.96f);
        Color hornRim = new(0.82f, 0.60f, 0.30f, 0.92f);

        Vector2[] leftHorn =
        {
            new(sealCenter.X - hornInnerX, hornBaseY),
            new(sealCenter.X - hornTipX, hornTipY),
            new(sealCenter.X - hornOuterX, sealCenter.Y - outerRadius * 0.24f),
        };
        Vector2[] rightHorn =
        {
            new(sealCenter.X + hornInnerX, hornBaseY),
            new(sealCenter.X + hornTipX, hornTipY),
            new(sealCenter.X + hornOuterX, sealCenter.Y - outerRadius * 0.24f),
        };
        DrawColoredPolygon(leftHorn, hornFill);
        DrawColoredPolygon(rightHorn, hornFill);
        DrawPolyline(
            new[] { leftHorn[0], leftHorn[1], leftHorn[2], leftHorn[0] },
            hornRim,
            _scale_px(1.3f, 0.9f),
            true
        );
        DrawPolyline(
            new[] { rightHorn[0], rightHorn[1], rightHorn[2], rightHorn[0] },
            hornRim,
            _scale_px(1.3f, 0.9f),
            true
        );

        // Obsidian fortress crest seal
        _draw_octagon(
            sealCenter + new Vector2(0.0f, _scale_px(2.0f, 1.0f)),
            outerRadius + _scale_px(1.8f, 0.9f),
            new Color(0.015f, 0.010f, 0.010f, 0.62f)
        );
        _draw_octagon(sealCenter, outerRadius, new Color(0.072f, 0.044f, 0.044f, 0.97f));
        _draw_octagon(sealCenter, outerRadius * 0.80f, encounter_marker_inner_color);
        _draw_octagon_outline(
            sealCenter,
            outerRadius,
            new Color(0.82f, 0.64f, 0.34f, 0.92f),
            _scale_px(1.6f, 1.0f)
        );
        DrawArc(
            sealCenter,
            outerRadius * 0.82f,
            0.0f,
            Mathf.Tau,
            28,
            ringColor,
            _scale_px(2.3f, 1.3f),
            true
        );

        if (riskLevel == WorldHoverRiskLevel.Deadly)
            _draw_deadly_cardinal_thorns(sealCenter, outerRadius * 0.98f, RiskDeadlyRingColor);

        // Inner skull-gate / fortress arch emblem
        float gateW = outerRadius * 0.72f;
        float gateH = outerRadius * 0.68f;
        var gateRect = new Rect2(
            sealCenter.X - gateW * 0.5f,
            sealCenter.Y - gateH * 0.42f,
            gateW,
            gateH
        );
        Color stoneColor = new(0.84f, 0.76f, 0.64f, 0.94f);
        DrawRect(gateRect, stoneColor, false, _scale_px(1.6f, 1.0f));
        // Battlement merlons along top of gate
        float merlonW = gateW * 0.22f;
        float merlonH = gateH * 0.22f;
        DrawRect(new Rect2(gateRect.Position.X, gateRect.Position.Y - merlonH, merlonW, merlonH), stoneColor);
        DrawRect(
            new Rect2(sealCenter.X - merlonW * 0.5f, gateRect.Position.Y - merlonH, merlonW, merlonH),
            stoneColor
        );
        DrawRect(
            new Rect2(gateRect.End.X - merlonW, gateRect.Position.Y - merlonH, merlonW, merlonH),
            stoneColor
        );
        // Dark portal slit + glowing ember eye core
        float slitW = gateW * 0.38f;
        float slitH = gateH * 0.56f;
        DrawRect(
            new Rect2(sealCenter.X - slitW * 0.5f, gateRect.End.Y - slitH, slitW, slitH),
            new Color(0.03f, 0.01f, 0.01f, 0.96f)
        );
        _draw_diamond(
            new Vector2(sealCenter.X, gateRect.End.Y - slitH * 0.52f),
            outerRadius * 0.16f,
            new Color(0.98f, 0.56f, 0.24f, 0.98f)
        );

        // Lair growth pips along the lower rim
        _draw_lair_growth_pips(
            new Vector2(sealCenter.X, sealCenter.Y + outerRadius + _scale_px(5.0f, 2.8f)),
            anchor.growth_stage,
            1.0f
        );
    }

    private void _draw_lair_growth_pips(Vector2 rowCenter, int growthStage, float alphaScale)
    {
        int filledPips = Math.Clamp(growthStage + 1, 1, 5);
        int totalPips = Math.Clamp(Math.Max(3, filledPips), 3, 5);

        float pipRadius = _scale_px(3.1f, 1.9f);
        float pipSpacing = _scale_px(8.5f, 5.0f);
        float totalWidth = (totalPips - 1) * pipSpacing;
        float stripPadX = _scale_px(5.5f, 3.0f);
        float stripPadY = _scale_px(2.4f, 1.4f);

        var stripRect = new Rect2(
            rowCenter.X - totalWidth * 0.5f - pipRadius - stripPadX,
            rowCenter.Y - pipRadius - stripPadY,
            totalWidth + (pipRadius + stripPadX) * 2.0f,
            (pipRadius + stripPadY) * 2.0f
        );
        DrawRect(stripRect, new Color(0.030f, 0.024f, 0.022f, 0.88f * alphaScale));
        DrawRect(
            stripRect,
            new Color(0.68f, 0.50f, 0.28f, 0.62f * alphaScale),
            false,
            _scale_px(1.0f, 0.8f)
        );

        Color emberFill = new(0.98f, 0.52f, 0.20f, 0.98f * alphaScale);
        Color emberCore = new(1.0f, 0.86f, 0.56f, 0.96f * alphaScale);
        Color socketFill = new(0.10f, 0.08f, 0.07f, 0.92f * alphaScale);
        Color socketRim = new(0.46f, 0.39f, 0.32f, 0.72f * alphaScale);

        float startX = rowCenter.X - totalWidth * 0.5f;
        for (int i = 0; i < totalPips; i++)
        {
            Vector2 pipCenter = new(startX + i * pipSpacing, rowCenter.Y);
            if (i < filledPips)
            {
                _draw_diamond(pipCenter, pipRadius, emberFill);
                _draw_diamond(pipCenter, pipRadius * 0.45f, emberCore);
            }
            else
            {
                _draw_diamond(pipCenter, pipRadius * 0.9f, socketFill);
                _draw_diamond_outline(pipCenter, pipRadius * 0.9f, socketRim, _scale_px(1.0f, 0.7f));
            }
        }
    }

    private void _draw_world_npc_marker(Vector2 center)
    {
        float outerRadius = cell_size * 0.215f;
        DrawCircle(
            center,
            cell_size * 0.29f,
            new Color(npc_marker_body_color.R, npc_marker_body_color.G, npc_marker_body_color.B, 0.14f)
        );
        DrawCircle(
            center + new Vector2(0.0f, _scale_px(2.0f, 1.0f)),
            outerRadius + _scale_px(2.0f, 1.0f),
            new Color(0.01f, 0.015f, 0.025f, 0.56f)
        );

        // Obsidian portrait medallion backing
        DrawCircle(center, outerRadius, new Color(0.042f, 0.056f, 0.072f, 0.96f));

        // Antique-gold outer beaded ring
        Color antiqueGold = new(0.86f, 0.71f, 0.40f, 0.92f);
        DrawArc(center, outerRadius, 0.0f, Mathf.Tau, 32, antiqueGold, _scale_px(1.7f, 1.0f), true);
        float beadRadius = _scale_px(1.4f, 0.9f);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * (Mathf.Tau / 8.0f);
            Vector2 beadPos = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * outerRadius;
            DrawCircle(beadPos, beadRadius, new Color(0.95f, 0.82f, 0.50f, 0.94f));
        }

        // Enamel inner ring tinted by npc_marker_body_color
        DrawArc(
            center,
            outerRadius * 0.80f,
            0.0f,
            Mathf.Tau,
            28,
            npc_marker_body_color,
            _scale_px(1.8f, 1.1f),
            true
        );

        // Stylized hooded traveler silhouette (pointed hood + draped cloak shoulders)
        Color cloakColor = new(
            npc_marker_body_color.R * 0.88f + 0.10f,
            npc_marker_body_color.G * 0.88f + 0.10f,
            npc_marker_body_color.B * 0.88f + 0.10f,
            0.95f
        );
        Vector2[] cloak =
        {
            center + new Vector2(0.0f, -outerRadius * 0.56f),
            center + new Vector2(outerRadius * 0.30f, -outerRadius * 0.14f),
            center + new Vector2(outerRadius * 0.46f, outerRadius * 0.44f),
            center + new Vector2(-outerRadius * 0.46f, outerRadius * 0.44f),
            center + new Vector2(-outerRadius * 0.30f, -outerRadius * 0.14f),
        };
        DrawColoredPolygon(cloak, cloakColor);
        // Dark hood face cavity
        DrawCircle(
            center + new Vector2(0.0f, -outerRadius * 0.14f),
            outerRadius * 0.20f,
            new Color(0.035f, 0.045f, 0.060f, 0.95f)
        );
        // Illuminated lantern gem held at chest/front
        Vector2 lanternPos = center + new Vector2(0.0f, outerRadius * 0.14f);
        DrawCircle(
            lanternPos,
            outerRadius * 0.26f,
            new Color(npc_marker_head_color.R, npc_marker_head_color.G, npc_marker_head_color.B, 0.24f)
        );
        _draw_diamond(lanternPos, outerRadius * 0.22f, npc_marker_head_color);
    }

    private void _draw_suppressed_encounter_marker(Vector2 center, bool isLair)
    {
        float radius = cell_size * (isLair ? 0.21f : 0.19f);
        Color ashFill = new(0.14f, 0.13f, 0.12f, 0.56f);
        Color ashRim = new(0.54f, 0.49f, 0.42f, 0.62f);
        Color ashInner = new(0.38f, 0.35f, 0.31f, 0.48f);

        _draw_octagon(center, radius, ashFill);
        _draw_octagon_outline(center, radius, ashRim, _scale_px(1.5f, 1.0f));
        DrawArc(center, radius * 0.72f, 0.0f, Mathf.Tau, 24, ashInner, _scale_px(1.1f, 0.8f), true);

        // Dormant inner mark
        _draw_diamond_outline(center, radius * 0.34f, ashInner, _scale_px(1.1f, 0.8f));

        // Diagonal crack / dormancy strike across the seal
        Vector2 slash = new(radius * 0.86f, -radius * 0.86f);
        DrawLine(
            center - slash,
            center + slash,
            new Color(0.03f, 0.03f, 0.03f, 0.62f),
            _scale_px(3.2f, 1.8f),
            true
        );
        DrawLine(
            center - slash,
            center + slash,
            new Color(0.68f, 0.62f, 0.52f, 0.74f),
            _scale_px(1.5f, 1.0f),
            true
        );
    }

    private void _draw_quest_encounter_marker(
        EncounterAnchorData encounterAnchor,
        Rect2 cellRect,
        Vector2 center,
        bool isSuppressed,
        bool isLair,
        WorldHoverRiskLevel riskLevel
    )
    {
        float alphaScale = isSuppressed ? 0.55f : 1.0f;
        Vector2 sealCenter = isLair ? center + new Vector2(0.0f, -cell_size * 0.08f) : center + new Vector2(0.0f, -cell_size * 0.04f);
        Color questGold = new(0.95f, 0.79f, 0.38f, 0.96f * alphaScale);
        Color riskColor = _get_encounter_risk_ring_color(riskLevel);
        riskColor.A *= alphaScale;

        // Gilded laurel/star outer halo & double gold seal ring
        DrawCircle(sealCenter, cell_size * 0.34f, new Color(0.96f, 0.80f, 0.36f, 0.20f * alphaScale));
        float laurelRadius = cell_size * 0.275f;
        DrawArc(
            sealCenter,
            laurelRadius,
            0.0f,
            Mathf.Tau,
            32,
            questGold,
            _scale_px(2.4f, 1.4f),
            true
        );
        // Subtle laurel ticks along left & right arcs
        float tickLen = _scale_px(3.6f, 2.0f);
        for (int side = -1; side <= 1; side += 2)
        {
            for (int k = -1; k <= 1; k++)
            {
                float angle = (side > 0 ? 0.0f : Mathf.Pi) + k * 0.42f;
                Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
                DrawLine(
                    sealCenter + dir * (laurelRadius - _scale_px(0.5f, 0.3f)),
                    sealCenter + dir * (laurelRadius + tickLen),
                    questGold,
                    _scale_px(1.5f, 1.0f),
                    true
                );
            }
        }

        // Obsidian wax-seal body + CR inner ring
        float sealRadius = cell_size * 0.215f;
        _draw_octagon(
            sealCenter,
            sealRadius,
            new Color(0.07f, 0.045f, 0.045f, 0.96f * alphaScale)
        );
        Color innerColor = encounter_marker_inner_color;
        innerColor.A *= alphaScale;
        DrawCircle(sealCenter, sealRadius * 0.76f, innerColor);
        DrawArc(
            sealCenter,
            sealRadius * 0.82f,
            0.0f,
            Mathf.Tau,
            28,
            riskColor,
            _scale_px(2.2f, 1.3f),
            true
        );

        if (!isSuppressed && riskLevel == WorldHoverRiskLevel.Deadly)
            _draw_deadly_cardinal_thorns(sealCenter, laurelRadius * 0.96f, RiskDeadlyRingColor);

        _draw_star_polygon(sealCenter, cell_size * 0.125f, cell_size * 0.052f, questGold);

        if (isSuppressed)
        {
            Vector2 slash = new(sealRadius * 0.84f, -sealRadius * 0.84f);
            DrawLine(
                sealCenter - slash,
                sealCenter + slash,
                new Color(0.68f, 0.62f, 0.52f, 0.68f),
                _scale_px(1.5f, 1.0f),
                true
            );
        }

        if (isLair)
        {
            _draw_lair_growth_pips(
                new Vector2(sealCenter.X, sealCenter.Y + sealRadius + _scale_px(4.5f, 2.5f)),
                encounterAnchor.growth_stage,
                alphaScale
            );
        }

        Font font = GetThemeDefaultFont();
        if (font == null)
            return;
        string label = string.IsNullOrWhiteSpace(encounterAnchor.display_name)
            ? "任务目标"
            : encounterAnchor.display_name.Trim();
        int fontSize = _scale_font_size(13, 10, 20);
        Vector2 textSize = font.GetStringSize(label, HorizontalAlignment.Left, -1.0f, fontSize);
        var padding = new Vector2(_scale_px(5.0f, 3.0f), _scale_px(2.0f, 1.0f));
        Vector2 bgSize = textSize + padding * 2.0f;
        var bgPos = new Vector2(
            center.X - bgSize.X * 0.5f,
            cellRect.End.Y - bgSize.Y - _scale_px(2.5f, 1.2f)
        );
        var bgRect = new Rect2(bgPos, bgSize);
        DrawRect(
            new Rect2(bgPos + new Vector2(0.0f, _scale_px(1.5f, 0.8f)), bgSize),
            new Color(0.01f, 0.01f, 0.01f, 0.52f * alphaScale)
        );
        DrawRect(bgRect, new Color(0.042f, 0.040f, 0.036f, 0.90f * alphaScale));
        DrawRect(bgRect, questGold, false, 1.0f);
        var textPos = new Vector2(
            bgPos.X + padding.X,
            bgPos.Y + padding.Y + font.GetAscent(fontSize)
        );
        DrawString(
            font,
            textPos,
            label,
            HorizontalAlignment.Left,
            -1.0f,
            fontSize,
            new Color(0.98f, 0.90f, 0.64f, alphaScale)
        );
    }

    private void _draw_star_polygon(
        Vector2 center,
        float outerRadius,
        float innerRadius,
        Color color
    )
    {
        const int pointsCount = 5;
        var vertices = new Vector2[pointsCount * 2];
        for (int index = 0; index < vertices.Length; index++)
        {
            float angle = -Mathf.Pi * 0.5f + index * (Mathf.Pi / pointsCount);
            float radius = index % 2 == 0 ? outerRadius : innerRadius;
            vertices[index] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        DrawColoredPolygon(vertices, color);
    }

    private void _draw_world_event_marker(
        WorldMapEventData worldEvent,
        Vector2 center,
        WorldMapFogStateKind fogState
    )
    {
        bool isExploredAfterimage = fogState == WorldMapFogStateKind.Explored;
        bool isSubmapPortal = worldEvent != null && worldEvent.IsTriggerableSubmapEntry;
        Color goldFill = ApplyEntityFogTint(world_event_marker_fill_color, fogState, 0.55f);
        Color darkOutline = ApplyEntityFogTint(world_event_marker_outline_color, fogState, 0.56f);
        Color coreDark = ApplyEntityFogTint(world_event_marker_center_color, fogState, 0.56f);

        if (isSubmapPortal)
        {
            // Dark-chronicle arcane rift portal seal: octagonal obsidian & gold rune-ring archway
            float outerRadius = cell_size * 0.24f;
            if (!isExploredAfterimage)
            {
                DrawCircle(
                    center,
                    cell_size * 0.35f,
                    new Color(
                        world_event_marker_fill_color.R,
                        world_event_marker_fill_color.G,
                        world_event_marker_fill_color.B,
                        0.15f
                    )
                );
                DrawCircle(
                    center,
                    cell_size * 0.26f,
                    new Color(
                        world_event_marker_fill_color.R,
                        world_event_marker_fill_color.G,
                        world_event_marker_fill_color.B,
                        0.22f
                    )
                );
            }

            _draw_octagon(
                center + new Vector2(0.0f, _scale_px(2.0f, 1.0f)),
                outerRadius + _scale_px(1.5f, 0.8f),
                ApplyEntityFogTint(new Color(0.01f, 0.01f, 0.01f, 0.54f), fogState, 0.42f)
            );
            _draw_octagon(center, outerRadius, coreDark);
            _draw_octagon_outline(center, outerRadius, darkOutline, _scale_px(3.2f, 1.8f));
            _draw_octagon_outline(center, outerRadius, goldFill, _scale_px(1.7f, 1.0f));
            DrawArc(
                center,
                outerRadius * 0.78f,
                0.0f,
                Mathf.Tau,
                28,
                ApplyEntityFogTint(
                    new Color(
                        world_event_marker_fill_color.R,
                        world_event_marker_fill_color.G,
                        world_event_marker_fill_color.B,
                        0.68f
                    ),
                    fogState,
                    0.50f
                ),
                _scale_px(1.1f, 0.8f),
                true
            );

            // 4 cardinal rune ticks on the octagon rim
            float tickR = _scale_px(2.4f, 1.3f);
            _draw_diamond(center + new Vector2(0.0f, -outerRadius), tickR, goldFill);
            _draw_diamond(center + new Vector2(0.0f, outerRadius), tickR, goldFill);
            _draw_diamond(center + new Vector2(outerRadius, 0.0f), tickR, goldFill);
            _draw_diamond(center + new Vector2(-outerRadius, 0.0f), tickR, goldFill);

            // Pointed Gothic archway + glowing amber vortex core
            float archW = outerRadius * 0.44f;
            float archTop = -outerRadius * 0.56f;
            float archMid = -outerRadius * 0.14f;
            float archBot = outerRadius * 0.48f;
            Vector2[] archway =
            {
                center + new Vector2(-archW, archBot),
                center + new Vector2(-archW, archMid),
                center + new Vector2(0.0f, archTop),
                center + new Vector2(archW, archMid),
                center + new Vector2(archW, archBot),
            };
            DrawPolyline(archway, goldFill, _scale_px(1.8f, 1.1f), true);

            Color vortexOuter = ApplyEntityFogTint(
                new Color(0.98f, 0.76f, 0.28f, 0.90f),
                fogState,
                0.50f
            );
            Color vortexBright = ApplyEntityFogTint(
                new Color(1.0f, 0.92f, 0.66f, 0.96f),
                fogState,
                0.50f
            );
            Vector2 vortexCenter = center + new Vector2(0.0f, outerRadius * 0.06f);
            _draw_diamond(vortexCenter, outerRadius * 0.30f, vortexOuter);
            _draw_diamond(vortexCenter, outerRadius * 0.16f, vortexBright);
            DrawCircle(vortexCenter, outerRadius * 0.07f, coreDark);
            return;
        }

        // General world event: gilded compass-scroll wax seal
        float radius = cell_size * 0.205f;
        if (!isExploredAfterimage)
        {
            DrawCircle(
                center,
                cell_size * 0.28f,
                new Color(
                    world_event_marker_fill_color.R,
                    world_event_marker_fill_color.G,
                    world_event_marker_fill_color.B,
                    0.16f
                )
            );
        }
        DrawCircle(
            center + new Vector2(0.0f, _scale_px(1.8f, 0.9f)),
            radius + _scale_px(1.4f, 0.7f),
            ApplyEntityFogTint(new Color(0.01f, 0.01f, 0.01f, 0.50f), fogState, 0.40f)
        );
        _draw_octagon(center, radius, goldFill);
        _draw_octagon_outline(center, radius, darkOutline, _scale_px(1.8f, 1.1f));
        DrawArc(center, radius * 0.72f, 0.0f, Mathf.Tau, 24, darkOutline, _scale_px(1.1f, 0.8f), true);

        // 4-point compass rose star inside seal
        float starOuter = radius * 0.68f;
        float starInner = radius * 0.24f;
        Vector2[] compass =
        {
            center + new Vector2(0.0f, -starOuter),
            center + new Vector2(starInner, -starInner),
            center + new Vector2(starOuter, 0.0f),
            center + new Vector2(starInner, starInner),
            center + new Vector2(0.0f, starOuter),
            center + new Vector2(-starInner, starInner),
            center + new Vector2(-starOuter, 0.0f),
            center + new Vector2(-starInner, -starInner),
        };
        DrawColoredPolygon(compass, coreDark);
        _draw_diamond(center, radius * 0.22f, goldFill);
    }

    private void _draw_resource_marker(
        WorldMapResourceNodeData resourceNode,
        Rect2 cellRect,
        WorldMapFogStateKind fogState
    )
    {
        bool isExploredAfterimage = fogState == WorldMapFogStateKind.Explored;
        var spriteCenter = new Vector2(
            cellRect.GetCenter().X,
            cellRect.Position.Y + cell_size * 0.40f
        );
        _get_resource_accent_colors(
            resourceNode.NodeKind,
            out Color glowInner,
            out Color glowOuter,
            out Color accentColor
        );

        if (!isExploredAfterimage)
        {
            // Soft, luminous type-tinted ground glow beneath live visible landmark sprite
            DrawCircle(spriteCenter, cell_size * 0.44f, glowOuter);
            DrawCircle(spriteCenter, cell_size * 0.34f, glowInner);
            DrawCircle(
                spriteCenter + new Vector2(0.0f, _scale_px(2.5f, 1.2f)),
                cell_size * 0.33f,
                new Color(0.015f, 0.015f, 0.015f, 0.30f)
            );
            _draw_corner_brackets(
                cellRect.Grow(-_scale_px(3.0f, 1.5f)),
                _scale_px(8.0f, 4.0f),
                _scale_px(1.5f, 1.0f),
                new Color(accentColor.R, accentColor.G, accentColor.B, 0.62f)
            );
        }
        else
        {
            // Explored sepia afterimage: suppress bright ground bloom; show faint ghost ring & muted ticks
            DrawArc(
                spriteCenter,
                cell_size * 0.28f,
                0.0f,
                Mathf.Tau,
                24,
                ApplyExploredAfterimageTint(accentColor, 0.34f),
                _scale_px(1.1f, 0.8f),
                true
            );
            _draw_corner_brackets(
                cellRect.Grow(-_scale_px(3.5f, 1.8f)),
                _scale_px(6.5f, 3.2f),
                _scale_px(1.1f, 0.8f),
                ApplyExploredAfterimageTint(accentColor, 0.34f)
            );
        }

        Texture2D texture = _get_resource_texture(resourceNode.NodeKind);
        if (texture != null)
        {
            float iconSize = cell_size * 0.76f;
            var iconRect = new Rect2(
                spriteCenter - new Vector2(iconSize * 0.5f, iconSize * 0.5f),
                new Vector2(iconSize, iconSize)
            );
            Color modulate = isExploredAfterimage
                ? ExploredAfterimageTextureModulate
                : Colors.White;
            DrawTextureRect(texture, iconRect, false, modulate);
        }
        else
        {
            _draw_resource_marker_fallback(resourceNode, spriteCenter, fogState);
        }

        float plaqueTopY = _draw_resource_label(resourceNode, cellRect, accentColor, fogState);
        _draw_resource_charge_pips(resourceNode, cellRect, plaqueTopY, accentColor, fogState);
    }

    private void _draw_resource_charge_pips(
        WorldMapResourceNodeData resourceNode,
        Rect2 cellRect,
        float plaqueTopY,
        Color accentColor,
        WorldMapFogStateKind fogState
    )
    {
        int maxCharges = Math.Clamp(resourceNode.MaxCharges, 0, 8);
        if (maxCharges <= 0)
            return;
        int remaining = Math.Clamp(resourceNode.RemainingCharges, 0, maxCharges);
        bool isExploredAfterimage = fogState == WorldMapFogStateKind.Explored;

        float pipRadius = _scale_px(3.2f, 1.9f);
        float pipSpacing = _scale_px(8.4f, 4.8f);
        float totalSpan = (maxCharges - 1) * pipSpacing;
        float centerX = cellRect.GetCenter().X;
        float centerY = plaqueTopY - pipRadius - _scale_px(3.8f, 2.2f);

        // Compact dark translucent backing strip behind the pips
        float padX = _scale_px(5.0f, 2.8f);
        float padY = _scale_px(2.0f, 1.2f);
        var stripRect = new Rect2(
            centerX - totalSpan * 0.5f - pipRadius - padX,
            centerY - pipRadius - padY,
            totalSpan + (pipRadius + padX) * 2.0f,
            (pipRadius + padY) * 2.0f
        );
        DrawRect(
            stripRect,
            isExploredAfterimage
                ? new Color(0.035f, 0.032f, 0.028f, 0.50f)
                : new Color(0.025f, 0.030f, 0.038f, 0.84f)
        );
        DrawRect(
            stripRect,
            isExploredAfterimage
                ? ApplyExploredAfterimageTint(accentColor, 0.34f)
                : new Color(accentColor.R, accentColor.G, accentColor.B, 0.45f),
            false,
            _scale_px(1.0f, 0.7f)
        );

        Color filledColor = isExploredAfterimage
            ? ApplyExploredAfterimageTint(accentColor, 0.54f)
            : accentColor;
        Color filledSpec = isExploredAfterimage
            ? ApplyExploredAfterimageTint(new Color(0.96f, 0.94f, 0.86f, 0.80f), 0.50f)
            : new Color(0.99f, 0.98f, 0.92f, 0.94f);
        Color emptyFill = isExploredAfterimage
            ? new Color(0.07f, 0.06f, 0.05f, 0.46f)
            : new Color(0.06f, 0.06f, 0.07f, 0.86f);
        Color emptyRim = isExploredAfterimage
            ? ApplyExploredAfterimageTint(accentColor, 0.32f)
            : new Color(0.46f, 0.44f, 0.40f, 0.72f);

        float startX = centerX - totalSpan * 0.5f;
        for (int i = 0; i < maxCharges; i++)
        {
            Vector2 pipCenter = new(startX + i * pipSpacing, centerY);
            if (i < remaining)
            {
                _draw_diamond(pipCenter, pipRadius, filledColor);
                _draw_diamond(pipCenter, pipRadius * 0.42f, filledSpec);
            }
            else
            {
                _draw_diamond(pipCenter, pipRadius * 0.92f, emptyFill);
                _draw_diamond_outline(pipCenter, pipRadius * 0.92f, emptyRim, _scale_px(1.0f, 0.7f));
            }
        }
    }

    private static void _get_resource_accent_colors(
        string nodeKind,
        out Color glowInner,
        out Color glowOuter,
        out Color accentColor
    )
    {
        switch (nodeKind)
        {
            case WorldMapResourceNodeData.KindFarm:
                glowInner = new Color(0.90f, 0.74f, 0.30f, 0.24f);
                glowOuter = new Color(0.90f, 0.74f, 0.30f, 0.10f);
                accentColor = new Color(0.86f, 0.73f, 0.38f, 1.0f);
                return;
            case WorldMapResourceNodeData.KindHerbGarden:
                glowInner = new Color(0.32f, 0.78f, 0.52f, 0.24f);
                glowOuter = new Color(0.32f, 0.78f, 0.52f, 0.10f);
                accentColor = new Color(0.36f, 0.78f, 0.55f, 1.0f);
                return;
            default:
                glowInner = new Color(0.64f, 0.72f, 0.82f, 0.22f);
                glowOuter = new Color(0.64f, 0.72f, 0.82f, 0.09f);
                accentColor = new Color(0.66f, 0.73f, 0.82f, 1.0f);
                return;
        }
    }

    private Texture2D _get_resource_texture(string nodeKind) =>
        nodeKind switch
        {
            WorldMapResourceNodeData.KindFarm => farm_resource_texture,
            WorldMapResourceNodeData.KindHerbGarden => herb_resource_texture,
            WorldMapResourceNodeData.KindMine => mine_resource_texture,
            _ => null,
        };

    private float _draw_resource_label(
        WorldMapResourceNodeData resourceNode,
        Rect2 cellRect,
        Color accentColor,
        WorldMapFogStateKind fogState
    )
    {
        Font font = GetThemeDefaultFont();
        if (font == null)
            return cellRect.End.Y - _scale_px(18.0f, 10.0f);

        bool isExploredAfterimage = fogState == WorldMapFogStateKind.Explored;
        int fontSize = _scale_font_size(13, 10, 20);
        string label = string.IsNullOrEmpty(resourceNode.DisplayName)
            ? "采集点"
            : resourceNode.DisplayName;
        Vector2 textSize = font.GetStringSize(
            label,
            HorizontalAlignment.Left,
            -1.0f,
            fontSize
        );
        float diamondRadius = _scale_px(3.0f, 1.7f);
        float diamondGap = _scale_px(4.8f, 2.4f);
        float padLeft = _scale_px(6.0f, 3.0f);
        float padRight = _scale_px(7.0f, 3.5f);
        float padY = _scale_px(2.0f, 1.0f);
        float bgWidth = padLeft + diamondRadius * 2.0f + diamondGap + textSize.X + padRight;
        float bgHeight = textSize.Y + padY * 2.0f;
        var bgPos = new Vector2(
            cellRect.GetCenter().X - bgWidth * 0.5f,
            cellRect.End.Y - bgHeight - _scale_px(2.0f, 1.0f)
        );
        var bgRect = new Rect2(bgPos, new Vector2(bgWidth, bgHeight));

        if (!isExploredAfterimage)
        {
            DrawRect(
                new Rect2(bgPos + new Vector2(0.0f, _scale_px(1.5f, 0.8f)), bgRect.Size),
                new Color(0.01f, 0.01f, 0.01f, 0.54f)
            );
        }
        DrawRect(
            bgRect,
            isExploredAfterimage
                ? new Color(0.045f, 0.040f, 0.034f, 0.58f)
                : new Color(0.032f, 0.038f, 0.046f, 0.92f)
        );
        DrawRect(
            bgRect,
            isExploredAfterimage
                ? ApplyExploredAfterimageTint(accentColor, 0.46f)
                : new Color(accentColor.R, accentColor.G, accentColor.B, 0.82f),
            false,
            _scale_px(1.2f, 1.0f)
        );

        var diamondCenter = new Vector2(
            bgPos.X + padLeft + diamondRadius,
            bgRect.GetCenter().Y
        );
        _draw_diamond(
            diamondCenter,
            diamondRadius,
            ApplyEntityFogTint(accentColor, fogState, 0.52f)
        );

        var textPos = new Vector2(
            bgPos.X + padLeft + diamondRadius * 2.0f + diamondGap,
            bgPos.Y + padY + font.GetAscent(fontSize)
        );
        DrawString(
            font,
            textPos,
            label,
            HorizontalAlignment.Left,
            -1.0f,
            fontSize,
            ApplyEntityFogTint(new Color(0.98f, 0.95f, 0.87f, 1.0f), fogState, 0.58f)
        );
        return bgPos.Y;
    }

    private void _draw_resource_marker_fallback(
        WorldMapResourceNodeData resourceNode,
        Vector2 center,
        WorldMapFogStateKind fogState
    )
    {
        float radius = cell_size * 0.17f;
        Color outlineColor = ApplyEntityFogTint(resource_marker_outline_color, fogState, 0.54f);
        Color stampBack = ApplyEntityFogTint(new Color(0.055f, 0.052f, 0.048f, 0.92f), fogState, 0.52f);
        _draw_octagon(center, radius * 1.18f, stampBack);
        _draw_octagon_outline(center, radius * 1.18f, outlineColor, _scale_px(1.6f, 1.0f));

        if (resourceNode.NodeKind == WorldMapResourceNodeData.KindFarm)
        {
            Rect2 body = new(center - Vector2.One * radius * 0.78f, Vector2.One * radius * 1.56f);
            DrawRect(body, ApplyEntityFogTint(farm_resource_marker_color, fogState, 0.54f));
            DrawRect(body, outlineColor, false, _scale_px(1.6f, 1.0f));
            DrawLine(
                new Vector2(body.Position.X, center.Y),
                new Vector2(body.End.X, center.Y),
                outlineColor,
                1.0f
            );
            DrawLine(
                new Vector2(center.X, body.Position.Y),
                new Vector2(center.X, body.End.Y),
                outlineColor,
                1.0f
            );
            return;
        }

        if (resourceNode.NodeKind == WorldMapResourceNodeData.KindHerbGarden)
        {
            DrawCircle(center, radius * 0.82f, ApplyEntityFogTint(herb_resource_marker_color, fogState, 0.54f));
            DrawArc(center, radius * 0.82f, 0.0f, Mathf.Tau, 24, outlineColor, _scale_px(1.6f, 1.0f), true);
            DrawCircle(
                center + new Vector2(-radius * 0.24f, -radius * 0.14f),
                radius * 0.26f,
                ApplyEntityFogTint(new Color(0.92f, 0.94f, 0.86f, 0.92f), fogState, 0.54f)
            );
            DrawCircle(
                center + new Vector2(radius * 0.22f, radius * 0.10f),
                radius * 0.22f,
                ApplyEntityFogTint(new Color(0.12f, 0.42f, 0.26f, 0.90f), fogState, 0.54f)
            );
            return;
        }

        _draw_diamond(center, radius * 0.88f, ApplyEntityFogTint(mine_resource_marker_color, fogState, 0.54f));
        _draw_diamond_outline(center, radius * 0.88f, outlineColor, _scale_px(1.6f, 1.0f));
    }

    private void _draw_player(Vector2 cameraOrigin)
    {
        if (!_playerVisibleOnMap || !_is_coord_visible_in_viewport(_playerCoord, cameraOrigin))
            return;
        Vector2 settlementOffset = _is_coord_inside_any_settlement(_playerCoord)
            ? new Vector2(0.0f, -cell_size * 0.04f)
            : new Vector2(0.0f, -cell_size * 0.05f);
        Vector2 center = _get_cell_rect_for_origin(_playerCoord, cameraOrigin).GetCenter() + settlementOffset;
        if (player_texture != null)
        {
            Rect2 drawRect = _get_player_draw_rect_for_origin(_playerCoord, cameraOrigin, settlementOffset);
            if (drawRect.Size.X > 0.0f && drawRect.Size.Y > 0.0f)
            {
                Vector2 footCenter = drawRect.GetCenter() + new Vector2(0.0f, drawRect.Size.Y * 0.40f);
                Vector2 auraCenter = drawRect.GetCenter() + new Vector2(0.0f, drawRect.Size.Y * 0.08f);
                _draw_player_underfoot_ring(auraCenter, footCenter);
                DrawTextureRect(player_texture, drawRect, false);
                return;
            }
        }

        _draw_player_underfoot_ring(center, center + new Vector2(0.0f, cell_size * 0.24f));
        Vector2[] points =
        {
            center + new Vector2(0, -cell_size * 0.26f),
            center + new Vector2(cell_size * 0.18f, 0),
            center + new Vector2(0, cell_size * 0.26f),
            center + new Vector2(-cell_size * 0.18f, 0),
        };
        DrawColoredPolygon(points, new Color(0.97f, 0.89f, 0.39f, 1.0f));
        Vector2[] outline = { points[0], points[1], points[2], points[3], points[0] };
        DrawPolyline(outline, new Color(0.18f, 0.12f, 0.02f, 1.0f), 2.0f);
    }

    private void _draw_player_underfoot_ring(Vector2 auraCenter, Vector2 footCenter)
    {
        // 3 soft concentric warm-gold radial aura circles to separate dark armor from scorched earth
        DrawCircle(auraCenter, cell_size * 0.48f, new Color(0.92f, 0.76f, 0.40f, 0.08f));
        DrawCircle(auraCenter, cell_size * 0.36f, new Color(0.94f, 0.78f, 0.42f, 0.14f));
        DrawCircle(auraCenter, cell_size * 0.24f, new Color(0.96f, 0.82f, 0.48f, 0.20f));

        // Soft elliptical contact shadow under boots
        _draw_filled_ellipse(
            footCenter + new Vector2(0.0f, _scale_px(1.5f, 0.8f)),
            cell_size * 0.36f,
            cell_size * 0.145f,
            32,
            new Color(0.015f, 0.012f, 0.010f, 0.44f)
        );
        _draw_filled_ellipse(
            footCenter,
            cell_size * 0.25f,
            cell_size * 0.095f,
            28,
            new Color(0.01f, 0.008f, 0.006f, 0.56f)
        );

        // Antique-gold elliptical pedestal ring + outer subtle halo ellipse
        float mainRx = cell_size * 0.33f;
        float mainRy = cell_size * 0.135f;
        _draw_ellipse_polyline(
            footCenter,
            cell_size * 0.385f,
            cell_size * 0.158f,
            40,
            new Color(0.92f, 0.76f, 0.42f, 0.30f),
            _scale_px(1.2f, 1.0f)
        );
        _draw_ellipse_polyline(
            footCenter,
            mainRx,
            mainRy,
            40,
            new Color(0.92f, 0.76f, 0.42f, 0.85f),
            _scale_px(2.0f, 1.2f)
        );
        _draw_ellipse_polyline(
            footCenter,
            mainRx * 0.78f,
            mainRy * 0.78f,
            36,
            new Color(0.76f, 0.60f, 0.30f, 0.45f),
            _scale_px(1.0f, 0.8f)
        );

        // 4 tiny cardinal diamond ticks at N / S / E / W
        Color cardinalGold = new(0.98f, 0.86f, 0.54f, 0.94f);
        float cardinalRadius = _scale_px(2.8f, 1.6f);
        _draw_diamond(footCenter + new Vector2(0.0f, -mainRy), cardinalRadius, cardinalGold);
        _draw_diamond(footCenter + new Vector2(0.0f, mainRy), cardinalRadius, cardinalGold);
        _draw_diamond(footCenter + new Vector2(mainRx, 0.0f), cardinalRadius, cardinalGold);
        _draw_diamond(footCenter + new Vector2(-mainRx, 0.0f), cardinalRadius, cardinalGold);
    }

    private bool _is_coord_inside_any_settlement(Vector2I coord)
    {
        foreach (WorldMapSettlementRecordData settlement in _worldData.Settlements)
        {
            if (settlement == null)
                continue;
            var footprintSize = new Vector2I(
                Mathf.Max(settlement.FootprintSize.X, 1),
                Mathf.Max(settlement.FootprintSize.Y, 1)
            );
            if (new Rect2I(settlement.Origin, footprintSize).HasPoint(coord))
                return true;
        }
        return false;
    }

    private void _draw_preview_path(Vector2 cameraOrigin)
    {
        if (_previewPathCoords.Count == 0)
            return;

        int startIndex = _previewPathCoords[0] == _playerCoord ? 1 : 0;
        int stepCount = _previewPathCoords.Count - startIndex;
        if (stepCount <= 0)
            return;

        Color shadowColor = _previewPathIsActiveWalk
            ? new Color(0.03f, 0.02f, 0.01f, 0.55f)
            : new Color(0.03f, 0.02f, 0.01f, 0.40f);
        Color dashColor = _previewPathIsActiveWalk
            ? new Color(0.98f, 0.84f, 0.44f, 0.94f)
            : new Color(0.90f, 0.76f, 0.42f, 0.68f);
        Color waypointColor = _previewPathIsActiveWalk
            ? new Color(0.99f, 0.89f, 0.56f, 0.96f)
            : new Color(0.92f, 0.78f, 0.46f, 0.74f);
        Color targetRingColor = _previewPathIsActiveWalk
            ? new Color(0.99f, 0.86f, 0.46f, 0.98f)
            : new Color(0.94f, 0.80f, 0.46f, 0.84f);

        float dashLength = _scale_px(9.0f, 5.0f);
        float gapLength = _scale_px(6.0f, 3.5f);
        float lineWidth = _scale_px(_previewPathIsActiveWalk ? 3.0f : 2.4f, 1.5f);
        float shadowWidth = lineWidth + _scale_px(1.8f, 1.0f);

        Vector2I prevCoord = _playerCoord;
        Vector2 prevCenter = _get_cell_rect_for_origin(prevCoord, cameraOrigin).GetCenter();

        for (int i = startIndex; i < _previewPathCoords.Count; i++)
        {
            Vector2I nextCoord = _previewPathCoords[i];
            Vector2 nextCenter = _get_cell_rect_for_origin(nextCoord, cameraOrigin).GetCenter();
            _draw_dashed_line(prevCenter, nextCenter, shadowColor, shadowWidth, dashLength, gapLength);
            _draw_dashed_line(prevCenter, nextCenter, dashColor, lineWidth, dashLength, gapLength);
            prevCoord = nextCoord;
            prevCenter = nextCenter;
        }

        // Intermediate waypoint dots (larger at directional turns)
        for (int i = startIndex; i < _previewPathCoords.Count - 1; i++)
        {
            Vector2I curr = _previewPathCoords[i];
            Vector2I prev = i == startIndex ? _playerCoord : _previewPathCoords[i - 1];
            Vector2I next = _previewPathCoords[i + 1];
            bool isTurn = (curr - prev) != (next - curr);
            float dotRadius = _scale_px(isTurn ? 3.6f : 2.4f, isTurn ? 2.2f : 1.5f);
            Vector2 dotCenter = _get_cell_rect_for_origin(curr, cameraOrigin).GetCenter();
            DrawCircle(dotCenter, dotRadius + _scale_px(1.2f, 0.8f), shadowColor);
            DrawCircle(dotCenter, dotRadius, waypointColor);
        }

        // Final target diamond ring
        Vector2I targetCoord = _previewPathCoords[^1];
        Rect2 targetCellRect = _get_cell_rect_for_origin(targetCoord, cameraOrigin);
        Vector2 targetCenter = targetCellRect.GetCenter();
        float ringRadius = cell_size * 0.22f;
        _draw_diamond_outline(
            targetCenter,
            ringRadius,
            shadowColor,
            _scale_px(4.0f, 2.2f)
        );
        _draw_diamond_outline(
            targetCenter,
            ringRadius,
            targetRingColor,
            _scale_px(2.2f, 1.4f)
        );
        _draw_diamond(targetCenter, cell_size * 0.06f, targetRingColor);

        // Compact Chronicle step-count badge near destination
        Font font = GetThemeDefaultFont();
        if (font == null)
            return;

        string stepLabel = $"{stepCount} 步";
        int fontSize = _scale_font_size(13, 10, 18);
        Vector2 textSize = font.GetStringSize(stepLabel, HorizontalAlignment.Left, -1.0f, fontSize);
        var pad = new Vector2(_scale_px(7.0f, 4.0f), _scale_px(2.5f, 1.5f));
        Vector2 badgeSize = textSize + pad * 2.0f;
        float badgeX = targetCenter.X - badgeSize.X * 0.5f;
        float badgeY = targetCellRect.Position.Y - badgeSize.Y - _scale_px(4.0f, 2.0f);
        Rect2 safeRect = _get_safe_viewport_rect();
        if (safeRect.Size.Y > 0.0f && badgeY < safeRect.Position.Y + 4.0f)
            badgeY = targetCenter.Y + ringRadius + _scale_px(5.0f, 3.0f);
        var badgeRect = new Rect2(new Vector2(badgeX, badgeY), badgeSize);

        DrawRect(
            new Rect2(badgeRect.Position + new Vector2(0.0f, _scale_px(1.5f, 1.0f)), badgeRect.Size),
            new Color(0.01f, 0.01f, 0.01f, 0.54f)
        );
        DrawRect(badgeRect, new Color(0.036f, 0.043f, 0.054f, 0.94f));
        DrawRect(badgeRect, targetRingColor, false, _scale_px(1.3f, 1.0f));
        var textPos = new Vector2(
            badgeRect.Position.X + pad.X,
            badgeRect.Position.Y + pad.Y + font.GetAscent(fontSize)
        );
        DrawString(
            font,
            textPos,
            stepLabel,
            HorizontalAlignment.Left,
            -1.0f,
            fontSize,
            _previewPathIsActiveWalk
                ? new Color(0.99f, 0.92f, 0.66f, 1.0f)
                : PlaqueTextColor
        );
    }

    private void _draw_dashed_line(
        Vector2 from,
        Vector2 to,
        Color color,
        float width,
        float dashLength,
        float gapLength
    )
    {
        Vector2 delta = to - from;
        float totalLength = delta.Length();
        if (totalLength <= 0.5f)
            return;
        Vector2 dir = delta / totalLength;
        float step = Mathf.Max(dashLength + gapLength, 1.0f);
        for (float dist = 0.0f; dist < totalLength; dist += step)
        {
            float segEnd = Mathf.Min(dist + dashLength, totalLength);
            DrawLine(from + dir * dist, from + dir * segEnd, color, width, true);
        }
    }

    private void _draw_selection(Vector2 cameraOrigin)
    {
        if (
            _hoveredCoord.HasValue
            && _is_coord_visible_in_viewport(_hoveredCoord.Value, cameraOrigin)
        )
        {
            Rect2 cellRect = _get_cell_rect_for_origin(_hoveredCoord.Value, cameraOrigin);
            Rect2 hoverRect = cellRect.Grow(-_scale_px(2.0f, 1.0f));
            DrawRect(hoverRect, HoverFillColor);
            DrawRect(hoverRect, HoverBorderColor, false, _scale_px(1.4f, 1.0f));
            _draw_corner_brackets(
                hoverRect.Grow(-_scale_px(1.5f, 1.0f)),
                _scale_px(9.0f, 4.5f),
                _scale_px(1.5f, 1.0f),
                HoverCornerTickColor
            );
        }
        if (
            _selectedCoord != _playerCoord
            && _is_coord_visible_in_viewport(_selectedCoord, cameraOrigin)
        )
        {
            Rect2 cellRect = _get_cell_rect_for_origin(_selectedCoord, cameraOrigin);
            Rect2 outerRect = cellRect.Grow(-_scale_px(2.5f, 1.2f));
            Rect2 innerRect = cellRect.Grow(-_scale_px(6.5f, 3.2f));
            DrawRect(
                outerRect,
                new Color(
                    selection_outline_color.R,
                    selection_outline_color.G,
                    selection_outline_color.B,
                    0.07f
                )
            );
            _draw_corner_brackets(
                outerRect,
                _scale_px(14.0f, 7.0f),
                _scale_px(2.2f, 1.2f),
                selection_outline_color
            );
            _draw_corner_brackets(
                innerRect,
                _scale_px(7.0f, 3.5f),
                _scale_px(1.2f, 1.0f),
                new Color(0.76f, 0.62f, 0.34f, 0.58f)
            );
        }
        if (
            _focusHighlightCoord.HasValue
            && _focusHighlightCoord.Value != _playerCoord
            && _is_coord_visible_in_viewport(_focusHighlightCoord.Value, cameraOrigin)
        )
        {
            Rect2 cellRect = _get_cell_rect_for_origin(_focusHighlightCoord.Value, cameraOrigin);
            Rect2 outerRect = cellRect.Grow(-_scale_px(2.0f, 1.0f));
            Rect2 innerRect = cellRect.Grow(-_scale_px(6.0f, 3.0f));
            DrawRect(outerRect, new Color(0.92f, 0.76f, 0.36f, 0.09f));
            _draw_corner_brackets(
                outerRect,
                _scale_px(16.0f, 8.0f),
                _scale_px(2.5f, 1.4f),
                new Color(0.96f, 0.82f, 0.44f, 0.96f)
            );
            _draw_corner_brackets(
                innerRect,
                _scale_px(9.0f, 4.5f),
                _scale_px(1.4f, 1.0f),
                new Color(0.98f, 0.90f, 0.62f, 0.74f)
            );
            _draw_corner_diamonds(
                outerRect,
                _scale_px(3.0f, 1.8f),
                new Color(0.98f, 0.86f, 0.50f, 0.95f)
            );
        }
    }

    private void _draw_offscreen_quest_arrow(
        WorldMapRenderSnapshot snapshot,
        Vector2 cameraOrigin
    )
    {
        if (
            !snapshot.TrackedQuestTargetCoord.HasValue
            || _gridSystem == null
            || Size.X <= 0.0f
            || Size.Y <= 0.0f
        )
        {
            _lastQuestArrowRect = null;
            return;
        }

        Vector2I targetCoord = snapshot.TrackedQuestTargetCoord.Value;
        if (!snapshot.IsInsideWorld(targetCoord) || IsCoordVisibleInSafeViewport(targetCoord))
        {
            _lastQuestArrowRect = null;
            return;
        }

        Rect2 safeRect = _get_safe_viewport_rect();
        if (safeRect.Size.X < 80.0f || safeRect.Size.Y < 60.0f)
        {
            _lastQuestArrowRect = null;
            return;
        }

        Vector2 safeCenter = safeRect.Position + safeRect.Size * 0.5f;
        Vector2 targetScreenPos =
            (ToVector2(targetCoord) + Vector2.One * 0.5f - cameraOrigin) * Mathf.Max(cell_size, 1);
        Vector2 toTarget = targetScreenPos - safeCenter;
        if (toTarget.LengthSquared() < 0.001f)
        {
            _lastQuestArrowRect = null;
            return;
        }
        Vector2 dir = toTarget.Normalized();

        int manhattanDist =
            Math.Abs(targetCoord.X - snapshot.PlayerCoord.X)
            + Math.Abs(targetCoord.Y - snapshot.PlayerCoord.Y);
        bool isClaimable = snapshot.TrackedQuestClaimable;
        string prefix = isClaimable ? "待交" : "任务";
        string badgeText = $"{prefix} · {manhattanDist}步";
        const int fontSize = 13;
        Font font = GetThemeDefaultFont();
        Vector2 textSize =
            font != null
                ? font.GetStringSize(badgeText, HorizontalAlignment.Left, -1.0f, fontSize)
                : new Vector2(72.0f, 16.0f);

        const float padLeft = 10.0f;
        const float padRight = 11.0f;
        const float medallionRadius = 9.0f;
        const float medallionGap = 7.0f;
        float pillWidth = padLeft + medallionRadius * 2.0f + medallionGap + textSize.X + padRight;
        float pillHeight = Mathf.Max(textSize.Y + 12.0f, 30.0f);

        const float edgeMargin = 28.0f;
        float minCenterX = safeRect.Position.X + edgeMargin + pillWidth * 0.5f;
        float maxCenterX = safeRect.End.X - edgeMargin - pillWidth * 0.5f;
        float minCenterY = safeRect.Position.Y + edgeMargin + pillHeight * 0.5f;
        float maxCenterY = safeRect.End.Y - edgeMargin - pillHeight * 0.5f;

        if (minCenterX > maxCenterX)
        {
            minCenterX = safeCenter.X;
            maxCenterX = safeCenter.X;
        }
        if (minCenterY > maxCenterY)
        {
            minCenterY = safeCenter.Y;
            maxCenterY = safeCenter.Y;
        }

        Vector2 boxCenter = new(
            (minCenterX + maxCenterX) * 0.5f,
            (minCenterY + maxCenterY) * 0.5f
        );
        float halfW = Mathf.Max((maxCenterX - minCenterX) * 0.5f, 0.0f);
        float halfH = Mathf.Max((maxCenterY - minCenterY) * 0.5f, 0.0f);

        float tx = Mathf.Abs(dir.X) > 0.0001f ? halfW / Mathf.Abs(dir.X) : float.MaxValue;
        float ty = Mathf.Abs(dir.Y) > 0.0001f ? halfH / Mathf.Abs(dir.Y) : float.MaxValue;
        float t = Mathf.Min(tx, ty);
        Vector2 pillCenter = t < float.MaxValue * 0.5f ? boxCenter + dir * t : boxCenter;
        pillCenter.X = Mathf.Clamp(pillCenter.X, minCenterX, maxCenterX);
        pillCenter.Y = Mathf.Clamp(pillCenter.Y, minCenterY, maxCenterY);

        var pillRect = new Rect2(
            pillCenter - new Vector2(pillWidth * 0.5f, pillHeight * 0.5f),
            new Vector2(pillWidth, pillHeight)
        );
        if (
            _questToastExclusionRect.HasValue
            && pillRect.Intersects(_questToastExclusionRect.Value.Grow(8.0f))
        )
        {
            float duckedY = Mathf.Clamp(
                _questToastExclusionRect.Value.End.Y + 10.0f,
                minCenterY - pillHeight * 0.5f,
                Mathf.Max(minCenterY - pillHeight * 0.5f, maxCenterY - pillHeight * 0.5f)
            );
            pillRect = new Rect2(new Vector2(pillRect.Position.X, duckedY), pillRect.Size);
            pillCenter = pillRect.GetCenter();
        }
        _lastQuestArrowRect = pillRect;

        bool isHovered = pillRect.HasPoint(_lastMouseLocalPos);
        Color bgColor = new(0.036f, 0.043f, 0.054f, isHovered ? 0.97f : 0.92f);
        Color borderColor = isClaimable
            ? new Color(0.98f, 0.84f, 0.36f, isHovered ? 1.0f : 0.96f)
            : new Color(0.84f, 0.68f, 0.38f, isHovered ? 0.98f : 0.90f);
        Color topHighlight = isClaimable
            ? new Color(1.0f, 0.91f, 0.54f, 1.0f)
            : PlaqueTopHighlightColor;
        Color chevronColor = isClaimable
            ? new Color(0.99f, 0.87f, 0.42f, 1.0f)
            : new Color(0.94f, 0.76f, 0.36f, 0.98f);
        Color textColor = isClaimable
            ? new Color(0.99f, 0.93f, 0.72f, 1.0f)
            : PlaqueTextColor;

        DrawRect(
            new Rect2(pillRect.Position + new Vector2(0.0f, 2.5f), pillRect.Size),
            new Color(0.01f, 0.01f, 0.01f, 0.58f)
        );
        DrawRect(pillRect, bgColor);
        DrawRect(pillRect, borderColor, false, isHovered ? 2.0f : 1.5f);
        DrawLine(
            pillRect.Position,
            new Vector2(pillRect.End.X, pillRect.Position.Y),
            topHighlight,
            1.8f
        );

        Vector2 medallionCenter = new(pillRect.Position.X + padLeft + medallionRadius, pillCenter.Y);
        DrawCircle(medallionCenter, medallionRadius, new Color(0.08f, 0.07f, 0.05f, 0.96f));
        DrawArc(medallionCenter, medallionRadius, 0.0f, Mathf.Tau, 24, borderColor, 1.3f, true);

        Vector2 perp = new(-dir.Y, dir.X);
        Vector2 tip = medallionCenter + dir * 6.4f;
        Vector2 leftWing = medallionCenter - dir * 4.4f + perp * 4.6f;
        Vector2 rightWing = medallionCenter - dir * 4.4f - perp * 4.6f;
        Vector2 notch = medallionCenter - dir * 1.8f;
        DrawColoredPolygon(new[] { tip, leftWing, notch }, chevronColor);
        DrawColoredPolygon(new[] { tip, notch, rightWing }, chevronColor);

        if (font != null)
        {
            float textX = pillRect.Position.X + padLeft + medallionRadius * 2.0f + medallionGap;
            float textY =
                pillCenter.Y + (font.GetAscent(fontSize) - font.GetDescent(fontSize)) * 0.5f;
            DrawString(
                font,
                new Vector2(textX, textY),
                badgeText,
                HorizontalAlignment.Left,
                -1.0f,
                fontSize,
                textColor
            );
        }
    }

    private void _draw_corner_brackets(Rect2 rect, float legLength, float width, Color color)
    {
        float leg = Mathf.Min(legLength, Mathf.Min(rect.Size.X, rect.Size.Y) * 0.4f);
        Vector2 tl = rect.Position;
        Vector2 tr = new(rect.End.X, rect.Position.Y);
        Vector2 br = rect.End;
        Vector2 bl = new(rect.Position.X, rect.End.Y);

        DrawPolyline(
            new[] { tl + new Vector2(0.0f, leg), tl, tl + new Vector2(leg, 0.0f) },
            color,
            width,
            true
        );
        DrawPolyline(
            new[] { tr + new Vector2(-leg, 0.0f), tr, tr + new Vector2(0.0f, leg) },
            color,
            width,
            true
        );
        DrawPolyline(
            new[] { br + new Vector2(0.0f, -leg), br, br + new Vector2(-leg, 0.0f) },
            color,
            width,
            true
        );
        DrawPolyline(
            new[] { bl + new Vector2(leg, 0.0f), bl, bl + new Vector2(0.0f, -leg) },
            color,
            width,
            true
        );
    }

    private void _draw_corner_diamonds(Rect2 rect, float radius, Color color)
    {
        _draw_diamond(rect.Position, radius, color);
        _draw_diamond(new Vector2(rect.End.X, rect.Position.Y), radius, color);
        _draw_diamond(rect.End, radius, color);
        _draw_diamond(new Vector2(rect.Position.X, rect.End.Y), radius, color);
    }

    private void _draw_diamond(Vector2 center, float radius, Color color)
    {
        Vector2[] points =
        {
            center + new Vector2(0.0f, -radius),
            center + new Vector2(radius, 0.0f),
            center + new Vector2(0.0f, radius),
            center + new Vector2(-radius, 0.0f),
        };
        DrawColoredPolygon(points, color);
    }

    private void _draw_diamond_outline(Vector2 center, float radius, Color color, float width)
    {
        Vector2 top = center + new Vector2(0.0f, -radius);
        Vector2[] outline =
        {
            top,
            center + new Vector2(radius, 0.0f),
            center + new Vector2(0.0f, radius),
            center + new Vector2(-radius, 0.0f),
            top,
        };
        DrawPolyline(outline, color, width, true);
    }

    private static Vector2[] _build_heraldic_shield_points(
        Vector2 center,
        float halfWidth,
        float halfHeight
    )
    {
        float topY = center.Y - halfHeight;
        float shoulderY = center.Y - halfHeight * 0.84f;
        float waistY = center.Y + halfHeight * 0.12f;
        float lowerY = center.Y + halfHeight * 0.64f;
        float tipY = center.Y + halfHeight;
        return new[]
        {
            new Vector2(center.X, topY),
            new Vector2(center.X + halfWidth, shoulderY),
            new Vector2(center.X + halfWidth * 0.94f, waistY),
            new Vector2(center.X + halfWidth * 0.58f, lowerY),
            new Vector2(center.X, tipY),
            new Vector2(center.X - halfWidth * 0.58f, lowerY),
            new Vector2(center.X - halfWidth * 0.94f, waistY),
            new Vector2(center.X - halfWidth, shoulderY),
        };
    }

    private void _draw_heraldic_shield(
        Vector2 center,
        float halfWidth,
        float halfHeight,
        Color color
    )
    {
        DrawColoredPolygon(_build_heraldic_shield_points(center, halfWidth, halfHeight), color);
    }

    private void _draw_heraldic_shield_outline(
        Vector2 center,
        float halfWidth,
        float halfHeight,
        Color color,
        float width
    )
    {
        Vector2[] pts = _build_heraldic_shield_points(center, halfWidth, halfHeight);
        var closed = new Vector2[pts.Length + 1];
        Array.Copy(pts, closed, pts.Length);
        closed[pts.Length] = pts[0];
        DrawPolyline(closed, color, width, true);
    }

    private void _draw_octagon(Vector2 center, float radius, Color color)
    {
        var points = new Vector2[8];
        for (int i = 0; i < 8; i++)
        {
            float angle = (Mathf.Pi * 0.125f) + i * (Mathf.Tau / 8.0f);
            points[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        DrawColoredPolygon(points, color);
    }

    private void _draw_octagon_outline(Vector2 center, float radius, Color color, float width)
    {
        var points = new Vector2[9];
        for (int i = 0; i <= 8; i++)
        {
            float angle = (Mathf.Pi * 0.125f) + (i % 8) * (Mathf.Tau / 8.0f);
            points[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        DrawPolyline(points, color, width, true);
    }

    private void _draw_filled_ellipse(
        Vector2 center,
        float rx,
        float ry,
        int segments,
        Color color
    )
    {
        var points = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float angle = i * (Mathf.Tau / segments);
            points[i] = center + new Vector2(Mathf.Cos(angle) * rx, Mathf.Sin(angle) * ry);
        }
        DrawColoredPolygon(points, color);
    }

    private void _draw_ellipse_polyline(
        Vector2 center,
        float rx,
        float ry,
        int segments,
        Color color,
        float width
    )
    {
        var points = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float angle = i * (Mathf.Tau / segments);
            points[i] = center + new Vector2(Mathf.Cos(angle) * rx, Mathf.Sin(angle) * ry);
        }
        DrawPolyline(points, color, width, true);
    }

    private float _get_zoom_scale()
    {
        return Mathf.Max(cell_size, 1) / 96.0f;
    }

    private int _scale_font_size(int baseSize, int minSize = 10, int maxSize = 22)
    {
        return Mathf.Clamp(Mathf.RoundToInt(baseSize * _get_zoom_scale()), minSize, maxSize);
    }

    private float _scale_px(float baseValue, float minValue = 0.0f)
    {
        return Mathf.Max(baseValue * _get_zoom_scale(), minValue);
    }

    private static int _snap_to_zoom_step(int targetCellSize)
    {
        int closest = ZoomCellSizes[0];
        int bestDiff = Math.Abs(targetCellSize - closest);
        for (int i = 1; i < ZoomCellSizes.Length; i++)
        {
            int diff = Math.Abs(targetCellSize - ZoomCellSizes[i]);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                closest = ZoomCellSizes[i];
            }
        }
        return closest;
    }

    private Rect2 _get_safe_viewport_rect()
    {
        if (Size.X <= 0.0f || Size.Y <= 0.0f)
            return new Rect2(Vector2.Zero, Size);
        float left = Mathf.Clamp(_safeInsetLeft, 0.0f, Size.X);
        float right = Mathf.Clamp(_safeInsetRight, 0.0f, Size.X);
        float top = Mathf.Clamp(_safeInsetTop, 0.0f, Size.Y);
        float bottom = Mathf.Clamp(_safeInsetBottom, 0.0f, Size.Y);
        float safeWidth = Size.X - left - right;
        float safeHeight = Size.Y - top - bottom;
        if (safeWidth < 64.0f || safeHeight < 64.0f)
            return new Rect2(Vector2.Zero, Size);
        return new Rect2(new Vector2(left, top), new Vector2(safeWidth, safeHeight));
    }

    private Vector2 _get_safe_viewport_center()
    {
        Rect2 safeRect = _get_safe_viewport_rect();
        if (safeRect.Size.X <= 0.0f || safeRect.Size.Y <= 0.0f)
            return Size * 0.5f;
        return safeRect.Position + safeRect.Size * 0.5f;
    }

    private bool _enter_free_pan_from_current_camera()
    {
        if (_isCameraFreePan)
            return false;
        _freeCameraOriginCells = _get_camera_origin_cells();
        _isCameraFreePan = true;
        return true;
    }

    private bool _pan_by_local_delta(Vector2 localDelta)
    {
        if (_gridSystem == null || localDelta == Vector2.Zero)
            return false;
        float safeCellSize = Mathf.Max(cell_size, 1);
        Vector2 previousOrigin = _freeCameraOriginCells;
        Vector2 nextOrigin = _clamp_camera_origin_cells(
            _freeCameraOriginCells - localDelta / safeCellSize
        );
        _freeCameraOriginCells = nextOrigin;
        if (!nextOrigin.IsEqualApprox(previousOrigin))
        {
            QueueRedraw();
            CameraTransformChanged?.Invoke();
            return true;
        }
        return false;
    }

    private void _update_hover_from_local_pos(Vector2 localPos)
    {
        _lastMouseLocalPos = localPos;
        if (_gridSystem == null || _isMiddleDragging || _isLeftDragging)
        {
            ClearHover();
            return;
        }

        bool arrowHovered =
            _lastQuestArrowRect.HasValue && _lastQuestArrowRect.Value.HasPoint(localPos);
        bool arrowHoverChanged = arrowHovered != _isQuestArrowHovered;
        _isQuestArrowHovered = arrowHovered;

        Vector2I coord = _local_to_cell(localPos);
        if (!_gridSystem.IsCellInsideWorld(coord))
        {
            if (_hoveredCoord.HasValue)
            {
                _hoveredCoord = null;
                QueueRedraw();
                HoverStateChanged?.Invoke(null, localPos);
            }
            else if (arrowHoverChanged)
            {
                QueueRedraw();
            }
            return;
        }

        bool coordChanged = !_hoveredCoord.HasValue || _hoveredCoord.Value != coord;
        _hoveredCoord = coord;
        if (coordChanged || arrowHoverChanged)
            QueueRedraw();
        HoverStateChanged?.Invoke(_hoveredCoord, localPos);
    }

    private Rect2 _get_cell_rect_for_origin(Vector2I coord, Vector2 cameraOrigin)
    {
        return new Rect2((ToVector2(coord) - cameraOrigin) * cell_size, Vector2.One * cell_size);
    }

    private Rect2 _get_player_draw_rect_for_origin(
        Vector2I coord,
        Vector2 cameraOrigin,
        Vector2 offset
    )
    {
        Vector2 center = _get_cell_rect_for_origin(coord, cameraOrigin).GetCenter() + offset;
        float targetHeight = cell_size * 1.06f;
        var drawSize = new Vector2(targetHeight, targetHeight);
        if (player_texture != null)
        {
            Vector2 texSize = player_texture.GetSize();
            if (texSize.X > 0.0f && texSize.Y > 0.0f)
            {
                float aspect = texSize.X / texSize.Y;
                drawSize = new Vector2(targetHeight * aspect, targetHeight);
            }
        }
        return new Rect2(center - drawSize * 0.5f, drawSize);
    }

    private Vector2I _local_to_cell(Vector2 position)
    {
        if (_gridSystem == null)
            return Vector2I.Zero;
        float safeCellSize = Mathf.Max(cell_size, 1);
        Vector2 cameraOrigin = _get_camera_origin_cells();
        return new Vector2I(
            Mathf.FloorToInt(cameraOrigin.X + position.X / safeCellSize),
            Mathf.FloorToInt(cameraOrigin.Y + position.Y / safeCellSize)
        );
    }

    private Vector2 _clamp_camera_origin_cells(Vector2 origin)
    {
        if (_gridSystem == null)
            return Vector2.Zero;
        Vector2 worldSizeCells = ToVector2(_gridSystem.GetWorldSizeCells());
        Vector2 cellSpan = _get_viewport_cell_span();
        return new Vector2(
            Mathf.Clamp(origin.X, 0.0f, Mathf.Max(worldSizeCells.X - cellSpan.X, 0.0f)),
            Mathf.Clamp(origin.Y, 0.0f, Mathf.Max(worldSizeCells.Y - cellSpan.Y, 0.0f))
        );
    }

    private Vector2 _get_camera_origin_cells()
    {
        if (_gridSystem == null)
            return Vector2.Zero;
        if (_isCameraFreePan)
            return _clamp_camera_origin_cells(_freeCameraOriginCells);

        Vector2 cellSpan = _get_viewport_cell_span();
        Vector2 safeCenterCells =
            Size.X > 0.0f && Size.Y > 0.0f
                ? _get_safe_viewport_center() / Mathf.Max(cell_size, 1)
                : cellSpan * 0.5f;
        Vector2I focusCoord = _focusHighlightCoord ?? _playerCoord;
        Vector2 origin = ToVector2(focusCoord) + Vector2.One * 0.5f - safeCenterCells;
        return _clamp_camera_origin_cells(origin);
    }

    private Vector2 _get_viewport_cell_span()
    {
        if (_gridSystem == null)
            return Vector2.One;
        float safeCellSize = Mathf.Max(cell_size, 1);
        Vector2 worldSizeCells = ToVector2(_gridSystem.GetWorldSizeCells());
        var span = new Vector2(
            Mathf.Max(Size.X / safeCellSize, 1.0f),
            Mathf.Max(Size.Y / safeCellSize, 1.0f)
        );
        span.X = Mathf.Min(span.X, Mathf.Max(worldSizeCells.X, 1.0f));
        span.Y = Mathf.Min(span.Y, Mathf.Max(worldSizeCells.Y, 1.0f));
        return span;
    }

    private Rect2I _get_visible_world_rect(Vector2 cameraOrigin)
    {
        if (_gridSystem == null)
            return new Rect2I(Vector2I.Zero, Vector2I.Zero);
        Vector2 cellSpan = _get_viewport_cell_span();
        Vector2I padding = Vector2I.One * viewport_padding_cells;
        var start = new Vector2I(
            Mathf.FloorToInt(cameraOrigin.X) - padding.X,
            Mathf.FloorToInt(cameraOrigin.Y) - padding.Y
        );
        var end = new Vector2I(
            Mathf.CeilToInt(cameraOrigin.X + cellSpan.X) + padding.X,
            Mathf.CeilToInt(cameraOrigin.Y + cellSpan.Y) + padding.Y
        );
        Vector2I worldSizeCells = _gridSystem.GetWorldSizeCells();
        start.X = Mathf.Clamp(start.X, 0, worldSizeCells.X);
        start.Y = Mathf.Clamp(start.Y, 0, worldSizeCells.Y);
        end.X = Mathf.Clamp(end.X, start.X, worldSizeCells.X);
        end.Y = Mathf.Clamp(end.Y, start.Y, worldSizeCells.Y);
        return new Rect2I(start, end - start);
    }

    private bool _is_coord_visible_in_viewport(Vector2I coord, Vector2 cameraOrigin)
    {
        if (_gridSystem == null)
            return false;
        var viewportBounds = new Rect2(cameraOrigin, _get_viewport_cell_span());
        Vector2 cellCenter = ToVector2(coord) + Vector2.One * 0.5f;
        return viewportBounds.HasPoint(cellCenter);
    }

    public Texture2D _get_settlement_texture(int tier)
    {
        if (tier == (int)SettlementTierKind.Village)
            return village_settlement_texture;
        if (tier == (int)SettlementTierKind.Town)
            return town_settlement_texture;
        if (tier == (int)SettlementTierKind.City)
            return city_settlement_texture;
        if (tier == (int)SettlementTierKind.Capital)
            return capital_settlement_texture;
        if (tier == (int)SettlementTierKind.WorldStronghold)
            return world_stronghold_settlement_texture;
        if (tier == (int)SettlementTierKind.Metropolis)
            return metropolis_settlement_texture;
        return null;
    }

    public Color _get_settlement_color(int tier)
    {
        if (tier == (int)SettlementTierKind.Village)
            return village_tier_color;
        if (tier == (int)SettlementTierKind.Town)
            return town_tier_color;
        if (tier == (int)SettlementTierKind.City)
            return city_tier_color;
        if (tier == (int)SettlementTierKind.Capital)
            return capital_tier_color;
        if (tier == (int)SettlementTierKind.WorldStronghold)
            return world_stronghold_tier_color;
        if (tier == (int)SettlementTierKind.Metropolis)
            return metropolis_tier_color;
        return fallback_tier_color;
    }

    private static Vector2 ToVector2(Vector2I value)
    {
        return new Vector2(value.X, value.Y);
    }
}
