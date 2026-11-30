using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// P0 regression for world-map system menu, input gating, HUD layout collisions,
/// submap explicit return button, single-line StatusPanel, RuntimeLogDock world capsule,
/// and typed quest-target / suppressed-encounter projection.
/// </summary>
public partial class run_world_map_p0_hud_menu_and_render_regression : LifecycleTestSceneTree
{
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
            RequestTestExit(_test.Finish("World map P0 HUD, system menu, and render regression"));
        }
    }

    private async Task RunAllChecksAsync()
    {
        new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
        await ProcessFrames(3);

        Error createError = (Error)_gameSession.StartNewGame(AshenWorldConfig);
        _test.Eq(createError, Error.Ok, "P0 回归前置：应能创建灰烬交界世界。");
        if (createError != Error.Ok)
            return;

        WorldMapSystem worldMap = WorldMapScene.Instantiate<WorldMapSystem>();
        Root.AddChild(worldMap);
        await ProcessFrames(3);

        try
        {
            VerifyAshenSettlementFootprintsAndSubmapGate(worldMap);
            VerifyBackgroundRemovedAndStatusSingleLine(worldMap);
            await VerifyWorldSystemMenuAndInputGating(worldMap);
            await VerifyLogDockCompactAndToastNoOverlap(worldMap);
            await VerifySubmapExplicitReturnAndLeftHudStack(worldMap);
            VerifyTypedQuestEncounterAndWorldStepProjection(worldMap);
        }
        finally
        {
            await DisposeNode(worldMap);
        }
    }

    private void VerifyAshenSettlementFootprintsAndSubmapGate(WorldMapSystem worldMap)
    {
        WorldRuntimeData worldData = worldMap._runtime.GetActiveWorldRuntimeData();
        _test.Eq(
            worldData.Settlements.Count,
            6,
            "P0：灰烬交界应生成全部 6 个固定据点。"
        );

        for (int i = 0; i < worldData.Settlements.Count; i++)
        {
            WorldMapSettlementRecordData settlementA = worldData.Settlements[i];
            _test.True(settlementA != null, $"P0：灰烬交界据点 #{i} 不应为空。");
            if (settlementA == null)
                continue;

            var rectA = new Rect2I(settlementA.Origin, settlementA.FootprintSize);
            for (int j = i + 1; j < worldData.Settlements.Count; j++)
            {
                WorldMapSettlementRecordData settlementB = worldData.Settlements[j];
                if (settlementB == null)
                    continue;
                var rectB = new Rect2I(settlementB.Origin, settlementB.FootprintSize);
                _test.False(
                    rectA.Intersects(rectB),
                    $"P0：灰烬交界固定据点不得重叠：{settlementA.SettlementId} {rectA} vs {settlementB.SettlementId} {rectB}。"
                );
            }
        }

        var expectedSettlements = new (string Prefix, Vector2I Origin, Vector2I FootprintSize)[]
        {
            ("embershrine_nexus", new Vector2I(47, 47), new Vector2I(5, 5)),
            ("charred_cathedral", new Vector2I(18, 18), new Vector2I(4, 4)),
            ("drowned_archive", new Vector2I(72, 22), new Vector2I(3, 3)),
            ("gravefall_town", new Vector2I(20, 74), new Vector2I(3, 3)),
            ("silverlight_metropolis", new Vector2I(64, 16), new Vector2I(6, 6)),
            ("broken_bridge_keep", new Vector2I(74, 74), new Vector2I(3, 3)),
        };

        WorldMapSettlementRecordData embershrine = null;
        foreach ((string prefix, Vector2I expectedOrigin, Vector2I expectedFootprint) in expectedSettlements)
        {
            WorldMapSettlementRecordData settlement = FindSettlementByPrefix(worldData, prefix);
            _test.True(settlement != null, $"P0：灰烬交界应生成固定据点 {prefix}。");
            if (settlement == null)
                continue;
            _test.Eq(
                settlement.Origin,
                expectedOrigin,
                $"P0：固定据点 {prefix} 应位于预期原点 {expectedOrigin}。"
            );
            _test.Eq(
                settlement.FootprintSize,
                expectedFootprint,
                $"P0：固定据点 {prefix} 占地尺寸应符合放大后的规模 {expectedFootprint}。"
            );
            if (prefix == "embershrine_nexus")
                embershrine = settlement;
        }

        if (embershrine != null)
        {
            var embershrineRect = new Rect2I(embershrine.Origin, embershrine.FootprintSize);
            Vector2I playerStart = worldMap._runtime.GetPlayerCoord();
            _test.True(
                embershrineRect.HasPoint(playerStart),
                $"P0：玩家出生坐标 {playerStart} 应位于 embershrine_nexus 5x5 占地 {embershrineRect} 内。"
            );

            var expectedGateCoord = new Vector2I(52, 49);
            _test.False(
                embershrineRect.HasPoint(expectedGateCoord),
                $"P0：子地图裂隙入口 (52,49) 必须保持在 embershrine_nexus 占地 {embershrineRect} 之外。"
            );

            WorldMapEventData submapGate = null;
            foreach (WorldMapEventData evt in worldData.WorldEvents)
            {
                if (evt != null && evt.IsTriggerableSubmapEntry)
                {
                    submapGate = evt;
                    break;
                }
            }
            _test.True(submapGate != null, "P0：灰烬交界应存在子地图入口事件。");
            if (submapGate != null)
            {
                _test.Eq(
                    submapGate.WorldCoord,
                    expectedGateCoord,
                    "P0：灰烬交界子地图入口应保持在 (52,49)。"
                );
                _test.False(
                    embershrineRect.HasPoint(submapGate.WorldCoord),
                    $"P0：子地图入口 {submapGate.WorldCoord} 不得与 embershrine_nexus 占地 {embershrineRect} 重叠。"
                );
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

    private void VerifyBackgroundRemovedAndStatusSingleLine(WorldMapSystem worldMap)
    {
        _test.True(
            worldMap.GetNodeOrNull("MapViewport/WorldMapBackground") == null,
            "P0：被遮挡的 WorldMapBackground 应已从 world_map.tscn 删除。"
        );

        _test.True(worldMap.status_panel != null && worldMap.status_label != null, "P0：StatusPanel 与 StatusLabel 应存在。");
        if (worldMap.status_panel == null || worldMap.status_label == null)
            return;

        _test.Eq(
            worldMap.status_label.AutowrapMode,
            TextServer.AutowrapMode.Off,
            "P0：StatusPanel 应收敛为单行不换行（AutowrapMode.Off）。"
        );
        _test.True(
            worldMap.status_panel.Size.Y <= 48.0f,
            $"P0：单行 StatusPanel 高度应保持紧凑 <= 48px，actual={worldMap.status_panel.Size.Y}。"
        );
        float initialStatusHeight = worldMap.status_panel.Size.Y;

        worldMap._runtime.UpdateStatus(
            "这是一条非常长的瞬态行动反馈消息，用于确认瞬态提示分流到 Toast/日志，绝不会撑高顶部单行遥测条。"
        );
        worldMap.RenderFromRuntime(false);

        _test.True(
            Mathf.IsEqualApprox(worldMap.status_panel.Size.Y, initialStatusHeight),
            $"P0：写入长瞬态提示后 StatusPanel 高度不得变化，before={initialStatusHeight}, after={worldMap.status_panel.Size.Y}。"
        );
        _test.False(
            worldMap.status_label.Text.Contains("绝不会撑高顶部单行遥测条", StringComparison.Ordinal),
            $"P0：瞬态反馈不应塞入单行常驻遥测条，actual={worldMap.status_label.Text}"
        );
    }

    private async Task VerifyWorldSystemMenuAndInputGating(WorldMapSystem worldMap)
    {
        _test.True(worldMap.menu_button != null, "P0：大地图底栏应提供菜单按钮（菜单 · Esc）。");
        _test.False(worldMap.IsWorldSystemMenuOpen, "P0：大地图系统菜单默认应关闭。");

        // Esc opens world system menu.
        using (var escOpen = new InputEventKey { Keycode = Key.Escape, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(escOpen), "P0：大地图按 Esc 应打开系统菜单。");
        }
        await ProcessFrames(1);
        _test.True(worldMap.IsWorldSystemMenuOpen, "P0：按 Esc 后 WorldSystemMenuOverlay 应处于打开状态。");

        // Verify all 5 world menu buttons exist.
        Button resumeButton = worldMap.FindChild("WorldSystemMenuResumeButton", true, false) as Button;
        Button saveButton = worldMap.FindChild("WorldSystemMenuSaveButton", true, false) as Button;
        Button displayButton = worldMap.FindChild("WorldSystemMenuDisplaySettingsButton", true, false) as Button;
        Button loadSaveButton = worldMap.FindChild("WorldSystemMenuLoadSaveButton", true, false) as Button;
        Button returnTitleButton = worldMap.FindChild("WorldSystemMenuReturnTitleButton", true, false) as Button;
        _test.True(
            resumeButton != null
                && saveButton != null
                && displayButton != null
                && loadSaveButton != null
                && returnTitleButton != null,
            "P0：大地图系统菜单应包含继续探索、保存游戏、显示设置、读取存档、返回标题 5 个入口。"
        );

        // Input gating while world system menu is open: WASD must not move player.
        Vector2I coordBeforeBlockedMove = worldMap._runtime.GetPlayerCoord();
        using (var moveKey = new InputEventKey { Keycode = Key.D, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(moveKey), "P0：系统菜单打开时方向键应被菜单吞掉。");
        }
        _test.Eq(
            worldMap._runtime.GetPlayerCoord(),
            coordBeforeBlockedMove,
            "P0：系统菜单打开时玩家不得移动。"
        );

        // Two-step confirmation on return title.
        string initialReturnText = returnTitleButton.Text;
        returnTitleButton.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(1);
        _test.True(worldMap.IsWorldSystemMenuOpen, "P0：首次点击返回标题应进入二次确认，不立即退出。");
        _test.True(returnTitleButton.Text != initialReturnText, "P0：首次点击返回标题应切换为二次确认文案。");

        // Manual save button flushes canonical runtime state cleanly and closes menu.
        saveButton.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(2);
        _test.False(worldMap.IsWorldSystemMenuOpen, "P0：点击保存游戏后应关闭系统菜单。");
        Control toastPanel = worldMap.GetNodeOrNull<Control>("%QuestToastPanel");
        Label toastLabel = worldMap.GetNodeOrNull<Label>("%QuestToastLabel");
        _test.True(
            toastPanel != null && toastPanel.Visible && toastLabel != null
                && toastLabel.Text.Contains("存档已保存", StringComparison.Ordinal),
            $"P0：手动保存应通过 Toast 提示保存成功，visible={toastPanel?.Visible}, text={toastLabel?.Text}"
        );

        // Open display settings from menu -> verify _handle_world_input blocks movement.
        worldMap.OpenWorldSystemMenu();
        await ProcessFrames(1);
        displayButton.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(2);
        _test.True(
            worldMap.display_settings_window != null && worldMap.display_settings_window.Visible,
            "P0：点击显示设置应复用打开 DisplaySettingsWindow。"
        );
        Vector2I coordBeforeDisplayMove = worldMap._runtime.GetPlayerCoord();
        using (var moveKey = new InputEventKey { Keycode = Key.D, Pressed = true })
        {
            _test.False(
                worldMap._handle_world_input(moveKey),
                "P0：显示设置弹窗打开时 _handle_world_input 应屏蔽世界移动。"
            );
        }
        _test.Eq(
            worldMap._runtime.GetPlayerCoord(),
            coordBeforeDisplayMove,
            "P0：显示设置弹窗打开时玩家坐标不得变化。"
        );
        worldMap.display_settings_window.Hide();
        await ProcessFrames(1);

        // Open save list window -> verify _handle_world_input blocks movement.
        worldMap.OpenWorldSystemMenu();
        await ProcessFrames(1);
        loadSaveButton.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(2);
        _test.True(
            worldMap.save_list_window != null && worldMap.save_list_window.Visible,
            "P0：点击读取存档应复用打开 SaveListWindow。"
        );
        Vector2I coordBeforeSaveMove = worldMap._runtime.GetPlayerCoord();
        using (var moveKey = new InputEventKey { Keycode = Key.D, Pressed = true })
        {
            _test.False(
                worldMap._handle_world_input(moveKey),
                "P0：读档弹窗打开时 _handle_world_input 应屏蔽世界移动。"
            );
        }
        _test.Eq(
            worldMap._runtime.GetPlayerCoord(),
            coordBeforeSaveMove,
            "P0：读档弹窗打开时玩家坐标不得变化。"
        );
        worldMap.save_list_window.Hide();
        await ProcessFrames(1);
    }

    private async Task VerifyLogDockCompactAndToastNoOverlap(WorldMapSystem worldMap)
    {
        RuntimeLogDock logDock = worldMap.runtime_log_dock;
        Control toastPanel = worldMap.GetNodeOrNull<Control>("%QuestToastPanel");
        Control leftHudColumn = worldMap.GetNodeOrNull<Control>("%LeftHudColumn");

        _test.True(logDock != null && logDock.IsCollapsed(), "P0：大地图日志栏默认应折叠为紧凑胶囊。");
        _test.True(
            logDock != null && logDock.Size.X <= 104.0f && logDock.Size.Y <= 40.0f,
            $"P0：大地图日志胶囊尺寸应紧凑，actual={logDock?.Size}。"
        );
        _test.True(
            logDock != null && logDock.collapse_button.Text.Contains("日志", StringComparison.Ordinal),
            $"P0：折叠胶囊文案应为日志入口，actual={logDock?.collapse_button.Text}"
        );

        // Force a toast and verify zero overlap with RuntimeLogDock and LeftHudColumn at 1280x720.
        worldMap._runtime.UpdateStatus("已接取任务：灰烬哨所侦察");
        worldMap.RenderFromRuntime(false);
        await ProcessFrames(2);

        if (toastPanel != null && toastPanel.Visible && logDock != null)
        {
            Rect2 toastRect = toastPanel.GetGlobalRect();
            Rect2 dockRect = logDock.GetGlobalRect();
            _test.False(
                toastRect.Intersects(dockRect),
                $"P0：1280×720 下 QuestToastPanel 不得与折叠日志胶囊重叠，toast={toastRect}, dock={dockRect}"
            );
            _test.True(
                toastRect.Size.Y <= 84.0f,
                $"P0：QuestToastPanel 高度应保持紧凑横幅（<= 84px），不得因首帧换行被异常拉高，actual={toastRect.Size}"
            );
            _test.True(
                toastRect.Position.Y >= worldMap.status_panel.GetGlobalRect().End.Y - 0.5f,
                $"P0：QuestToastPanel 应位于 StatusPanel 下方，toastTop={toastRect.Position.Y}, statusBottom={worldMap.status_panel.GetGlobalRect().End.Y}"
            );
        }

        if (leftHudColumn != null)
        {
            _test.True(
                leftHudColumn.GetGlobalRect().Position.Y >= worldMap.status_panel.GetGlobalRect().End.Y - 0.5f,
                $"P0：LeftHudColumn 顶部应动态锚定在 StatusPanel 下方，leftTop={leftHudColumn.GetGlobalRect().Position.Y}, statusBottom={worldMap.status_panel.GetGlobalRect().End.Y}"
            );
        }

        // L hotkey toggles RuntimeLogDock.
        using (var lKey = new InputEventKey { Keycode = Key.L, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(lKey), "P0：大地图按 L 应切换日志面板。");
        }
        await ProcessFrames(2);
        _test.False(logDock.IsCollapsed(), "P0：按 L 后日志面板应展开。");

        using (var lKeyClose = new InputEventKey { Keycode = Key.L, Pressed = true })
        {
            _test.True(worldMap._handle_world_input(lKeyClose), "P0：再次按 L 应收起日志面板。");
        }
        await ProcessFrames(2);
        _test.True(logDock.IsCollapsed(), "P0：再次按 L 后日志面板应收起。");
    }

    private async Task VerifySubmapExplicitReturnAndLeftHudStack(WorldMapSystem worldMap)
    {
        Control leftHudColumn = worldMap.GetNodeOrNull<Control>("%LeftHudColumn");
        Control submapHintPanel = worldMap.submap_hint_panel;
        Control questTrackerPanel = worldMap.GetNodeOrNull<Control>("%QuestTrackerPanel");
        Button returnButton = worldMap.submap_return_button;

        _test.True(leftHudColumn != null, "P0：应存在左侧 HUD VBoxContainer（LeftHudColumn）。");
        _test.True(
            submapHintPanel != null && submapHintPanel.GetParent() == leftHudColumn,
            "P0：SubmapHintPanel 应已移出 MapViewport 并放入 LeftHudColumn。"
        );
        _test.True(
            questTrackerPanel != null && questTrackerPanel.GetParent() == leftHudColumn,
            "P0：QuestTrackerPanel 应位于同一 LeftHudColumn 中。"
        );
        _test.True(returnButton != null, "P0：SubmapHintPanel 内应存在显式返回大地图按钮。");
        _test.True(submapHintPanel?.Theme != null, "P0：SubmapHintPanel 应统一套用 chronicle_theme.tres。");

        // Enter the ashen submap (at 52,49 in ashen_intersection -> move to it or use runtime).
        WorldRuntimeData worldData = worldMap._runtime.GetActiveWorldRuntimeData();
        WorldMapEventData submapGate = null;
        foreach (WorldMapEventData evt in worldData.WorldEvents)
        {
            if (evt != null && evt.IsTriggerableSubmapEntry)
            {
                submapGate = evt;
                break;
            }
        }
        _test.True(submapGate != null, "P0：灰烬交界应存在子地图入口事件。");
        if (submapGate == null)
            return;

        // Move step-by-step or command submap entry via runtime proxy.
        Vector2I current = worldMap._runtime.GetPlayerCoord();
        Vector2I target = submapGate.WorldCoord;
        int safety = 0;
        while (current != target && safety++ < 40 && !worldMap._runtime.IsModalWindowOpen())
        {
            Vector2I step = new(
                Math.Sign(target.X - current.X),
                target.X == current.X ? Math.Sign(target.Y - current.Y) : 0
            );
            worldMap._runtime.CommandWorldMoveTyped(step, 1);
            current = worldMap._runtime.GetPlayerCoord();
        }
        if (worldMap._runtime.GetActiveModalId() == "submap_confirm")
        {
            worldMap._runtime_proxy.CommandConfirmSubmapEntry();
        }
        worldMap.RenderFromRuntime(true);
        await ProcessFrames(2);

        _test.True(worldMap._runtime.IsSubmapActive(), "P0：确认入口后应进入子地图。");
        _test.True(submapHintPanel.Visible, "P0：进入子地图后 SubmapHintPanel 应可见。");

        // Clicking a cell in submap must NOT exit the submap anymore!
        Vector2I clickCoord = worldMap._runtime.GetPlayerCoord() + Vector2I.Right;
        worldMap._runtime_proxy.SelectWorldCell(clickCoord);
        worldMap.RenderFromRuntime(false);
        await ProcessFrames(1);
        _test.True(
            worldMap._runtime.IsSubmapActive(),
            "P0：子地图中点击任意格不得退出子地图，应改由显式“返回大地图”按钮触发。"
        );

        // Clicking the explicit 返回大地图 button exits cleanly.
        returnButton.EmitSignal(BaseButton.SignalName.Pressed);
        await ProcessFrames(2);
        _test.False(
            worldMap._runtime.IsSubmapActive(),
            "P0：点击显式“返回大地图”按钮应返回主地图。"
        );
        _test.False(submapHintPanel.Visible, "P0：返回大地图后 SubmapHintPanel 应隐藏。");
    }

    private void VerifyTypedQuestEncounterAndWorldStepProjection(WorldMapSystem worldMap)
    {
        WorldRuntimeViewModel vm = worldMap._runtime.GetWorldRuntimeViewModel(0);
        _test.Eq(
            vm.WorldStep,
            worldMap._runtime.GetWorldStep(),
            "P0：WorldRuntimeViewModel.WorldStep 应与 GameRuntimeFacade.GetWorldStep() 一致。"
        );
        _test.True(
            vm.ActiveQuestEncounterAnchorIds != null,
            "P0：WorldRuntimeViewModel 应投射 typed ActiveQuestEncounterAnchorIds 集合。"
        );
        _test.Eq(
            vm.ActiveQuestEncounterAnchorIds.Count,
            0,
            "P0：未接取任务时 ActiveQuestEncounterAnchorIds 应为空（不应依赖前缀猜想）。"
        );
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
