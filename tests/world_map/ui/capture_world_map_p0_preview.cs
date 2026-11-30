using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Native display capture script for P0 world-map visual, HUD, system menu, log dock, and submap verification.
/// Writes PNGs to MAGIC_WORLD_MAP_P0_CAPTURE_DIR (outside the repository).
/// </summary>
public partial class capture_world_map_p0_preview : LifecycleTestSceneTree
{
    private const string TestWorldConfig = "test";
    private const string AshenWorldConfig = "ashen_intersection";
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
                await CaptureTestWorldViewsAsync();
                await ResetSession();
                await CaptureAshenSettlementShowcaseAsync();
                await ResetSession();
                await CaptureSubmapViewAsync();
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
            RequestTestExit(_test.Finish("World map P0 native preview capture"));
        }
    }

    private async Task CaptureTestWorldViewsAsync()
    {
        if (DisplayServer.GetName() == "headless")
            throw new InvalidOperationException("P0 preview capture requires a native display.");

        string outputDir = ResolveCaptureDirectory();
        Directory.CreateDirectory(outputDir);

        var display = new DisplaySettingsService();
        var res720 = new Vector2I(1280, 720);
        var res1080 = new Vector2I(1920, 1080);

        display.ApplySettings(new(res720, false), Root);
        await WaitForResolution(res720);

        Error createError = (Error)_gameSession.StartNewGame(TestWorldConfig);
        _test.Eq(createError, Error.Ok, "Capture setup: should create test world.");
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
            string factionId = worldMap._runtime_proxy.GetPlayerFactionId();

            // Reveal a cluster containing a Village + Farm/Herb/Mine resource nodes so the viewer
            // sees both Visible and Explored fog zones (and Unexplored pure black around the edges).
            WorldMapSettlementRecordData village = FindVillageOrFirstSettlement(worldData);
            _test.True(
                village != null
                    && village.FootprintSize == new Vector2I(2, 2)
                    && new Rect2I(village.Origin, village.FootprintSize).HasPoint(runtime.GetPlayerCoord()),
                $"Capture Shot 1/5: player {runtime.GetPlayerCoord()} should stand inside 2x2 starting village ({village?.Origin}, {village?.FootprintSize})."
            );
            List<Vector2I> exploredCoords = new();
            if (village != null)
            {
                for (int dy = -2; dy <= village.FootprintSize.Y + 2; dy++)
                {
                    for (int dx = -3; dx <= village.FootprintSize.X + 3; dx++)
                    {
                        Vector2I c = village.Origin + new Vector2I(dx, dy);
                        if (worldMap._runtime_proxy.GetGridSystem().IsCellInsideWorld(c))
                            exploredCoords.Add(c);
                    }
                }
            }

            // Place/reveal nearby farm, herb_garden, and mine nodes in both Visible and Explored fog
            // if the test map already has them; reveal around them as Explored.
            foreach (WorldMapResourceNodeData node in worldData.ResourceNodes)
            {
                if (node == null || !node.Exists)
                    continue;
                int dist = Math.Abs(node.WorldCoord.X - runtime.GetPlayerCoord().X)
                    + Math.Abs(node.WorldCoord.Y - runtime.GetPlayerCoord().Y);
                if (dist <= 6)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            Vector2I c = node.WorldCoord + new Vector2I(dx, dy);
                            if (worldMap._runtime_proxy.GetGridSystem().IsCellInsideWorld(c))
                                exploredCoords.Add(c);
                        }
                    }
                }
            }
            if (exploredCoords.Count > 0)
            {
                foreach (Vector2I c in exploredCoords)
                    fogSystem.MarkExplored(c, factionId);
            }

            // Accept one quest cleanly if a settlement has a contract/bounty offer so QuestTrackerPanel
            // and settlement quest badges show live production data.
            TryAcceptFirstAvailableSettlementQuest(worldMap, village);

            // Ensure no modal is open before capturing Shots 1-3.
            if (runtime.IsModalWindowOpen())
                worldMap._runtime_proxy.CommandCloseActiveModal();

            // Record 5 clean world log entries so Shot 3 shows crisp 15px unclipped logs.
            _gameSession.RecordLogEvent(GameLogLevel.Info, "world", "p0.log.1", "已抵达边界村落附近，周边视野已更新。");
            _gameSession.RecordLogEvent(GameLogLevel.Info, "world", "p0.log.2", "斥候标出了附近的农田、草药园与矿点。");
            _gameSession.RecordLogEvent(GameLogLevel.Info, "world", "p0.log.3", "可在底栏按 Esc 打开大地图系统菜单。");

            worldMap.RenderFromRuntime(true);
            await ProcessFrames(3);

            // Shot 1: 1280x720 overview with QuestToastPanel visible (zero collision with 日志 · L and LeftHudColumn).
            runtime.UpdateStatus("任务进度已更新：边界巡查与采集 (1/3)");
            worldMap.RenderFromRuntime(false);
            await ProcessFrames(3);
            await SaveFrameAsync(outputDir, "01_world_overview_1280x720.png");

            // Shot 2: 1280x720 with WorldSystemMenuOverlay open (Esc).
            worldMap.OpenWorldSystemMenu();
            await ProcessFrames(3);
            _test.True(worldMap.IsWorldSystemMenuOpen, "Capture Shot 2: WorldSystemMenuOverlay must be open.");
            await SaveFrameAsync(outputDir, "02_world_system_menu_1280x720.png");
            worldMap.CloseWorldSystemMenu();
            await ProcessFrames(2);

            // Shot 3: 1280x720 with RuntimeLogDock expanded (L) — add enough entries to also prove
            // overflow scrolling NEVER clips the top visible line!
            for (int i = 1; i <= 14; i++)
            {
                _gameSession.RecordLogEvent(
                    GameLogLevel.Info,
                    "world",
                    $"p0.log.extra.{i}",
                    $"巡逻日志 #{i:D2}：周边道路通畅，未发现敌方增援。"
                );
            }
            worldMap.RenderFromRuntime(false);
            if (worldMap.runtime_log_dock.IsCollapsed())
                worldMap.runtime_log_dock.ToggleCollapsed();
            await ProcessFrames(4);
            await SaveFrameAsync(outputDir, "03_world_log_expanded_1280x720.png");
            worldMap.runtime_log_dock.ToggleCollapsed();
            await ProcessFrames(2);

            // Shot 5: 1920x1080 Full HD view centered on Village + nearby resource medallions (Visible + Explored).
            display.ApplySettings(new(res1080, false), Root);
            await WaitForResolution(res1080);
            if (village != null)
            {
                // Make sure village + adjacent farm/herb/mine cells show both Visible and Explored contrast.
                fogSystem.RebuildVisibilityForFaction(
                    factionId,
                    new List<VisionSourceData>
                    {
                        new("capture_village", village.Origin, 6, factionId),
                    }
                );
                fogSystem.RebuildVisibilityForFaction(
                    factionId,
                    new List<VisionSourceData>
                    {
                        new("capture_player", runtime.GetPlayerCoord(), 3, factionId),
                    }
                );
            }
            worldMap.RenderFromRuntime(true);
            if (village != null)
                worldMap.world_map_view.FocusOnCoord(village.Origin);
            await ProcessFrames(4);
            await SaveFrameAsync(outputDir, "05_world_village_resources_1920x1080.png");
        }
        finally
        {
            await DisposeNode(worldMap);
        }
    }

    private async Task CaptureAshenSettlementShowcaseAsync()
    {
        if (DisplayServer.GetName() == "headless")
            throw new InvalidOperationException("P0 preview capture requires a native display.");

        string outputDir = ResolveCaptureDirectory();
        Directory.CreateDirectory(outputDir);

        var display = new DisplaySettingsService();
        var res1080 = new Vector2I(1920, 1080);
        display.ApplySettings(new(res1080, false), Root);
        await WaitForResolution(res1080);

        Error createError = (Error)_gameSession.StartNewGame(AshenWorldConfig);
        _test.Eq(createError, Error.Ok, "Capture settlement showcase setup: should create ashen_intersection world.");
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

            if (runtime.IsModalWindowOpen())
                worldMap._runtime_proxy.CommandCloseActiveModal();

            WorldMapSettlementRecordData town = FindSettlementByPrefix(worldData, "gravefall_town");
            WorldMapSettlementRecordData capital = FindSettlementByPrefix(worldData, "charred_cathedral");
            WorldMapSettlementRecordData stronghold = FindSettlementByPrefix(worldData, "embershrine_nexus");
            WorldMapSettlementRecordData metropolis = FindSettlementByPrefix(worldData, "silverlight_metropolis");
            WorldMapSettlementRecordData archiveCity = FindSettlementByPrefix(worldData, "drowned_archive");

            _test.True(town != null && town.FootprintSize == new Vector2I(3, 3), "Capture Shot 6: gravefall_town should be 3x3.");
            _test.True(capital != null && capital.FootprintSize == new Vector2I(4, 4), "Capture Shot 7: charred_cathedral should be 4x4.");
            _test.True(
                stronghold != null
                    && stronghold.FootprintSize == new Vector2I(5, 5)
                    && new Rect2I(stronghold.Origin, stronghold.FootprintSize).HasPoint(runtime.GetPlayerCoord()),
                $"Capture Shot 8: player {runtime.GetPlayerCoord()} should stand inside 5x5 embershrine_nexus."
            );
            _test.True(metropolis != null && metropolis.FootprintSize == new Vector2I(6, 6), "Capture Shot 9: silverlight_metropolis should be 6x6.");

            // Shot 6: 1920x1080 showcase of 3x3 Town (gravefall_town) with full footprint + Visible/Explored border.
            if (town != null)
            {
                RevealSettlementShowcaseFog(fogSystem, gridSystem, factionId, new[] { town });
                worldMap.RenderFromRuntime(true);
                worldMap.world_map_view.FocusOnCoord(
                    new Vector2I(town.Origin.X + town.FootprintSize.X, town.Origin.Y + town.FootprintSize.Y / 2)
                );
                await ProcessFrames(4);
                await SaveFrameAsync(outputDir, "06_settlement_town_city_1920x1080.png");
            }

            // Shot 7: 1920x1080 showcase of 4x4 Capital (charred_cathedral) with full footprint + Visible/Explored border.
            if (capital != null)
            {
                RevealSettlementShowcaseFog(fogSystem, gridSystem, factionId, new[] { capital });
                worldMap.RenderFromRuntime(true);
                worldMap.world_map_view.FocusOnCoord(
                    new Vector2I(capital.Origin.X + capital.FootprintSize.X, capital.Origin.Y + capital.FootprintSize.Y / 2)
                );
                await ProcessFrames(4);
                await SaveFrameAsync(outputDir, "07_settlement_capital_1920x1080.png");
            }

            // Shot 8: 1920x1080 showcase of 5x5 WorldStronghold (embershrine_nexus) with player inside
            // and (52,49) submap rift gate visible right outside its east edge.
            if (stronghold != null)
            {
                WorldMapEventData submapGate = FindSubmapGate(worldData);
                Vector2I[] extraVisible = submapGate != null
                    ? new[] { submapGate.WorldCoord }
                    : Array.Empty<Vector2I>();
                RevealSettlementShowcaseFog(
                    fogSystem,
                    gridSystem,
                    factionId,
                    new[] { stronghold },
                    extraVisible
                );
                worldMap.RenderFromRuntime(true);
                worldMap.world_map_view.FocusOnCoord(runtime.GetPlayerCoord());
                await ProcessFrames(4);
                await SaveFrameAsync(outputDir, "08_settlement_stronghold_1920x1080.png");
            }

            // Shot 9: 1920x1080 showcase of 6x6 Metropolis (silverlight_metropolis) with nearby 3x3 City (drowned_archive).
            if (metropolis != null)
            {
                var targets = new List<WorldMapSettlementRecordData> { metropolis };
                if (archiveCity != null)
                    targets.Add(archiveCity);
                RevealSettlementShowcaseFog(fogSystem, gridSystem, factionId, targets);
                worldMap.RenderFromRuntime(true);
                // Focus on empty corridor cell just east of metropolis so both 6x6 Metropolis and 3x3 City
                // sit cleanly inside 1920x1080 without a selection bracket overlapping either settlement.
                Vector2I metropolisFocus = archiveCity != null
                    ? new Vector2I(
                        metropolis.Origin.X + metropolis.FootprintSize.X,
                        metropolis.Origin.Y + metropolis.FootprintSize.Y - 2
                    )
                    : new Vector2I(
                        metropolis.Origin.X + metropolis.FootprintSize.X,
                        metropolis.Origin.Y + metropolis.FootprintSize.Y / 2
                    );
                worldMap.world_map_view.FocusOnCoord(metropolisFocus);
                await ProcessFrames(4);
                await SaveFrameAsync(outputDir, "09_settlement_metropolis_1920x1080.png");
            }
        }
        finally
        {
            await DisposeNode(worldMap);
        }
    }

    private async Task CaptureSubmapViewAsync()
    {
        string outputDir = ResolveCaptureDirectory();
        var display = new DisplaySettingsService();
        var res720 = new Vector2I(1280, 720);
        display.ApplySettings(new(res720, false), Root);
        await WaitForResolution(res720);

        Error createError = (Error)_gameSession.StartNewGame(AshenWorldConfig);
        _test.Eq(createError, Error.Ok, "Capture submap setup: should create ashen_intersection world.");
        if (createError != Error.Ok)
            return;

        WorldMapSystem worldMap = WorldMapScene.Instantiate<WorldMapSystem>();
        Root.AddChild(worldMap);
        await ProcessFrames(4);

        try
        {
            GameRuntimeFacade runtime = worldMap._runtime;
            WorldRuntimeData worldData = runtime.GetActiveWorldRuntimeData();
            WorldMapSettlementRecordData startSettlement = FindVillageOrFirstSettlement(worldData);
            TryAcceptFirstAvailableSettlementQuest(worldMap, startSettlement);
            if (runtime.IsModalWindowOpen())
                worldMap._runtime_proxy.CommandCloseActiveModal();

            WorldMapEventData submapGate = null;
            foreach (WorldMapEventData evt in worldData.WorldEvents)
            {
                if (evt != null && evt.IsTriggerableSubmapEntry)
                {
                    submapGate = evt;
                    break;
                }
            }
            if (submapGate != null)
            {
                Vector2I cur = runtime.GetPlayerCoord();
                int guard = 0;
                while (cur != submapGate.WorldCoord && guard++ < 40 && !runtime.IsModalWindowOpen())
                {
                    Vector2I step = new(
                        Math.Sign(submapGate.WorldCoord.X - cur.X),
                        submapGate.WorldCoord.X == cur.X ? Math.Sign(submapGate.WorldCoord.Y - cur.Y) : 0
                    );
                    runtime.CommandWorldMoveTyped(step, 1);
                    cur = runtime.GetPlayerCoord();
                }
                if (runtime.GetActiveModalId() == "submap_confirm")
                    worldMap._runtime_proxy.CommandConfirmSubmapEntry();
                worldMap.RenderFromRuntime(true);
                await ProcessFrames(4);
                await SaveFrameAsync(outputDir, "04_world_submap_1280x720.png");
            }
        }
        finally
        {
            await DisposeNode(worldMap);
        }
    }

    private static WorldMapSettlementRecordData FindVillageOrFirstSettlement(WorldRuntimeData worldData)
    {
        WorldMapSettlementRecordData first = null;
        foreach (WorldMapSettlementRecordData s in worldData.Settlements)
        {
            if (s == null)
                continue;
            first ??= s;
            if (s.Tier == (int)SettlementTierKind.Village)
                return s;
        }
        return first;
    }

    private static WorldMapSettlementRecordData FindSettlementByPrefix(
        WorldRuntimeData worldData,
        string templateId
    )
    {
        if (worldData == null || string.IsNullOrEmpty(templateId))
            return null;
        string prefixWithUnderscore = templateId + "_";
        foreach (WorldMapSettlementRecordData settlement in worldData.Settlements)
        {
            if (settlement == null || string.IsNullOrEmpty(settlement.SettlementId))
                continue;
            if (
                settlement.SettlementId == templateId
                || settlement.SettlementId.StartsWith(prefixWithUnderscore, StringComparison.Ordinal)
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

    private static void RevealSettlementShowcaseFog(
        WorldMapFogSystem fogSystem,
        WorldMapGridSystem gridSystem,
        string factionId,
        IReadOnlyList<WorldMapSettlementRecordData> settlements,
        IReadOnlyList<Vector2I> extraVisibleCoords = null
    )
    {
        var visibleSources = new List<VisionSourceData>();
        int sourceIndex = 0;

        foreach (WorldMapSettlementRecordData settlement in settlements)
        {
            if (settlement == null)
                continue;

            int minX = settlement.Origin.X;
            int minY = settlement.Origin.Y;
            int maxX = minX + Math.Max(settlement.FootprintSize.X, 1) - 1;
            int maxY = minY + Math.Max(settlement.FootprintSize.Y, 1) - 1;

            // Mark an organic Explored halo (Manhattan distance <= 4 from the footprint)
            // so the outer terrain transitions cleanly from Visible -> Explored -> Unexplored.
            const int exploredHaloRadius = 4;
            for (int y = minY - exploredHaloRadius; y <= maxY + exploredHaloRadius; y++)
            {
                for (int x = minX - exploredHaloRadius; x <= maxX + exploredHaloRadius; x++)
                {
                    int dx = x < minX ? minX - x : (x > maxX ? x - maxX : 0);
                    int dy = y < minY ? minY - y : (y > maxY ? y - maxY : 0);
                    if (dx + dy > exploredHaloRadius)
                        continue;
                    var coord = new Vector2I(x, y);
                    if (gridSystem.IsCellInsideWorld(coord))
                        fogSystem.MarkExplored(coord, factionId);
                }
            }

            // Guarantee every footprint cell + immediate 1-cell border is Visible.
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    visibleSources.Add(
                        new VisionSourceData(
                            $"showcase_cell_{sourceIndex++}",
                            new Vector2I(x, y),
                            1,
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
                    new VisionSourceData($"showcase_extra_{sourceIndex++}", coord, 1, factionId)
                );
            }
        }

        fogSystem.RebuildVisibilityForFaction(factionId, visibleSources);
    }

    private void TryAcceptFirstAvailableSettlementQuest(
        WorldMapSystem worldMap,
        WorldMapSettlementRecordData settlement
    )
    {
        if (worldMap?._runtime == null || settlement == null)
            return;
        // Inject one real catalog quest directly into PartyState if board requires proximity,
        // so QuestTrackerPanel displays a genuine tracked quest without spamming error logs.
        GameContentCatalog catalog = _gameSession?.GetContentCatalogTyped();
        PartyState party = worldMap._runtime.GetPartyState();
        if (catalog == null || party == null)
            return;
        foreach (QuestDefinition quest in catalog.GetQuestDefsTyped().Values)
        {
            if (quest == null || quest.QuestId.IsEmpty || quest.Objectives.Count == 0)
                continue;
            QuestState state = new() { quest_id = quest.QuestId };
            state.MarkAccepted(worldMap._runtime.GetWorldStep());
            party.SetActiveQuestState(state);
            return;
        }
    }

    private async Task SaveFrameAsync(string outputDir, string fileName)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        string fullPath = Path.Combine(outputDir, fileName);
        _test.Eq(image.SavePng(fullPath), Error.Ok, $"Capture should save: {fileName}");
        ConsoleProcessOutput.WriteStandard($"WORLD_MAP_P0_CAPTURE={fullPath}");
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
        string envDir = OS.GetEnvironment("MAGIC_WORLD_MAP_P0_CAPTURE_DIR");
        if (!string.IsNullOrWhiteSpace(envDir))
            return envDir;
        return Path.Combine(Path.GetTempPath(), "magic-world-map-p0-captures");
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
