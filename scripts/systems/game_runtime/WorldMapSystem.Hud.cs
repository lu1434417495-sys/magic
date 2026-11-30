using System;
using System.Collections.Generic;
using System.Text;
using Godot;

public partial class WorldMapSystem
{
    private static readonly Color TELEMETRY_DAY_COLOR = new(0.96f, 0.87f, 0.62f, 1.0f);
    private static readonly Color TELEMETRY_DAWN_COLOR = new(0.98f, 0.82f, 0.48f, 1.0f);
    private static readonly Color TELEMETRY_NIGHT_COLOR = new(0.76f, 0.83f, 0.96f, 1.0f);
    private static readonly Color PARTY_DOT_HEALTHY_COLOR = new(0.28f, 0.82f, 0.52f, 1.0f);
    private static readonly Color PARTY_DOT_WARN_COLOR = new(0.93f, 0.69f, 0.26f, 1.0f);
    private static readonly Color PARTY_DOT_CRITICAL_COLOR = new(0.89f, 0.30f, 0.30f, 1.0f);
    private static readonly Color PARTY_DOT_DEAD_BG_COLOR = new(0.20f, 0.22f, 0.26f, 0.95f);
    private static readonly Color PARTY_DOT_DEAD_CROSS_COLOR = new(0.82f, 0.36f, 0.36f, 0.95f);
    private static readonly Color PARTY_DOT_RIM_COLOR = new(0.06f, 0.07f, 0.09f, 0.92f);
    private static readonly Color PARTY_DOT_LEADER_RING_COLOR = new(0.96f, 0.82f, 0.44f, 0.96f);

    public Button warehouse_button;
    public Button context_action_button;
    public Button recenter_button;
    public Button legend_button;
    public Button log_toggle_button;

    private HBoxContainer _telemetry_bar;
    private Label _telemetry_location_label;
    private Label _telemetry_time_label;
    private Button _telemetry_weather_button;
    private Label _telemetry_gold_label;
    private HBoxContainer _telemetry_party_status_box;
    private Control _telemetry_party_dots_canvas;
    private Button _telemetry_party_status_button;

    private Control _quest_tracker_location_row;
    private Label _quest_tracker_coord_label;
    private Button _quest_tracker_locate_button;

    private bool _has_party_weather_forecast;
    private StringName _weather_forecast_member_id = "";
    private bool _weather_button_forecast_styled;
    private bool _log_toggle_button_active_styled;
    private bool _legend_button_active_styled;
    private IReadOnlyList<WorldPartyMemberSummaryViewModel> _cached_party_members =
        Array.Empty<WorldPartyMemberSummaryViewModel>();

    private bool _tracked_quest_has_coord;
    private Vector2I _tracked_quest_coord = new(-1, -1);
    private string _tracked_quest_title = "";
    private bool _tracked_quest_claimable;

    private void BindWorldHudNodes()
    {
        _telemetry_bar = GetNodeOrNull<HBoxContainer>("%TelemetryBar");
        _telemetry_location_label = GetNodeOrNull<Label>("%TelemetryLocationLabel");
        _telemetry_time_label = GetNodeOrNull<Label>("%TelemetryTimeLabel");
        _telemetry_weather_button = GetNodeOrNull<Button>("%TelemetryWeatherButton");
        _telemetry_gold_label = GetNodeOrNull<Label>("%TelemetryGoldLabel");
        _telemetry_party_status_box = GetNodeOrNull<HBoxContainer>("%TelemetryPartyStatusBox");
        _telemetry_party_status_button = GetNodeOrNull<Button>("%TelemetryPartyStatusButton");

        if (_telemetry_party_status_box != null && _telemetry_party_dots_canvas == null)
        {
            _telemetry_party_dots_canvas = new Control
            {
                Name = "TelemetryPartyDotsCanvas",
                CustomMinimumSize = new Vector2(0.0f, 22.0f),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Pass,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            _telemetry_party_status_box.AddChild(_telemetry_party_dots_canvas);
            _telemetry_party_status_box.MoveChild(_telemetry_party_dots_canvas, 0);
        }

        warehouse_button = GetNodeOrNull<Button>("%WarehouseButton");
        context_action_button = GetNodeOrNull<Button>("%ContextActionButton");
        recenter_button = GetNodeOrNull<Button>("%RecenterButton");
        legend_button = GetNodeOrNull<Button>("%LegendButton");
        log_toggle_button = GetNodeOrNull<Button>("%LogToggleButton");

        _quest_tracker_location_row = GetNodeOrNull<Control>("%QuestTrackerLocationRow");
        _quest_tracker_coord_label = GetNodeOrNull<Label>("%QuestTrackerCoordLabel");
        _quest_tracker_locate_button = GetNodeOrNull<Button>("%QuestTrackerLocateButton");
    }

    private void ConnectWorldHudSignals()
    {
        if (_telemetry_weather_button != null)
            _telemetry_weather_button.Pressed += OnTelemetryWeatherButtonPressed;
        if (_telemetry_party_status_button != null)
            _telemetry_party_status_button.Pressed += _on_party_button_pressed;
        if (_telemetry_party_status_box != null)
            _telemetry_party_status_box.GuiInput += OnTelemetryPartyStatusGuiInput;
        if (_telemetry_party_dots_canvas != null)
        {
            _telemetry_party_dots_canvas.Draw += OnTelemetryPartyDotsDraw;
            _telemetry_party_dots_canvas.GuiInput += OnTelemetryPartyStatusGuiInput;
        }
        if (warehouse_button != null)
            warehouse_button.Pressed += OnWarehouseButtonPressed;
        if (context_action_button != null)
            context_action_button.Pressed += OnContextActionButtonPressed;
        if (recenter_button != null)
            recenter_button.Pressed += OnRecenterButtonPressed;
        if (legend_button != null)
            legend_button.Pressed += OnLegendButtonPressed;
        if (log_toggle_button != null)
            log_toggle_button.Pressed += OnLogToggleButtonPressed;
        if (_quest_tracker_locate_button != null)
            _quest_tracker_locate_button.Pressed += OnQuestTrackerLocatePressed;
    }

    private void DisconnectWorldHudSignals()
    {
        if (_telemetry_weather_button != null && GodotObject.IsInstanceValid(_telemetry_weather_button))
            _telemetry_weather_button.Pressed -= OnTelemetryWeatherButtonPressed;
        if (
            _telemetry_party_status_button != null
            && GodotObject.IsInstanceValid(_telemetry_party_status_button)
        )
        {
            _telemetry_party_status_button.Pressed -= _on_party_button_pressed;
        }
        if (
            _telemetry_party_status_box != null
            && GodotObject.IsInstanceValid(_telemetry_party_status_box)
        )
        {
            _telemetry_party_status_box.GuiInput -= OnTelemetryPartyStatusGuiInput;
        }
        if (
            _telemetry_party_dots_canvas != null
            && GodotObject.IsInstanceValid(_telemetry_party_dots_canvas)
        )
        {
            _telemetry_party_dots_canvas.Draw -= OnTelemetryPartyDotsDraw;
            _telemetry_party_dots_canvas.GuiInput -= OnTelemetryPartyStatusGuiInput;
        }
        if (warehouse_button != null && GodotObject.IsInstanceValid(warehouse_button))
            warehouse_button.Pressed -= OnWarehouseButtonPressed;
        if (context_action_button != null && GodotObject.IsInstanceValid(context_action_button))
            context_action_button.Pressed -= OnContextActionButtonPressed;
        if (recenter_button != null && GodotObject.IsInstanceValid(recenter_button))
            recenter_button.Pressed -= OnRecenterButtonPressed;
        if (legend_button != null && GodotObject.IsInstanceValid(legend_button))
            legend_button.Pressed -= OnLegendButtonPressed;
        if (log_toggle_button != null && GodotObject.IsInstanceValid(log_toggle_button))
            log_toggle_button.Pressed -= OnLogToggleButtonPressed;
        if (
            _quest_tracker_locate_button != null
            && GodotObject.IsInstanceValid(_quest_tracker_locate_button)
        )
        {
            _quest_tracker_locate_button.Pressed -= OnQuestTrackerLocatePressed;
        }
    }

    private void ClearWorldHudNodeRefs()
    {
        if (_telemetry_time_label != null && GodotObject.IsInstanceValid(_telemetry_time_label))
            _telemetry_time_label.RemoveThemeColorOverride("font_color");

        _telemetry_bar = null;
        _telemetry_location_label = null;
        _telemetry_time_label = null;
        _telemetry_weather_button = null;
        _telemetry_gold_label = null;
        _telemetry_party_status_box = null;
        _telemetry_party_dots_canvas = null;
        _telemetry_party_status_button = null;

        warehouse_button = null;
        context_action_button = null;
        recenter_button = null;
        legend_button = null;
        log_toggle_button = null;

        _quest_tracker_location_row = null;
        _quest_tracker_coord_label = null;
        _quest_tracker_locate_button = null;

        _has_party_weather_forecast = false;
        _weather_forecast_member_id = "";
        _weather_button_forecast_styled = false;
        _log_toggle_button_active_styled = false;
        _legend_button_active_styled = false;
        _cached_party_members = Array.Empty<WorldPartyMemberSummaryViewModel>();
        _tracked_quest_has_coord = false;
        _tracked_quest_coord = new Vector2I(-1, -1);
        _tracked_quest_title = "";
        _tracked_quest_claimable = false;
    }

    private void UpdateWorldTelemetryBar(
        WorldRuntimeViewModel worldViewModel,
        bool isBattleActive,
        bool isModalOpen
    )
    {
        if (worldViewModel == null)
            return;

        if (_telemetry_location_label != null)
        {
            string mapName = (worldViewModel.ActiveMapDisplayName ?? "").Trim();
            Vector2I coord = worldViewModel.PlayerCoord;
            string cellSummary = (worldViewModel.CurrentCellSummary ?? "").Trim();
            bool hasNamedCellSummary =
                !string.IsNullOrEmpty(cellSummary)
                && !cellSummary.StartsWith("野外", StringComparison.Ordinal);

            string locationText;
            if (!string.IsNullOrEmpty(mapName) && hasNamedCellSummary)
                locationText = $"◆ {mapName} · ({coord.X}, {coord.Y}) · {cellSummary}";
            else if (!string.IsNullOrEmpty(mapName))
                locationText = $"◆ {mapName} · ({coord.X}, {coord.Y})";
            else if (hasNamedCellSummary)
                locationText = $"◆ ({coord.X}, {coord.Y}) · {cellSummary}";
            else
                locationText = $"◆ ({coord.X}, {coord.Y})";

            _telemetry_location_label.Text = locationText;
            _telemetry_location_label.TooltipText = locationText;
        }

        if (_telemetry_time_label != null)
        {
            int dayNumber = Math.Max(worldViewModel.WorldDay, 1);
            int worldStep = Math.Max(worldViewModel.WorldStep, 0);
            int dayStep = Math.Clamp(worldViewModel.DayStep, 0, WorldTimeSystem.StepsPerDay - 1);
            string phaseText;
            Color phaseColor;
            if (worldViewModel.IsDawn)
            {
                phaseText = "☀ 黎明";
                phaseColor = TELEMETRY_DAWN_COLOR;
            }
            else if (worldViewModel.IsNight)
            {
                phaseText = "☽ 夜晚";
                phaseColor = TELEMETRY_NIGHT_COLOR;
            }
            else
            {
                phaseText = "☀ 白昼";
                phaseColor = TELEMETRY_DAY_COLOR;
            }
            _telemetry_time_label.Text = $"第 {dayNumber} 天 · {phaseText}";
            _telemetry_time_label.AddThemeColorOverride("font_color", phaseColor);
            _telemetry_time_label.TooltipText =
                $"世界第 {worldStep} 步 · 今日 {dayStep + 1}/{WorldTimeSystem.StepsPerDay} 步";
        }

        if (_telemetry_weather_button != null)
        {
            WorldWeatherSnapshot weather =
                worldViewModel.CurrentWeather ?? WorldWeatherSnapshot.Unknown;
            string weatherLabel = FormatWeatherBadgeLabel(weather);
            bool hasForecast = worldViewModel.HasPartyWeatherForecast;
            _has_party_weather_forecast = hasForecast;
            _weather_forecast_member_id = worldViewModel.WeatherForecastMemberId;

            ApplyWeatherBadgeStyle(hasForecast, force: false);
            if (hasForecast)
            {
                _telemetry_weather_button.Text = $"{weatherLabel} ✦";
                _telemetry_weather_button.Disabled = isBattleActive || isModalOpen;
                _telemetry_weather_button.MouseDefaultCursorShape = CursorShape.PointingHand;
                _telemetry_weather_button.TooltipText =
                    "拥有天气预测能力，点击前往队伍探索页查看未来天气";
            }
            else
            {
                _telemetry_weather_button.Text = weatherLabel;
                _telemetry_weather_button.Disabled = true;
                _telemetry_weather_button.MouseDefaultCursorShape = CursorShape.Arrow;
                _telemetry_weather_button.TooltipText = "当前队伍未装备天气预测能力";
            }
        }

        if (_telemetry_gold_label != null)
        {
            _telemetry_gold_label.Text = $"◈ {worldViewModel.PartyGold} G";
            _telemetry_gold_label.TooltipText = "队伍当前持有金币";
        }

        UpdateTelemetryPartyStatusDots(worldViewModel.PartyMembers, isBattleActive, isModalOpen);
    }

    private void UpdateTelemetryPartyStatusDots(
        IReadOnlyList<WorldPartyMemberSummaryViewModel> partyMembers,
        bool isBattleActive,
        bool isModalOpen
    )
    {
        _cached_party_members = partyMembers ?? Array.Empty<WorldPartyMemberSummaryViewModel>();
        int totalCount = _cached_party_members.Count;
        int aliveCount = 0;

        var tooltipBuilder = new StringBuilder();
        tooltipBuilder.Append("队伍状态（点击管理队伍）");
        for (int index = 0; index < totalCount; index++)
        {
            WorldPartyMemberSummaryViewModel member = _cached_party_members[index];
            if (!member.IsDead)
                aliveCount++;
            tooltipBuilder.Append('\n');
            tooltipBuilder.Append(member.IsLeader ? "★ " : "• ");
            tooltipBuilder.Append(
                string.IsNullOrWhiteSpace(member.DisplayName)
                    ? member.MemberId.ToString()
                    : member.DisplayName
            );
            tooltipBuilder.Append("：");
            tooltipBuilder.Append(
                member.IsDead ? "阵亡" : $"{member.CurrentHp}/{Math.Max(member.MaxHp, 1)} HP"
            );
        }
        string partyTooltip = tooltipBuilder.ToString();

        if (_telemetry_party_dots_canvas != null && GodotObject.IsInstanceValid(_telemetry_party_dots_canvas))
        {
            float dotsWidth = totalCount > 0 ? totalCount * 16.0f + 4.0f : 0.0f;
            _telemetry_party_dots_canvas.CustomMinimumSize = new Vector2(dotsWidth, 22.0f);
            _telemetry_party_dots_canvas.Visible = totalCount > 0;
            _telemetry_party_dots_canvas.TooltipText = partyTooltip;
            _telemetry_party_dots_canvas.QueueRedraw();
        }
        if (_telemetry_party_status_box != null)
            _telemetry_party_status_box.TooltipText = partyTooltip;
        if (_telemetry_party_status_button != null)
        {
            _telemetry_party_status_button.Text =
                aliveCount == totalCount ? $"{totalCount}人" : $"{aliveCount}/{totalCount}";
            _telemetry_party_status_button.Disabled = isBattleActive || isModalOpen;
            _telemetry_party_status_button.TooltipText = partyTooltip;
        }
    }

    private void OnTelemetryPartyDotsDraw()
    {
        if (
            _telemetry_party_dots_canvas == null
            || !GodotObject.IsInstanceValid(_telemetry_party_dots_canvas)
            || _cached_party_members == null
            || _cached_party_members.Count == 0
        )
        {
            return;
        }

        float centerY = _telemetry_party_dots_canvas.Size.Y * 0.5f;
        const float spacing = 16.0f;
        const float dotRadius = 5.0f;

        for (int index = 0; index < _cached_party_members.Count; index++)
        {
            WorldPartyMemberSummaryViewModel member = _cached_party_members[index];
            Vector2 center = new(8.0f + index * spacing, centerY);

            if (member.IsLeader)
            {
                _telemetry_party_dots_canvas.DrawArc(
                    center,
                    dotRadius + 2.2f,
                    0.0f,
                    Mathf.Tau,
                    20,
                    PARTY_DOT_LEADER_RING_COLOR,
                    1.3f,
                    true
                );
            }

            _telemetry_party_dots_canvas.DrawCircle(center, dotRadius + 0.8f, PARTY_DOT_RIM_COLOR);

            if (member.IsDead)
            {
                _telemetry_party_dots_canvas.DrawCircle(center, dotRadius, PARTY_DOT_DEAD_BG_COLOR);
                const float crossHalf = 3.0f;
                _telemetry_party_dots_canvas.DrawLine(
                    center + new Vector2(-crossHalf, -crossHalf),
                    center + new Vector2(crossHalf, crossHalf),
                    PARTY_DOT_DEAD_CROSS_COLOR,
                    1.5f,
                    true
                );
                _telemetry_party_dots_canvas.DrawLine(
                    center + new Vector2(crossHalf, -crossHalf),
                    center + new Vector2(-crossHalf, crossHalf),
                    PARTY_DOT_DEAD_CROSS_COLOR,
                    1.5f,
                    true
                );
            }
            else
            {
                float ratio =
                    member.MaxHp > 0 ? (float)member.CurrentHp / member.MaxHp : 0.0f;
                Color fill = ratio >= 0.70f
                    ? PARTY_DOT_HEALTHY_COLOR
                    : ratio >= 0.30f
                        ? PARTY_DOT_WARN_COLOR
                        : PARTY_DOT_CRITICAL_COLOR;
                _telemetry_party_dots_canvas.DrawCircle(center, dotRadius, fill);
            }
        }
    }

    private void OnTelemetryPartyStatusGuiInput(InputEvent @event)
    {
        if (
            @event is InputEventMouseButton mouseEvent
            && mouseEvent.Pressed
            && mouseEvent.ButtonIndex == MouseButton.Left
        )
        {
            _on_party_button_pressed();
        }
    }

    private void ApplyWeatherBadgeStyle(bool hasForecast, bool force)
    {
        if (_telemetry_weather_button == null)
            return;
        if (!force && _weather_button_forecast_styled == hasForecast)
            return;

        _weather_button_forecast_styled = hasForecast;
        _telemetry_weather_button.ThemeTypeVariation = hasForecast
            ? "ChronicleHudWeatherForecast"
            : "ChronicleHudWeatherMuted";
    }

    private static string FormatWeatherBadgeLabel(WorldWeatherSnapshot weather)
    {
        if (weather == null || !weather.AllowsNaturalWeather)
            return "◌ 无自然天气";
        string icon = weather.Kind switch
        {
            WorldWeatherKind.Rain => "☂",
            WorldWeatherKind.Thunderstorm => "⚡",
            _ => "☀",
        };
        string displayName = string.IsNullOrWhiteSpace(weather.DisplayName)
            ? "晴"
            : weather.DisplayName.Trim();
        return $"{icon} {displayName}";
    }

    private void UpdateWorldCommandDock(
        WorldRuntimeViewModel worldViewModel,
        bool isBattleActive,
        bool isModalOpen
    )
    {
        bool overlayBlocking = IsWorldOverlayBlockingInput();
        bool disableCore = isBattleActive || isModalOpen;

        if (warehouse_button != null)
            warehouse_button.Disabled = disableCore;
        if (recenter_button != null)
            recenter_button.Disabled = disableCore;
        if (legend_button != null)
            legend_button.Disabled = disableCore;
        if (log_toggle_button != null)
            log_toggle_button.Disabled = disableCore;

        if (context_action_button != null)
        {
            WorldContextActionViewModel contextAction =
                worldViewModel?.ContextAction ?? WorldContextActionViewModel.None;
            bool showContext =
                !isBattleActive
                && contextAction.IsAvailable
                && !string.IsNullOrWhiteSpace(contextAction.Label);
            context_action_button.Visible = showContext;
            if (showContext)
            {
                context_action_button.Text = contextAction.Label;
                context_action_button.Disabled = isModalOpen || overlayBlocking;
            }
        }

        UpdateWorldCommandDockButtonActiveStates();
    }

    private void UpdateWorldCommandDockButtonActiveStates()
    {
        bool logExpanded =
            runtime_log_dock != null
            && GodotObject.IsInstanceValid(runtime_log_dock)
            && !runtime_log_dock.IsCollapsed();
        if (log_toggle_button != null && _log_toggle_button_active_styled != logExpanded)
        {
            _log_toggle_button_active_styled = logExpanded;
            log_toggle_button.ThemeTypeVariation = logExpanded
                ? "ChronicleHudToggleActive"
                : "ChronicleHudBarButton";
        }

        bool legendOpen = IsWorldLegendOverlayOpen;
        if (legend_button != null && _legend_button_active_styled != legendOpen)
        {
            _legend_button_active_styled = legendOpen;
            legend_button.ThemeTypeVariation = legendOpen
                ? "ChronicleHudToggleActive"
                : "ChronicleHudBarButton";
        }
    }

    private void OnTelemetryWeatherButtonPressed()
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || !_has_party_weather_forecast
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
            || IsWorldOverlayBlockingInput()
        )
        {
            return;
        }
        _clear_world_move_hold();
        CancelWorldAutoWalk();
        HideWorldHoverTooltip();
        _runtime_proxy.CommandOpenParty();
        if (_weather_forecast_member_id != "")
            _runtime_proxy.CommandSelectPartyMember(_weather_forecast_member_id);
        party_management_window?.SelectExplorationTab();
    }

    private void OnWarehouseButtonPressed()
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
        _clear_world_move_hold();
        CancelWorldAutoWalk();
        HideWorldHoverTooltip();
        _runtime_proxy.CommandOpenPartyWarehouse();
    }

    private void OnContextActionButtonPressed()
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
        _clear_world_move_hold();
        CancelWorldAutoWalk();
        HideWorldHoverTooltip();
        _runtime_proxy.CommandTriggerWorldContextAction();
    }

    private void OnRecenterButtonPressed()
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
        RecenterWorldCamera();
    }

    private void OnLegendButtonPressed()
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
        _clear_world_move_hold();
        CancelWorldAutoWalk();
        HideWorldHoverTooltip();
        ToggleWorldLegendOverlay();
    }

    private void OnLogToggleButtonPressed()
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
        runtime_log_dock?.ToggleCollapsed();
        UpdateWorldCommandDockButtonActiveStates();
    }

    private void OnQuestTrackerLocatePressed()
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || !_tracked_quest_has_coord
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
            || IsWorldOverlayBlockingInput()
        )
        {
            return;
        }
        FocusWorldCameraOnCoord(_tracked_quest_coord, _tracked_quest_title);
    }
}
