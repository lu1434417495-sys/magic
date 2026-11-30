using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

/// <summary>
/// Comprehensive P2 headless regression covering:
/// 1. WorldMapRenderSnapshot zero-alloc fog set parity, neighbor fog bitmasks,
///    visited vs unvisited settlement distinction, pre-resolved EncounterRiskLevels,
///    unused legacy dictionary helper removal on WorldMapView, and 4-step zoom redraw stress.
/// 2. HUD ThemeTypeVariation toggles (LogToggleButton, LegendButton, TelemetryWeatherButton)
///    with zero C# StyleBox overrides.
/// 3. Typed World Notification Queue (QuestToastPanel) silent boot, silent UpdateStatus,
///    Quest & Warning formatting, and CommandWorldSelectTyped non-toast behavior.
/// 4. SubmapEntryWindow scenario artwork switching (settlement_or_submap, resource_harvest,
///    battle_start, game_over, HideWindow reset) and real WorldMapSystem GameOver prompt
///    button hierarchy both WITH and WITHOUT a persisted save.
/// </summary>
public partial class run_world_map_p2_polish_and_closure_regression : LifecycleTestSceneTree
{
    private const string AshenWorldConfig = "ashen_intersection";
    private const string WeatherForecastTrinketId = "acc_storm_walker_trinket_6";
    private const string WeatherForecastSlotId = "special_trinket";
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
                _test.Finish("World map P2 polish, render snapshot, notification queue, and closure regression")
            );
        }
    }

    private async Task RunAllChecksAsync()
    {
        new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
        await ProcessFrames(3);

        Error createError = (Error)_gameSession.StartNewGame(AshenWorldConfig);
        _test.Eq(createError, Error.Ok, "P2 回归前置：应能创建灰烬交界世界。");
        if (createError != Error.Ok)
            return;

        WorldMapSystem worldMap = WorldMapScene.Instantiate<WorldMapSystem>();
        Root.AddChild(worldMap);
        await ProcessFrames(3);

        try
        {
            // Run typed notification checks first while boot state is completely fresh.
            await VerifyTypedNotificationQueueAsync(worldMap);
            await VerifyRenderSnapshotAndViewCleanupAsync(worldMap);
            await VerifyHudThemeVariationsWithoutStyleBoxOverridesAsync(worldMap);
            await VerifySubmapEntryWindowScenarioArtworkAsync(worldMap);
        }
        finally
        {
            await DisposeNode(worldMap);
        }

        // Verify real WorldMapSystem GameOver prompt hierarchy with and without persisted save.
        await VerifyRealGameOverPromptHierarchyAsync();
    }

    private async Task VerifyTypedNotificationQueueAsync(WorldMapSystem worldMap)
    {
        Control questToastPanel = worldMap.GetNodeOrNull<Control>("%QuestToastPanel");
        Label questToastLabel = worldMap.GetNodeOrNull<Label>("%QuestToastLabel");
        _test.True(
            questToastPanel != null && questToastLabel != null,
            "P2：%QuestToastPanel 与 %QuestToastLabel 必须存在。"
        );
        if (questToastPanel == null || questToastLabel == null)
            return;

        // 1. Fresh boot must NOT show QuestToastPanel (boot status uses enqueueToast: false).
        _test.False(
            questToastPanel.Visible,
            "P2：大地图初次载入后 QuestToastPanel 不得弹出（启动状态使用 enqueueToast: false）。"
        );

        // 2. Silent UpdateStatus updates status text without showing QuestToastPanel.
        long seqBeforeSilent = worldMap._runtime.GetLatestWorldNotificationSequence();
        worldMap._runtime.UpdateStatus("静默状态", WorldNotificationKind.Info, enqueueToast: false);
        worldMap.RenderFromRuntime(false);
        await ProcessFrames(1);
        _test.True(
            worldMap._runtime.GetStatusText().Contains("静默状态", StringComparison.Ordinal),
            $"P2：静默 UpdateStatus 应更新状态文本，actual={worldMap._runtime.GetStatusText()}。"
        );
        _test.Eq(
            worldMap._runtime.GetLatestWorldNotificationSequence(),
            seqBeforeSilent,
            "P2：enqueueToast: false 不得推进世界通知序列号。"
        );
        _test.False(
            questToastPanel.Visible,
            "P2：enqueueToast: false 的静默状态不得显示 QuestToastPanel。"
        );

        // 3. CommandWorldSelectTyped on an empty cell must NOT enqueue or show a toast.
        WorldRuntimeData worldData = worldMap._runtime.GetActiveWorldRuntimeData();
        WorldMapGridSystem gridSystem = worldMap._runtime_proxy.GetGridSystem();
        Vector2I emptyCoord = FindWalkableEmptyCell(worldData, gridSystem, worldMap._runtime.GetPlayerCoord());
        _test.True(emptyCoord.X >= 0, "P2：应能找到可行走空地格用于选择指令校验。");
        if (emptyCoord.X >= 0)
        {
            long seqBeforeSelect = worldMap._runtime.GetLatestWorldNotificationSequence();
            RuntimeCommandResult selectResult = worldMap._runtime.CommandWorldSelectTyped(emptyCoord);
            _test.True(
                selectResult.Ok,
                $"P2：CommandWorldSelectTyped({emptyCoord}) 应成功，msg={selectResult.Message}。"
            );
            worldMap.RenderFromRuntime(false);
            await ProcessFrames(1);
            _test.Eq(
                worldMap._runtime.GetLatestWorldNotificationSequence(),
                seqBeforeSelect,
                "P2：CommandWorldSelectTyped 选中空地格不得向通知队列入队新通知。"
            );
            _test.False(
                questToastPanel.Visible,
                "P2：CommandWorldSelectTyped 选中空地格不得弹出 QuestToastPanel。"
            );
        }

        // 4. Quest notification via UpdateStatus shows QuestToastPanel with ✦ icon.
        worldMap._runtime.UpdateStatus("任务进度更新：侦察哨所", WorldNotificationKind.Quest);
        worldMap.RenderFromRuntime(false);
        await ProcessFrames(1);
        _test.True(
            questToastPanel.Visible,
            "P2：WorldNotificationKind.Quest 通知后 QuestToastPanel 应显示。"
        );
        _test.True(
            questToastLabel.Text.Contains("任务进度更新：侦察哨所", StringComparison.Ordinal)
                && questToastLabel.Text.Contains("✦", StringComparison.Ordinal),
            $"P2：Quest 通知横幅应包含 ✦ 与消息正文，actual={questToastLabel.Text}。"
        );

        // 5. Warning notification via EnqueueWorldNotification updates QuestToastPanel with ⚠ icon.
        worldMap._runtime.EnqueueWorldNotification(WorldNotificationKind.Warning, "前方高危警告");
        worldMap.RenderFromRuntime(false);
        await ProcessFrames(1);
        _test.True(
            questToastPanel.Visible,
            "P2：WorldNotificationKind.Warning 通知后 QuestToastPanel 应保持显示。"
        );
        _test.True(
            questToastLabel.Text.Contains("⚠", StringComparison.Ordinal)
                && questToastLabel.Text.Contains("前方高危警告", StringComparison.Ordinal),
            $"P2：Warning 通知横幅应包含 ⚠ 与消息正文，actual={questToastLabel.Text}。"
        );

        // 6. Selecting another empty cell while a toast already rendered must NOT enqueue or overwrite toast.
        if (emptyCoord.X >= 0)
        {
            long seqAfterWarning = worldMap._runtime.GetLatestWorldNotificationSequence();
            string toastTextAfterWarning = questToastLabel.Text;
            RuntimeCommandResult selectAgain = worldMap._runtime.CommandWorldSelectTyped(
                worldMap._runtime.GetPlayerCoord()
            );
            _test.True(selectAgain.Ok, "P2：再次执行 CommandWorldSelectTyped 应成功。");
            worldMap.RenderFromRuntime(false);
            await ProcessFrames(1);
            _test.Eq(
                worldMap._runtime.GetLatestWorldNotificationSequence(),
                seqAfterWarning,
                "P2：再次选中格子不得触发新的世界通知。"
            );
            _test.Eq(
                questToastLabel.Text,
                toastTextAfterWarning,
                "P2：选中格子不得覆盖现有通知横幅内容。"
            );
        }
    }

    private async Task VerifyRenderSnapshotAndViewCleanupAsync(WorldMapSystem worldMap)
    {
        GameRuntimeFacade runtime = worldMap._runtime;
        WorldMapView view = worldMap.world_map_view;
        WorldRuntimeData worldData = runtime.GetActiveWorldRuntimeData();
        WorldMapFogSystem fogSystem = worldMap._runtime_proxy.GetFogSystem();
        WorldMapGridSystem gridSystem = worldMap._runtime_proxy.GetGridSystem();
        string factionId = worldMap._runtime_proxy.GetPlayerFactionId();

        Vector2I playerCoord = runtime.GetPlayerCoord();

        // Reveal a non-cleared wild encounter first so EncounterRiskLevels is populated on RenderFromRuntime(true)
        // without risking overlap with the explored-only / unexplored test coords chosen afterward.
        EncounterAnchorData sampleEncounter = FindSampleWildEncounter(worldData);
        _test.True(sampleEncounter != null, "P2：灰烬交界应存在未清除的野外遭遇用于风险等级快照校验。");
        if (sampleEncounter != null)
        {
            fogSystem.RebuildVisibilityForFaction(
                factionId,
                new List<VisionSourceData>
                {
                    new("p2_player_vision", playerCoord, 3, factionId),
                    new("p2_encounter_vision", sampleEncounter.world_coord, 1, factionId),
                }
            );
            worldMap.RenderFromRuntime(true);
            await ProcessFrames(1);
        }

        Vector2I unexploredCoord = FindUnexploredCoordWithUnexploredNeighbors(gridSystem, fogSystem, factionId);
        _test.True(unexploredCoord.X >= 0, "P2：应存在未探索区域坐标用于迷雾快照校验。");

        // Create a deterministic Explored-only coordinate surrounded by unexplored cells so both
        // Explored state and GetUnexploredNeighborCardinalMask are guaranteed non-trivial.
        Vector2I exploredOnlyCoord = FindExploredOnlyTargetCoord(gridSystem, fogSystem, factionId, unexploredCoord);
        _test.True(exploredOnlyCoord.X >= 0, "P2：应能找到一个可标记为仅已探索的坐标。");
        if (exploredOnlyCoord.X >= 0)
        {
            fogSystem.MarkExplored(exploredOnlyCoord, factionId);
        }

        WorldMapRenderSnapshot snapshot = view.BuildRenderSnapshotForTest();
        _test.True(snapshot != null, "P2：BuildRenderSnapshotForTest() 应返回非空快照。");
        if (snapshot != null)
        {
            fogSystem.GetFactionFogSets(
                factionId,
                out IReadOnlySet<Vector2I> fogVisible,
                out IReadOnlySet<Vector2I> fogExplored,
                out IReadOnlySet<Vector2I> fogRevealed
            );

            _test.Eq(
                snapshot.VisibleCells.Count,
                fogVisible.Count,
                "P2：快照 VisibleCells 数量应与 WorldMapFogSystem 一致。"
            );
            _test.Eq(
                snapshot.ExploredCells.Count,
                fogExplored.Count,
                "P2：快照 ExploredCells 数量应与 WorldMapFogSystem 一致。"
            );
            _test.Eq(
                snapshot.RevealedCells.Count,
                fogRevealed.Count,
                "P2：快照 RevealedCells 数量应与 WorldMapFogSystem 一致。"
            );

            // Player coord -> Visible.
            _test.True(
                snapshot.VisibleCells.Contains(playerCoord)
                    && snapshot.GetFogState(playerCoord) == WorldMapFogStateKind.Visible
                    && WorldMapFogSystem.ToFogStateKind(fogSystem.GetFogState(playerCoord, factionId))
                        == WorldMapFogStateKind.Visible,
                $"P2：玩家坐标 {playerCoord} 在快照与迷雾系统中应同为 Visible。"
            );

            // Explored-only coord -> Explored.
            if (exploredOnlyCoord.X >= 0)
            {
                _test.True(
                    !snapshot.VisibleCells.Contains(exploredOnlyCoord)
                        && (
                            snapshot.ExploredCells.Contains(exploredOnlyCoord)
                            || snapshot.RevealedCells.Contains(exploredOnlyCoord)
                        )
                        && snapshot.GetFogState(exploredOnlyCoord) == WorldMapFogStateKind.Explored
                        && WorldMapFogSystem.ToFogStateKind(
                            fogSystem.GetFogState(exploredOnlyCoord, factionId)
                        ) == WorldMapFogStateKind.Explored,
                    $"P2：仅探索坐标 {exploredOnlyCoord} 在快照与迷雾系统中应同为 Explored。"
                );

                int unexploredMask = snapshot.GetUnexploredNeighborCardinalMask(exploredOnlyCoord);
                _test.True(
                    unexploredMask != 0,
                    $"P2：位于未探索边界的坐标 {exploredOnlyCoord} 的 GetUnexploredNeighborCardinalMask 应非零，actual={unexploredMask}。"
                );
            }

            // Unexplored coord -> Unexplored.
            if (unexploredCoord.X >= 0)
            {
                _test.True(
                    !snapshot.VisibleCells.Contains(unexploredCoord)
                        && !snapshot.ExploredCells.Contains(unexploredCoord)
                        && !snapshot.RevealedCells.Contains(unexploredCoord)
                        && snapshot.GetFogState(unexploredCoord) == WorldMapFogStateKind.Unexplored
                        && WorldMapFogSystem.ToFogStateKind(
                            fogSystem.GetFogState(unexploredCoord, factionId)
                        ) == WorldMapFogStateKind.Unexplored,
                    $"P2：未探索坐标 {unexploredCoord} 在快照与迷雾系统中应同为 Unexplored。"
                );
            }

            // Visible boundary -> GetNonVisibleNeighborCardinalMask non-zero.
            Vector2I visibleBoundaryCoord = FindVisibleBoundaryCoord(snapshot);
            _test.True(
                visibleBoundaryCoord.X >= 0,
                "P2：应存在至少一个处于可见视野边缘的坐标。"
            );
            if (visibleBoundaryCoord.X >= 0)
            {
                int nonVisibleMask = snapshot.GetNonVisibleNeighborCardinalMask(visibleBoundaryCoord);
                _test.True(
                    nonVisibleMask != 0,
                    $"P2：可见边界坐标 {visibleBoundaryCoord} 的 GetNonVisibleNeighborCardinalMask 应非零，actual={nonVisibleMask}。"
                );
            }

            // Visited starting settlement vs unvisited distant settlement.
            WorldMapSettlementRecordData startSettlement = FindSettlementByPrefix(
                worldData,
                "embershrine_nexus"
            );
            WorldMapSettlementRecordData unvisitedSettlement = FindFirstUnvisitedSettlement(worldData);
            _test.True(startSettlement != null, "P2：应存在起始据点 embershrine_nexus。");
            _test.True(unvisitedSettlement != null, "P2：应存在未访问远端据点用于 IsSettlementVisited 校验。");
            if (startSettlement != null)
            {
                if (!runtime.IsSettlementVisited(startSettlement.SettlementId))
                {
                    runtime.MarkSettlementVisited(startSettlement.SettlementId);
                    worldMap.RenderFromRuntime(true);
                    worldData = runtime.GetActiveWorldRuntimeData();
                    startSettlement = FindSettlementByPrefix(worldData, "embershrine_nexus");
                    snapshot = view.BuildRenderSnapshotForTest();
                }
                _test.True(
                    snapshot.IsSettlementVisited(startSettlement),
                    $"P2：已访问起始据点 {startSettlement.SettlementId} 应判定为已访问（true）。"
                );
            }
            if (unvisitedSettlement != null)
            {
                if (startSettlement != null && unvisitedSettlement.SettlementId == startSettlement.SettlementId)
                {
                    unvisitedSettlement = FindFirstUnvisitedSettlement(worldData);
                }
                _test.True(unvisitedSettlement != null, "P2：标记起始据点已访问后仍应存在未访问远端据点。");
                if (unvisitedSettlement != null)
                {
                    _test.False(
                        snapshot.IsSettlementVisited(unvisitedSettlement),
                        $"P2：远端未访问据点 {unvisitedSettlement.SettlementId} 应判定为未访问（false）。"
                    );
                }
            }

            // Pre-resolved EncounterRiskLevels for visible non-cleared encounters.
            if (sampleEncounter != null)
            {
                _test.True(
                    snapshot.EncounterRiskLevels.Count > 0,
                    "P2：存在可见未清除遭遇时，快照 EncounterRiskLevels 不应为空。"
                );
                _test.True(
                    snapshot.EncounterRiskLevels.ContainsKey(sampleEncounter.entity_id),
                    $"P2：可见遭遇 {sampleEncounter.entity_id} 应出现在快照 EncounterRiskLevels 中。"
                );
                _test.True(
                    snapshot.GetEncounterRiskLevel(sampleEncounter.entity_id)
                        != WorldHoverRiskLevel.None,
                    $"P2：可见遭遇 {sampleEncounter.entity_id} 风险等级不应为 None，actual={snapshot.GetEncounterRiskLevel(sampleEncounter.entity_id)}。"
                );
            }
        }

        // Reflection check on typeof(WorldMapView): unused dictionary helper methods must be removed.
        const BindingFlags allMembers =
            BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.Instance
            | BindingFlags.Static;
        string[] removedMethods =
        {
            "DictArray",
            "DictVector2I",
            "DictString",
            "DictInt",
            "DictBool",
            "ReadDictionaryItems",
        };
        Type viewType = typeof(WorldMapView);
        foreach (string methodName in removedMethods)
        {
            MethodInfo[] matches = Array.FindAll(
                viewType.GetMethods(allMembers),
                m => string.Equals(m.Name, methodName, StringComparison.Ordinal)
            );
            _test.Eq(
                matches.Length,
                0,
                $"P2：WorldMapView 不应再保留废弃字典辅助方法 {methodName}，found={matches.Length}。"
            );
        }

        // Redraw stress check across zoom steps 48, 72, 96, 128.
        int[] zoomSteps = { 48, 72, 96, 128, 96 };
        foreach (int zoomSize in zoomSteps)
        {
            view.SetZoomCellSize(zoomSize);
            view.QueueRedraw();
            await ProcessFrames(2);
            _test.Eq(
                view.GetCurrentCellSize(),
                zoomSize,
                $"P2：缩放重绘压测后当前格距应为 {zoomSize}。"
            );
        }
    }

    private async Task VerifyHudThemeVariationsWithoutStyleBoxOverridesAsync(WorldMapSystem worldMap)
    {
        Button logToggleButton = worldMap.GetNodeOrNull<Button>("%LogToggleButton");
        Button legendButton = worldMap.GetNodeOrNull<Button>("%LegendButton");
        Button weatherButton = worldMap.GetNodeOrNull<Button>("%TelemetryWeatherButton");

        _test.True(
            logToggleButton != null && legendButton != null && weatherButton != null,
            "P2：%LogToggleButton、%LegendButton 与 %TelemetryWeatherButton 必须存在。"
        );
        if (logToggleButton == null || legendButton == null || weatherButton == null)
            return;

        // 1. LogToggleButton toggles ChronicleHudBarButton <-> ChronicleHudToggleActive with zero StyleBox override.
        if (worldMap.runtime_log_dock != null && !worldMap.runtime_log_dock.IsCollapsed())
        {
            logToggleButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ProcessFrames(1);
        }
        _test.Eq(
            logToggleButton.ThemeTypeVariation.ToString(),
            "ChronicleHudBarButton",
            $"P2：日志折叠时 LogToggleButton 应使用 ChronicleHudBarButton，actual={logToggleButton.ThemeTypeVariation}。"
        );
        _test.False(
            logToggleButton.HasThemeStyleboxOverride("normal"),
            "P2：LogToggleButton 不得包含 C# normal StyleBox 覆写。"
        );

        logToggleButton.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(1);
        _test.Eq(
            logToggleButton.ThemeTypeVariation.ToString(),
            "ChronicleHudToggleActive",
            $"P2：日志展开时 LogToggleButton 应切换为 ChronicleHudToggleActive，actual={logToggleButton.ThemeTypeVariation}。"
        );
        _test.False(
            logToggleButton.HasThemeStyleboxOverride("normal"),
            "P2：LogToggleButton 激活态不得包含 C# normal StyleBox 覆写。"
        );

        logToggleButton.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(1);
        _test.Eq(
            logToggleButton.ThemeTypeVariation.ToString(),
            "ChronicleHudBarButton",
            $"P2：日志再次折叠后 LogToggleButton 应恢复 ChronicleHudBarButton，actual={logToggleButton.ThemeTypeVariation}。"
        );
        _test.False(
            logToggleButton.HasThemeStyleboxOverride("normal"),
            "P2：LogToggleButton 复位后不得包含 C# normal StyleBox 覆写。"
        );

        // 2. LegendButton toggles ChronicleHudBarButton <-> ChronicleHudToggleActive with zero StyleBox override.
        if (worldMap.IsWorldLegendOverlayOpen)
        {
            worldMap.CloseWorldLegendOverlay();
            await ProcessFrames(1);
        }
        _test.Eq(
            legendButton.ThemeTypeVariation.ToString(),
            "ChronicleHudBarButton",
            $"P2：图例关闭时 LegendButton 应使用 ChronicleHudBarButton，actual={legendButton.ThemeTypeVariation}。"
        );
        _test.False(
            legendButton.HasThemeStyleboxOverride("normal"),
            "P2：LegendButton 不得包含 C# normal StyleBox 覆写。"
        );

        legendButton.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(1);
        _test.True(worldMap.IsWorldLegendOverlayOpen, "P2：点击 LegendButton 应打开图例浮层。");
        _test.Eq(
            legendButton.ThemeTypeVariation.ToString(),
            "ChronicleHudToggleActive",
            $"P2：图例打开时 LegendButton 应切换为 ChronicleHudToggleActive，actual={legendButton.ThemeTypeVariation}。"
        );
        _test.False(
            legendButton.HasThemeStyleboxOverride("normal"),
            "P2：LegendButton 激活态不得包含 C# normal StyleBox 覆写。"
        );

        legendButton.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(1);
        _test.False(worldMap.IsWorldLegendOverlayOpen, "P2：再次点击 LegendButton 应关闭图例浮层。");
        _test.Eq(
            legendButton.ThemeTypeVariation.ToString(),
            "ChronicleHudBarButton",
            $"P2：图例关闭后 LegendButton 应恢复 ChronicleHudBarButton，actual={legendButton.ThemeTypeVariation}。"
        );
        _test.False(
            legendButton.HasThemeStyleboxOverride("normal"),
            "P2：LegendButton 复位后不得包含 C# normal StyleBox 覆写。"
        );

        // 3. TelemetryWeatherButton uses ChronicleHudWeatherMuted / ChronicleHudWeatherForecast with zero StyleBox override.
        _test.Eq(
            weatherButton.ThemeTypeVariation.ToString(),
            "ChronicleHudWeatherMuted",
            $"P2：无天气预测能力时 TelemetryWeatherButton 应使用 ChronicleHudWeatherMuted，actual={weatherButton.ThemeTypeVariation}。"
        );
        _test.False(
            weatherButton.HasThemeStyleboxOverride("normal"),
            "P2：TelemetryWeatherButton 静默态不得包含 C# normal StyleBox 覆写。"
        );

        PartyState party = worldMap._runtime.GetPartyState();
        PartyMemberState leader = party?.GetMemberState(party.leader_member_id);
        _test.True(leader?.equipment_state != null, "P2：队长装备状态应存在。");
        if (leader?.equipment_state != null)
        {
            bool equipped = leader.equipment_state.SetEquippedEntry(
                WeatherForecastSlotId,
                WeatherForecastTrinketId,
                new StringName[] { WeatherForecastSlotId },
                EquipmentInstanceState.CreateInstance(
                    WeatherForecastTrinketId,
                    "p2_test_weather_trinket"
                )
            );
            _test.True(equipped, "P2：应能为队长装备风暴行者风暴瓶以校验天气按钮 ThemeTypeVariation。");
            try
            {
                worldMap.RenderFromRuntime(false);
                await ProcessFrames(1);
                _test.Eq(
                    weatherButton.ThemeTypeVariation.ToString(),
                    "ChronicleHudWeatherForecast",
                    $"P2：具备天气预测能力时 TelemetryWeatherButton 应切换为 ChronicleHudWeatherForecast，actual={weatherButton.ThemeTypeVariation}。"
                );
                _test.False(
                    weatherButton.HasThemeStyleboxOverride("normal"),
                    "P2：TelemetryWeatherButton 预测高亮态不得包含 C# normal StyleBox 覆写。"
                );
            }
            finally
            {
                leader.equipment_state.ClearSlot(WeatherForecastSlotId);
                worldMap.RenderFromRuntime(false);
                await ProcessFrames(1);
            }

            _test.Eq(
                weatherButton.ThemeTypeVariation.ToString(),
                "ChronicleHudWeatherMuted",
                $"P2：卸下风暴瓶后 TelemetryWeatherButton 应恢复 ChronicleHudWeatherMuted，actual={weatherButton.ThemeTypeVariation}。"
            );
            _test.False(
                weatherButton.HasThemeStyleboxOverride("normal"),
                "P2：TelemetryWeatherButton 恢复静默态后不得包含 C# normal StyleBox 覆写。"
            );
        }
    }

    private async Task VerifySubmapEntryWindowScenarioArtworkAsync(WorldMapSystem worldMap)
    {
        SubmapEntryWindow window = worldMap.submap_entry_window;
        _test.True(window != null, "P2：WorldMapSystem.submap_entry_window 必须存在。");
        if (window == null)
            return;

        ChronicleWindowDecoration decoration = window.GetNodeOrNull<ChronicleWindowDecoration>(
            "CenterContainer/Panel/WindowDecoration"
        );
        _test.True(decoration != null, "P2：SubmapEntryWindow 应挂载 WindowDecoration 装饰节点。");
        if (decoration == null)
            return;

        // 1. settlement_or_submap -> settlement_vignette.png
        window.ShowPrompt(
            new GDictionary
            {
                ["prompt_scenario"] = "settlement_or_submap",
                ["title"] = "进入裂隙入口",
                ["description"] = "确认后将进入子地图区域。",
            }
        );
        await ProcessFrames(1);
        TextureRect headerVignette = decoration.GetNodeOrNull<TextureRect>("HeaderVignette");
        _test.Eq(
            window.ActiveScenario,
            SubmapPromptScenario.SettlementOrSubmap,
            "P2：settlement_or_submap 应设置 ActiveScenario 为 SettlementOrSubmap。"
        );
        _test.True(
            decoration.IsArtworkVisible,
            "P2：settlement_or_submap 场景下 WindowDecoration.IsArtworkVisible 应为 true。"
        );
        _test.True(
            headerVignette?.Texture?.ResourcePath?.EndsWith(
                "settlement_vignette.png",
                StringComparison.Ordinal
            ) == true,
            $"P2：settlement_or_submap 顶图应为 settlement_vignette.png，actual={headerVignette?.Texture?.ResourcePath}。"
        );

        // 2. resource_harvest -> travel_kit_vignette.png
        window.ShowPrompt(
            new GDictionary
            {
                ["prompt_scenario"] = "resource_harvest",
                ["title"] = "采集资源",
                ["description"] = "确认采集当前资源点。",
            }
        );
        await ProcessFrames(1);
        headerVignette = decoration.GetNodeOrNull<TextureRect>("HeaderVignette");
        _test.Eq(
            window.ActiveScenario,
            SubmapPromptScenario.ResourceHarvest,
            "P2：resource_harvest 应设置 ActiveScenario 为 ResourceHarvest。"
        );
        _test.True(
            decoration.IsArtworkVisible,
            "P2：resource_harvest 场景下 WindowDecoration.IsArtworkVisible 应为 true。"
        );
        _test.True(
            headerVignette?.Texture?.ResourcePath?.EndsWith(
                "travel_kit_vignette.png",
                StringComparison.Ordinal
            ) == true,
            $"P2：resource_harvest 顶图应为 travel_kit_vignette.png，actual={headerVignette?.Texture?.ResourcePath}。"
        );

        // 3. battle_start -> artwork hidden
        window.ShowPrompt(
            new GDictionary
            {
                ["prompt_scenario"] = "battle_start",
                ["title"] = "遭遇强敌",
                ["description"] = "确认进入战斗。",
            }
        );
        await ProcessFrames(1);
        _test.Eq(
            window.ActiveScenario,
            SubmapPromptScenario.BattleStart,
            "P2：battle_start 应设置 ActiveScenario 为 BattleStart。"
        );
        _test.False(
            decoration.IsArtworkVisible,
            "P2：battle_start 场景下 WindowDecoration.IsArtworkVisible 应为 false。"
        );

        // 4. game_over -> artwork hidden
        window.ShowPrompt(
            new GDictionary
            {
                ["prompt_scenario"] = "game_over",
                ["title"] = "战斗败北",
                ["description"] = "主角已阵亡。",
            }
        );
        await ProcessFrames(1);
        _test.Eq(
            window.ActiveScenario,
            SubmapPromptScenario.GameOver,
            "P2：game_over 应设置 ActiveScenario 为 GameOver。"
        );
        _test.False(
            decoration.IsArtworkVisible,
            "P2：game_over 场景下 WindowDecoration.IsArtworkVisible 应为 false。"
        );

        // 5. HideWindow() restores Default scenario & settlement_vignette.png
        window.HideWindow();
        await ProcessFrames(1);
        headerVignette = decoration.GetNodeOrNull<TextureRect>("HeaderVignette");
        _test.Eq(
            window.ActiveScenario,
            SubmapPromptScenario.Default,
            "P2：HideWindow() 应恢复 ActiveScenario 为 Default。"
        );
        _test.True(
            decoration.IsArtworkVisible,
            "P2：HideWindow() 后 WindowDecoration.IsArtworkVisible 应恢复为 true。"
        );
        _test.True(
            headerVignette?.Texture?.ResourcePath?.EndsWith(
                "settlement_vignette.png",
                StringComparison.Ordinal
            ) == true,
            $"P2：HideWindow() 后默认顶图应恢复为 settlement_vignette.png，actual={headerVignette?.Texture?.ResourcePath}。"
        );
    }

    private async Task VerifyRealGameOverPromptHierarchyAsync()
    {
        // Prepare a clean persisted save, then mark main character dead before mounting WorldMapSystem
        // so GameRuntimeFacade.Setup(...) legitimately enters RuntimeModalKind.GameOver.
        await ResetSession();
        Error createError = (Error)_gameSession.StartNewGame(AshenWorldConfig);
        _test.Eq(createError, Error.Ok, "P2 GameOver 校验前置：应能创建带持久化存档的新游戏。");
        if (createError != Error.Ok)
            return;

        PartyState party = _gameSession.GetPartyState();
        StringName mainId = party != null ? party.GetResolvedMainCharacterMemberId() : new StringName("");
        PartyMemberState mainChar = party?.GetMemberState(mainId);
        _test.True(mainChar != null, "P2 GameOver 校验前置：应能获取主角成员状态。");
        if (mainChar == null)
            return;

        mainChar.current_hp = 0;
        _test.True(mainChar.is_dead, "P2 GameOver 校验前置：将主角 HP 归零后 is_dead 应为 true。");

        WorldMapSystem gameOverWorldMap = WorldMapScene.Instantiate<WorldMapSystem>();
        Root.AddChild(gameOverWorldMap);
        await ProcessFrames(3);

        try
        {
            SubmapEntryWindow win = gameOverWorldMap.submap_entry_window;
            ChronicleWindowDecoration decoration = win?.GetNodeOrNull<ChronicleWindowDecoration>(
                "CenterContainer/Panel/WindowDecoration"
            );

            // Case A: WITH a persisted save present.
            _test.Eq(
                gameOverWorldMap._runtime.GetActiveModalId(),
                "game_over",
                "P2 GameOver（有存档）：主角阵亡载入后 ActiveModalId 应为 game_over。"
            );
            _test.True(
                gameOverWorldMap._runtime.HasLatestSaveToLoad(),
                "P2 GameOver（有存档）：HasLatestSaveToLoad() 应为 true。"
            );
            _test.True(
                win != null && win.Visible,
                "P2 GameOver（有存档）：submap_entry_window 应可见。"
            );
            if (win != null)
            {
                _test.Eq(
                    win.ActiveScenario,
                    SubmapPromptScenario.GameOver,
                    "P2 GameOver（有存档）：ActiveScenario 应为 GameOver。"
                );
                _test.Eq(
                    win.confirm_button.Text,
                    "读取最近存档",
                    $"P2 GameOver（有存档）：主按钮文案应为“读取最近存档”，actual={win.confirm_button.Text}。"
                );
                _test.Eq(
                    win.confirm_button.ThemeTypeVariation.ToString(),
                    "ChroniclePrimary",
                    $"P2 GameOver（有存档）：主按钮 ThemeTypeVariation 应为 ChroniclePrimary，actual={win.confirm_button.ThemeTypeVariation}。"
                );
                _test.True(
                    win.cancel_button.Visible,
                    "P2 GameOver（有存档）：次按钮 cancel_button 应可见。"
                );
                _test.Eq(
                    win.cancel_button.Text,
                    "返回标题",
                    $"P2 GameOver（有存档）：次按钮文案应为“返回标题”，actual={win.cancel_button.Text}。"
                );
                _test.Eq(
                    win.cancel_button.ThemeTypeVariation.ToString(),
                    "ChronicleQuiet",
                    $"P2 GameOver（有存档）：次按钮 ThemeTypeVariation 应为 ChronicleQuiet，actual={win.cancel_button.ThemeTypeVariation}。"
                );
                _test.False(
                    decoration != null && decoration.IsArtworkVisible,
                    "P2 GameOver（有存档）：不得显示和平据点顶图（WindowDecoration.IsArtworkVisible == false）。"
                );
            }

            // Case B: WITHOUT any persisted save (after ClearPersistedGame).
            _gameSession.ClearPersistedGame();
            gameOverWorldMap.RenderFromRuntime(false);
            await ProcessFrames(1);

            _test.False(
                gameOverWorldMap._runtime.HasLatestSaveToLoad(),
                "P2 GameOver（无存档）：清理存档后 HasLatestSaveToLoad() 应为 false。"
            );
            if (win != null)
            {
                _test.True(win.Visible, "P2 GameOver（无存档）：submap_entry_window 应仍可见。");
                _test.Eq(
                    win.confirm_button.Text,
                    "返回标题",
                    $"P2 GameOver（无存档）：主按钮应降级为“返回标题”，actual={win.confirm_button.Text}。"
                );
                _test.False(
                    win.cancel_button.Visible,
                    "P2 GameOver（无存档）：无存档时次按钮 cancel_button 应隐藏。"
                );
                _test.False(
                    decoration != null && decoration.IsArtworkVisible,
                    "P2 GameOver（无存档）：WindowDecoration.IsArtworkVisible 应为 false。"
                );
            }
        }
        finally
        {
            await DisposeNode(gameOverWorldMap);
        }
    }

    private static Vector2I FindWalkableEmptyCell(
        WorldRuntimeData worldData,
        WorldMapGridSystem grid,
        Vector2I origin
    )
    {
        if (grid == null)
            return new Vector2I(-1, -1);

        var occupied = new HashSet<Vector2I> { origin };
        if (worldData != null)
        {
            foreach (WorldMapSettlementRecordData s in worldData.Settlements)
            {
                if (s == null)
                    continue;
                int w = Math.Max(s.FootprintSize.X, 1);
                int h = Math.Max(s.FootprintSize.Y, 1);
                for (int dy = 0; dy < h; dy++)
                    for (int dx = 0; dx < w; dx++)
                        occupied.Add(new Vector2I(s.Origin.X + dx, s.Origin.Y + dy));
            }
            foreach (EncounterAnchorData a in worldData.EncounterAnchors)
                if (a != null && !a.is_cleared)
                    occupied.Add(a.world_coord);
            foreach (WorldMapResourceNodeData r in worldData.ResourceNodes)
                if (r != null && r.Exists)
                    occupied.Add(r.WorldCoord);
            foreach (WorldMapEventData e in worldData.WorldEvents)
                if (e != null)
                    occupied.Add(e.WorldCoord);
        }

        for (int radius = 1; radius <= 12; radius++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) != radius)
                        continue;
                    var coord = new Vector2I(origin.X + dx, origin.Y + dy);
                    if (grid.IsCellWalkable(coord) && !occupied.Contains(coord))
                        return coord;
                }
            }
        }
        return new Vector2I(-1, -1);
    }

    private static Vector2I FindUnexploredCoordWithUnexploredNeighbors(
        WorldMapGridSystem grid,
        WorldMapFogSystem fog,
        string factionId
    )
    {
        Vector2I size = grid.GetWorldSizeCells();
        for (int y = 2; y < size.Y - 2; y++)
        {
            for (int x = 2; x < size.X - 2; x++)
            {
                var coord = new Vector2I(x, y);
                if (
                    WorldMapFogSystem.ToFogStateKind(fog.GetFogState(coord, factionId))
                    != WorldMapFogStateKind.Unexplored
                )
                    continue;
                if (
                    WorldMapFogSystem.ToFogStateKind(fog.GetFogState(coord + Vector2I.Right, factionId))
                        == WorldMapFogStateKind.Unexplored
                    && WorldMapFogSystem.ToFogStateKind(fog.GetFogState(coord + Vector2I.Down, factionId))
                        == WorldMapFogStateKind.Unexplored
                )
                {
                    return coord;
                }
            }
        }
        return new Vector2I(-1, -1);
    }

    private static Vector2I FindExploredOnlyTargetCoord(
        WorldMapGridSystem grid,
        WorldMapFogSystem fog,
        string factionId,
        Vector2I avoidUnexploredCoord
    )
    {
        Vector2I size = grid.GetWorldSizeCells();
        for (int y = 2; y < size.Y - 2; y++)
        {
            for (int x = 2; x < size.X - 2; x++)
            {
                var coord = new Vector2I(x, y);
                if (coord == avoidUnexploredCoord)
                    continue;
                if (
                    Math.Abs(coord.X - avoidUnexploredCoord.X)
                        + Math.Abs(coord.Y - avoidUnexploredCoord.Y)
                    < 4
                )
                    continue;
                if (
                    WorldMapFogSystem.ToFogStateKind(fog.GetFogState(coord, factionId))
                    != WorldMapFogStateKind.Unexplored
                )
                    continue;
                if (
                    WorldMapFogSystem.ToFogStateKind(fog.GetFogState(coord + Vector2I.Right, factionId))
                    == WorldMapFogStateKind.Unexplored
                )
                {
                    return coord;
                }
            }
        }
        return new Vector2I(-1, -1);
    }

    private static Vector2I FindVisibleBoundaryCoord(WorldMapRenderSnapshot snapshot)
    {
        foreach (Vector2I coord in snapshot.VisibleCells)
        {
            if (snapshot.GetNonVisibleNeighborCardinalMask(coord) != 0)
                return coord;
        }
        return new Vector2I(-1, -1);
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

    private static WorldMapSettlementRecordData FindFirstUnvisitedSettlement(
        WorldRuntimeData worldData
    )
    {
        if (worldData == null)
            return null;
        foreach (WorldMapSettlementRecordData settlement in worldData.Settlements)
        {
            if (settlement != null && settlement.SettlementState?.Visited != true)
                return settlement;
        }
        return null;
    }

    private static EncounterAnchorData FindSampleWildEncounter(WorldRuntimeData worldData)
    {
        EncounterAnchorData fallback = null;
        if (worldData?.EncounterAnchors == null)
            return null;
        foreach (EncounterAnchorData anchor in worldData.EncounterAnchors)
        {
            if (
                anchor == null
                || anchor.is_cleared
                || anchor.entity_id == ""
                || anchor.encounter_profile_id == ""
            )
                continue;
            fallback ??= anchor;
            if (
                EncounterAnchorData.ToEncounterKind(anchor.encounter_kind)
                != EncounterAnchorKind.Settlement
            )
            {
                return anchor;
            }
        }
        return fallback;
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
