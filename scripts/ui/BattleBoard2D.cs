using System;
using System.Collections.Generic;
using Godot;

[GlobalClass]
public partial class BattleBoard2D : Node2D
{
    [Signal]
    public delegate void battle_cell_clickedEventHandler(Vector2I coord);

    [Signal]
    public delegate void battle_cell_right_clickedEventHandler(Vector2I coord);

    [Signal]
    public delegate void battle_cell_hoveredEventHandler(Vector2I coord);

    private const int MIN_RENDER_HEIGHT = BattleBoardRenderProfile.MinimumHeight;
    private const int MAX_RENDER_HEIGHT = BattleBoardRenderProfile.MaximumHeight;
    private const float DEFAULT_CAMERA_ZOOM = 2.0f;
    private const float MIN_CAMERA_ZOOM = 1.25f;
    internal float MinimumCameraZoom { get; set; } = MIN_CAMERA_ZOOM;
    private const float MAX_CAMERA_ZOOM = 4.0f;
    private const float CAMERA_ZOOM_STEP = 0.2f;
    private const float KEYBOARD_CAMERA_PAN_STEP = 96.0f;
    private const float PAN_STEP_VIEWPORT_RATIO = 0.08f;
    private const float PAN_STEP_MIN_PX = 64.0f;
    private const float PAN_STEP_MAX_PX = 240.0f;
    private const float DEFAULT_FALLBACK_VIEWPORT_WIDTH = 1280.0f;
    private const float DEFAULT_FALLBACK_VIEWPORT_HEIGHT = 720.0f;
    private const float DRAG_PAN_THRESHOLD_PX = 6.0f;
    private const float CAMERA_SMOOTH_SPEED = 10.0f;
    private const float CAMERA_SMOOTH_SNAP_EPSILON = 0.5f;
    private static readonly Vector2 FOCUS_VIEWPORT_RATIO = new(0.5f, 0.44f);

    internal event Action CameraPositionChanged;

    private const int MOUSE_BUTTON_LEFT_VALUE = 1;
    private const int MOUSE_BUTTON_RIGHT_VALUE = 2;
    private const int MOUSE_BUTTON_MASK_LEFT_VALUE = (int)MouseButtonMask.Left;
    private const int MOUSE_BUTTON_MASK_RIGHT_VALUE = (int)MouseButtonMask.Right;
    private const int MOUSE_BUTTON_MASK_MIDDLE_VALUE = (int)MouseButtonMask.Middle;

    public TileMapLayer input_layer;
    public List<TileMapLayer> top_layers = new();
    public List<TileMapLayer> edge_drop_east_layers = new();
    public List<TileMapLayer> edge_drop_south_layers = new();
    public List<TileMapLayer> wall_east_layers = new();
    public List<TileMapLayer> wall_south_layers = new();
    public List<TileMapLayer> overlay_layers = new();
    public List<TileMapLayer> marker_layers = new();
    public Node2D prop_layer;
    public Node2D unit_layer;
    public Node2D target_highlight_layer;

    public BattleBoardController _controller = new();
    public BattleBoardRenderProfile _render_profile =
        BattleBoardRenderProfile.ForTerrainProfileId(
            BattleBoardRenderProfile.TERRAIN_PROFILE_DEFAULT()
        );
    public bool _is_bound;
    public BattleBoardRenderSnapshot _pending_snapshot;
    public Vector2I _pending_selected_coord = new(-1, -1);
    public List<Vector2I> _pending_preview_target_coords = new();
    public List<Vector2I> _pending_valid_target_coords = new();
    public List<Vector2I> _pending_effect_preview_coords = new();
    public List<StringName> _pending_coordinated_preview_actor_unit_ids = new();
    public Vector2I _pending_hover_tile_coord = new(-1, -1);
    public List<Vector2I> _pending_movement_path_coords = new();
    public int _pending_movement_path_cost = -1;
    public int _pending_movement_path_remaining = -1;
    public List<Vector2I> _pending_threat_range_coords = new();
    public StringName _pending_target_selection_mode = "single_unit";
    public int _pending_target_min_count = 1;
    public int _pending_target_max_count = 1;
    public Dictionary<Vector2I, string> _pending_target_hit_badges = new();
    public Vector2 _viewport_size = Vector2.Zero;
    public float _camera_zoom = DEFAULT_CAMERA_ZOOM;
    public Rect2 _content_bounds = new();
    public bool _has_content_bounds;
    public bool _camera_initialized;
    public Vector2I _last_focus_coord = new(-9999, -9999);
    private Vector2 _last_focus_anchor;
    public bool _has_manual_zoom_override;
    public bool _is_panning;
    public Vector2 _last_pan_viewport_position = Vector2.Zero;
    private MouseButton _active_pan_button = MouseButton.None;
    private MouseButton _pending_drag_button = MouseButton.None;
    private Vector2 _pending_drag_origin = Vector2.Zero;
    private bool _pending_drag_started_while_busy;
    public Vector2I _hovered_coord = new(-1, -1);
    private bool _has_camera_pan_target;
    private Vector2 _camera_pan_target_position = Vector2.Zero;

    public bool IsCameraSmoothing => _has_camera_pan_target;

    public override void _Ready()
    {
        YSortEnabled = false;
        Scale = Vector2.One * _camera_zoom;
        input_layer = GetNode<TileMapLayer>("%InputLayer");
        top_layers = _collect_tile_layers("TopH", MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT);
        edge_drop_east_layers = _collect_tile_layers("EdgeDropEastH", MIN_RENDER_HEIGHT + 1, MAX_RENDER_HEIGHT);
        edge_drop_south_layers = _collect_tile_layers("EdgeDropSouthH", MIN_RENDER_HEIGHT + 1, MAX_RENDER_HEIGHT);
        wall_east_layers = _collect_tile_layers("WallEastH", MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT);
        wall_south_layers = _collect_tile_layers("WallSouthH", MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT);
        overlay_layers = _collect_tile_layers("OverlayH", MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT);
        marker_layers = _collect_tile_layers("MarkerH", MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT);
        prop_layer = GetNode<Node2D>("%PropLayer");
        unit_layer = GetNode<Node2D>("%UnitLayer");
        target_highlight_layer = GetNode<Node2D>("%TargetHighlightLayer");
        _bind_controller();
        _apply_pending_configuration();
    }

    public override void _Process(double delta)
    {
        if (StepCameraSmoothing(delta))
            CameraPositionChanged?.Invoke();
    }

    public override void _ExitTree()
    {
        CancelCameraSmoothing();
        EndViewportPan();
        ClearPendingDrag();
        CameraPositionChanged = null;
        _controller?.Dispose();
        _controller = null;
        _pending_snapshot = null;
        _pending_preview_target_coords.Clear();
        _pending_valid_target_coords.Clear();
        _pending_effect_preview_coords.Clear();
        _pending_coordinated_preview_actor_unit_ids.Clear();
        _pending_target_hit_badges.Clear();
        _pending_hover_tile_coord = new Vector2I(-1, -1);
        _pending_movement_path_coords.Clear();
        _pending_movement_path_cost = -1;
        _pending_movement_path_remaining = -1;
        _pending_threat_range_coords.Clear();
        input_layer = null;
        top_layers.Clear();
        edge_drop_east_layers.Clear();
        edge_drop_south_layers.Clear();
        wall_east_layers.Clear();
        wall_south_layers.Clear();
        overlay_layers.Clear();
        marker_layers.Clear();
        prop_layer = null;
        unit_layer = null;
        target_highlight_layer = null;
        _render_profile = null;
        _is_bound = false;
    }

    public void Configure(
        BattleBoardRenderSnapshot snapshot,
        Vector2I selected_coord,
        IEnumerable<Vector2I> preview_target_coords = null,
        IEnumerable<Vector2I> valid_target_coords = null,
        StringName target_selection_mode = default,
        int min_target_count = 1,
        int max_target_count = 1,
        IReadOnlyDictionary<Vector2I, string> target_hit_badges = null,
        IEnumerable<StringName> coordinated_preview_actor_unit_ids = null,
        IEnumerable<Vector2I> effect_preview_coords = null
    )
    {
        bool changedBattle = _pending_snapshot?.BattleId != snapshot?.BattleId;
        if (changedBattle)
        {
            _pending_hover_tile_coord = new Vector2I(-1, -1);
            _pending_movement_path_coords.Clear();
            _pending_movement_path_cost = -1;
            _pending_movement_path_remaining = -1;
            _pending_threat_range_coords.Clear();
        }
        _pending_snapshot = snapshot;
        _set_render_profile_for_snapshot(snapshot);
        _pending_selected_coord = selected_coord;
        _pending_preview_target_coords = CloneCoords(preview_target_coords);
        _pending_valid_target_coords = CloneCoords(valid_target_coords);
        _pending_effect_preview_coords = CloneCoords(effect_preview_coords);
        _pending_coordinated_preview_actor_unit_ids = CloneUnitIds(
            coordinated_preview_actor_unit_ids
        );
        _pending_target_selection_mode = NormalizeTargetSelectionMode(target_selection_mode);
        _pending_target_min_count = Mathf.Max(min_target_count, 1);
        _pending_target_max_count = Mathf.Max(max_target_count, _pending_target_min_count);
        _pending_target_hit_badges = CloneHitBadges(target_hit_badges);
        // A completed action rebuilds the same board to include reactions. Preserve
        // its current framing unless the focus changed; terrain height changes
        // retain the focus's screen position, and a new battle still recenters.
        _apply_pending_configuration(changedBattle);
    }

    public void UpdateSelection(
        Vector2I selected_coord,
        IEnumerable<Vector2I> preview_target_coords = null,
        IEnumerable<Vector2I> valid_target_coords = null,
        StringName target_selection_mode = default,
        int min_target_count = 1,
        int max_target_count = 1,
        IReadOnlyDictionary<Vector2I, string> target_hit_badges = null,
        IEnumerable<StringName> coordinated_preview_actor_unit_ids = null,
        IEnumerable<Vector2I> effect_preview_coords = null
    )
    {
        _pending_selected_coord = selected_coord;
        _pending_preview_target_coords = CloneCoords(preview_target_coords);
        _pending_valid_target_coords = CloneCoords(valid_target_coords);
        _pending_effect_preview_coords = CloneCoords(effect_preview_coords);
        _pending_coordinated_preview_actor_unit_ids = CloneUnitIds(
            coordinated_preview_actor_unit_ids
        );
        _pending_target_selection_mode = NormalizeTargetSelectionMode(target_selection_mode);
        _pending_target_min_count = Mathf.Max(min_target_count, 1);
        _pending_target_max_count = Mathf.Max(max_target_count, _pending_target_min_count);
        _pending_target_hit_badges = CloneHitBadges(target_hit_badges);
        _apply_pending_marker_update();
    }

    internal void SetEffectPreviewCoords(IEnumerable<Vector2I> coords)
    {
        _pending_effect_preview_coords = CloneCoords(coords);
        _apply_pending_marker_update();
    }

    public void SetHoverTileCoord(Vector2I coord)
    {
        _pending_hover_tile_coord = coord;
        if (_is_bound && _controller != null)
            _controller.SetHoverTileCoord(_pending_hover_tile_coord);
    }

    public void SetMovementPathPreview(
        IReadOnlyList<Vector2I> pathCoords,
        int moveCost,
        int remainingMovePoints
    )
    {
        _pending_movement_path_coords = CloneCoords(pathCoords);
        bool valid = _pending_movement_path_coords.Count >= 2 && moveCost >= 0;
        _pending_movement_path_cost = valid ? moveCost : -1;
        _pending_movement_path_remaining = valid ? remainingMovePoints : -1;
        if (_is_bound && _controller != null)
        {
            _controller.SetMovementPathPreview(
                _pending_movement_path_coords,
                _pending_movement_path_cost,
                _pending_movement_path_remaining
            );
        }
    }

    public void SetThreatRangeOverlay(IReadOnlyList<Vector2I> threatCoords)
    {
        _pending_threat_range_coords = CloneCoords(threatCoords);
        if (_is_bound && _controller != null)
            _controller.SetThreatRangeOverlay(_pending_threat_range_coords);
    }

    public void ClearHoverOverlays()
    {
        _pending_hover_tile_coord = new Vector2I(-1, -1);
        _pending_movement_path_coords.Clear();
        _pending_movement_path_cost = -1;
        _pending_movement_path_remaining = -1;
        _pending_threat_range_coords.Clear();
        if (_is_bound && _controller != null)
            _controller.ClearHoverOverlays();
    }

    public void RefreshUnits(
        BattleBoardUnitUpdateSnapshot update
    )
    {
        if (_pending_snapshot == null || update == null)
            return;
        var requestedUnitIds = new HashSet<StringName>(update.RequestedUnitIds);
        if (update.ReplacesAllUnits)
        {
            foreach (StringName existingUnitId in _pending_snapshot.Units.Keys)
                requestedUnitIds.Add(existingUnitId);
        }
        _pending_snapshot = _pending_snapshot.ApplyUnitUpdate(update);
        if (!_is_bound)
            _bind_controller();
        if (!_is_bound)
            return;
        _controller.RefreshUnits(_pending_snapshot, requestedUnitIds);
    }

    public void SetViewportSize(Vector2 viewport_size)
    {
        if (_viewport_size.IsEqualApprox(viewport_size))
            return;
        _viewport_size = viewport_size;
        // Re-focus after a physical resize: the previous clamped camera position
        // can leave the acting unit outside a smaller viewport.
        _fit_to_viewport(force_focus: true);
    }

    public void BeginViewportPan(Vector2 viewport_position) =>
        BeginViewportPan(viewport_position, MouseButton.Middle);

    private void BeginViewportPan(Vector2 viewport_position, MouseButton button)
    {
        CancelCameraSmoothing();
        ClearPendingDrag();
        _is_panning = true;
        _active_pan_button = button;
        _last_pan_viewport_position = viewport_position;
    }

    public void EndViewportPan()
    {
        _is_panning = false;
        _active_pan_button = MouseButton.None;
    }

    private void ClearPendingDrag()
    {
        _pending_drag_button = MouseButton.None;
        _pending_drag_origin = Vector2.Zero;
        _pending_drag_started_while_busy = false;
    }

    public bool IsViewportPanning()
    {
        return _is_panning || _pending_drag_button != MouseButton.None;
    }

    public bool HandleViewportMouseMotion(Vector2 viewport_position, int button_mask)
    {
        if (_is_panning)
        {
            int requiredMask = GetMouseButtonMask(_active_pan_button);
            if (requiredMask == 0 || (button_mask & requiredMask) == 0)
            {
                EndViewportPan();
                return false;
            }

            CancelCameraSmoothing();
            Vector2 delta = viewport_position - _last_pan_viewport_position;
            _last_pan_viewport_position = viewport_position;
            Vector2 previousPosition = Position;
            Position += delta;
            _clamp_camera_position();
            if (!Position.IsEqualApprox(previousPosition))
                CameraPositionChanged?.Invoke();
            return true;
        }

        if (_pending_drag_button != MouseButton.None)
        {
            int requiredMask = GetMouseButtonMask(_pending_drag_button);
            if (requiredMask == 0 || (button_mask & requiredMask) == 0)
            {
                bool startedWhileBusy = _pending_drag_started_while_busy;
                ClearPendingDrag();
                return startedWhileBusy ? false : _update_hovered_coord(viewport_position);
            }

            if (viewport_position.DistanceTo(_pending_drag_origin) > DRAG_PAN_THRESHOLD_PX)
            {
                MouseButton dragButton = _pending_drag_button;
                Vector2 origin = _pending_drag_origin;
                BeginViewportPan(origin, dragButton);
                Vector2 delta = viewport_position - _last_pan_viewport_position;
                _last_pan_viewport_position = viewport_position;
                Vector2 previousPosition = Position;
                Position += delta;
                _clamp_camera_position();
                if (!Position.IsEqualApprox(previousPosition))
                    CameraPositionChanged?.Invoke();
                return true;
            }

            return false;
        }

        return _update_hovered_coord(viewport_position);
    }

    public bool ZoomViewport(int step, Vector2 viewport_position)
    {
        float nextZoom = Mathf.Clamp(
            _camera_zoom + (float)step * CAMERA_ZOOM_STEP,
            MinimumCameraZoom,
            MAX_CAMERA_ZOOM
        );
        if (Mathf.IsEqualApprox(nextZoom, _camera_zoom))
            return false;

        CancelCameraSmoothing();
        Vector2 localAnchor = (viewport_position - Position) / _camera_zoom;
        _camera_zoom = nextZoom;
        _has_manual_zoom_override = true;
        Scale = Vector2.One * _camera_zoom;
        Position = viewport_position - localAnchor * _camera_zoom;
        _camera_initialized = true;
        _clamp_camera_position();
        CameraPositionChanged?.Invoke();
        return true;
    }

    public float GetCameraZoom() => _camera_zoom;

    // Authoring tools can frame all participants, including their body/caption height.
    // Normal battle cameras retain their existing minimum zoom and focus behavior.
    internal void FrameViewportBounds(Rect2 bounds)
    {
        if (!bounds.HasArea() || _viewport_size.X <= 0 || _viewport_size.Y <= 0) return;
        CancelCameraSmoothing();
        _camera_zoom = Mathf.Clamp(Mathf.Min(_viewport_size.X / bounds.Size.X,
            _viewport_size.Y / bounds.Size.Y), MinimumCameraZoom, MAX_CAMERA_ZOOM);
        _has_manual_zoom_override = true;
        _camera_initialized = true;
        Scale = Vector2.One * _camera_zoom;
        Position = _viewport_size * 0.5f - bounds.GetCenter() * _camera_zoom;
        _clamp_camera_position();
    }

    public bool CenterOnCoord(Vector2I coord, bool preserveZoom = true, bool instant = false)
    {
        if (
            _pending_snapshot == null
            || input_layer == null
            || !_pending_snapshot.ContainsCell(coord)
            || _viewport_size == Vector2.Zero
        )
            return false;

        if (!_has_content_bounds)
            _refresh_content_bounds();

        if (!preserveZoom)
        {
            _has_manual_zoom_override = false;
            _camera_zoom = _compute_horizontal_fit_zoom();
            Scale = Vector2.One * _camera_zoom;
        }

        Vector2 targetPosition = _compute_clamped_camera_position_for_coord(coord);
        _camera_initialized = true;
        if (instant || Position.DistanceTo(targetPosition) <= CAMERA_SMOOTH_SNAP_EPSILON)
        {
            CancelCameraSmoothing();
            Position = targetPosition;
            CameraPositionChanged?.Invoke();
            return true;
        }

        _camera_pan_target_position = targetPosition;
        _has_camera_pan_target = true;
        return true;
    }

    public bool StepCameraSmoothing(double delta)
    {
        if (!_has_camera_pan_target)
            return false;

        double safeDelta = Math.Clamp(delta, 0.0, 0.1);
        if (safeDelta <= 0.0)
            return false;

        Vector2 previousPosition = Position;
        float weight = 1.0f - Mathf.Exp(-CAMERA_SMOOTH_SPEED * (float)safeDelta);
        Position = Position.Lerp(_camera_pan_target_position, weight);
        _clamp_camera_position();
        if (Position.DistanceTo(_camera_pan_target_position) <= CAMERA_SMOOTH_SNAP_EPSILON)
        {
            Position = _camera_pan_target_position;
            _clamp_camera_position();
            _has_camera_pan_target = false;
        }
        return !Position.IsEqualApprox(previousPosition);
    }

    public void CancelCameraSmoothing()
    {
        _has_camera_pan_target = false;
    }

    // 重置视角：清除手动缩放覆盖，回到水平适配缩放并重新聚焦当前焦点格。
    public bool ResetViewportCamera()
    {
        CancelCameraSmoothing();
        _has_manual_zoom_override = false;
        _fit_to_viewport(true);
        return true;
    }

    public bool PanViewportByViewportRatio(Vector2 normalized_delta)
    {
        if (normalized_delta.IsZeroApprox())
            return false;

        Vector2 effectiveViewportSize = new(
            _viewport_size.X > 1.0f ? _viewport_size.X : DEFAULT_FALLBACK_VIEWPORT_WIDTH,
            _viewport_size.Y > 1.0f ? _viewport_size.Y : DEFAULT_FALLBACK_VIEWPORT_HEIGHT
        );
        Vector2 pixelDelta = new(
            normalized_delta.X * effectiveViewportSize.X,
            normalized_delta.Y * effectiveViewportSize.Y
        );
        CancelCameraSmoothing();
        Vector2 previousPosition = Position;
        Position -= pixelDelta;
        _camera_initialized = true;
        _clamp_camera_position();
        bool moved = !Position.IsEqualApprox(previousPosition);
        if (moved)
            CameraPositionChanged?.Invoke();
        return moved;
    }

    public bool PanViewportDirection(Vector2I direction)
    {
        if (direction == Vector2I.Zero)
            return false;

        float step = _viewport_size.X > 1.0f
            ? Mathf.Clamp(_viewport_size.X * PAN_STEP_VIEWPORT_RATIO, PAN_STEP_MIN_PX, PAN_STEP_MAX_PX)
            : KEYBOARD_CAMERA_PAN_STEP;
        CancelCameraSmoothing();
        Vector2 previousPosition = Position;
        Position -= new Vector2(direction.X, direction.Y) * step;
        _camera_initialized = true;
        _clamp_camera_position();
        bool moved = !Position.IsEqualApprox(previousPosition);
        if (moved)
            CameraPositionChanged?.Invoke();
        return moved;
    }

    public bool HandleViewportMouseButtonEvent(
        Vector2 viewport_position,
        MouseButton button_index,
        bool pressed,
        bool presentation_busy = false
    )
    {
        if (button_index == MouseButton.Middle)
        {
            if (pressed)
                BeginViewportPan(viewport_position, MouseButton.Middle);
            else if (_is_panning && _active_pan_button == MouseButton.Middle)
                EndViewportPan();
            return true;
        }

        if (button_index == MouseButton.WheelUp)
            return pressed && ZoomViewport(1, viewport_position);

        if (button_index == MouseButton.WheelDown)
            return pressed && ZoomViewport(-1, viewport_position);

        if (button_index == MouseButton.Right)
        {
            if (pressed)
            {
                _pending_drag_button = MouseButton.Right;
                _pending_drag_origin = viewport_position;
                _pending_drag_started_while_busy = presentation_busy;
                return true;
            }
            if (_is_panning && _active_pan_button == MouseButton.Right)
            {
                EndViewportPan();
                return true;
            }
            if (_pending_drag_button == MouseButton.Right)
            {
                bool startedWhileBusy = _pending_drag_started_while_busy;
                ClearPendingDrag();
                if (presentation_busy || startedWhileBusy)
                    return false;
                return HandleViewportMouseButton(viewport_position, MOUSE_BUTTON_RIGHT_VALUE);
            }
            return false;
        }

        if (button_index == MouseButton.Left)
        {
            if (pressed)
            {
                if (presentation_busy || CanStartLeftEmptyGroundDrag(viewport_position))
                {
                    _pending_drag_button = MouseButton.Left;
                    _pending_drag_origin = viewport_position;
                    _pending_drag_started_while_busy = presentation_busy;
                    return true;
                }
                ClearPendingDrag();
                return HandleViewportMouseButton(viewport_position, MOUSE_BUTTON_LEFT_VALUE);
            }
            if (_is_panning && _active_pan_button == MouseButton.Left)
            {
                EndViewportPan();
                return true;
            }
            if (_pending_drag_button == MouseButton.Left)
            {
                bool startedWhileBusy = _pending_drag_started_while_busy;
                ClearPendingDrag();
                if (presentation_busy || startedWhileBusy)
                    return false;
                return HandleViewportMouseButton(viewport_position, MOUSE_BUTTON_LEFT_VALUE);
            }
            return false;
        }

        return false;
    }

    private bool CanStartLeftEmptyGroundDrag(Vector2 viewport_position)
    {
        if (_pending_snapshot == null)
            return true;
        return !IsUnitAtViewportPosition(viewport_position);
    }

    private bool IsUnitAtViewportPosition(Vector2 viewport_position)
    {
        if (_pending_snapshot == null)
            return false;
        if (_controller != null)
        {
            Vector2 boardPosition = ToLocal(viewport_position);
            if (_controller.PickHoveredUnit(boardPosition) != new Vector2I(-1, -1))
                return true;
        }
        Vector2I coord = _viewport_position_to_board_coord(viewport_position);
        if (coord == new Vector2I(-1, -1))
            return false;
        foreach (BattleBoardUnitSnapshot unit in _pending_snapshot.Units.Values)
        {
            if (unit != null && unit.IsAlive && unit.OccupiesCoord(coord))
                return true;
        }
        return false;
    }

    private static int GetMouseButtonMask(MouseButton button) => button switch
    {
        MouseButton.Left => MOUSE_BUTTON_MASK_LEFT_VALUE,
        MouseButton.Right => MOUSE_BUTTON_MASK_RIGHT_VALUE,
        MouseButton.Middle => MOUSE_BUTTON_MASK_MIDDLE_VALUE,
        _ => 0,
    };

    public bool HandleViewportMouseButton(Vector2 viewport_position, int button_index)
    {
        if (_controller == null || _pending_snapshot == null || _is_panning)
            return false;

        Vector2I clickedCoord = ResolvePointerCoord(viewport_position);
        if (clickedCoord == new Vector2I(-1, -1))
            return false;

        if (button_index == MOUSE_BUTTON_LEFT_VALUE)
        {
            EmitSignal(SignalName.battle_cell_clicked, clickedCoord);
            return true;
        }

        if (button_index == MOUSE_BUTTON_RIGHT_VALUE)
        {
            EmitSignal(SignalName.battle_cell_right_clicked, clickedCoord);
            return true;
        }

        return false;
    }

    public void ClearBoard()
    {
        CancelCameraSmoothing();
        _pending_snapshot = null;
        _render_profile = BattleBoardRenderProfile.ForTerrainProfileId(
            BattleBoardRenderProfile.TERRAIN_PROFILE_DEFAULT()
        );
        _pending_selected_coord = new Vector2I(-1, -1);
        _pending_preview_target_coords.Clear();
        _pending_valid_target_coords.Clear();
        _pending_effect_preview_coords.Clear();
        _pending_coordinated_preview_actor_unit_ids.Clear();
        _pending_target_hit_badges.Clear();
        _pending_hover_tile_coord = new Vector2I(-1, -1);
        _pending_movement_path_coords.Clear();
        _pending_movement_path_cost = -1;
        _pending_movement_path_remaining = -1;
        _pending_threat_range_coords.Clear();
        _pending_target_selection_mode = "single_unit";
        _pending_target_min_count = 1;
        _pending_target_max_count = 1;
        EndViewportPan();
        ClearPendingDrag();
        _has_content_bounds = false;
        _camera_initialized = false;
        _has_manual_zoom_override = false;
        _camera_zoom = DEFAULT_CAMERA_ZOOM;
        _last_focus_coord = new Vector2I(-9999, -9999);
        _last_focus_anchor = Vector2.Zero;
        _set_hovered_coord(new Vector2I(-1, -1));
        try
        {
            _controller?.Clear();
        }
        finally
        {
            _is_bound = false;
        }
        _fit_to_viewport();
    }

    public bool IsRenderContentReady()
    {
        return _is_bound
            && _pending_snapshot != null
            && _controller != null
            && _controller.IsRenderContentReady();
    }

    public Vector2 CoordToViewportPosition(Vector2I coord)
    {
        if (_pending_snapshot == null || input_layer == null)
            return new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        if (!_pending_snapshot.ContainsCell(coord))
            return new Vector2(float.NegativeInfinity, float.NegativeInfinity);

        Vector2 anchor = _get_coord_anchor(coord);
        return Position + anchor * _camera_zoom;
    }

    // Same-height tile axes. Sampling actual neighbor heights would tilt the
    // facing chooser whenever adjacent terrain has a different elevation.
    internal bool TryGetFacingProjection(Vector2I coord,
        out Vector2 viewportCenter, out Vector2 viewportEast, out Vector2 viewportSouth)
    {
        viewportCenter = viewportEast = viewportSouth = Vector2.Zero;
        if (_pending_snapshot == null || input_layer == null || !_pending_snapshot.ContainsCell(coord))
            return false;
        viewportCenter = CoordToViewportPosition(coord);
        if (_viewport_size != Vector2.Zero && !IsCoordInViewport(coord))
            return false;
        Vector2 anchor = input_layer.MapToLocal(coord);
        viewportEast = (input_layer.MapToLocal(coord + Vector2I.Right) - anchor) * _camera_zoom;
        viewportSouth = (input_layer.MapToLocal(coord + Vector2I.Down) - anchor) * _camera_zoom;
        return viewportEast.LengthSquared() > 1 && viewportSouth.LengthSquared() > 1;
    }

    public bool IsCoordInViewport(Vector2I coord)
    {
        return IsCoordInViewportSafeArea(coord, 0.0f, 0.0f);
    }

    public bool IsCoordInViewportSafeArea(
        Vector2I coord,
        float marginRatioX = 0.12f,
        float marginRatioY = 0.16f
    )
    {
        if (_viewport_size == Vector2.Zero)
            return false;

        Vector2 viewportPosition = CoordToViewportPosition(coord);
        if (
            float.IsNegativeInfinity(viewportPosition.X)
            || float.IsNegativeInfinity(viewportPosition.Y)
        )
            return false;

        float marginX = _viewport_size.X * Mathf.Clamp(marginRatioX, 0.0f, 0.45f);
        float marginY = _viewport_size.Y * Mathf.Clamp(marginRatioY, 0.0f, 0.45f);
        return viewportPosition.X >= marginX
            && viewportPosition.Y >= marginY
            && viewportPosition.X <= _viewport_size.X - marginX
            && viewportPosition.Y <= _viewport_size.Y - marginY;
    }

    private void _bind_controller()
    {
        if (_is_bound || _controller == null)
            return;

        _controller.BindLayers(
            input_layer,
            top_layers,
            edge_drop_east_layers,
            edge_drop_south_layers,
            wall_east_layers,
            wall_south_layers,
            overlay_layers,
            marker_layers,
            prop_layer,
            unit_layer,
            target_highlight_layer
        );
        _is_bound = true;
    }

    private void _apply_pending_configuration(bool force_focus = false)
    {
        if (!_is_bound)
            _bind_controller();
        if (!_is_bound)
            return;

        _controller.Configure(
            _pending_snapshot,
            _pending_selected_coord,
            _pending_preview_target_coords,
            _pending_target_selection_mode,
            _pending_target_min_count,
            _pending_target_max_count,
            _pending_target_hit_badges,
            _pending_coordinated_preview_actor_unit_ids,
            _pending_effect_preview_coords
        );
        _controller.UpdateMarkers(
            _pending_selected_coord,
            _pending_preview_target_coords,
            _pending_valid_target_coords,
            _pending_target_selection_mode,
            _pending_target_min_count,
            _pending_target_max_count,
            _pending_target_hit_badges,
            _pending_coordinated_preview_actor_unit_ids,
            _pending_effect_preview_coords
        );
        _controller.SetThreatRangeOverlay(_pending_threat_range_coords);
        _controller.SetHoverTileCoord(_pending_hover_tile_coord);
        _controller.SetMovementPathPreview(
            _pending_movement_path_coords,
            _pending_movement_path_cost,
            _pending_movement_path_remaining
        );
        _refresh_content_bounds();
        _fit_to_viewport(force_focus);
    }

    private void _apply_pending_marker_update()
    {
        if (!_is_bound || _pending_snapshot == null)
            return;

        _controller.UpdateMarkers(
            _pending_selected_coord,
            _pending_preview_target_coords,
            _pending_valid_target_coords,
            _pending_target_selection_mode,
            _pending_target_min_count,
            _pending_target_max_count,
            _pending_target_hit_badges,
            _pending_coordinated_preview_actor_unit_ids,
            _pending_effect_preview_coords
        );
    }

    private void _set_render_profile_for_snapshot(BattleBoardRenderSnapshot snapshot)
    {
        StringName terrainProfileId = BattleBoardRenderProfile.TERRAIN_PROFILE_DEFAULT();
        if (snapshot != null)
            terrainProfileId = snapshot.TerrainProfileId;
        _render_profile = BattleBoardRenderProfile.ForTerrainProfileId(terrainProfileId);
    }

    private Vector2I _viewport_position_to_board_coord(Vector2 viewport_position)
    {
        if (input_layer == null || _pending_snapshot == null)
            return new Vector2I(-1, -1);

        Vector2 boardLocal = ToLocal(viewport_position);
        Vector2I visualCoord = _pick_visual_surface_coord(boardLocal);
        if (visualCoord != new Vector2I(-1, -1))
            return visualCoord;

        Vector2 inputLocal = input_layer.ToLocal(ToGlobal(boardLocal));
        Vector2I coord = input_layer.LocalToMap(inputLocal);
        if (!_pending_snapshot.ContainsCell(coord))
            return new Vector2I(-1, -1);
        if (_controller?.IsCellOccludedByForegroundRaisedWall(boardLocal, coord) == true)
            return new Vector2I(-1, -1);
        return coord;
    }

    private bool _update_hovered_coord(Vector2 viewport_position)
    {
        if (_pending_snapshot == null)
            return _set_hovered_coord(new Vector2I(-1, -1));
        return _set_hovered_coord(ResolveHoverCoord(viewport_position));
    }

    internal Vector2I ResolvePointerCoord(Vector2 viewportPosition)
    {
        if (_pending_snapshot == null)
            return new Vector2I(-1, -1);
        if (_controller != null)
        {
            Vector2 boardPosition = ToLocal(viewportPosition);
            Vector2I unitCoord = _controller.PickHoveredUnit(boardPosition);
            if (unitCoord != new Vector2I(-1, -1))
                return unitCoord;
        }
        return _viewport_position_to_board_coord(viewportPosition);
    }

    internal Vector2I ResolveHoverCoord(Vector2 viewportPosition) =>
        ResolvePointerCoord(viewportPosition);

    internal void ClearHover() => _set_hovered_coord(new Vector2I(-1, -1));

    private bool _set_hovered_coord(Vector2I coord)
    {
        if (coord == _hovered_coord)
            return false;

        _hovered_coord = coord;
        SetHoverTileCoord(_hovered_coord);
        EmitSignal(SignalName.battle_cell_hovered, _hovered_coord);
        return true;
    }

    private Vector2I _pick_visual_surface_coord(Vector2 board_local)
    {
        if (_pending_snapshot == null || _pending_snapshot.Cells.Count == 0)
            return new Vector2I(-1, -1);

        Vector2I bestCoord = new(-1, -1);
        double bestSortKey = -1e20;
        float bestDistanceSq = float.PositiveInfinity;
        foreach (BattleBoardCellSnapshot cellState in _pending_snapshot.Cells.Values)
        {
            if (cellState == null)
                continue;

            Vector2 anchor = _get_coord_anchor(cellState.Coord);
            if (!_point_hits_cell_top_surface(board_local, anchor))
                continue;
            if (_controller?.IsCellOccludedByForegroundRaisedWall(board_local, cellState.Coord) == true)
                continue;

            Vector2 planeAnchor = input_layer.MapToLocal(cellState.Coord);
            float sortKey = _build_visual_pick_sort_key(
                cellState.Height,
                planeAnchor.Y
            );
            float distanceSq = board_local.DistanceSquaredTo(anchor);
            if (sortKey > bestSortKey)
            {
                bestCoord = cellState.Coord;
                bestSortKey = sortKey;
                bestDistanceSq = distanceSq;
                continue;
            }

            if (Mathf.IsEqualApprox(sortKey, (float)bestSortKey) && distanceSq < bestDistanceSq)
            {
                bestCoord = cellState.Coord;
                bestDistanceSq = distanceSq;
            }
        }
        return bestCoord;
    }

    private bool _point_hits_cell_top_surface(Vector2 point, Vector2 anchor)
    {
        return _render_profile.PointHitsTopSurface(point, anchor);
    }

    private float _build_visual_pick_sort_key(int height_value, float plane_anchor_y)
    {
        int clampedHeight = Mathf.Clamp(height_value, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT);
        return plane_anchor_y * (MAX_RENDER_HEIGHT - MIN_RENDER_HEIGHT + 1) + clampedHeight;
    }

    private void _fit_to_viewport(bool force_focus = false)
    {
        if (_viewport_size == Vector2.Zero)
            return;

        if (_pending_snapshot == null || _pending_snapshot.Cells.Count == 0)
        {
            Scale = Vector2.One * _camera_zoom;
            Position = _viewport_size * 0.5f;
            return;
        }

        Scale = Vector2.One * _camera_zoom;
        if (!_has_content_bounds)
            _refresh_content_bounds();
        if (!_has_content_bounds)
        {
            Position = _viewport_size * 0.5f;
            return;
        }

        float previousZoom = _camera_zoom;
        if (!_has_manual_zoom_override)
            _camera_zoom = _compute_horizontal_fit_zoom();

        Vector2I focusCoord = _resolve_focus_coord();
        Vector2 focusAnchor = _get_coord_anchor(focusCoord);
        Scale = Vector2.One * _camera_zoom;
        if (force_focus || !_camera_initialized || focusCoord != _last_focus_coord)
        {
            _center_camera_on_coord(focusCoord);
            _camera_initialized = true;
        }
        else
        {
            // A cell can move on screen without changing coordinates. Keep the
            // player's framing when its surface moves, using the current zoom
            // because manual zoom can change between configuration updates.
            if (!focusAnchor.IsEqualApprox(_last_focus_anchor))
                Position += _last_focus_anchor * previousZoom - focusAnchor * _camera_zoom;
            _clamp_camera_position();
        }
        _last_focus_coord = focusCoord;
        _last_focus_anchor = focusAnchor;
    }

    private void _refresh_content_bounds()
    {
        _has_content_bounds = false;
        _content_bounds = new Rect2();
        if (_pending_snapshot == null || _pending_snapshot.Cells.Count == 0)
            return;

        foreach (BattleBoardCellSnapshot cellState in _pending_snapshot.Cells.Values)
        {
            if (cellState == null)
                continue;

            Vector2 anchor = _get_coord_anchor(cellState.Coord);
            Vector2 tileHalfSize = _render_profile.tile_half_size;
            Rect2 cellRect = new(anchor - tileHalfSize, tileHalfSize * 2.0f);
            if (!_has_content_bounds)
            {
                _content_bounds = cellRect;
                _has_content_bounds = true;
            }
            else
            {
                _content_bounds = _content_bounds.Merge(cellRect);
            }
        }

        if (_has_content_bounds)
        {
            Vector4 boundsMargin = _render_profile.content_bounds_margin;
            _content_bounds = _content_bounds.GrowIndividual(
                boundsMargin.X,
                boundsMargin.Y,
                boundsMargin.Z,
                boundsMargin.W
            );
        }
    }

    private Vector2I _resolve_focus_coord()
    {
        if (_pending_snapshot == null)
            return Vector2I.Zero;

        if (
            _pending_selected_coord != new Vector2I(-1, -1)
            && _pending_snapshot.ContainsCell(_pending_selected_coord)
        )
            return _pending_selected_coord;

        BattleBoardUnitSnapshot activeUnit = _pending_snapshot.GetUnit(
            _pending_snapshot.ActiveUnitId
        );
        if (
            activeUnit != null
            && activeUnit.IsAlive
            && _pending_snapshot.ContainsCell(activeUnit.AnchorCoord)
        )
            return activeUnit.AnchorCoord;

        foreach (StringName allyUnitId in _pending_snapshot.AllyUnitIds)
        {
            BattleBoardUnitSnapshot allyUnit = _pending_snapshot.GetUnit(allyUnitId);
            if (
                allyUnit != null
                && allyUnit.IsAlive
                && _pending_snapshot.ContainsCell(allyUnit.AnchorCoord)
            )
                return allyUnit.AnchorCoord;
        }

        foreach ((Vector2I coord, BattleBoardCellSnapshot _) in _pending_snapshot.Cells)
            return coord;
        return Vector2I.Zero;
    }

    public Vector2 _get_coord_anchor(Vector2I coord)
    {
        Vector2 anchor = input_layer.MapToLocal(coord);
        BattleBoardCellSnapshot cellState = _pending_snapshot?.GetCell(coord);

        if (cellState != null)
            anchor.Y -=
                (float)Mathf.Clamp(cellState.Height, MIN_RENDER_HEIGHT, MAX_RENDER_HEIGHT)
                * _render_profile.visual_height_step;
        return anchor;
    }

    private Vector2 _get_focus_viewport_position()
    {
        return new Vector2(
            _viewport_size.X * FOCUS_VIEWPORT_RATIO.X,
            _viewport_size.Y * FOCUS_VIEWPORT_RATIO.Y
        );
    }

    private void _center_camera_on_coord(Vector2I coord)
    {
        CancelCameraSmoothing();
        Position = _compute_clamped_camera_position_for_coord(coord);
    }

    private Vector2 _compute_clamped_camera_position_for_coord(Vector2I coord)
    {
        Vector2 candidate = _get_focus_viewport_position() - _get_coord_anchor(coord) * _camera_zoom;
        return _clamp_camera_position_value(candidate);
    }

    private void _clamp_camera_position()
    {
        Position = _clamp_camera_position_value(Position);
    }

    private Vector2 _clamp_camera_position_value(Vector2 candidate)
    {
        if (_viewport_size == Vector2.Zero || !_has_content_bounds)
            return candidate;

        Vector2 boundsEnd = _content_bounds.Position + _content_bounds.Size;
        return new Vector2(
            _clamp_camera_axis(
                candidate.X,
                _content_bounds.Position.X,
                boundsEnd.X,
                _viewport_size.X,
                _render_profile.camera_margin.X
            ),
            _clamp_camera_axis(
                candidate.Y,
                _content_bounds.Position.Y,
                boundsEnd.Y,
                _viewport_size.Y,
                _render_profile.camera_margin.Y
            )
        );
    }

    private float _compute_horizontal_fit_zoom()
    {
        if (!_has_content_bounds)
            return DEFAULT_CAMERA_ZOOM;

        float availableWidth = Mathf.Max(
            _viewport_size.X - _render_profile.camera_margin.X * 2.0f,
            1.0f
        );
        float contentWidth = Mathf.Max(_content_bounds.Size.X, 1.0f);
        return Mathf.Clamp(availableWidth / contentWidth, MinimumCameraZoom, MAX_CAMERA_ZOOM);
    }

    private float _clamp_camera_axis(
        float current_position,
        float bounds_start,
        float bounds_end,
        float viewport_extent,
        float margin
    )
    {
        float minPosition = viewport_extent - margin - bounds_end * _camera_zoom;
        float maxPosition = margin - bounds_start * _camera_zoom;
        if (minPosition > maxPosition)
            return (viewport_extent - (bounds_start + bounds_end) * _camera_zoom) * 0.5f;
        return Mathf.Clamp(current_position, minPosition, maxPosition);
    }

    private List<TileMapLayer> _collect_tile_layers(string prefix, int start_height, int end_height)
    {
        var layers = new List<TileMapLayer>();
        for (int height = start_height; height <= end_height; height++)
        {
            TileMapLayer layer = GetNodeOrNull<TileMapLayer>($"{prefix}{height}");
            if (layer != null)
                layers.Add(layer);
        }
        return layers;
    }

    private static List<Vector2I> CloneCoords(IEnumerable<Vector2I> values)
        => values != null ? new List<Vector2I>(values) : new List<Vector2I>();

    private static List<StringName> CloneUnitIds(IEnumerable<StringName> values)
    {
        var result = new List<StringName>();
        if (values == null)
            return result;
        var seen = new HashSet<StringName>();
        foreach (StringName value in values)
        {
            if (value != null && value != "" && seen.Add(value))
                result.Add(value);
        }
        return result;
    }

    private static Dictionary<Vector2I, string> CloneHitBadges(
        IReadOnlyDictionary<Vector2I, string> values
    )
    {
        var result = new Dictionary<Vector2I, string>();
        if (values == null)
            return result;
        foreach ((Vector2I coord, string badgeText) in values)
        {
            if (!string.IsNullOrEmpty(badgeText))
                result[coord] = badgeText;
        }
        return result;
    }

    private static StringName NormalizeTargetSelectionMode(StringName value)
    {
        return value == "" ? new StringName("single_unit") : value;
    }

}
