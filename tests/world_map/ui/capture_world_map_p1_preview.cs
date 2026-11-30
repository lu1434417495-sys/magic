using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Native Vulkan display capture script for P1 world-map HUD, telemetry bar, command dock,
/// hover tooltip + dashed path preview, 4-step zoom (48 &amp; 128), minimap + log dock non-overlap,
/// full-map Chronicle overview (M), and legend overlay (H).
/// Writes PNGs to MAGIC_WORLD_MAP_P1_CAPTURE_DIR (or %TEMP%\magic-animation\world_map_p1\captures).
/// </summary>
public partial class capture_world_map_p1_preview : LifecycleTestSceneTree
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
                await CaptureAllP1ShotsAsync();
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
            RequestTestExit(_test.Finish("World map P1 native preview capture"));
        }
    }

    private async Task CaptureAllP1ShotsAsync()
    {
        if (DisplayServer.GetName() == "headless")
            throw new InvalidOperationException("P1 preview capture requires a native display.");

        string outputDir = ResolveCaptureDirectory();
        Directory.CreateDirectory(outputDir);

        var display = new DisplaySettingsService();
        var res720 = new Vector2I(1280, 720);
        var res1080 = new Vector2I(1920, 1080);

        display.ApplySettings(new(res720, false), Root);
        await WaitForResolution(res720);

        Error createError = (Error)_gameSession.StartNewGame(AshenWorldConfig);
        _test.Eq(createError, Error.Ok, "Capture setup: should create ashen_intersection world.");
        if (createError != Error.Ok)
            return;

        WorldMapSystem worldMap = WorldMapScene.Instantiate<WorldMapSystem>();
        Root.AddChild(worldMap);
        await ProcessFrames(4);

        try
        {
            GameRuntimeFacade runtime = worldMap._runtime;
            WorldRuntimeData worldData = runtime.GetActiveWorldRuntimeData();
            WorldMapFogSystem fogSystem = worldMap._runtime_proxy.GetFogSystem();
            WorldMapGridSystem gridSystem = worldMap._runtime_proxy.GetGridSystem();
            string factionId = worldMap._runtime_proxy.GetPlayerFactionId();

            WorldMapSettlementRecordData embershrine = FindSettlementByPrefix(
                worldData,
                "embershrine_nexus"
            );
            WorldMapSettlementRecordData cathedral = FindSettlementByPrefix(
                worldData,
                "charred_cathedral"
            );
            WorldMapSettlementRecordData drownedArchive = FindSettlementByPrefix(
                worldData,
                "drowned_archive"
            );
            WorldMapSettlementRecordData gravefallTown = FindSettlementByPrefix(
                worldData,
                "gravefall_town"
            );
            WorldMapEventData submapGate = FindSubmapGate(worldData);

            // Equip weather forecast trinket on leader so the top telemetry weather pill shows the gold ✦ forecast state.
            PartyState party = runtime.GetPartyState();
            PartyMemberState leader = party?.GetMemberState(party.leader_member_id);
            leader?.equipment_state?.SetEquippedEntry(
                WeatherForecastSlotId,
                WeatherForecastTrinketId,
                new StringName[] { WeatherForecastSlotId },
                EquipmentInstanceState.CreateInstance(
                    WeatherForecastTrinketId,
                    "p1_capture_weather_trinket"
                )
            );

            // Accept a real contract quest via the starting settlement's contract board so QuestTrackerPanel displays Hint above Objectives + LocationRow + Locate button.
            RuntimeCommandResult acceptResult = AcceptContractQuestViaSettlementBoard(
                worldMap,
                embershrine,
                AshenContractQuestId
            );
            _test.True(acceptResult.Ok, $"Capture setup: should accept {AshenContractQuestId} contract quest: {acceptResult.Message}");
            while (runtime.IsModalWindowOpen())
                worldMap._runtime_proxy.CommandCloseActiveModal();

            // Reveal an organic Visible + Explored zone around embershrine_nexus and nearby submap gate/resources.
            RevealClusterFog(
                fogSystem,
                gridSystem,
                factionId,
                embershrine,
                submapGate != null ? new[] { submapGate.WorldCoord } : Array.Empty<Vector2I>(),
                exploredRadius: 6
            );

            // Add concise chronicle logs so Shot 3 (expanded log dock) shows clean non-overlapping content.
            _gameSession.RecordLogEvent(
                GameLogLevel.Info,
                "world",
                "p1.log.1",
                "已接取契约【收集余烬】，左栏可一键定位目标。"
            );
            _gameSession.RecordLogEvent(
                GameLogLevel.Info,
                "world",
                "p1.log.2",
                "风暴行者风暴瓶生效：顶部天气徽章可直达探索页预测天气。"
            );
            _gameSession.RecordLogEvent(
                GameLogLevel.Info,
                "world",
                "p1.log.3",
                "滚轮四档缩放、拖拽平移与左键自动寻路已就绪。"
            );

            // =========================================================================
            // Shot 1: 01_p1_hud_overview_1280x720.png
            // Full P1 HUD at 1280x720: 5-zone telemetry bar, 3-zone command dock with
            // center context action button, QuestTrackerPanel (hint above objectives +
            // Locate button), bottom-right Chronicle minimap, collapsed Log pill, and
            // off-screen quest edge arrow pointing toward far settlement!
            // =========================================================================
            worldMap.world_map_view.SetZoomCellSize(96);
            worldMap.RecenterWorldCamera();
            worldMap.RenderFromRuntime(true);

            Vector2I farQuestCoord = cathedral != null ? cathedral.Origin : new Vector2I(18, 18);
            worldMap.world_map_view.SetTrackedQuestTarget(farQuestCoord, "炭化大教堂委托", false);
            worldMap.WorldMinimap?.UpdateState(
                worldData,
                runtime.GetPlayerCoord(),
                worldMap.world_map_view.GetVisibleCameraRectCells(),
                farQuestCoord,
                false,
                runtime.GetWorldRuntimeViewModel(0).ActiveQuestEncounterAnchorIds,
                runtime.GetWorldStep()
            );
            await ProcessFrames(4);
            _test.False(
                worldMap.world_map_view.IsCoordVisibleInSafeViewport(farQuestCoord),
                "Capture Shot 1: far quest target must be off-screen to display edge arrow."
            );
            await SaveFrameAsync(outputDir, "01_p1_hud_overview_1280x720.png");

            // =========================================================================
            // Shot 2: 02_p1_hover_tooltip_and_path_1920x1080.png
            // Hovering a visible settlement / POI at 1920x1080 with Chronicle hover frame,
            // dashed antique-gold path preview + step-count badge, and WorldMapHoverTooltip!
            // =========================================================================
            display.ApplySettings(new(res1080, false), Root);
            await WaitForResolution(res1080);

            Vector2I playerStartCoord = runtime.GetPlayerCoord();
            Vector2I hoverTargetCoord = embershrine != null
                ? new Vector2I(embershrine.Origin.X, embershrine.Origin.Y + 2)
                : playerStartCoord;
            Vector2I vantageCoord = FindHoverVantageOutsideSettlement(
                worldData,
                gridSystem,
                embershrine,
                hoverTargetCoord
            );
            if (vantageCoord.X >= 0)
            {
                MovePlayerDirectlyToward(runtime, hoverTargetCoord, maxSteps: 16);
                MovePlayerDirectlyToward(runtime, vantageCoord, maxSteps: 8);
                if (runtime.IsModalWindowOpen())
                    worldMap._runtime_proxy.CommandCloseActiveModal();
            }

            RevealClusterFog(
                fogSystem,
                gridSystem,
                factionId,
                embershrine,
                new[] { runtime.GetPlayerCoord(), hoverTargetCoord },
                exploredRadius: 7
            );
            worldMap.world_map_view.SetZoomCellSize(96);
            worldMap.RecenterWorldCamera();
            worldMap.RenderFromRuntime(true);
            await ProcessFrames(3);

            Vector2 hoverLocalPos = CellCenterToLocalPos(worldMap.world_map_view, hoverTargetCoord);
            using (
                var hoverMotion = new InputEventMouseMotion
                {
                    Position = hoverLocalPos,
                    GlobalPosition = worldMap.world_map_view.GlobalPosition + hoverLocalPos,
                }
            )
            {
                worldMap.world_map_view._GuiInput(hoverMotion);
            }
            await ProcessFrames(4);
            _test.True(
                worldMap.WorldHoverTooltip != null && worldMap.WorldHoverTooltip.Visible,
                "Capture Shot 2: WorldMapHoverTooltip must be visible on hovered settlement cell."
            );
            await SaveFrameAsync(outputDir, "02_p1_hover_tooltip_and_path_1920x1080.png");

            worldMap.world_map_view.ClearHover();
            await ProcessFrames(1);

            // Return player inside embershrine_nexus for Shots 3-6.
            MovePlayerDirectlyToward(runtime, playerStartCoord, maxSteps: 20);
            if (runtime.IsModalWindowOpen())
                worldMap._runtime_proxy.CommandCloseActiveModal();

            // =========================================================================
            // Shot 3: 03_p1_zoom_48_and_minimap_1920x1080.png
            // Zoomed out (cell_size = 48) showing proportional icon/font scaling +
            // minimap camera viewport box + expanded RuntimeLogDock with ZERO overlap!
            // =========================================================================
            RevealWideOverviewFog(
                fogSystem,
                gridSystem,
                factionId,
                embershrine,
                new[] { cathedral, drownedArchive, gravefallTown },
                submapGate != null ? new[] { submapGate.WorldCoord } : Array.Empty<Vector2I>()
            );
            for (int i = 1; i <= 8; i++)
            {
                _gameSession.RecordLogEvent(
                    GameLogLevel.Info,
                    "world",
                    $"p1.zoom.log.{i}",
                    $"斥候回报 #{i:D2}：外围荒原与据点道路已标绘至缩略图。"
                );
            }
            worldMap.world_map_view.SetZoomCellSize(48);
            worldMap.RecenterWorldCamera();
            worldMap.RenderFromRuntime(true);
            if (worldMap.runtime_log_dock != null && worldMap.runtime_log_dock.IsCollapsed())
                worldMap.runtime_log_dock.ToggleCollapsed();
            await ProcessFrames(4);

            if (worldMap.runtime_log_dock != null && worldMap.WorldMinimap != null)
            {
                _test.False(
                    worldMap.runtime_log_dock.GetGlobalRect().Intersects(
                        worldMap.WorldMinimap.GetGlobalRect()
                    ),
                    "Capture Shot 3: expanded RuntimeLogDock must not overlap WorldMapMinimap."
                );
            }
            await SaveFrameAsync(outputDir, "03_p1_zoom_48_and_minimap_1920x1080.png");

            if (worldMap.runtime_log_dock != null && !worldMap.runtime_log_dock.IsCollapsed())
                worldMap.runtime_log_dock.ToggleCollapsed();
            await ProcessFrames(2);

            // =========================================================================
            // Shot 4: 04_p1_zoom_128_closeup_1920x1080.png
            // Zoomed in (cell_size = 128) close-up showing crisp scaled nameplates,
            // resource badges, and player pedestal!
            // =========================================================================
            worldMap.world_map_view.SetZoomCellSize(128);
            worldMap.RecenterWorldCamera();
            worldMap.RenderFromRuntime(false);
            await ProcessFrames(4);
            await SaveFrameAsync(outputDir, "04_p1_zoom_128_closeup_1920x1080.png");

            // =========================================================================
            // Shot 5: 05_p1_full_map_overview_1280x720.png
            // M key Full-Map Chronicle Overview modal open at 1280x720!
            // =========================================================================
            display.ApplySettings(new(res720, false), Root);
            await WaitForResolution(res720);
            worldMap.world_map_view.SetZoomCellSize(96);
            worldMap.RecenterWorldCamera();
            worldMap.RenderFromRuntime(false);
            await ProcessFrames(2);

            using (var mKey = new InputEventKey { Keycode = Key.M, Pressed = true })
            {
                worldMap._handle_world_input(mKey);
            }
            await ProcessFrames(4);
            _test.True(
                worldMap.IsWorldMinimapOverviewOpen,
                "Capture Shot 5: Full-Map Chronicle Overview must be open."
            );
            await SaveFrameAsync(outputDir, "05_p1_full_map_overview_1280x720.png");

            worldMap.CloseWorldMinimapOverview();
            await ProcessFrames(2);

            // =========================================================================
            // Shot 6: 06_p1_legend_overlay_1280x720.png
            // H key Chronicle Legend & Shortcuts overlay open at 1280x720!
            // =========================================================================
            using (var hKey = new InputEventKey { Keycode = Key.H, Pressed = true })
            {
                worldMap._handle_world_input(hKey);
            }
            await ProcessFrames(4);
            _test.True(
                worldMap.IsWorldLegendOverlayOpen,
                "Capture Shot 6: Chronicle Legend Overlay must be open."
            );
            await SaveFrameAsync(outputDir, "06_p1_legend_overlay_1280x720.png");

            worldMap.CloseWorldLegendOverlay();
            await ProcessFrames(2);
        }
        finally
        {
            await DisposeNode(worldMap);
        }
    }

    private static Vector2 CellCenterToLocalPos(WorldMapView view, Vector2I coord)
    {
        Vector2 origin = view.GetCameraOriginCells();
        int cellSize = view.GetCurrentCellSize();
        return (new Vector2(coord.X + 0.5f, coord.Y + 0.5f) - origin) * cellSize;
    }

    private static Vector2I FindHoverVantageOutsideSettlement(
        WorldRuntimeData worldData,
        WorldMapGridSystem grid,
        WorldMapSettlementRecordData settlement,
        Vector2I targetCoord
    )
    {
        if (settlement == null || grid == null)
            return new Vector2I(-1, -1);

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
        var settlementRect = new Rect2I(settlement.Origin, settlement.FootprintSize);

        // Prefer 4 steps west of targetCoord so path preview spans 4 clear cells into the settlement.
        for (int dist = 4; dist >= 2; dist--)
        {
            Vector2I candidate = targetCoord + new Vector2I(-dist, 0);
            bool pathClear = true;
            for (int step = 1; step <= dist; step++)
            {
                Vector2I cell = targetCoord + new Vector2I(-step, 0);
                if (!grid.IsCellWalkable(cell) || hazards.Contains(cell) || settlementRect.HasPoint(cell))
                {
                    pathClear = false;
                    break;
                }
            }
            if (pathClear)
                return candidate;
        }
        return new Vector2I(-1, -1);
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

    private static void RevealClusterFog(
        WorldMapFogSystem fogSystem,
        WorldMapGridSystem gridSystem,
        string factionId,
        WorldMapSettlementRecordData settlement,
        IReadOnlyList<Vector2I> extraVisibleCoords,
        int exploredRadius
    )
    {
        var visibleSources = new List<VisionSourceData>();
        int sourceIndex = 0;

        if (settlement != null)
        {
            int minX = settlement.Origin.X;
            int minY = settlement.Origin.Y;
            int maxX = minX + Math.Max(settlement.FootprintSize.X, 1) - 1;
            int maxY = minY + Math.Max(settlement.FootprintSize.Y, 1) - 1;

            for (int y = minY - exploredRadius; y <= maxY + exploredRadius; y++)
            {
                for (int x = minX - exploredRadius; x <= maxX + exploredRadius; x++)
                {
                    int dx = x < minX ? minX - x : (x > maxX ? x - maxX : 0);
                    int dy = y < minY ? minY - y : (y > maxY ? y - maxY : 0);
                    if (dx + dy > exploredRadius)
                        continue;
                    var coord = new Vector2I(x, y);
                    if (gridSystem.IsCellInsideWorld(coord))
                        fogSystem.MarkExplored(coord, factionId);
                }
            }

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    visibleSources.Add(
                        new VisionSourceData(
                            $"p1_vis_{sourceIndex++}",
                            new Vector2I(x, y),
                            2,
                            factionId
                        )
                    );
                }
            }
        }

        if (extraVisibleCoords != null)
        {
            foreach (Vector2I coord in extraVisibleCoords)
            {
                if (!gridSystem.IsCellInsideWorld(coord))
                    continue;
                visibleSources.Add(
                    new VisionSourceData($"p1_extra_{sourceIndex++}", coord, 3, factionId)
                );
            }
        }

        if (visibleSources.Count > 0)
            fogSystem.RebuildVisibilityForFaction(factionId, visibleSources);
    }

    private static void RevealWideOverviewFog(
        WorldMapFogSystem fogSystem,
        WorldMapGridSystem gridSystem,
        string factionId,
        WorldMapSettlementRecordData primary,
        IReadOnlyList<WorldMapSettlementRecordData> secondarySettlements,
        IReadOnlyList<Vector2I> extraVisibleCoords
    )
    {
        if (secondarySettlements != null)
        {
            foreach (WorldMapSettlementRecordData s in secondarySettlements)
            {
                if (s == null)
                    continue;
                int minX = s.Origin.X - 5;
                int minY = s.Origin.Y - 5;
                int maxX = s.Origin.X + Math.Max(s.FootprintSize.X, 1) + 4;
                int maxY = s.Origin.Y + Math.Max(s.FootprintSize.Y, 1) + 4;
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        var coord = new Vector2I(x, y);
                        if (gridSystem.IsCellInsideWorld(coord))
                            fogSystem.MarkExplored(coord, factionId);
                    }
                }
            }
        }

        RevealClusterFog(
            fogSystem,
            gridSystem,
            factionId,
            primary,
            extraVisibleCoords,
            exploredRadius: 12
        );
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

    private async Task SaveFrameAsync(string outputDir, string fileName)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        string fullPath = Path.Combine(outputDir, fileName);
        _test.Eq(image.SavePng(fullPath), Error.Ok, $"Capture should save: {fileName}");
        ConsoleProcessOutput.WriteStandard($"WORLD_MAP_P1_CAPTURE={fullPath}");
    }

    private async Task WaitForResolution(Vector2I expected)
    {
        for (int frame = 0; frame < 20; frame++)
        {
            await ProcessFrames(1);
            if (Root.Size == expected)
                break;
        }
        await ProcessFrames(2);
    }

    private static string ResolveCaptureDirectory()
    {
        string envDir = OS.GetEnvironment("MAGIC_WORLD_MAP_P1_CAPTURE_DIR");
        if (!string.IsNullOrWhiteSpace(envDir))
            return envDir;
        return Path.Combine(Path.GetTempPath(), "magic-animation", "world_map_p1", "captures");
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
        var candidates = new List<WorldMapSettlementRecordData>();
        if (preferredSettlement != null)
            candidates.Add(preferredSettlement);
        if (worldData?.Settlements != null)
            candidates.AddRange(worldData.Settlements);
        foreach (WorldMapSettlementRecordData candidate in candidates)
        {
            if (candidate == null)
                continue;
            SettlementOverviewWindowData overview = runtime.GetSettlementOverviewWindowData(
                candidate.SettlementId
            );
            if (overview?.Services == null)
                continue;
            foreach (SettlementServiceEntryData service in overview.Services)
            {
                if (
                    service != null
                    && service.InteractionScriptId == "service_contract_board"
                    && service.IsEnabled
                )
                {
                    providerSettlement = candidate;
                    boardService = service;
                    break;
                }
            }
            if (boardService != null)
                break;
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
                new[] { new VisionSourceData("p1_capture_board_provider", settlementCoord, 4, faction) }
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
                    new[] { new VisionSourceData("p1_capture_board_restore", originalCoord, 4, faction) }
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
