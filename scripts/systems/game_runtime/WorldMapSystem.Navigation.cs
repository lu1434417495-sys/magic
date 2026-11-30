using System;
using System.Collections.Generic;
using Godot;

public partial class WorldMapSystem
{
    private const float WORLD_MOVE_INITIAL_HOLD_DELAY = 0.24f;
    private const int WORLD_PATHFIND_MAX_STEPS = 80;
    private const float WORLD_MINIMAP_RIGHT_MARGIN = 12.0f;
    private const float WORLD_MINIMAP_BOTTOM_GAP = 10.0f;
    private const float WORLD_LOG_MINIMAP_VERTICAL_GAP = 12.0f;

    private static readonly Vector2I[] WorldCardinalDirections =
    {
        Vector2I.Up,
        Vector2I.Down,
        Vector2I.Left,
        Vector2I.Right,
    };

    private WorldMapHoverTooltip _world_hover_tooltip;
    private WorldMapMinimap _world_minimap;
    private WorldMapLegendOverlay _world_legend_overlay;

    private readonly List<Vector2I> _auto_walk_path = new();
    private int _auto_walk_index;
    private Vector2I _auto_walk_goal = new(-1, -1);
    private string _auto_walk_origin_settlement_id = "";
    private float _auto_walk_step_timer;

    private Vector2I? _last_hover_preview_coord;
    private Vector2I _last_hover_preview_player_coord = new(-1, -1);

    private float _world_safe_inset_left;
    private float _world_safe_inset_top;
    private float _world_safe_inset_right;
    private float _world_safe_inset_bottom;

    private WorldRuntimeViewModel _last_minimap_world_view_model;
    private bool _world_minimap_configured;

    internal bool IsWorldAutoWalking =>
        _auto_walk_path.Count > 0 && _auto_walk_index < _auto_walk_path.Count;

    public bool IsWorldLegendOverlayOpen =>
        _world_legend_overlay != null
        && GodotObject.IsInstanceValid(_world_legend_overlay)
        && _world_legend_overlay.IsOpen;

    public bool IsWorldMinimapOverviewOpen =>
        _world_minimap != null
        && GodotObject.IsInstanceValid(_world_minimap)
        && _world_minimap.IsOverviewOpen;

    internal WorldMapMinimap WorldMinimap => _world_minimap;
    internal WorldMapHoverTooltip WorldHoverTooltip => _world_hover_tooltip;
    internal WorldMapLegendOverlay WorldLegendOverlay => _world_legend_overlay;

    private void EnsureWorldNavigationWidgets()
    {
        int insertIndex =
            bottom_action_bar != null && bottom_action_bar.GetParent() == this
                ? bottom_action_bar.GetIndex() + 1
                : GetChildCount();

        if (_world_minimap == null || !GodotObject.IsInstanceValid(_world_minimap))
        {
            _world_minimap = new WorldMapMinimap { Name = "WorldMapMinimap" };
            AddChild(_world_minimap);
            MoveChild(_world_minimap, Math.Min(insertIndex, GetChildCount() - 1));
            insertIndex = _world_minimap.GetIndex() + 1;
        }

        if (_world_hover_tooltip == null || !GodotObject.IsInstanceValid(_world_hover_tooltip))
        {
            _world_hover_tooltip = new WorldMapHoverTooltip { Name = "WorldMapHoverTooltip" };
            AddChild(_world_hover_tooltip);
            MoveChild(_world_hover_tooltip, Math.Min(insertIndex, GetChildCount() - 1));
        }

        if (_world_legend_overlay == null || !GodotObject.IsInstanceValid(_world_legend_overlay))
        {
            _world_legend_overlay = new WorldMapLegendOverlay { Name = "WorldMapLegendOverlay" };
            AddChild(_world_legend_overlay);
        }
    }

    private void ConnectWorldNavigationSignals()
    {
        if (world_map_view != null)
        {
            world_map_view.HoverStateChanged += OnWorldMapHoverStateChanged;
            world_map_view.QuestEdgeArrowClicked += OnWorldQuestEdgeArrowClicked;
            world_map_view.CameraTransformChanged += OnWorldCameraTransformChanged;
        }
        if (_world_minimap != null && GodotObject.IsInstanceValid(_world_minimap))
        {
            _world_minimap.MapCoordRequested += OnWorldMinimapCoordRequested;
            _world_minimap.OverviewVisibilityChanged += OnWorldMinimapOverviewVisibilityChanged;
            _world_minimap.Resized += _update_responsive_log_layout;
        }
        if (_world_legend_overlay != null && GodotObject.IsInstanceValid(_world_legend_overlay))
        {
            _world_legend_overlay.Closed += OnWorldLegendOverlayClosed;
        }
    }

    private void DisconnectWorldNavigationSignals()
    {
        if (world_map_view != null && GodotObject.IsInstanceValid(world_map_view))
        {
            world_map_view.HoverStateChanged -= OnWorldMapHoverStateChanged;
            world_map_view.QuestEdgeArrowClicked -= OnWorldQuestEdgeArrowClicked;
            world_map_view.CameraTransformChanged -= OnWorldCameraTransformChanged;
        }
        if (_world_minimap != null && GodotObject.IsInstanceValid(_world_minimap))
        {
            _world_minimap.MapCoordRequested -= OnWorldMinimapCoordRequested;
            _world_minimap.OverviewVisibilityChanged -= OnWorldMinimapOverviewVisibilityChanged;
            _world_minimap.Resized -= _update_responsive_log_layout;
        }
        if (_world_legend_overlay != null && GodotObject.IsInstanceValid(_world_legend_overlay))
        {
            _world_legend_overlay.Closed -= OnWorldLegendOverlayClosed;
        }
    }

    private void ClearWorldNavigationRefs()
    {
        CancelWorldAutoWalk();
        HideWorldHoverTooltip();
        _world_hover_tooltip = null;
        _world_minimap = null;
        _world_legend_overlay = null;
        _last_hover_preview_coord = null;
        _last_hover_preview_player_coord = new Vector2I(-1, -1);
        _last_minimap_world_view_model = null;
        _world_minimap_configured = false;
        _world_safe_inset_left = 0.0f;
        _world_safe_inset_top = 0.0f;
        _world_safe_inset_right = 0.0f;
        _world_safe_inset_bottom = 0.0f;
    }

    internal void ConfigureWorldMinimapFromRuntime()
    {
        if (
            _world_minimap == null
            || !GodotObject.IsInstanceValid(_world_minimap)
            || _runtime_proxy == null
        )
        {
            return;
        }
        _world_minimap.Configure(
            _runtime_proxy.GetGridSystem(),
            _runtime_proxy.GetFogSystem(),
            _runtime_proxy.GetPlayerFactionId()
        );
        _world_minimap_configured = true;
    }

    internal void RefreshWorldMinimapState(WorldRuntimeViewModel worldViewModel = null)
    {
        if (
            _world_minimap == null
            || !GodotObject.IsInstanceValid(_world_minimap)
            || _runtime_proxy == null
        )
        {
            return;
        }
        if (!_world_minimap_configured)
            ConfigureWorldMinimapFromRuntime();

        WorldRuntimeViewModel vm = worldViewModel ?? _last_minimap_world_view_model;
        if (vm == null)
            vm = _runtime_proxy.GetWorldRuntimeViewModel(0);
        _last_minimap_world_view_model = vm;

        Rect2 visibleRect =
            world_map_view != null && GodotObject.IsInstanceValid(world_map_view)
                ? world_map_view.GetVisibleCameraRectCells()
                : new Rect2();
        Vector2I? trackedCoord = _tracked_quest_has_coord ? _tracked_quest_coord : null;

        _world_minimap.UpdateState(
            _runtime_proxy.GetWorldRuntimeData(),
            vm.PlayerCoord,
            visibleRect,
            trackedCoord,
            _tracked_quest_claimable,
            vm.ActiveQuestEncounterAnchorIds,
            vm.WorldStep
        );
    }

    private void HideWorldNavigationOverlaysForBattle()
    {
        CancelWorldAutoWalk();
        HideWorldHoverTooltip();
        world_map_view?.ClearHover();
        CloseWorldLegendOverlay();
        if (_world_minimap != null && GodotObject.IsInstanceValid(_world_minimap))
        {
            _world_minimap.CloseOverview();
            _world_minimap.Visible = false;
        }
    }

    private void ShowWorldMinimapForExploration()
    {
        if (_world_minimap != null && GodotObject.IsInstanceValid(_world_minimap))
            _world_minimap.Visible = true;
    }

    private void HideWorldHoverTooltip()
    {
        if (_world_hover_tooltip != null && GodotObject.IsInstanceValid(_world_hover_tooltip))
            _world_hover_tooltip.HideTooltip();
        _last_hover_preview_coord = null;
        if (!IsWorldAutoWalking && world_map_view != null && GodotObject.IsInstanceValid(world_map_view))
            world_map_view.ClearPreviewPath();
    }

    public void RecenterWorldCamera()
    {
        if (_runtime == null || _runtime_proxy == null || _runtime_proxy.IsBattleActive())
            return;
        world_map_view?.RecenterOnPlayer();
        if (!IsWorldAutoWalking)
        {
            _last_hover_preview_coord = null;
            world_map_view?.ClearPreviewPath();
        }
        RefreshWorldMinimapState();
    }

    internal void FocusWorldCameraOnCoord(Vector2I coord, string label)
    {
        if (_runtime == null || _runtime_proxy == null || _runtime_proxy.IsBattleActive())
            return;
        world_map_view?.FocusOnCoord(coord);
        RefreshWorldMinimapState();
        string targetLabel = string.IsNullOrWhiteSpace(label) ? "目标地点" : label.Trim();
        ShowTransientToast($"已定位到：{targetLabel} ({coord.X}, {coord.Y})");
    }

    public void OpenWorldLegendOverlay()
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
        )
        {
            return;
        }
        if (IsWorldSystemMenuOpen)
            CloseWorldSystemMenu();
        if (IsWorldMinimapOverviewOpen)
            CloseWorldMinimapOverview();
        _clear_world_move_hold();
        CancelWorldAutoWalk();
        HideWorldHoverTooltip();
        _world_legend_overlay?.Open();
        UpdateWorldCommandDockButtonActiveStates();
    }

    public void CloseWorldLegendOverlay()
    {
        if (_world_legend_overlay != null && GodotObject.IsInstanceValid(_world_legend_overlay))
            _world_legend_overlay.Close();
        UpdateWorldCommandDockButtonActiveStates();
    }

    public void ToggleWorldLegendOverlay()
    {
        if (IsWorldLegendOverlayOpen)
            CloseWorldLegendOverlay();
        else
            OpenWorldLegendOverlay();
    }

    public void CloseWorldMinimapOverview()
    {
        if (_world_minimap != null && GodotObject.IsInstanceValid(_world_minimap))
            _world_minimap.CloseOverview();
    }

    public void ToggleWorldMinimapOverview()
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
            || _world_minimap == null
            || !GodotObject.IsInstanceValid(_world_minimap)
        )
        {
            return;
        }
        if (!_world_minimap.IsOverviewOpen)
        {
            if (IsWorldSystemMenuOpen)
                CloseWorldSystemMenu();
            if (IsWorldLegendOverlayOpen)
                CloseWorldLegendOverlay();
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            RefreshWorldMinimapState();
        }
        _world_minimap.ToggleOverview();
    }

    private void OnWorldLegendOverlayClosed()
    {
        UpdateWorldCommandDockButtonActiveStates();
    }

    private void OnWorldMinimapCoordRequested(Vector2I coord)
    {
        if (_runtime == null || _runtime_proxy == null || _runtime_proxy.IsBattleActive())
            return;
        world_map_view?.FocusOnCoord(coord);
        RefreshWorldMinimapState();
    }

    private void OnWorldMinimapOverviewVisibilityChanged()
    {
        if (IsWorldMinimapOverviewOpen)
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            RefreshWorldMinimapState();
        }
        _update_responsive_log_layout();
    }

    private void OnWorldQuestEdgeArrowClicked(Vector2I coord)
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
            || IsWorldOverlayBlockingInput()
        )
        {
            return;
        }
        FocusWorldCameraOnCoord(coord, _tracked_quest_title);
    }

    private void OnWorldCameraTransformChanged()
    {
        if (_runtime == null || _runtime_proxy == null || _runtime_proxy.IsBattleActive())
            return;
        RefreshWorldMinimapState();
    }

    private void OnWorldMapHoverStateChanged(Vector2I? coord, Vector2 cursorLocalPos)
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
            || IsWorldOverlayBlockingInput()
            || !coord.HasValue
        )
        {
            HideWorldHoverTooltip();
            return;
        }

        WorldHoverCellInfo cellInfo = _runtime_proxy.GetWorldHoverCellInfoTyped(coord.Value);
        Vector2 cursorPos =
            world_map_view != null && GodotObject.IsInstanceValid(world_map_view)
                ? world_map_view.Position + cursorLocalPos
                : cursorLocalPos;
        _world_hover_tooltip?.ShowCellInfo(
            cellInfo,
            cursorPos,
            Size,
            _world_safe_inset_top,
            _world_safe_inset_bottom,
            _world_safe_inset_left,
            _world_safe_inset_right
        );

        if (IsWorldAutoWalking)
            return;

        Vector2I playerCoord = _runtime_proxy.GetPlayerCoord();
        if (
            _last_hover_preview_coord == coord.Value
            && _last_hover_preview_player_coord == playerCoord
        )
        {
            return;
        }
        _last_hover_preview_coord = coord.Value;
        _last_hover_preview_player_coord = playerCoord;

        if (
            coord.Value != playerCoord
            && cellInfo != null
            && cellInfo.FogState != WorldMapFogStateKind.Unexplored
        )
        {
            IReadOnlyList<Vector2I> path = ComputeWorldPath(playerCoord, coord.Value);
            if (path.Count > 0)
                world_map_view?.SetPreviewPath(path, isActiveWalk: false);
            else
                world_map_view?.ClearPreviewPath();
        }
        else
        {
            world_map_view?.ClearPreviewPath();
        }
    }

    internal IReadOnlyList<Vector2I> ComputeWorldPath(Vector2I start, Vector2I goal)
    {
        if (_runtime_proxy == null || start == goal)
            return Array.Empty<Vector2I>();

        WorldMapGridSystem grid = _runtime_proxy.GetGridSystem();
        WorldMapFogSystem fog = _runtime_proxy.GetFogSystem();
        WorldRuntimeData worldData = _runtime_proxy.GetWorldRuntimeData();
        string factionId = _runtime_proxy.GetPlayerFactionId();
        if (grid == null || fog == null || !grid.IsCellWalkable(goal))
            return Array.Empty<Vector2I>();

        int manhattan = Math.Abs(goal.X - start.X) + Math.Abs(goal.Y - start.Y);
        if (manhattan <= 0 || manhattan > WORLD_PATHFIND_MAX_STEPS)
            return Array.Empty<Vector2I>();

        WorldMapFogStateKind goalFog = WorldMapFogSystem.ToFogStateKind(
            fog.GetFogState(goal, factionId)
        );
        if (goalFog == WorldMapFogStateKind.Unexplored && manhattan > 1)
            return Array.Empty<Vector2I>();

        var avoidCoords = new HashSet<Vector2I>();
        if (worldData != null)
        {
            foreach (EncounterAnchorData anchor in worldData.EncounterAnchors)
            {
                if (
                    anchor == null
                    || anchor.is_cleared
                    || anchor.world_coord == start
                    || anchor.world_coord == goal
                )
                {
                    continue;
                }
                if (
                    WorldMapFogSystem.ToFogStateKind(fog.GetFogState(anchor.world_coord, factionId))
                    == WorldMapFogStateKind.Visible
                )
                {
                    avoidCoords.Add(anchor.world_coord);
                }
            }
            foreach (WorldMapEventData evt in worldData.WorldEvents)
            {
                if (
                    evt == null
                    || !evt.IsTriggerableSubmapEntry
                    || evt.WorldCoord == start
                    || evt.WorldCoord == goal
                )
                {
                    continue;
                }
                if (
                    WorldMapFogSystem.ToFogStateKind(fog.GetFogState(evt.WorldCoord, factionId))
                    != WorldMapFogStateKind.Unexplored
                )
                {
                    avoidCoords.Add(evt.WorldCoord);
                }
            }
        }

        var queue = new Queue<(Vector2I Coord, int Dist)>();
        var cameFrom = new Dictionary<Vector2I, Vector2I>();
        queue.Enqueue((start, 0));
        cameFrom[start] = start;

        while (queue.Count > 0)
        {
            (Vector2I current, int dist) = queue.Dequeue();
            if (dist >= WORLD_PATHFIND_MAX_STEPS)
                continue;

            for (int dirIndex = 0; dirIndex < WorldCardinalDirections.Length; dirIndex++)
            {
                Vector2I next = current + WorldCardinalDirections[dirIndex];
                if (cameFrom.ContainsKey(next) || !grid.IsCellWalkable(next))
                    continue;

                if (next != goal)
                {
                    if (avoidCoords.Contains(next))
                        continue;
                    WorldMapFogStateKind nextFog = WorldMapFogSystem.ToFogStateKind(
                        fog.GetFogState(next, factionId)
                    );
                    if (nextFog == WorldMapFogStateKind.Unexplored)
                        continue;
                }

                cameFrom[next] = current;
                if (next == goal)
                    return ReconstructWorldPath(cameFrom, start, goal);

                queue.Enqueue((next, dist + 1));
            }
        }

        return Array.Empty<Vector2I>();
    }

    private static List<Vector2I> ReconstructWorldPath(
        Dictionary<Vector2I, Vector2I> cameFrom,
        Vector2I start,
        Vector2I goal
    )
    {
        var path = new List<Vector2I>();
        Vector2I cursor = goal;
        while (cursor != start)
        {
            path.Add(cursor);
            if (!cameFrom.TryGetValue(cursor, out Vector2I prev) || prev == cursor)
                break;
            cursor = prev;
        }
        path.Reverse();
        return path;
    }

    private void HandleWorldMapCellClicked(Vector2I coord)
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
            || IsWorldOverlayBlockingInput()
        )
        {
            return;
        }

        CancelWorldAutoWalk();
        Vector2I playerCoord = _runtime_proxy.GetPlayerCoord();
        bool isImmediateTarget =
            coord == playerCoord
            || IsVisibleSettlementAt(coord)
            || IsAdjacentVisibleResourceNodeAt(coord, playerCoord);

        _runtime_proxy.SelectWorldCell(coord);

        if (
            isImmediateTarget
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
        )
        {
            return;
        }

        WorldMapFogSystem fog = _runtime_proxy.GetFogSystem();
        string factionId = _runtime_proxy.GetPlayerFactionId();
        if (fog == null)
            return;
        WorldMapFogStateKind targetFog = WorldMapFogSystem.ToFogStateKind(
            fog.GetFogState(coord, factionId)
        );
        if (targetFog == WorldMapFogStateKind.Unexplored)
            return;

        IReadOnlyList<Vector2I> path = ComputeWorldPath(playerCoord, coord);
        if (path.Count == 0)
            return;

        _auto_walk_path.Clear();
        _auto_walk_path.AddRange(path);
        _auto_walk_index = 0;
        _auto_walk_goal = coord;
        _auto_walk_origin_settlement_id = GetSettlementIdAtCoord(playerCoord);
        _auto_walk_step_timer = 0.0f;
        world_map_view?.SetPreviewPath(_auto_walk_path, isActiveWalk: true);
    }

    internal void CancelWorldAutoWalk()
    {
        bool wasWalking = IsWorldAutoWalking;
        _auto_walk_path.Clear();
        _auto_walk_index = 0;
        _auto_walk_goal = new Vector2I(-1, -1);
        _auto_walk_origin_settlement_id = "";
        _auto_walk_step_timer = 0.0f;
        if (wasWalking)
        {
            _last_hover_preview_coord = null;
            if (world_map_view != null && GodotObject.IsInstanceValid(world_map_view))
                world_map_view.ClearPreviewPath();
        }
    }

    private void ProcessWorldAutoWalk(float delta)
    {
        if (!IsWorldAutoWalking)
            return;
        if (
            _runtime_proxy == null
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
            || IsWorldOverlayBlockingInput()
        )
        {
            CancelWorldAutoWalk();
            return;
        }

        _auto_walk_step_timer -= delta;
        if (_auto_walk_step_timer > 0.0f)
            return;

        Vector2I currentCoord = _runtime_proxy.GetPlayerCoord();
        Vector2I nextCoord = _auto_walk_path[_auto_walk_index];
        Vector2I stepDir = nextCoord - currentCoord;
        if (Math.Abs(stepDir.X) + Math.Abs(stepDir.Y) != 1)
        {
            CancelWorldAutoWalk();
            return;
        }

        if (nextCoord != _auto_walk_goal && HasUnexpectedAutoWalkStopAt(currentCoord, nextCoord))
        {
            CancelWorldAutoWalk();
            ShowTransientToast("前方发现异常，已自动停步。");
            return;
        }

        RuntimeCommandResult moveResult = _runtime_proxy.CommandWorldMove(stepDir, 1);
        if (
            !moveResult.Ok
            || !IsWorldAutoWalking
            || _runtime_proxy == null
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
            || IsWorldOverlayBlockingInput()
            || _runtime_proxy.GetPlayerCoord() != nextCoord
        )
        {
            CancelWorldAutoWalk();
            return;
        }

        _auto_walk_index++;
        if (_auto_walk_index >= _auto_walk_path.Count)
        {
            CancelWorldAutoWalk();
            return;
        }

        _auto_walk_step_timer = WORLD_MOVE_REPEAT_INTERVAL;
        List<Vector2I> remaining = _auto_walk_path.GetRange(
            _auto_walk_index,
            _auto_walk_path.Count - _auto_walk_index
        );
        world_map_view?.SetPreviewPath(remaining, isActiveWalk: true);
    }

    private bool HasUnexpectedAutoWalkStopAt(Vector2I currentCoord, Vector2I nextCoord)
    {
        if (_runtime_proxy == null)
            return false;
        WorldRuntimeData worldData = _runtime_proxy.GetWorldRuntimeData();
        WorldMapFogSystem fog = _runtime_proxy.GetFogSystem();
        string factionId = _runtime_proxy.GetPlayerFactionId();
        if (worldData == null || fog == null)
            return false;

        WorldMapFogStateKind nextFog = WorldMapFogSystem.ToFogStateKind(
            fog.GetFogState(nextCoord, factionId)
        );
        if (nextFog == WorldMapFogStateKind.Visible)
        {
            foreach (EncounterAnchorData anchor in worldData.EncounterAnchors)
            {
                if (anchor != null && !anchor.is_cleared && anchor.world_coord == nextCoord)
                    return true;
            }
        }

        foreach (WorldMapEventData evt in worldData.WorldEvents)
        {
            if (evt != null && evt.IsTriggerableSubmapEntry && evt.WorldCoord == nextCoord)
                return true;
        }

        string nextSettlementId = GetSettlementIdAtCoord(nextCoord);
        if (
            !string.IsNullOrEmpty(nextSettlementId)
            && !string.Equals(nextSettlementId, _auto_walk_origin_settlement_id, StringComparison.Ordinal)
            && !string.Equals(
                nextSettlementId,
                GetSettlementIdAtCoord(currentCoord),
                StringComparison.Ordinal
            )
        )
        {
            return true;
        }

        return false;
    }

    private bool IsVisibleSettlementAt(Vector2I coord)
    {
        if (_runtime_proxy == null)
            return false;
        WorldMapFogSystem fog = _runtime_proxy.GetFogSystem();
        string factionId = _runtime_proxy.GetPlayerFactionId();
        if (
            fog == null
            || WorldMapFogSystem.ToFogStateKind(fog.GetFogState(coord, factionId))
                != WorldMapFogStateKind.Visible
        )
        {
            return false;
        }
        return !string.IsNullOrEmpty(GetSettlementIdAtCoord(coord));
    }

    private string GetSettlementIdAtCoord(Vector2I coord)
    {
        WorldRuntimeData worldData = _runtime_proxy?.GetWorldRuntimeData();
        if (worldData == null)
            return "";
        foreach (WorldMapSettlementRecordData settlement in worldData.Settlements)
        {
            if (settlement == null)
                continue;
            var rect = new Rect2I(settlement.Origin, settlement.FootprintSize);
            if (rect.HasPoint(coord))
                return settlement.SettlementId ?? "";
        }
        return "";
    }

    private bool IsAdjacentVisibleResourceNodeAt(Vector2I coord, Vector2I playerCoord)
    {
        if (_runtime_proxy == null)
            return false;
        int chebyshev = Math.Max(Math.Abs(coord.X - playerCoord.X), Math.Abs(coord.Y - playerCoord.Y));
        if (chebyshev > 1)
            return false;
        WorldMapFogSystem fog = _runtime_proxy.GetFogSystem();
        string factionId = _runtime_proxy.GetPlayerFactionId();
        if (
            fog == null
            || WorldMapFogSystem.ToFogStateKind(fog.GetFogState(coord, factionId))
                != WorldMapFogStateKind.Visible
        )
        {
            return false;
        }
        WorldRuntimeData worldData = _runtime_proxy.GetWorldRuntimeData();
        if (worldData == null)
            return false;
        foreach (WorldMapResourceNodeData node in worldData.ResourceNodes)
        {
            if (
                node != null
                && node.Exists
                && node.RemainingCharges > 0
                && node.WorldCoord == coord
            )
            {
                return true;
            }
        }
        return false;
    }

    private float GetBottomActionBarHeight()
    {
        if (
            bottom_action_bar != null
            && GodotObject.IsInstanceValid(bottom_action_bar)
            && bottom_action_bar.Size.Y > 0.0f
        )
        {
            return bottom_action_bar.Size.Y;
        }
        return 56.0f;
    }

    private float LayoutWorldMinimapAndComputeLogBottomMargin(
        Vector2 viewportSize,
        bool isBattleActive
    )
    {
        if (isBattleActive)
            return LOG_DOCK_BATTLE_BOTTOM_MARGIN;

        float bottomBarHeight = GetBottomActionBarHeight();
        if (_world_minimap == null || !GodotObject.IsInstanceValid(_world_minimap))
            return Mathf.Max(LOG_DOCK_DESIGN_BOTTOM_MARGIN, bottomBarHeight + 8.0f);

        Vector2 dockSize = _world_minimap.GetDockSize();
        float bottomOffset = bottomBarHeight + WORLD_MINIMAP_BOTTOM_GAP;
        float targetLeft = -WORLD_MINIMAP_RIGHT_MARGIN - dockSize.X;
        float targetTop = -bottomOffset - dockSize.Y;
        float targetRight = -WORLD_MINIMAP_RIGHT_MARGIN;
        float targetBottom = -bottomOffset;

        if (
            !Mathf.IsEqualApprox(_world_minimap.AnchorLeft, 1.0f)
            || !Mathf.IsEqualApprox(_world_minimap.AnchorRight, 1.0f)
            || !Mathf.IsEqualApprox(_world_minimap.AnchorTop, 1.0f)
            || !Mathf.IsEqualApprox(_world_minimap.AnchorBottom, 1.0f)
            || !Mathf.IsEqualApprox(_world_minimap.OffsetLeft, targetLeft)
            || !Mathf.IsEqualApprox(_world_minimap.OffsetTop, targetTop)
            || !Mathf.IsEqualApprox(_world_minimap.OffsetRight, targetRight)
            || !Mathf.IsEqualApprox(_world_minimap.OffsetBottom, targetBottom)
        )
        {
            _world_minimap.AnchorLeft = 1.0f;
            _world_minimap.AnchorRight = 1.0f;
            _world_minimap.AnchorTop = 1.0f;
            _world_minimap.AnchorBottom = 1.0f;
            _world_minimap.OffsetRight = targetRight;
            _world_minimap.OffsetLeft = targetLeft;
            _world_minimap.OffsetBottom = targetBottom;
            _world_minimap.OffsetTop = targetTop;
        }

        return Mathf.Max(
            LOG_DOCK_DESIGN_BOTTOM_MARGIN,
            bottomOffset + dockSize.Y + WORLD_LOG_MINIMAP_VERTICAL_GAP
        );
    }

    private void UpdateWorldCameraSafeInsets(
        Vector2 viewportSize,
        bool isBattleActive,
        float logDockWidth,
        float logDockRightMargin
    )
    {
        if (isBattleActive)
            return;

        float topInset = GetStatusPanelBottomY();
        float bottomInset = GetBottomActionBarHeight();
        float leftInset =
            _left_hud_column != null
            && GodotObject.IsInstanceValid(_left_hud_column)
            && _left_hud_column.Visible
                ? Mathf.Min(LEFT_HUD_COLUMN_RIGHT_EDGE + 8.0f, viewportSize.X * 0.30f)
                : 0.0f;

        float rightOccupied = 0.0f;
        if (
            _world_minimap != null
            && GodotObject.IsInstanceValid(_world_minimap)
            && _world_minimap.Visible
            && !_world_minimap.IsCollapsed
        )
        {
            rightOccupied = Mathf.Max(
                rightOccupied,
                _world_minimap.GetDockSize().X + WORLD_MINIMAP_RIGHT_MARGIN + 4.0f
            );
        }
        if (
            runtime_log_dock != null
            && GodotObject.IsInstanceValid(runtime_log_dock)
            && !runtime_log_dock.IsCollapsed()
        )
        {
            rightOccupied = Mathf.Max(rightOccupied, logDockWidth + logDockRightMargin + 8.0f);
        }
        float rightInset = Mathf.Min(rightOccupied, viewportSize.X * 0.30f);

        _world_safe_inset_left = leftInset;
        _world_safe_inset_top = topInset;
        _world_safe_inset_right = rightInset;
        _world_safe_inset_bottom = bottomInset;

        if (world_map_view != null && GodotObject.IsInstanceValid(world_map_view))
            world_map_view.SetCameraSafeInsets(leftInset, topInset, rightInset, bottomInset);
    }
}
