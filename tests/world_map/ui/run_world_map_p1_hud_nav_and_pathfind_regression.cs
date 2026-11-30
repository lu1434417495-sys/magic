using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Comprehensive P1 regression covering WorldRuntimeViewModel, 5-zone top telemetry bar,
/// weather forecast Exploration-tab jump, partitioned World Command Dock + context actions,
/// Chronicle hover highlight + tooltip, QuestTrackerPanel text order + Locate focus,
/// 4-step zoom, free pan + Space/Home/Recenter, safe-area centering, Legend (H) &amp; Overview (M)
/// Esc priority, Minimap collapse/no-overlap with expanded RuntimeLogDock, off-screen quest arrow,
/// smooth keyboard repeat (&lt;=0.20s), 4-directional hostile-avoiding pathfinding, and click-to-pathfind auto-stop.
/// </summary>
public partial class run_world_map_p1_hud_nav_and_pathfind_regression : LifecycleTestSceneTree
{
    private const string AshenWorldConfig = "ashen_intersection";
    private const string WeatherForecastTrinketId = "acc_storm_walker_trinket_6";
    private const string WeatherForecastSlotId = "special_trinket";
    private const string AshenContractQuestId = "ashen_embers";
    private static readonly PackedScene WorldMapScene = GD.Load<PackedScene>(
        "res://scenes/main/world_map.tscn"
    );

    private readonly TestHarness _test = new();
    private GameSession _gameSession;

    public override async void _Initialize()
    {
        try
        {
            try
            {
                await EnsureGameSession();
                await ResetSession();
                await RunAllChecksAsync();
            }
            finally
            {
                await Cleanup();
            }
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(
                _test.Finish("World map P1 HUD, navigation, minimap, hover, and pathfind regression")
            );
        }
    }

    private async Task RunAllChecksAsync()
    {
        new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
        await ProcessFrames(3);

        Error createError = (Error)_gameSession.StartNewGame(AshenWorldConfig);
        _test.Eq(createError, Error.Ok, "P1 回归前置：应能创建灰烬交界世界。");
        if (createError != Error.Ok)
            return;

        WorldMapSystem worldMap = WorldMapScene.Instantiate<WorldMapSystem>();
        Root.AddChild(worldMap);
        await ProcessFrames(3);

        try
        {
            await VerifyViewModelAndTelemetryBarAsync(worldMap);
            await VerifyWorldCommandDockAndContextActionsAsync(worldMap);
            await VerifyHoverTooltipAndQuestTrackerAsync(worldMap);
            await VerifyCameraOverlaysMinimapAndQuestArrowAsync(worldMap);
            await VerifySmoothKeyboardRepeatAndPathfindingAsync(worldMap);
        }
        finally
        {
            await DisposeNode(worldMap);
        }
    }

    private async Task VerifyViewModelAndTelemetryBarAsync(WorldMapSystem worldMap)
    {
        GameRuntimeFacade runtime = worldMap._runtime;
        PartyState party = runtime.GetPartyState();
        WorldRuntimeViewModel vm = runtime.GetWorldRuntimeViewModel(0);

        _test.True(vm.WorldDay >= 1, $"P1：WorldDay 应 >= 1，actual={vm.WorldDay}。");
        _test.True(
            vm.DayStep >= 0 && vm.DayStep < WorldTimeSystem.StepsPerDay,
            $"P1：DayStep 应落在 [0, {WorldTimeSystem.StepsPerDay - 1}]，actual={vm.DayStep}。"
        );
        _test.Eq(
            vm.IsNight,
            WorldTimeSystem.IsNightStep(vm.WorldStep),
            "P1：WorldRuntimeViewModel.IsNight 应与 WorldTimeSystem 一致。"
        );
        _test.Eq(
            vm.PartyGold,
            party?.gold ?? 0,
            "P1：WorldRuntimeViewModel.PartyGold 应与 PartyState.gold 一致。"
        );
        _test.True(
            vm.PartyMembers != null && vm.PartyMembers.Count >= 1,
            $"P1：WorldRuntimeViewModel.PartyMembers 应至少包含 1 名队员，actual={vm.PartyMembers?.Count ?? 0}。"
        );
        if (vm.PartyMembers != null)
        {
            foreach (WorldPartyMemberSummaryViewModel member in vm.PartyMembers)
            {
                _test.True(
                    member.MaxHp >= 1 && member.CurrentHp >= 0 && member.CurrentHp <= member.MaxHp,
                    $"P1：队员 {member.MemberId} HP 应有效，actual={member.CurrentHp}/{member.MaxHp}。"
                );
            }
        }
        _test.True(
            !string.IsNullOrWhiteSpace(vm.CurrentCellSummary),
            "P1：CurrentCellSummary 应包含当前所在格摘要。"
        );
        _test.True(
            vm.CurrentWeather != null,
            "P1：WorldRuntimeViewModel.CurrentWeather 不应为空。"
        );
        _test.False(
            vm.HasPartyWeatherForecast,
            "P1：初始未装备预测道具时 HasPartyWeatherForecast 应为 false。"
        );
        _test.True(
            vm.ContextAction.IsAvailable
                && vm.ContextAction.Kind == WorldContextActionKind.EnterSettlement,
            $"P1：出生在起始据点时 ContextAction 应为 EnterSettlement，actual={vm.ContextAction.Kind}, avail={vm.ContextAction.IsAvailable}。"
        );

        HBoxContainer telemetryBar = worldMap.GetNodeOrNull<HBoxContainer>("%TelemetryBar");
        Label locationLabel = worldMap.GetNodeOrNull<Label>("%TelemetryLocationLabel");
        Label timeLabel = worldMap.GetNodeOrNull<Label>("%TelemetryTimeLabel");
        Button weatherButton = worldMap.GetNodeOrNull<Button>("%TelemetryWeatherButton");
        Label goldLabel = worldMap.GetNodeOrNull<Label>("%TelemetryGoldLabel");
        HBoxContainer partyStatusBox = worldMap.GetNodeOrNull<HBoxContainer>(
            "%TelemetryPartyStatusBox"
        );

        _test.True(
            telemetryBar != null
                && locationLabel != null
                && timeLabel != null
                && weatherButton != null
                && goldLabel != null
                && partyStatusBox != null,
            "P1：顶部 5 区遥测条所有核心控件必须存在。"
        );
        _test.True(
            worldMap.status_panel != null && worldMap.status_panel.Size.Y <= 48.0f,
            $"P1：1280×720 下顶部遥测条 StatusPanel 高度应保持 <= 48px，actual={worldMap.status_panel?.Size.Y}。"
        );
        if (locationLabel != null)
        {
            _test.True(
                !string.IsNullOrWhiteSpace(locationLabel.Text),
                "P1：TelemetryLocationLabel 应显示位置与坐标摘要。"
            );
        }
        if (timeLabel != null)
        {
            _test.True(
                timeLabel.Text.Contains($"第 {vm.WorldDay} 天", StringComparison.Ordinal),
                $"P1：TelemetryTimeLabel 应显示天数，actual={timeLabel.Text}。"
            );
        }
        if (goldLabel != null)
        {
            _test.True(
                goldLabel.Text.Contains($"{vm.PartyGold} G", StringComparison.Ordinal),
                $"P1：TelemetryGoldLabel 应显示队伍金币，actual={goldLabel.Text}。"
            );
        }
        if (weatherButton != null)
        {
            _test.True(
                weatherButton.Disabled,
                "P1：未装备天气预测能力时，天气徽章按钮应处于禁用状态。"
            );
        }

        // Equip storm_walker_trinket (weather_forecast) on party leader and verify badge enables + jumps to Exploration tab.
        PartyMemberState leader = party?.GetMemberState(party.leader_member_id);
        _test.True(leader?.equipment_state != null, "P1：队长装备状态应存在。");
        if (leader?.equipment_state != null && weatherButton != null)
        {
            bool equipped = leader.equipment_state.SetEquippedEntry(
                WeatherForecastSlotId,
                WeatherForecastTrinketId,
                new StringName[] { WeatherForecastSlotId },
                EquipmentInstanceState.CreateInstance(
                    WeatherForecastTrinketId,
                    "p1_test_weather_trinket"
                )
            );
            _test.True(equipped, "P1：应能为队长装备风暴行者风暴瓶以获得天气预测能力。");
            try
            {
                WorldRuntimeViewModel forecastVm = runtime.GetWorldRuntimeViewModel(0);
                _test.True(
                    forecastVm.HasPartyWeatherForecast,
                    "P1：装备风暴瓶后 WorldRuntimeViewModel.HasPartyWeatherForecast 应为 true。"
                );
                _test.Eq(
                    forecastVm.WeatherForecastMemberId,
                    leader.member_id,
                    "P1：WeatherForecastMemberId 应指向持有天气预测能力的队员。"
                );

                worldMap.RenderFromRuntime(false);
                await ProcessFrames(1);
                _test.False(
                    weatherButton.Disabled,
                    "P1：拥有天气预测能力时，天气徽章按钮应可点击。"
                );
                _test.True(
                    weatherButton.Text.Contains("✦", StringComparison.Ordinal),
                    $"P1：拥有天气预测能力时，天气徽章应显示高亮星标，actual={weatherButton.Text}。"
                );

                weatherButton.EmitSignal(BaseButton.SignalName.Pressed);
                await ProcessFrames(2);
                _test.Eq(
                    runtime.GetActiveModalId(),
                    "party",
                    "P1：点击天气预测徽章应打开队伍管理窗口。"
                );
                _test.True(
                    worldMap.party_management_window != null
                        && worldMap.party_management_window.Visible,
                    "P1：点击天气预测徽章后 PartyManagementWindow 应可见。"
                );

                TabContainer detailsTabs =
                    worldMap.party_management_window?.GetNodeOrNull<TabContainer>("%DetailsTabs");
                _test.True(detailsTabs != null, "P1：PartyManagementWindow 应包含 %DetailsTabs。");
                if (detailsTabs != null)
                {
                    Control activeTab = detailsTabs.GetTabControl(detailsTabs.CurrentTab);
                    _test.Eq(
                        activeTab?.Name.ToString(),
                        "探索",
                        $"P1：点击天气预测徽章后应自动切到探索页，actual={activeTab?.Name}。"
                    );

                    // Also directly verify SelectExplorationTab() switches back from tab 0 to 探索.
                    detailsTabs.CurrentTab = 0;
                    _test.True(
                        worldMap.party_management_window.SelectExplorationTab(),
                        "P1：SelectExplorationTab() 应返回 true。"
                    );
                    _test.Eq(
                        detailsTabs.GetTabControl(detailsTabs.CurrentTab)?.Name.ToString(),
                        "探索",
                        "P1：SelectExplorationTab() 应切换到探索页。"
                    );
                }

                worldMap._runtime_proxy.CommandCloseActiveModal();
                await ProcessFrames(1);
            }
            finally
            {
                leader.equipment_state.ClearSlot(WeatherForecastSlotId);
                worldMap.RenderFromRuntime(false);
                await ProcessFrames(1);
            }

            _test.True(
                weatherButton.Disabled,
                "P1：卸下天气预测装备后天气徽章应恢复禁用。"
            );
        }
    }

    private async Task VerifyWorldCommandDockAndContextActionsAsync(WorldMapSystem worldMap)
    {
        GameRuntimeFacade runtime = worldMap._runtime;

        Button partyBtn = worldMap.GetNodeOrNull<Button>("%PartyButton");
        Button warehouseBtn = worldMap.GetNodeOrNull<Button>("%WarehouseButton");
        Button questBtn = worldMap.GetNodeOrNull<Button>("%QuestButton");
        Button promotionBtn = worldMap.GetNodeOrNull<Button>("%PromotionReminderButton");
        Button contextBtn = worldMap.GetNodeOrNull<Button>("%ContextActionButton");
        Button recenterBtn = worldMap.GetNodeOrNull<Button>("%RecenterButton");
        Button legendBtn = worldMap.GetNodeOrNull<Button>("%LegendButton");
        Button logToggleBtn = worldMap.GetNodeOrNull<Button>("%LogToggleButton");
        Button menuBtn = worldMap.GetNodeOrNull<Button>("%MenuButton");

        _test.True(
            partyBtn != null
                && warehouseBtn != null
                && questBtn != null
                && promotionBtn != null
                && contextBtn != null
                && recenterBtn != null
                && legendBtn != null
                && logToggleBtn != null
                && menuBtn != null,
            "P1：底栏分区命令坞应包含左组、中区上下文槽与右组工具全部 9 个按钮节点。"
        );

        // Verify 1280x720 horizontal bounds & partition ordering with zero overflow/clipping.
        Button[] allDockButtons =
        {
            partyBtn,
            warehouseBtn,
            questBtn,
            promotionBtn,
            contextBtn,
            recenterBtn,
            legendBtn,
            logToggleBtn,
            menuBtn,
        };
        foreach (Button btn in allDockButtons)
        {
            if (btn == null || !btn.Visible)
                continue;
            Rect2 rect = btn.GetGlobalRect();
            _test.True(
                rect.Position.X >= -0.5f && rect.End.X <= 1280.5f && rect.Size.X > 0.0f,
                $"P1：1280×720 下底栏按钮 {btn.Name} 不得水平溢出或被裁切，rect={rect}。"
            );
        }
        if (questBtn != null && contextBtn != null && contextBtn.Visible && recenterBtn != null)
        {
            _test.True(
                questBtn.GetGlobalRect().End.X <= contextBtn.GetGlobalRect().Position.X + 1.0f
                    && contextBtn.GetGlobalRect().End.X <= recenterBtn.GetGlobalRect().Position.X + 1.0f,
                "P1：底栏三分区应保持 左组 <= 中区上下文槽 <= 右组工具 的严格顺序。"
            );
        }

        // Verify I hotkey opens Party Warehouse, then close cleanly.
        using (var iKey = new InputEventKey { Keycode = Key.I, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(iKey), "P1：按 I 键应触发打开队伍仓库。");
        }
        await ProcessFrames(2);
        _test.Eq(
            runtime.GetActiveModalId(),
            "warehouse",
            "P1：按 I 键后 ActiveModalId 应为 warehouse。"
        );
        worldMap._runtime_proxy.CommandCloseActiveModal();
        await ProcessFrames(1);
        _test.Eq(runtime.GetActiveModalId(), "", "P1：关闭仓库窗口后 ActiveModalId 应清空。");

        // Verify %WarehouseButton opens Party Warehouse, then close cleanly.
        warehouseBtn?.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(2);
        _test.Eq(
            runtime.GetActiveModalId(),
            "warehouse",
            "P1：点击底栏 %WarehouseButton 应打开队伍仓库。"
        );
        worldMap._runtime_proxy.CommandCloseActiveModal();
        await ProcessFrames(1);

        // Verify %ContextActionButton on starting settlement + Enter hotkey + click.
        _test.True(
            contextBtn != null
                && contextBtn.Visible
                && contextBtn.Text.Contains("进入", StringComparison.Ordinal)
                && contextBtn.Text.Contains("Enter", StringComparison.Ordinal),
            $"P1：位于起始据点时 %ContextActionButton 应显示“进入... · Enter”，visible={contextBtn?.Visible}, text={contextBtn?.Text}。"
        );
        using (var enterKey = new InputEventKey { Keycode = Key.Enter, Pressed = true })
        {
            _test.True(
                worldMap._handle_world_input(enterKey),
                "P1：在据点上按 Enter 应触发上下文主操作打开据点。"
            );
        }
        await ProcessFrames(2);
        _test.Eq(
            runtime.GetActiveModalId(),
            "settlement",
            "P1：按 Enter 后应打开据点窗口。"
        );
        worldMap._runtime_proxy.CommandCloseActiveModal();
        await ProcessFrames(1);

        contextBtn?.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(2);
        _test.Eq(
            runtime.GetActiveModalId(),
            "settlement",
            "P1：点击 %ContextActionButton 应打开据点窗口。"
        );
        worldMap._runtime_proxy.CommandCloseActiveModal();
        await ProcessFrames(1);

        // Move onto the submap gate at (52, 49), dismiss auto-prompt, and verify EnterSubmap context action.
        Vector2I startCoord = runtime.GetPlayerCoord();
        WorldRuntimeData worldData = runtime.GetActiveWorldRuntimeData();
        WorldMapEventData submapGate = FindSubmapGate(worldData);
        _test.True(submapGate != null, "P1：灰烬交界应存在子地图入口事件。");
        if (submapGate != null)
        {
            MovePlayerDirectlyToward(runtime, submapGate.WorldCoord, maxSteps: 20);
            if (runtime.GetActiveModalId() == "submap_confirm")
                worldMap._runtime_proxy.CommandCloseActiveModal();
            worldMap.RenderFromRuntime(false);
            await ProcessFrames(1);

            _test.Eq(
                runtime.GetPlayerCoord(),
                submapGate.WorldCoord,
                $"P1：玩家应站在子地图入口格 {submapGate.WorldCoord} 上。"
            );
            WorldRuntimeViewModel gateVm = runtime.GetWorldRuntimeViewModel(0);
            _test.Eq(
                gateVm.ContextAction.Kind,
                WorldContextActionKind.EnterSubmap,
                $"P1：站在子地图入口格时 ContextAction 应为 EnterSubmap，actual={gateVm.ContextAction.Kind}。"
            );
            _test.True(
                contextBtn != null
                    && contextBtn.Visible
                    && contextBtn.Text.Contains("Enter", StringComparison.Ordinal),
                $"P1：站在子地图入口格时 %ContextActionButton 应可见并提示 Enter，text={contextBtn?.Text}。"
            );

            contextBtn?.EmitSignal(BaseButton.SignalName.Pressed);
            await ProcessFrames(2);
            _test.Eq(
                runtime.GetActiveModalId(),
                "submap_confirm",
                "P1：在子地图入口点击 %ContextActionButton 应弹出子地图确认窗口。"
            );
            worldMap._runtime_proxy.CommandCloseActiveModal();
            await ProcessFrames(1);

            // Step back onto starting settlement for subsequent tests.
            MovePlayerDirectlyToward(runtime, startCoord, maxSteps: 20);
            if (runtime.IsModalWindowOpen())
                worldMap._runtime_proxy.CommandCloseActiveModal();
            worldMap.RenderFromRuntime(false);
            await ProcessFrames(1);
        }
    }

    private async Task VerifyHoverTooltipAndQuestTrackerAsync(WorldMapSystem worldMap)
    {
        GameRuntimeFacade runtime = worldMap._runtime;
        WorldRuntimeData worldData = runtime.GetActiveWorldRuntimeData();
        WorldMapFogSystem fogSystem = worldMap._runtime_proxy.GetFogSystem();
        WorldMapGridSystem gridSystem = worldMap._runtime_proxy.GetGridSystem();
        string factionId = worldMap._runtime_proxy.GetPlayerFactionId();

        // 1. Verify structured GetWorldHoverCellInfoTyped across settlement, encounter, resource, and unexplored fog.
        WorldMapSettlementRecordData startSettlement = FindSettlementByPrefix(
            worldData,
            "embershrine_nexus"
        );
        EncounterAnchorData sampleEncounter = FindSampleEncounter(worldData);
        WorldMapResourceNodeData sampleResource = FindSampleResourceNode(worldData);
        Vector2I unexploredCoord = FindUnexploredCoord(gridSystem, fogSystem, factionId);

        // Reveal sample encounter & resource temporarily as Visible so hover queries inspect real live objects.
        var tempVision = new List<VisionSourceData>
        {
            new("p1_hover_player", runtime.GetPlayerCoord(), 4, factionId),
        };
        if (startSettlement != null)
            tempVision.Add(new("p1_hover_settlement", startSettlement.Origin, 2, factionId));
        if (sampleEncounter != null)
            tempVision.Add(new("p1_hover_encounter", sampleEncounter.world_coord, 1, factionId));
        if (sampleResource != null)
            tempVision.Add(new("p1_hover_resource", sampleResource.WorldCoord, 1, factionId));
        fogSystem.RebuildVisibilityForFaction(factionId, tempVision);

        if (startSettlement != null)
        {
            WorldHoverCellInfo settlementInfo =
                worldMap._runtime_proxy.GetWorldHoverCellInfoTyped(startSettlement.Origin);
            _test.True(settlementInfo.HasContent, "P1：据点悬停信息 HasContent 应为 true。");
            _test.Eq(
                settlementInfo.RiskLevel,
                WorldHoverRiskLevel.Safe,
                "P1：据点悬停信息 RiskLevel 应为 Safe。"
            );
            _test.True(
                !string.IsNullOrWhiteSpace(settlementInfo.Title)
                    && !string.IsNullOrWhiteSpace(settlementInfo.Subtitle)
                    && settlementInfo.Details.Contains("服务：", StringComparison.Ordinal),
                $"P1：据点悬停信息应包含名称、档位与服务列表，title={settlementInfo.Title}, sub={settlementInfo.Subtitle}, details={settlementInfo.Details}。"
            );
        }

        _test.True(sampleEncounter != null, "P1：灰烬交界应存在未清除的敌对遭遇用于悬停校验。");
        if (sampleEncounter != null)
        {
            WorldHoverCellInfo encounterInfo =
                worldMap._runtime_proxy.GetWorldHoverCellInfoTyped(sampleEncounter.world_coord);
            _test.True(encounterInfo.HasContent, "P1：可见遭遇悬停信息 HasContent 应为 true。");
            _test.True(
                encounterInfo.Subtitle.Contains("CR ", StringComparison.Ordinal),
                $"P1：可见遭遇悬停副标题应包含 CR 评估，actual={encounterInfo.Subtitle}。"
            );
            _test.True(
                encounterInfo.RiskLevel != WorldHoverRiskLevel.None,
                $"P1：可见遭遇悬停信息应包含风险等级，actual={encounterInfo.RiskLevel}。"
            );
            bool expectedNest =
                EncounterAnchorData.ToEncounterKind(sampleEncounter.encounter_kind)
                == EncounterAnchorKind.Settlement;
            _test.Eq(
                encounterInfo.IsNest,
                expectedNest,
                "P1：据点型遭遇（巢穴）悬停信息 IsNest 标志应与遭遇类型一致。"
            );
        }

        _test.True(sampleResource != null, "P1：灰烬交界应存在可采集资源点用于悬停校验。");
        if (sampleResource != null)
        {
            WorldHoverCellInfo resourceInfo =
                worldMap._runtime_proxy.GetWorldHoverCellInfoTyped(sampleResource.WorldCoord);
            _test.True(resourceInfo.HasContent, "P1：资源点悬停信息 HasContent 应为 true。");
            _test.True(
                resourceInfo.Subtitle.Contains("剩余", StringComparison.Ordinal),
                $"P1：资源点悬停信息应包含剩余采集次数，actual={resourceInfo.Subtitle}。"
            );
        }

        if (unexploredCoord.X >= 0)
        {
            WorldHoverCellInfo fogInfo =
                worldMap._runtime_proxy.GetWorldHoverCellInfoTyped(unexploredCoord);
            _test.Eq(
                fogInfo.FogState,
                WorldMapFogStateKind.Unexplored,
                "P1：未探索格 FogState 应为 Unexplored。"
            );
            _test.False(fogInfo.HasContent, "P1：未探索格 HasContent 应为 false。");
            _test.Eq(fogInfo.Title, "未探索区域", "P1：未探索格标题应为“未探索区域”。");
        }

        // 2. Send InputEventMouseMotion to world_map_view over a visible settlement cell -> verify WorldHoverTooltip.
        worldMap.RecenterWorldCamera();
        await ProcessFrames(2);
        Vector2I hoverTarget = startSettlement != null ? startSettlement.Origin : runtime.GetPlayerCoord();
        Vector2 hoverLocalPos = CellCenterToLocalPos(worldMap.world_map_view, hoverTarget);
        using (
            var motion = new InputEventMouseMotion
            {
                Position = hoverLocalPos,
                GlobalPosition = worldMap.world_map_view.GlobalPosition + hoverLocalPos,
            }
        )
        {
            worldMap.world_map_view._GuiInput(motion);
        }
        await ProcessFrames(1);

        WorldMapHoverTooltip tooltip = worldMap.WorldHoverTooltip;
        _test.True(
            tooltip != null && tooltip.Visible,
            "P1：向 WorldMapView 发送悬停鼠标事件后 WorldHoverTooltip 应可见。"
        );
        if (tooltip != null && tooltip.Visible)
        {
            Label tooltipTitle = tooltip.FindChild("TitleLabel", true, false) as Label;
            Label tooltipDistance = tooltip.FindChild("DistanceLabel", true, false) as Label;
            Label tooltipHint = tooltip.FindChild("ActionHintLabel", true, false) as Label;
            _test.True(
                !string.IsNullOrWhiteSpace(tooltipTitle?.Text)
                    && !string.IsNullOrWhiteSpace(tooltipDistance?.Text)
                    && !string.IsNullOrWhiteSpace(tooltipHint?.Text),
                $"P1：悬停信息卡应显示非空标题/距离/操作提示，title={tooltipTitle?.Text}, dist={tooltipDistance?.Text}, hint={tooltipHint?.Text}。"
            );

            Rect2 tooltipRect = tooltip.GetGlobalRect();
            _test.True(
                tooltipRect.Position.X >= 0.0f
                    && tooltipRect.Position.Y >= 0.0f
                    && tooltipRect.End.X <= 1280.5f
                    && tooltipRect.End.Y <= 720.5f,
                $"P1：悬停信息卡必须完整留在 1280×720 视口内，rect={tooltipRect}。"
            );
            _test.True(
                tooltipRect.Size.Y <= 240.0f,
                $"P1：悬停信息卡高度应保持紧凑（<= 240px），不得因换行布局被异常拉高，actual={tooltipRect.Size}。"
            );
        }
        worldMap.world_map_view.ClearHover();
        await ProcessFrames(1);
        _test.False(
            tooltip != null && tooltip.Visible,
            "P1：清除悬停后 WorldHoverTooltip 应隐藏。"
        );

        // 3. Accept a real contract quest via the settlement contract board and verify QuestTrackerPanel text order + Locate button.
        RuntimeCommandResult acceptResult = AcceptContractQuestViaSettlementBoard(
            worldMap,
            startSettlement,
            AshenContractQuestId
        );
        _test.True(
            acceptResult.Ok,
            $"P1：应能通过据点委托板接取正式契约任务 {AshenContractQuestId}，msg={acceptResult.Message}。"
        );
        worldMap.RenderFromRuntime(false);
        await ProcessFrames(2);

        QuestJournalEntryData tracked = worldMap._runtime_proxy.GetTrackedQuestEntryTyped();
        _test.True(
            tracked != null && tracked.HasTargetCoord,
            "P1：接取契约任务后应有带目标坐标的追踪任务。"
        );

        Control trackerPanel = worldMap.GetNodeOrNull<Control>("%QuestTrackerPanel");
        Label trackerHint = worldMap.GetNodeOrNull<Label>("%QuestTrackerHint");
        Label trackerObjectives = worldMap.GetNodeOrNull<Label>("%QuestTrackerObjectives");
        Control locationRow = worldMap.GetNodeOrNull<Control>("%QuestTrackerLocationRow");
        Button locateButton = worldMap.GetNodeOrNull<Button>("%QuestTrackerLocateButton");

        _test.True(
            trackerPanel != null && trackerPanel.Visible,
            "P1：有追踪任务时 QuestTrackerPanel 应可见。"
        );
        _test.True(
            trackerHint != null
                && trackerObjectives != null
                && trackerHint.GetParent() == trackerObjectives.GetParent()
                && trackerHint.GetIndex() < trackerObjectives.GetIndex(),
            $"P1：QuestTrackerPanel 必须将 %QuestTrackerHint 置于 %QuestTrackerObjectives 上方，hintIdx={trackerHint?.GetIndex()}, objIdx={trackerObjectives?.GetIndex()}。"
        );
        _test.True(
            locationRow != null && locationRow.Visible && locateButton != null && !locateButton.Disabled,
            "P1：追踪任务有目标坐标时应显示 %QuestTrackerLocationRow 与可用的 %QuestTrackerLocateButton。"
        );

        locateButton?.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(1);
        _test.Eq(
            worldMap.world_map_view.GetFocusHighlightCoord(),
            tracked?.TargetCoord,
            "P1：点击 %QuestTrackerLocateButton 应调用 FocusOnCoord 将镜头聚焦到追踪目标坐标。"
        );

        worldMap.RecenterWorldCamera();
        await ProcessFrames(1);
    }

    private async Task VerifyCameraOverlaysMinimapAndQuestArrowAsync(WorldMapSystem worldMap)
    {
        WorldMapView view = worldMap.world_map_view;

        // 1. 4-step zoom transitions.
        _test.Eq(view.GetCurrentCellSize(), 96, "P1：默认缩放档位应为 96。");
        _test.True(view.ZoomStep(1), "P1：从 96 放大应成功。");
        _test.Eq(view.GetCurrentCellSize(), 128, "P1：ZoomStep(+1) 应到达 128。");
        _test.False(view.ZoomStep(1), "P1：已在最大缩放 128 时继续放大应返回 false。");
        _test.True(view.ZoomStep(-1), "P1：128 -> 96 应成功。");
        _test.Eq(view.GetCurrentCellSize(), 96, "P1：ZoomStep(-1) 应回到 96。");
        _test.True(view.ZoomStep(-1), "P1：96 -> 72 应成功。");
        _test.Eq(view.GetCurrentCellSize(), 72, "P1：ZoomStep(-1) 应到达 72。");
        _test.True(view.ZoomStep(-1), "P1：72 -> 48 应成功。");
        _test.Eq(view.GetCurrentCellSize(), 48, "P1：ZoomStep(-1) 应到达 48。");
        _test.False(view.ZoomStep(-1), "P1：已在最小缩放 48 时继续缩小应返回 false。");
        _test.True(view.SetZoomCellSize(96), "P1：SetZoomCellSize(96) 应恢复默认档位。");
        _test.Eq(view.GetCurrentCellSize(), 96, "P1：恢复后缩放应为 96。");

        // 2. Left-drag >= 6px & middle-drag free pan + Space/Home/%RecenterButton recenter.
        worldMap.RecenterWorldCamera();
        await ProcessFrames(1);
        _test.False(view.IsCameraFreePanned, "P1：初始回中后 IsCameraFreePanned 应为 false。");
        Vector2 originBeforeLeftDrag = view.GetCameraOriginCells();

        SendMouseButton(view, MouseButton.Left, pressed: true, new Vector2(640.0f, 360.0f));
        SendMouseMotion(view, new Vector2(500.0f, 280.0f));
        SendMouseButton(view, MouseButton.Left, pressed: false, new Vector2(500.0f, 280.0f));
        _test.True(view.IsCameraFreePanned, "P1：左键拖拽 >= 6px 后应进入自由平移状态。");
        _test.False(
            view.GetCameraOriginCells().IsEqualApprox(originBeforeLeftDrag),
            $"P1：左键拖拽后相机原点应发生偏移，before={originBeforeLeftDrag}, after={view.GetCameraOriginCells()}。"
        );

        using (var spaceKey = new InputEventKey { Keycode = Key.Space, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(spaceKey), "P1：按 Space 应触发一键回中。");
        }
        _test.False(view.IsCameraFreePanned, "P1：按 Space 回中后 IsCameraFreePanned 应清除。");
        _test.True(
            !view.GetFocusHighlightCoord().HasValue,
            "P1：按 Space 回中后 FocusHighlightCoord 应清空。"
        );

        Vector2 originBeforeMidDrag = view.GetCameraOriginCells();
        SendMouseButton(view, MouseButton.Middle, pressed: true, new Vector2(640.0f, 360.0f));
        SendMouseMotion(view, new Vector2(780.0f, 440.0f));
        SendMouseButton(view, MouseButton.Middle, pressed: false, new Vector2(780.0f, 440.0f));
        _test.True(view.IsCameraFreePanned, "P1：中键拖拽后应进入自由平移状态。");
        _test.False(
            view.GetCameraOriginCells().IsEqualApprox(originBeforeMidDrag),
            "P1：中键拖拽后相机原点应发生偏移。"
        );

        view.FocusOnCoord(new Vector2I(18, 18));
        _test.Eq(
            view.GetFocusHighlightCoord(),
            new Vector2I(18, 18),
            "P1：FocusOnCoord 应记录聚焦高亮坐标。"
        );
        using (var homeKey = new InputEventKey { Keycode = Key.Home, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(homeKey), "P1：按 Home 应触发一键回中。");
        }
        _test.False(view.IsCameraFreePanned, "P1：按 Home 回中后 IsCameraFreePanned 应为 false。");
        _test.True(
            !view.GetFocusHighlightCoord().HasValue,
            "P1：按 Home 回中后 FocusHighlightCoord 应为 null。"
        );

        view.FocusOnCoord(new Vector2I(20, 20));
        worldMap.recenter_button?.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(1);
        _test.False(view.IsCameraFreePanned, "P1：点击 %RecenterButton 后应退出自由平移。");
        _test.True(
            !view.GetFocusHighlightCoord().HasValue,
            "P1：点击 %RecenterButton 后应清除聚焦高亮坐标。"
        );

        // 3. Safe-area centering shifts player into unobstructed safe viewport center.
        view.SetCameraSafeInsets(0.0f, 0.0f, 0.0f, 0.0f);
        Vector2 originZeroInsets = view.GetCameraOriginCells();
        view.SetCameraSafeInsets(320.0f, 44.0f, 0.0f, 56.0f);
        Vector2 originLeftInset = view.GetCameraOriginCells();
        _test.True(
            originLeftInset.X < originZeroInsets.X - 0.5f,
            $"P1：增加左侧安全边距后相机原点应向左偏移以将主角居中在安全区内，zero={originZeroInsets}, leftInset={originLeftInset}。"
        );
        worldMap._update_responsive_log_layout();
        await ProcessFrames(1);

        // 4. Legend overlay (%LegendButton / H / Esc closes Legend before System Menu).
        _test.False(worldMap.IsWorldLegendOverlayOpen, "P1：图例浮层默认应关闭。");
        worldMap.legend_button?.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(1);
        _test.True(worldMap.IsWorldLegendOverlayOpen, "P1：点击 %LegendButton 应打开图例浮层。");
        using (var escLegend = new InputEventKey { Keycode = Key.Escape, Pressed = true })
        {
            _test.True(
                worldMap._handle_world_input(escLegend),
                "P1：图例浮层打开时按 Esc 应由图例浮层优先消费。"
            );
        }
        await ProcessFrames(1);
        _test.False(worldMap.IsWorldLegendOverlayOpen, "P1：按 Esc 应关闭图例浮层。");
        _test.False(
            worldMap.IsWorldSystemMenuOpen,
            "P1：按 Esc 关闭图例浮层时不得同时弹出大地图系统菜单。"
        );

        using (var hOpen = new InputEventKey { Keycode = Key.H, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(hOpen), "P1：按 H 键应打开图例浮层。");
        }
        _test.True(worldMap.IsWorldLegendOverlayOpen, "P1：按 H 键后图例浮层应处于打开状态。");
        using (var hClose = new InputEventKey { Keycode = Key.H, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(hClose), "P1：再次按 H 键应关闭图例浮层。");
        }
        _test.False(worldMap.IsWorldLegendOverlayOpen, "P1：再次按 H 键后图例浮层应关闭。");

        // 5. Full-Map Overview (M / Esc closes Overview before System Menu).
        _test.False(worldMap.IsWorldMinimapOverviewOpen, "P1：全图总览默认应关闭。");
        using (var mOpen = new InputEventKey { Keycode = Key.M, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(mOpen), "P1：按 M 键应打开全图总览。");
        }
        await ProcessFrames(1);
        _test.True(worldMap.IsWorldMinimapOverviewOpen, "P1：按 M 键后全图总览应打开。");
        using (var escOverview = new InputEventKey { Keycode = Key.Escape, Pressed = true })
        {
            _test.True(
                worldMap._handle_world_input(escOverview),
                "P1：全图总览打开时按 Esc 应优先关闭全图总览。"
            );
        }
        await ProcessFrames(1);
        _test.False(worldMap.IsWorldMinimapOverviewOpen, "P1：按 Esc 后全图总览应关闭。");
        _test.False(
            worldMap.IsWorldSystemMenuOpen,
            "P1：按 Esc 关闭全图总览时不得弹出大地图系统菜单。"
        );

        // 6. Minimap collapse/expand + ZERO overlap with expanded RuntimeLogDock at 1280x720.
        WorldMapMinimap minimap = worldMap.WorldMinimap;
        RuntimeLogDock logDock = worldMap.runtime_log_dock;
        _test.True(minimap != null && !minimap.IsCollapsed, "P1：右下角缩略图默认应展开。");
        if (logDock != null && logDock.IsCollapsed())
            logDock.ToggleCollapsed();
        await ProcessFrames(2);
        _test.True(
            logDock != null && !logDock.IsCollapsed(),
            "P1：测试前置应成功展开 RuntimeLogDock。"
        );
        if (minimap != null && logDock != null)
        {
            Rect2 logRect = logDock.GetGlobalRect();
            Rect2 minimapRect = minimap.GetGlobalRect();
            _test.False(
                logRect.Intersects(minimapRect),
                $"P1：1280×720 下展开的 RuntimeLogDock 不得与 WorldMinimap 重叠，log={logRect}, minimap={minimapRect}。"
            );

            minimap.ToggleCollapsed();
            await ProcessFrames(2);
            _test.True(minimap.IsCollapsed, "P1：ToggleCollapsed() 应折叠缩略图。");
            _test.True(
                minimap.Size.Y <= 36.0f,
                $"P1：折叠后缩略图高度应收缩至标题栏 <= 36px，actual={minimap.Size}。"
            );
            _test.False(
                logDock.GetGlobalRect().Intersects(minimap.GetGlobalRect()),
                "P1：折叠缩略图后与展开的 RuntimeLogDock 仍不得重叠。"
            );

            minimap.ToggleCollapsed();
            await ProcessFrames(2);
            _test.False(minimap.IsCollapsed, "P1：再次 ToggleCollapsed() 应恢复展开缩略图。");
        }
        if (logDock != null && !logDock.IsCollapsed())
            logDock.ToggleCollapsed();
        await ProcessFrames(2);

        // 7. Off-screen quest edge arrow target check.
        var farQuestCoord = new Vector2I(18, 18);
        worldMap.RecenterWorldCamera();
        await ProcessFrames(1);
        _test.False(
            view.IsCoordVisibleInSafeViewport(farQuestCoord),
            $"P1：远端任务坐标 {farQuestCoord} 应位于当前安全视口之外。"
        );
        view.SetTrackedQuestTarget(farQuestCoord, "远端契约目标", false);
        await ProcessFrames(2);
        _test.Eq(
            view.TrackedQuestLabel,
            "远端契约目标",
            "P1：SetTrackedQuestTarget 应保存离屏追踪任务标签。"
        );
        _test.False(
            view.IsCoordVisibleInSafeViewport(farQuestCoord),
            "P1：离屏任务目标在回中状态下仍处于安全视口外（触发边缘箭头绘制）。"
        );
        view.FocusOnCoord(farQuestCoord);
        await ProcessFrames(1);
        _test.True(
            view.IsCoordVisibleInSafeViewport(farQuestCoord),
            "P1：FocusOnCoord(farQuestCoord) 后目标应进入安全视口内。"
        );
        worldMap.RecenterWorldCamera();
        await ProcessFrames(1);
    }

    private async Task VerifySmoothKeyboardRepeatAndPathfindingAsync(WorldMapSystem worldMap)
    {
        GameRuntimeFacade runtime = worldMap._runtime;
        WorldRuntimeData worldData = runtime.GetActiveWorldRuntimeData();
        WorldMapGridSystem gridSystem = worldMap._runtime_proxy.GetGridSystem();
        WorldMapFogSystem fogSystem = worldMap._runtime_proxy.GetFogSystem();
        string factionId = worldMap._runtime_proxy.GetPlayerFactionId();

        // 1. Verify smooth keyboard repeat interval after initial hold is <= 0.20s (~0.16s).
        WorldMapSettlementRecordData startSettlement = FindSettlementByPrefix(
            worldData,
            "embershrine_nexus"
        );
        if (startSettlement != null)
        {
            var leftSafe = new Vector2I(startSettlement.Origin.X, startSettlement.Origin.Y + 2);
            MovePlayerDirectlyToward(runtime, leftSafe, maxSteps: 16);
            if (runtime.IsModalWindowOpen())
                worldMap._runtime_proxy.CommandCloseActiveModal();
        }

        Vector2I coordBeforeHold = runtime.GetPlayerCoord();
        using (var dDown = new InputEventKey { Keycode = Key.D, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(dDown), "P1：按下 D 键应立即执行首步移动。");
        }
        Vector2I coordAfterInitialStep = runtime.GetPlayerCoord();
        _test.Eq(
            coordAfterInitialStep,
            coordBeforeHold + Vector2I.Right,
            "P1：按下 D 键应立即向右移动 1 格。"
        );

        // Advance past initial hold delay (0.24s) -> triggers 1st repeat step.
        worldMap._process_world_held_movement(0.25f);
        Vector2I coordAfterFirstRepeat = runtime.GetPlayerCoord();
        _test.Eq(
            coordAfterFirstRepeat,
            coordAfterInitialStep + Vector2I.Right,
            "P1：长按超过初始延迟后应触发第 1 次连续移动。"
        );

        // Advance <= 0.20s (0.18s) -> must trigger 2nd repeat step (proves repeat interval <= 0.20s, ~0.16s).
        worldMap._process_world_held_movement(0.18f);
        Vector2I coordAfterSecondRepeat = runtime.GetPlayerCoord();
        _test.Eq(
            coordAfterSecondRepeat,
            coordAfterFirstRepeat + Vector2I.Right,
            "P1：首次重复后在 <= 0.20s (0.18s) 内必须触发下一次连续步进（间隔约 0.16s）。"
        );

        using (var dUp = new InputEventKey { Keycode = Key.D, Pressed = false })
        {
            worldMap._handle_world_input(dUp);
        }
        _test.Eq(
            worldMap._held_world_move_keys.Count,
            0,
            "P1：松开 D 键后持续按键队列应清空。"
        );

        // 2. Verify ComputeWorldPath returns valid 4-directional path on discovered cells AND avoids visible hostile encounters.
        EncounterAnchorData detourAnchor = FindDetourableEncounterAnchor(worldData, gridSystem);
        _test.True(
            detourAnchor != null,
            "P1：应能找到一个周围可通行的真实未清除遭遇以校验寻路避敌。"
        );
        if (detourAnchor != null)
        {
            Vector2I anchorCoord = detourAnchor.world_coord;
            Vector2I pathStart = anchorCoord + Vector2I.Left;
            Vector2I pathGoal = anchorCoord + Vector2I.Right;

            // Mark 5x5 region around anchor Visible so pathfinder sees both the corridor and the hostile anchor.
            var vision = new List<VisionSourceData>
            {
                new("p1_path_player", runtime.GetPlayerCoord(), 3, factionId),
                new("p1_path_anchor", anchorCoord, 3, factionId),
            };
            fogSystem.RebuildVisibilityForFaction(factionId, vision);

            IReadOnlyList<Vector2I> detourPath = worldMap.ComputeWorldPath(pathStart, pathGoal);
            _test.True(
                detourPath.Count >= 4,
                $"P1：可见敌对遭遇阻挡直线时，ComputeWorldPath 应绕行（步数 >= 4），actual={detourPath.Count}。"
            );
            AssertFourDirectionalContiguousPath(pathStart, pathGoal, detourPath, "P1 避敌绕行路径");
            _test.False(
                detourPath.Contains(anchorCoord),
                $"P1：ComputeWorldPath 必须避开中间可见敌对遭遇格 {anchorCoord}。"
            );

            // Temporarily clear the anchor and verify ComputeWorldPath takes the direct 2-step path.
            bool previousCleared = detourAnchor.is_cleared;
            try
            {
                detourAnchor.is_cleared = true;
                IReadOnlyList<Vector2I> directPath = worldMap.ComputeWorldPath(pathStart, pathGoal);
                _test.Eq(
                    directPath.Count,
                    2,
                    $"P1：清除遭遇后 ComputeWorldPath 应走最短 2 步直线，actual={directPath.Count}。"
                );
                AssertFourDirectionalContiguousPath(pathStart, pathGoal, directPath, "P1 直线路径");
            }
            finally
            {
                detourAnchor.is_cleared = previousCleared;
            }
        }

        // 3. Verify click-to-pathfind moves step-by-step via _Process and auto-stops cleanly on movement key & modal/event.
        if (
            startSettlement != null
            && TryFindOpenWalkCorridorNearSettlement(
                worldData,
                gridSystem,
                startSettlement,
                out Vector2I corridorAnchorInside,
                out Vector2I openCorridorStart,
                out Vector2I openCorridorGoal
            )
        )
        {
            MovePlayerDirectlyToward(runtime, corridorAnchorInside, maxSteps: 16);
            MovePlayerDirectlyToward(runtime, openCorridorStart, maxSteps: 4);
            if (runtime.IsModalWindowOpen())
                worldMap._runtime_proxy.CommandCloseActiveModal();

            // Ensure entire corridor is Visible/Explored so click-to-pathfind activates.
            fogSystem.RebuildVisibilityForFaction(
                factionId,
                new List<VisionSourceData>
                {
                    new("p1_walk_start", openCorridorStart, 5, factionId),
                    new("p1_walk_goal", openCorridorGoal, 3, factionId),
                }
            );
            worldMap.RenderFromRuntime(false);
            await ProcessFrames(1);

            Vector2I beforeWalkCoord = runtime.GetPlayerCoord();
            worldMap._on_world_map_cell_clicked(openCorridorGoal);
            _test.True(
                worldMap.IsWorldAutoWalking,
                $"P1：点击已探索非据点可行走格 {openCorridorGoal}（起点 {beforeWalkCoord}）应启动自动寻路。"
            );

            // Step 1 executes immediately on first _Process tick.
            worldMap._Process(0.02);
            Vector2I afterStep1 = runtime.GetPlayerCoord();
            _test.Eq(
                Math.Abs(afterStep1.X - beforeWalkCoord.X) + Math.Abs(afterStep1.Y - beforeWalkCoord.Y),
                1,
                $"P1：自动寻路首帧 _Process 应推进 1 格，before={beforeWalkCoord}, after={afterStep1}。"
            );
            _test.True(
                worldMap.IsWorldAutoWalking,
                "P1：尚未到达终点时自动寻路应保持活跃。"
            );

            // Manual movement key cancels auto-walk cleanly (step back toward corridorStart).
            Vector2I cancelDir = openCorridorStart - afterStep1;
            Key cancelKey =
                cancelDir.X < 0 ? Key.A
                : cancelDir.X > 0 ? Key.D
                : cancelDir.Y < 0 ? Key.W
                : Key.S;
            using (var cancelMoveDown = new InputEventKey { Keycode = cancelKey, Pressed = true })
            {
                worldMap._handle_world_input(cancelMoveDown);
            }
            using (var cancelMoveUp = new InputEventKey { Keycode = cancelKey, Pressed = false })
            {
                worldMap._handle_world_input(cancelMoveUp);
            }
            _test.False(
                worldMap.IsWorldAutoWalking,
                "P1：自动寻路途中按下方向移动键应立即中断自动寻路。"
            );

            // Start a fresh click-to-pathfind and verify opening a modal auto-stops it cleanly.
            MovePlayerDirectlyToward(runtime, openCorridorStart, maxSteps: 8);
            if (runtime.IsModalWindowOpen())
                worldMap._runtime_proxy.CommandCloseActiveModal();
            worldMap._on_world_map_cell_clicked(openCorridorGoal);
            _test.True(
                worldMap.IsWorldAutoWalking,
                "P1：重新点击远端空地格应再次启动自动寻路。"
            );
            using (var openWarehouse = new InputEventKey { Keycode = Key.I, Pressed = true })
            {
                worldMap._handle_world_input(openWarehouse);
            }
            await ProcessFrames(1);
            _test.False(
                worldMap.IsWorldAutoWalking,
                "P1：弹出模态窗口时自动寻路必须自动停止。"
            );
            worldMap._runtime_proxy.CommandCloseActiveModal();
            await ProcessFrames(1);

            // Finally verify click-to-pathfind stepping onto submap gate opens modal and auto-stops cleanly.
            WorldMapEventData submapGate = FindSubmapGate(worldData);
            if (submapGate != null)
            {
                // Start inside settlement just west of submap gate (2 steps away: (50,49)->(51,49)->(52,49)).
                Vector2I gateStart = new(submapGate.WorldCoord.X - 2, submapGate.WorldCoord.Y);
                runtime.SetPlayerCoord(gateStart);
                runtime.PersistPlayerCoord();
                while (runtime.IsModalWindowOpen())
                    worldMap._runtime_proxy.CommandCloseActiveModal();
                fogSystem.RebuildVisibilityForFaction(
                    factionId,
                    new List<VisionSourceData>
                    {
                        new("p1_gate_walk", submapGate.WorldCoord, 4, factionId),
                    }
                );
                worldMap.RenderFromRuntime(false);

                worldMap._on_world_map_cell_clicked(submapGate.WorldCoord);
                _test.True(
                    worldMap.IsWorldAutoWalking,
                    "P1：点击可见子地图入口应启动自动寻路。"
                );
                for (int stepTick = 0; stepTick < 6 && worldMap.IsWorldAutoWalking; stepTick++)
                    worldMap._Process(0.20);
                _test.False(
                    worldMap.IsWorldAutoWalking,
                    "P1：自动寻路踏入子地图入口触发事件弹窗后应自动停步。"
                );
                _test.Eq(
                    runtime.GetActiveModalId(),
                    "submap_confirm",
                    "P1：自动寻路抵达子地图入口后应打开 submap_confirm 弹窗。"
                );
                worldMap._runtime_proxy.CommandCloseActiveModal();
                await ProcessFrames(1);
            }
        }
        else
        {
            _test.Fail("P1：未能在起始据点周边找到用于自动寻路校验的可行走非据点走廊。");
        }
    }

    private void AssertFourDirectionalContiguousPath(
        Vector2I start,
        Vector2I goal,
        IReadOnlyList<Vector2I> path,
        string label
    )
    {
        _test.True(path.Count > 0, $"{label}：路径不应为空。");
        if (path.Count == 0)
            return;
        Vector2I prev = start;
        for (int i = 0; i < path.Count; i++)
        {
            int dist = Math.Abs(path[i].X - prev.X) + Math.Abs(path[i].Y - prev.Y);
            _test.Eq(
                dist,
                1,
                $"{label}：第 {i} 步 {prev} -> {path[i]} 必须为严格四方向相邻步进。"
            );
            prev = path[i];
        }
        _test.Eq(path[^1], goal, $"{label}：路径终点应等于目标坐标 {goal}。");
    }

    private static Vector2 CellCenterToLocalPos(WorldMapView view, Vector2I coord)
    {
        Vector2 origin = view.GetCameraOriginCells();
        int cellSize = view.GetCurrentCellSize();
        return (new Vector2(coord.X + 0.5f, coord.Y + 0.5f) - origin) * cellSize;
    }

    private static void SendMouseButton(
        WorldMapView view,
        MouseButton button,
        bool pressed,
        Vector2 localPos
    )
    {
        using var ev = new InputEventMouseButton
        {
            ButtonIndex = button,
            Pressed = pressed,
            Position = localPos,
            GlobalPosition = view.GlobalPosition + localPos,
        };
        view._GuiInput(ev);
    }

    private static void SendMouseMotion(WorldMapView view, Vector2 localPos)
    {
        using var ev = new InputEventMouseMotion
        {
            Position = localPos,
            GlobalPosition = view.GlobalPosition + localPos,
        };
        view._GuiInput(ev);
    }

    private static void MovePlayerDirectlyToward(
        GameRuntimeFacade runtime,
        Vector2I target,
        int maxSteps
    )
    {
        Vector2I current = runtime.GetPlayerCoord();
        int guard = 0;
        while (current != target && guard++ < maxSteps)
        {
            if (runtime.IsModalWindowOpen())
                break;
            Vector2I step = new(
                Math.Sign(target.X - current.X),
                target.X == current.X ? Math.Sign(target.Y - current.Y) : 0
            );
            RuntimeCommandResult result = runtime.CommandWorldMoveTyped(step, 1);
            if (!result.Ok)
                break;
            Vector2I next = runtime.GetPlayerCoord();
            if (next == current)
                break;
            current = next;
        }
    }

    private static WorldMapSettlementRecordData FindSettlementByPrefix(
        WorldRuntimeData worldData,
        string templateId
    )
    {
        if (worldData == null || string.IsNullOrEmpty(templateId))
            return null;
        string prefix = templateId + "_";
        foreach (WorldMapSettlementRecordData settlement in worldData.Settlements)
        {
            if (settlement == null || string.IsNullOrEmpty(settlement.SettlementId))
                continue;
            if (
                settlement.SettlementId == templateId
                || settlement.SettlementId.StartsWith(prefix, StringComparison.Ordinal)
            )
            {
                return settlement;
            }
        }
        return null;
    }

    private static WorldMapEventData FindSubmapGate(WorldRuntimeData worldData)
    {
        if (worldData == null)
            return null;
        foreach (WorldMapEventData evt in worldData.WorldEvents)
        {
            if (evt != null && evt.IsTriggerableSubmapEntry)
                return evt;
        }
        return null;
    }

    private static EncounterAnchorData FindSampleEncounter(WorldRuntimeData worldData)
    {
        EncounterAnchorData fallback = null;
        if (worldData?.EncounterAnchors == null)
            return null;
        foreach (EncounterAnchorData anchor in worldData.EncounterAnchors)
        {
            if (anchor == null || anchor.is_cleared)
                continue;
            fallback ??= anchor;
            if (
                EncounterAnchorData.ToEncounterKind(anchor.encounter_kind)
                == EncounterAnchorKind.Settlement
            )
            {
                return anchor;
            }
        }
        return fallback;
    }

    private static WorldMapResourceNodeData FindSampleResourceNode(WorldRuntimeData worldData)
    {
        if (worldData?.ResourceNodes == null)
            return null;
        foreach (WorldMapResourceNodeData node in worldData.ResourceNodes)
        {
            if (node != null && node.Exists && node.RemainingCharges > 0)
                return node;
        }
        return null;
    }

    private static Vector2I FindUnexploredCoord(
        WorldMapGridSystem grid,
        WorldMapFogSystem fog,
        string factionId
    )
    {
        Vector2I size = grid.GetWorldSizeCells();
        Vector2I[] candidates =
        {
            new(0, 0),
            new(size.X - 1, 0),
            new(0, size.Y - 1),
            new(size.X - 1, size.Y - 1),
        };
        foreach (Vector2I coord in candidates)
        {
            if (
                grid.IsCellInsideWorld(coord)
                && WorldMapFogSystem.ToFogStateKind(fog.GetFogState(coord, factionId))
                    == WorldMapFogStateKind.Unexplored
            )
            {
                return coord;
            }
        }
        for (int y = 0; y < size.Y; y++)
        {
            for (int x = 0; x < size.X; x++)
            {
                var coord = new Vector2I(x, y);
                if (
                    WorldMapFogSystem.ToFogStateKind(fog.GetFogState(coord, factionId))
                    == WorldMapFogStateKind.Unexplored
                )
                {
                    return coord;
                }
            }
        }
        return new Vector2I(-1, -1);
    }

    private static EncounterAnchorData FindDetourableEncounterAnchor(
        WorldRuntimeData worldData,
        WorldMapGridSystem grid
    )
    {
        if (worldData?.EncounterAnchors == null || grid == null)
            return null;
        var blockedCoords = new HashSet<Vector2I>();
        foreach (EncounterAnchorData other in worldData.EncounterAnchors)
        {
            if (other != null && !other.is_cleared)
                blockedCoords.Add(other.world_coord);
        }
        foreach (WorldMapEventData evt in worldData.WorldEvents)
        {
            if (evt != null && evt.IsTriggerableSubmapEntry)
                blockedCoords.Add(evt.WorldCoord);
        }

        foreach (EncounterAnchorData anchor in worldData.EncounterAnchors)
        {
            if (anchor == null || anchor.is_cleared)
                continue;
            Vector2I c = anchor.world_coord;
            Vector2I left = c + Vector2I.Left;
            Vector2I right = c + Vector2I.Right;
            if (!grid.IsCellWalkable(left) || !grid.IsCellWalkable(right))
                continue;
            if (blockedCoords.Contains(left) || blockedCoords.Contains(right))
                continue;

            bool northDetourClear =
                grid.IsCellWalkable(left + Vector2I.Up)
                && grid.IsCellWalkable(c + Vector2I.Up)
                && grid.IsCellWalkable(right + Vector2I.Up)
                && !blockedCoords.Contains(left + Vector2I.Up)
                && !blockedCoords.Contains(c + Vector2I.Up)
                && !blockedCoords.Contains(right + Vector2I.Up);
            bool southDetourClear =
                grid.IsCellWalkable(left + Vector2I.Down)
                && grid.IsCellWalkable(c + Vector2I.Down)
                && grid.IsCellWalkable(right + Vector2I.Down)
                && !blockedCoords.Contains(left + Vector2I.Down)
                && !blockedCoords.Contains(c + Vector2I.Down)
                && !blockedCoords.Contains(right + Vector2I.Down);

            if (northDetourClear || southDetourClear)
                return anchor;
        }
        return null;
    }

    private static bool TryFindOpenWalkCorridorNearSettlement(
        WorldRuntimeData worldData,
        WorldMapGridSystem grid,
        WorldMapSettlementRecordData settlement,
        out Vector2I corridorAnchorInside,
        out Vector2I corridorStart,
        out Vector2I corridorGoal
    )
    {
        corridorAnchorInside = settlement.Origin;
        corridorStart = new Vector2I(-1, -1);
        corridorGoal = new Vector2I(-1, -1);

        var settlementRects = new List<Rect2I>();
        foreach (WorldMapSettlementRecordData s in worldData.Settlements)
        {
            if (s != null)
                settlementRects.Add(new Rect2I(s.Origin, s.FootprintSize));
        }
        var hazards = new HashSet<Vector2I>();
        foreach (EncounterAnchorData a in worldData.EncounterAnchors)
        {
            if (a != null && !a.is_cleared)
                hazards.Add(a.world_coord);
        }
        foreach (WorldMapEventData evt in worldData.WorldEvents)
        {
            if (evt != null)
                hazards.Add(evt.WorldCoord);
        }
        foreach (WorldMapResourceNodeData res in worldData.ResourceNodes)
        {
            if (res != null && res.Exists)
                hazards.Add(res.WorldCoord);
        }

        bool IsOpen(Vector2I coord)
        {
            if (!grid.IsCellWalkable(coord) || hazards.Contains(coord))
                return false;
            for (int i = 0; i < settlementRects.Count; i++)
            {
                if (settlementRects[i].HasPoint(coord))
                    return false;
            }
            return true;
        }

        // Check straight 4-step open corridors just outside West / North / South edges of the settlement.
        var candidateLines = new (Vector2I InsideAnchor, Vector2I Start, Vector2I Dir)[]
        {
            (
                new Vector2I(settlement.Origin.X, settlement.Origin.Y + 1),
                new Vector2I(settlement.Origin.X - 1, settlement.Origin.Y + 1),
                Vector2I.Left
            ),
            (
                new Vector2I(settlement.Origin.X, settlement.Origin.Y + 2),
                new Vector2I(settlement.Origin.X - 1, settlement.Origin.Y + 2),
                Vector2I.Left
            ),
            (
                new Vector2I(settlement.Origin.X + 1, settlement.Origin.Y),
                new Vector2I(settlement.Origin.X + 1, settlement.Origin.Y - 1),
                Vector2I.Up
            ),
            (
                new Vector2I(settlement.Origin.X + 2, settlement.Origin.Y),
                new Vector2I(settlement.Origin.X + 2, settlement.Origin.Y - 1),
                Vector2I.Up
            ),
            (
                new Vector2I(settlement.Origin.X + 1, settlement.Origin.Y + settlement.FootprintSize.Y - 1),
                new Vector2I(settlement.Origin.X + 1, settlement.Origin.Y + settlement.FootprintSize.Y),
                Vector2I.Down
            ),
        };

        foreach ((Vector2I insideAnchor, Vector2I start, Vector2I dir) in candidateLines)
        {
            bool allOpen = true;
            for (int step = 0; step <= 4; step++)
            {
                if (!IsOpen(start + dir * step))
                {
                    allOpen = false;
                    break;
                }
            }
            if (allOpen)
            {
                corridorAnchorInside = insideAnchor;
                corridorStart = start;
                corridorGoal = start + dir * 4;
                return true;
            }
        }
        return false;
    }

    private static RuntimeCommandResult AcceptContractQuestViaSettlementBoard(
        WorldMapSystem worldMap,
        WorldMapSettlementRecordData preferredSettlement,
        string questId
    )
    {
        if (worldMap?._runtime == null || worldMap._runtime_proxy == null)
            return RuntimeCommandResult.Failure("invalid_settlement_fixture");

        GameRuntimeFacade runtime = worldMap._runtime;
        WorldMapRuntimeProxy proxy = worldMap._runtime_proxy;
        WorldRuntimeData worldData = runtime.GetActiveWorldRuntimeData();

        WorldMapSettlementRecordData providerSettlement = null;
        SettlementServiceEntryData boardService = null;
        IEnumerable<WorldMapSettlementRecordData> candidates =
            preferredSettlement != null
                ? new[] { preferredSettlement }.Concat(worldData.Settlements)
                : worldData.Settlements;
        foreach (WorldMapSettlementRecordData candidate in candidates)
        {
            if (candidate == null)
                continue;
            SettlementOverviewWindowData overview = runtime.GetSettlementOverviewWindowData(
                candidate.SettlementId
            );
            SettlementServiceEntryData service = overview?.Services?.FirstOrDefault(
                s => s != null && s.InteractionScriptId == "service_contract_board" && s.IsEnabled
            );
            if (service != null)
            {
                providerSettlement = candidate;
                boardService = service;
                break;
            }
        }
        if (providerSettlement == null || boardService == null)
            return RuntimeCommandResult.Failure("contract_board_service_missing");

        Vector2I originalCoord = runtime.GetPlayerCoord();
        string faction = runtime.GetPlayerFactionId();
        Vector2I settlementCoord = providerSettlement.Origin;
        if (runtime.GetPlayerCoord() != settlementCoord)
        {
            runtime.SetPlayerCoord(settlementCoord);
            runtime.PersistPlayerCoord();
            proxy.GetFogSystem().RebuildVisibilityForFaction(
                faction,
                new[] { new VisionSourceData("p1_quest_board_provider", settlementCoord, 4, faction) }
            );
        }

        RuntimeCommandResult acceptResult;
        try
        {
            RuntimeCommandResult openSettlement = proxy.CommandOpenSettlement(settlementCoord);
            if (!openSettlement.Ok)
                return openSettlement;

            var openBoardRequest = new SettlementActionRequest(
                providerSettlement.SettlementId,
                boardService.ActionId,
                boardService.ActionId,
                runtime.GetPartyState().main_character_member_id,
                0,
                SettlementSubmissionSource.Settlement
            );
            RuntimeCommandResult openBoard = proxy.CommandExecuteSettlementAction(openBoardRequest);
            if (!openBoard.Ok)
                return openBoard;

            var acceptBoardRequest = new SettlementQuestBoardActionRequest(
                openBoardRequest with { Source = SettlementSubmissionSource.ContractBoard },
                QuestBoardKind.ContractBoard,
                QuestBoardActionKind.PrimaryAction,
                questId
            );
            acceptResult = proxy.CommandExecuteQuestBoardAction(acceptBoardRequest);
        }
        finally
        {
            while (runtime.IsModalWindowOpen())
                proxy.CommandCloseActiveModal();
            if (runtime.GetPlayerCoord() != originalCoord)
            {
                runtime.SetPlayerCoord(originalCoord);
                runtime.PersistPlayerCoord();
                proxy.GetFogSystem().RebuildVisibilityForFaction(
                    faction,
                    new[] { new VisionSourceData("p1_quest_board_restore", originalCoord, 4, faction) }
                );
            }
        }
        return acceptResult;
    }

    private async Task EnsureGameSession()
    {
        _gameSession = Root.GetNodeOrNull<GameSession>("GameSession");
        if (_gameSession != null)
            return;
        _gameSession = GameSessionTestFactory.CreateForCoordinatorAttachment();
        Root.AddChild(_gameSession);
        await ProcessFrames(1);
    }

    private async Task ResetSession()
    {
        _gameSession?.ClearPersistedGame();
        await ProcessFrames(1);
    }

    private async Task Cleanup()
    {
        _gameSession?.ClearPersistedGame();
        await ProcessFrames(1);
    }

    private async Task DisposeNode(Node node)
    {
        if (node == null || !GodotObject.IsInstanceValid(node))
            return;
        node.QueueFree();
        await ProcessFrames(2);
    }

    private async Task ProcessFrames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
