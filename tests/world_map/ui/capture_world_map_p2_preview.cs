using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

/// <summary>
/// Native Vulkan display capture script for P2 world-map visual polish & closure:
/// 1. 01_p2_candlelight_fog_and_visited_settlement_1920x1080.png
/// 2. 02_p2_unvisited_settlement_and_explored_ghosts_1920x1080.png
/// 3. 03_p2_stamps_closeup_128px_1920x1080.png
/// 4. 04_p2_harvest_modal_vignette_1280x720.png
/// 5. 05_p2_gameover_modal_hierarchy_1280x720.png
/// 6. 06_p2_legend_overlay_1920x1080.png
/// Writes PNGs to MAGIC_WORLD_MAP_P2_CAPTURE_DIR (or %TEMP%\magic-animation\world_map_p2\captures).
/// </summary>
public partial class capture_world_map_p2_preview : LifecycleTestSceneTree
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
                await CaptureAllP2ShotsAsync();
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
            RequestTestExit(_test.Finish("World map P2 native preview capture"));
        }
    }

    private async Task CaptureAllP2ShotsAsync()
    {
        if (DisplayServer.GetName() == "headless")
            throw new InvalidOperationException("P2 preview capture requires a native display.");

        string outputDir = ResolveCaptureDirectory();
        Directory.CreateDirectory(outputDir);

        var display = new DisplaySettingsService();
        var res720 = new Vector2I(1280, 720);
        var res1080 = new Vector2I(1920, 1080);

        display.ApplySettings(new(res1080, false), Root);
        await WaitForResolution(res1080);

        Error createError = (Error)_gameSession.StartNewGame(AshenWorldConfig);
        _test.Eq(createError, Error.Ok, "P2 capture setup: should create ashen_intersection world.");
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
            WorldMapSettlementRecordData unvisitedSettlement = SelectBestUnvisitedSettlement(
                worldData
            );
            WorldMapEventData submapGate = FindSubmapGate(worldData);
            Vector2I anchorCenter = embershrine != null
                ? GetSettlementCenter(embershrine)
                : runtime.GetPlayerCoord();

            List<EncounterAnchorData> nearbyEncounters = FindClosestEncounters(
                worldData,
                anchorCenter,
                maxCount: 3,
                maxManhattanDist: 10
            );
            List<WorldMapResourceNodeData> nearbyResources = FindClosestResources(
                worldData,
                anchorCenter,
                maxCount: 3,
                maxManhattanDist: 10
            );

            // Equip weather forecast trinket on leader so the top telemetry bar shows full unified HUD styling.
            PartyState party = runtime.GetPartyState();
            PartyMemberState leader = party?.GetMemberState(party.leader_member_id);
            leader?.equipment_state?.SetEquippedEntry(
                WeatherForecastSlotId,
                WeatherForecastTrinketId,
                new StringName[] { WeatherForecastSlotId },
                EquipmentInstanceState.CreateInstance(
                    WeatherForecastTrinketId,
                    "p2_capture_weather_trinket"
                )
            );

            // Mark starting settlement embershrine_nexus visited so Shot 1 clearly showcases the
            // Visited warm-gold double-rampart wall frame & illuminated tier V crest (contrasting
            // against Shot 2's Unvisited dashed slate-bronze wall frame & muted tier III crest).
            if (embershrine != null && !runtime.IsSettlementVisited(embershrine.SettlementId))
            {
                runtime.MarkSettlementVisited(embershrine.SettlementId);
                worldData = runtime.GetActiveWorldRuntimeData();
                embershrine = FindSettlementByPrefix(worldData, "embershrine_nexus");
            }

            // Accept a real contract quest so the unified Chronicle QuestTrackerPanel card is visible.
            RuntimeCommandResult acceptResult = AcceptContractQuestViaSettlementBoard(
                worldMap,
                embershrine,
                AshenContractQuestId
            );
            _test.True(
                acceptResult.Ok,
                $"P2 capture setup: should accept {AshenContractQuestId} contract quest: {acceptResult.Message}"
            );
            while (runtime.IsModalWindowOpen())
                worldMap._runtime_proxy.CommandCloseActiveModal();

            // =========================================================================
            // Shot 1: 01_p2_candlelight_fog_and_visited_settlement_1920x1080.png
            // Visited embershrine_nexus (warm-gold walls & tier V emblem), visible nearby
            // encounters (CR rings / nest pips), resource charge pips, submap gate, and
            // organic 3-tier Visible/Explored/Unexplored feathered candlelight fog boundary.
            // =========================================================================
            var shot1VisibleExtras = new List<Vector2I>();
            if (submapGate != null)
                shot1VisibleExtras.Add(submapGate.WorldCoord);
            foreach (EncounterAnchorData encounter in nearbyEncounters)
                shot1VisibleExtras.Add(encounter.world_coord);
            foreach (WorldMapResourceNodeData res in nearbyResources)
                shot1VisibleExtras.Add(res.WorldCoord);

            RevealClusterFog(
                fogSystem,
                gridSystem,
                factionId,
                embershrine,
                shot1VisibleExtras,
                visibleRadiusExtra: 1,
                exploredRadius: 5
            );
            worldMap.world_map_view.SetZoomCellSize(96);
            worldMap.RecenterWorldCamera();
            worldMap.RenderFromRuntime(true);
            // Clear setup toasts cleanly so Shot 1 is unobstructed.
            await WaitForQuestToastIdleAsync(worldMap, maxWaitSeconds: 20.0);
            await ProcessFrames(4);
            await SaveFrameAsync(
                outputDir,
                "01_p2_candlelight_fog_and_visited_settlement_1920x1080.png"
            );

            // =========================================================================
            // Shot 2: 02_p2_unvisited_settlement_and_explored_ghosts_1920x1080.png
            // Camera focused on an unvisited settlement (charred_cathedral / drowned_archive)
            // revealed as Explored-only alongside explored-only resource nodes & discovered
            // world event showing weakened sepia memory afterimages + feathered fog edge.
            // =========================================================================
            _test.True(
                unvisitedSettlement != null,
                "P2 Capture Shot 2: should find an unvisited settlement."
            );
            if (unvisitedSettlement != null)
            {
                Vector2I unvisitedCenter = GetSettlementCenter(unvisitedSettlement);
                MarkOrganicExploredPatch(
                    fogSystem,
                    gridSystem,
                    factionId,
                    unvisitedSettlement,
                    exploredRadius: 4
                );

                // Ensure nearby resource nodes and any discovered world events around the unvisited
                // settlement are also Explored-only so sepia memory afterimages render beside it.
                foreach (WorldMapResourceNodeData res in FindClosestResources(worldData, unvisitedCenter, 4, 8))
                {
                    MarkExploredDiamond(fogSystem, gridSystem, factionId, res.WorldCoord, radius: 1);
                }
                foreach (WorldMapEventData evt in worldData.WorldEvents)
                {
                    if (evt == null || !evt.IsDiscovered)
                        continue;
                    if (Manhattan(evt.WorldCoord, unvisitedCenter) <= 8)
                    {
                        MarkExploredDiamond(fogSystem, gridSystem, factionId, evt.WorldCoord, radius: 1);
                    }
                }

                // Keep live visibility strictly back at embershrine_nexus so unvisitedSettlement is Explored-only.
                fogSystem.RebuildVisibilityForFaction(
                    factionId,
                    new List<VisionSourceData>
                    {
                        new("p2_shot2_player_only", runtime.GetPlayerCoord(), 2, factionId),
                    }
                );

                worldMap.world_map_view.SetZoomCellSize(96);
                worldMap.world_map_view.FocusOnCoord(unvisitedCenter);
                worldMap.RenderFromRuntime(true);
                await WaitForQuestToastIdleAsync(worldMap, maxWaitSeconds: 5.0);
                await ProcessFrames(4);
                await SaveFrameAsync(
                    outputDir,
                    "02_p2_unvisited_settlement_and_explored_ghosts_1920x1080.png"
                );
            }

            // =========================================================================
            // Shot 3: 03_p2_stamps_closeup_128px_1920x1080.png
            // cell_size = 128 close-up centered on real wild encounter & nest stamps
            // (CR danger color rings + lair growth pips + resource charge pips) +
            // visible typed Quest Toast notification banner (✦ ...).
            // =========================================================================
            EncounterAnchorData showcaseNest = null;
            EncounterAnchorData showcaseWild = null;
            foreach (EncounterAnchorData anchor in worldData.EncounterAnchors)
            {
                if (anchor == null || anchor.is_cleared)
                    continue;
                if (
                    showcaseNest == null
                    && EncounterAnchorData.ToEncounterKind(anchor.encounter_kind)
                        == EncounterAnchorKind.Settlement
                )
                {
                    showcaseNest = anchor;
                }
                else if (showcaseWild == null)
                {
                    showcaseWild = anchor;
                }
                if (showcaseNest != null && showcaseWild != null)
                    break;
            }
            EncounterAnchorData primaryStampAnchor = showcaseNest ?? showcaseWild;
            Vector2I closeupFocus = primaryStampAnchor != null
                ? primaryStampAnchor.world_coord
                : (submapGate != null ? submapGate.WorldCoord : anchorCenter);

            List<EncounterAnchorData> closeupEncounters = FindClosestEncounters(
                worldData,
                closeupFocus,
                maxCount: 6,
                maxManhattanDist: 10
            );
            List<WorldMapResourceNodeData> closeupResources = FindClosestResources(
                worldData,
                closeupFocus,
                maxCount: 4,
                maxManhattanDist: 10
            );

            var shot3Sources = new List<VisionSourceData>
            {
                new("p2_shot3_focus", closeupFocus, 5, factionId),
            };
            foreach (EncounterAnchorData enc in closeupEncounters)
                shot3Sources.Add(new VisionSourceData($"p2_shot3_enc_{enc.entity_id}", enc.world_coord, 2, factionId));
            foreach (WorldMapResourceNodeData res in closeupResources)
                shot3Sources.Add(new VisionSourceData($"p2_shot3_res_{res.NodeId}", res.WorldCoord, 2, factionId));

            MarkExploredDiamond(fogSystem, gridSystem, factionId, closeupFocus, radius: 8);
            fogSystem.RebuildVisibilityForFaction(factionId, shot3Sources);

            worldMap.world_map_view.SetZoomCellSize(128);
            worldMap.world_map_view.FocusOnCoord(closeupFocus);
            worldMap.RenderFromRuntime(true);
            await ProcessFrames(2);

            // Emit a real typed Quest notification so QuestToastPanel displays crisp ✦ banner.
            worldMap._runtime.UpdateStatus(
                "任务进度更新：已勘明荒原巢穴与周边威胁等级",
                WorldNotificationKind.Quest
            );
            worldMap.RenderFromRuntime(false);
            Control toastPanel = worldMap.GetNodeOrNull<Control>("%QuestToastPanel");
            await WaitForControlOpaqueAsync(toastPanel, timeoutSeconds: 0.35);
            _test.True(
                toastPanel != null && toastPanel.Visible,
                "P2 Capture Shot 3: QuestToastPanel must be visible for close-up shot."
            );
            await SaveFrameAsync(outputDir, "03_p2_stamps_closeup_128px_1920x1080.png");

            // =========================================================================
            // Shot 4: 04_p2_harvest_modal_vignette_1280x720.png
            // SubmapEntryWindow shown with resource_harvest scenario (travel_kit_vignette.png).
            // =========================================================================
            display.ApplySettings(new(res720, false), Root);
            await WaitForResolution(res720);
            await WaitForQuestToastIdleAsync(worldMap, maxWaitSeconds: 5.0);
            worldMap.world_map_view.SetZoomCellSize(96);
            worldMap.RecenterWorldCamera();
            worldMap.RenderFromRuntime(false);
            await ProcessFrames(2);

            worldMap.submap_entry_window.ShowPrompt(
                new GDictionary
                {
                    ["prompt_scenario"] = "resource_harvest",
                    ["title"] = "采集荒原草药丛",
                    ["briefing"] = "剩余采集次数：3 / 3 · 预计消耗 1 步时间并获得草药补给",
                    ["description"] = "确认在当前坐标展开采集作业？采集完成后可继续沿道路行进。",
                    ["confirm_text"] = "开始采集",
                    ["cancel_text"] = "暂不采集",
                    ["cancel_visible"] = true,
                    ["dismiss_on_shade"] = true,
                    ["accept_input_enabled"] = true,
                }
            );
            await WaitForControlOpaqueAsync(worldMap.submap_entry_window.panel, timeoutSeconds: 0.30);

            ChronicleWindowDecoration harvestDeco =
                worldMap.submap_entry_window.GetNodeOrNull<ChronicleWindowDecoration>(
                    "CenterContainer/Panel/WindowDecoration"
                );
            TextureRect harvestVignette = harvestDeco?.GetNodeOrNull<TextureRect>("HeaderVignette");
            _test.Eq(
                worldMap.submap_entry_window.ActiveScenario,
                SubmapPromptScenario.ResourceHarvest,
                "P2 Capture Shot 4: SubmapEntryWindow ActiveScenario must be ResourceHarvest."
            );
            _test.True(
                harvestDeco != null
                    && harvestDeco.IsArtworkVisible
                    && harvestVignette?.Texture?.ResourcePath?.EndsWith(
                        "travel_kit_vignette.png",
                        StringComparison.Ordinal
                    ) == true,
                $"P2 Capture Shot 4: harvest modal must display travel_kit_vignette.png, actual={harvestVignette?.Texture?.ResourcePath}."
            );
            await SaveFrameAsync(outputDir, "04_p2_harvest_modal_vignette_1280x720.png");

            worldMap.submap_entry_window.HideWindow();
            await ProcessFrames(2);

            // =========================================================================
            // Shot 6: 06_p2_legend_overlay_1920x1080.png
            // WorldMapLegendOverlay (H key) showing aligned Chronicle stamps/crests/fog swatches.
            // (Captured before disposing worldMap for the real GameOver Shot 5.)
            // =========================================================================
            display.ApplySettings(new(res1080, false), Root);
            await WaitForResolution(res1080);
            worldMap.world_map_view.SetZoomCellSize(96);
            worldMap.RecenterWorldCamera();
            worldMap.RenderFromRuntime(false);
            await ProcessFrames(2);

            using (var hKey = new InputEventKey { Keycode = Key.H, Pressed = true })
            {
                worldMap._handle_world_input(hKey);
            }
            await ProcessFrames(4);
            _test.True(
                worldMap.IsWorldLegendOverlayOpen,
                "P2 Capture Shot 6: Chronicle Legend Overlay must be open."
            );
            await SaveFrameAsync(outputDir, "06_p2_legend_overlay_1920x1080.png");

            worldMap.CloseWorldLegendOverlay();
            await ProcessFrames(2);
        }
        finally
        {
            await DisposeNode(worldMap);
        }

        // =========================================================================
        // Shot 5: 05_p2_gameover_modal_hierarchy_1280x720.png
        // Real WorldMapSystem GameOver prompt with persisted save present:
        // NO peaceful settlement vignette, "读取最近存档" as primary gold button,
        // "返回标题" as quiet secondary button.
        // =========================================================================
        display.ApplySettings(new(res720, false), Root);
        await WaitForResolution(res720);

        PartyState sessionParty = _gameSession.GetPartyState();
        StringName mainId = sessionParty != null
            ? sessionParty.GetResolvedMainCharacterMemberId()
            : new StringName("");
        PartyMemberState mainChar = sessionParty?.GetMemberState(mainId);
        _test.True(mainChar != null, "P2 Capture Shot 5: should resolve main character for GameOver.");
        if (mainChar == null)
            return;

        mainChar.current_hp = 0;

        WorldMapSystem gameOverWorldMap = WorldMapScene.Instantiate<WorldMapSystem>();
        Root.AddChild(gameOverWorldMap);
        await ProcessFrames(3);

        try
        {
            await WaitForControlOpaqueAsync(
                gameOverWorldMap.submap_entry_window?.panel,
                timeoutSeconds: 0.30
            );

            SubmapEntryWindow win = gameOverWorldMap.submap_entry_window;
            ChronicleWindowDecoration gameOverDeco =
                win?.GetNodeOrNull<ChronicleWindowDecoration>(
                    "CenterContainer/Panel/WindowDecoration"
                );
            _test.True(
                win != null && win.Visible && win.ActiveScenario == SubmapPromptScenario.GameOver,
                "P2 Capture Shot 5: SubmapEntryWindow must be visible in GameOver scenario."
            );
            _test.False(
                gameOverDeco != null && gameOverDeco.IsArtworkVisible,
                "P2 Capture Shot 5: GameOver modal must hide peaceful settlement vignette."
            );
            _test.Eq(
                win?.confirm_button?.Text,
                "读取最近存档",
                "P2 Capture Shot 5: primary button must read 读取最近存档."
            );
            _test.True(
                win?.cancel_button != null
                    && win.cancel_button.Visible
                    && win.cancel_button.Text == "返回标题",
                "P2 Capture Shot 5: secondary button must be visible and read 返回标题."
            );

            await SaveFrameAsync(outputDir, "05_p2_gameover_modal_hierarchy_1280x720.png");
        }
        finally
        {
            await DisposeNode(gameOverWorldMap);
        }
    }

    private async Task WaitForControlOpaqueAsync(Control control, double timeoutSeconds)
    {
        if (control == null || !GodotObject.IsInstanceValid(control))
        {
            await ProcessFrames(4);
            return;
        }
        await ToSignal(CreateTimer(timeoutSeconds), SceneTreeTimer.SignalName.Timeout);
        await ProcessFrames(2);
    }

    private async Task WaitForQuestToastIdleAsync(WorldMapSystem worldMap, double maxWaitSeconds)
    {
        Control toastPanel = worldMap?.GetNodeOrNull<Control>("%QuestToastPanel");
        if (toastPanel == null || !GodotObject.IsInstanceValid(toastPanel))
            return;
        double elapsed = 0.0;
        const double step = 0.15;
        while (GodotObject.IsInstanceValid(toastPanel) && toastPanel.Visible && elapsed < maxWaitSeconds)
        {
            await ToSignal(CreateTimer(step), SceneTreeTimer.SignalName.Timeout);
            elapsed += step;
        }
        await ProcessFrames(2);
    }

    private static Vector2I GetSettlementCenter(WorldMapSettlementRecordData settlement)
    {
        if (settlement == null)
            return Vector2I.Zero;
        return new Vector2I(
            settlement.Origin.X + Math.Max(settlement.FootprintSize.X, 1) / 2,
            settlement.Origin.Y + Math.Max(settlement.FootprintSize.Y, 1) / 2
        );
    }

    private static int Manhattan(Vector2I a, Vector2I b) =>
        Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    private static WorldMapSettlementRecordData SelectBestUnvisitedSettlement(
        WorldRuntimeData worldData
    )
    {
        WorldMapSettlementRecordData charred = FindSettlementByPrefix(worldData, "charred_cathedral");
        WorldMapSettlementRecordData drowned = FindSettlementByPrefix(worldData, "drowned_archive");

        var preferred = new List<WorldMapSettlementRecordData>();
        if (charred != null && charred.SettlementState?.Visited != true)
            preferred.Add(charred);
        if (drowned != null && drowned.SettlementState?.Visited != true)
            preferred.Add(drowned);
        if (worldData?.Settlements != null)
        {
            foreach (WorldMapSettlementRecordData s in worldData.Settlements)
            {
                if (s != null && s.SettlementState?.Visited != true && !preferred.Contains(s))
                    preferred.Add(s);
            }
        }

        WorldMapSettlementRecordData best = null;
        int bestScore = -1;
        foreach (WorldMapSettlementRecordData candidate in preferred)
        {
            Vector2I center = GetSettlementCenter(candidate);
            int nearbyRes = FindClosestResources(worldData, center, 4, 7).Count;
            int nearbyEvents = 0;
            if (worldData?.WorldEvents != null)
            {
                foreach (WorldMapEventData evt in worldData.WorldEvents)
                {
                    if (evt != null && evt.IsDiscovered && Manhattan(evt.WorldCoord, center) <= 7)
                        nearbyEvents++;
                }
            }
            int score = nearbyRes * 2 + nearbyEvents * 3;
            if (candidate == charred || candidate == drowned)
                score += 2;
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }
        return best;
    }

    private static List<EncounterAnchorData> FindClosestEncounters(
        WorldRuntimeData worldData,
        Vector2I center,
        int maxCount,
        int maxManhattanDist
    )
    {
        var result = new List<EncounterAnchorData>();
        if (worldData?.EncounterAnchors == null)
            return result;

        var candidates = new List<(EncounterAnchorData Anchor, int Dist, bool IsNest)>();
        foreach (EncounterAnchorData anchor in worldData.EncounterAnchors)
        {
            if (anchor == null || anchor.is_cleared)
                continue;
            int dist = Manhattan(anchor.world_coord, center);
            if (dist > maxManhattanDist)
                continue;
            bool isNest =
                EncounterAnchorData.ToEncounterKind(anchor.encounter_kind)
                == EncounterAnchorKind.Settlement;
            candidates.Add((anchor, dist, isNest));
        }

        candidates.Sort((a, b) =>
        {
            int distCmp = a.Dist.CompareTo(b.Dist);
            if (distCmp != 0)
                return distCmp;
            return b.IsNest.CompareTo(a.IsNest);
        });

        // Guarantee at least one nest if present in the candidate list.
        int nestIdx = candidates.FindIndex(c => c.IsNest);
        if (nestIdx >= 0)
        {
            result.Add(candidates[nestIdx].Anchor);
            candidates.RemoveAt(nestIdx);
        }
        for (int i = 0; i < candidates.Count && result.Count < maxCount; i++)
            result.Add(candidates[i].Anchor);
        return result;
    }

    private static List<WorldMapResourceNodeData> FindClosestResources(
        WorldRuntimeData worldData,
        Vector2I center,
        int maxCount,
        int maxManhattanDist
    )
    {
        var candidates = new List<(WorldMapResourceNodeData Node, int Dist)>();
        if (worldData?.ResourceNodes != null)
        {
            foreach (WorldMapResourceNodeData node in worldData.ResourceNodes)
            {
                if (node == null || !node.Exists || node.RemainingCharges <= 0)
                    continue;
                int dist = Manhattan(node.WorldCoord, center);
                if (dist <= maxManhattanDist)
                    candidates.Add((node, dist));
            }
        }
        candidates.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        var result = new List<WorldMapResourceNodeData>();
        for (int i = 0; i < candidates.Count && result.Count < maxCount; i++)
            result.Add(candidates[i].Node);
        return result;
    }

    private static Vector2I FindSafeWalkableNear(
        WorldRuntimeData worldData,
        WorldMapGridSystem grid,
        Vector2I preferred,
        int maxRadius
    )
    {
        if (grid == null)
            return new Vector2I(-1, -1);

        var hazards = new HashSet<Vector2I>();
        if (worldData != null)
        {
            foreach (EncounterAnchorData a in worldData.EncounterAnchors)
                if (a != null && !a.is_cleared)
                    hazards.Add(a.world_coord);
            foreach (WorldMapEventData evt in worldData.WorldEvents)
                if (evt != null && evt.IsTriggerableSubmapEntry)
                    hazards.Add(evt.WorldCoord);
        }

        for (int r = 0; r <= maxRadius; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) != r)
                        continue;
                    var coord = new Vector2I(preferred.X + dx, preferred.Y + dy);
                    if (grid.IsCellWalkable(coord) && !hazards.Contains(coord))
                        return coord;
                }
            }
        }
        return new Vector2I(-1, -1);
    }

    private static void RevealClusterFog(
        WorldMapFogSystem fogSystem,
        WorldMapGridSystem gridSystem,
        string factionId,
        WorldMapSettlementRecordData settlement,
        IReadOnlyList<Vector2I> extraVisibleCoords,
        int visibleRadiusExtra,
        int exploredRadius
    )
    {
        var visibleSources = new List<VisionSourceData>();
        int sourceIndex = 0;

        if (settlement != null)
        {
            MarkOrganicExploredPatch(fogSystem, gridSystem, factionId, settlement, exploredRadius);

            int minX = settlement.Origin.X;
            int minY = settlement.Origin.Y;
            int maxX = minX + Math.Max(settlement.FootprintSize.X, 1) - 1;
            int maxY = minY + Math.Max(settlement.FootprintSize.Y, 1) - 1;
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    visibleSources.Add(
                        new VisionSourceData(
                            $"p2_vis_{sourceIndex++}",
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
                MarkExploredDiamond(fogSystem, gridSystem, factionId, coord, radius: visibleRadiusExtra + 2);
                visibleSources.Add(
                    new VisionSourceData(
                        $"p2_extra_{sourceIndex++}",
                        coord,
                        visibleRadiusExtra,
                        factionId
                    )
                );
            }
        }

        if (visibleSources.Count > 0)
            fogSystem.RebuildVisibilityForFaction(factionId, visibleSources);
    }

    private static void MarkOrganicExploredPatch(
        WorldMapFogSystem fogSystem,
        WorldMapGridSystem gridSystem,
        string factionId,
        WorldMapSettlementRecordData settlement,
        int exploredRadius
    )
    {
        if (settlement == null)
            return;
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
    }

    private static void MarkExploredDiamond(
        WorldMapFogSystem fogSystem,
        WorldMapGridSystem gridSystem,
        string factionId,
        Vector2I center,
        int radius
    )
    {
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if (Math.Abs(dx) + Math.Abs(dy) > radius)
                    continue;
                var coord = new Vector2I(center.X + dx, center.Y + dy);
                if (gridSystem.IsCellInsideWorld(coord))
                    fogSystem.MarkExplored(coord, factionId);
            }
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

    private async Task SaveFrameAsync(string outputDir, string fileName)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        string fullPath = Path.Combine(outputDir, fileName);
        _test.Eq(image.SavePng(fullPath), Error.Ok, $"Capture should save: {fileName}");
        ConsoleProcessOutput.WriteStandard($"WORLD_MAP_P2_CAPTURE={fullPath}");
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
        string envDir = OS.GetEnvironment("MAGIC_WORLD_MAP_P2_CAPTURE_DIR");
        if (!string.IsNullOrWhiteSpace(envDir))
            return envDir;
        return Path.Combine(Path.GetTempPath(), "magic-animation", "world_map_p2", "captures");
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
                new[] { new VisionSourceData("p2_capture_board_provider", settlementCoord, 4, faction) }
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
                    new[] { new VisionSourceData("p2_capture_board_restore", originalCoord, 4, faction) }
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
