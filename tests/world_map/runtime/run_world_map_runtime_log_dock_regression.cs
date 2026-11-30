using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_world_map_runtime_log_dock_regression : LifecycleTestSceneTree
{
    private const string TestConfigPath = "test";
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
                await TestRuntimeLogDockReusesSameWindowForWorldAndBattle();
            }
            finally
            {
                await Cleanup();
            }
        }
        catch (System.Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("World map runtime log dock regression"));
        }
    }

    private async Task TestRuntimeLogDockReusesSameWindowForWorldAndBattle()
    {
        new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
        await ProcessFrames(3);
        Error createError = (Error)_gameSession.StartNewGame(TestConfigPath);
        _test.Eq(createError, Error.Ok, "runtime log dock 回归前置：应能创建测试世界。");
        if (createError != Error.Ok)
            return;

        WorldMapSystem worldMap = WorldMapScene.Instantiate<WorldMapSystem>();
        Root.AddChild(worldMap);
        await ProcessFrames(2);

        RuntimeLogDock runtimeLogDock = worldMap.GetNode<RuntimeLogDock>("%RuntimeLogDock");
        Control mapViewport = worldMap.GetNode<Control>("MapViewport");
        _test.True(runtimeLogDock != null, "world_map.tscn 应提供共享 RuntimeLogDock。");
        if (runtimeLogDock == null)
        {
            await DisposeNode(worldMap);
            return;
        }

        _gameSession.RecordLogEvent(
            GameLogLevel.Info,
            "world",
            "world.runtime_log_dock.test",
            "世界日志窗口回归。"
        );
        worldMap.RenderFromRuntime(false);
        await ProcessFrames(1);

        _test.Eq(runtimeLogDock.title_label.Text, "运行日志", "世界态应使用共享日志窗口显示运行日志。");
        _test.True(
            runtimeLogDock.log_output.GetParsedText().Contains("世界日志窗口回归。"),
            "世界态共享日志窗口应显示最近运行日志。"
        );
        _test.True(runtimeLogDock.meta_label.Text.Contains("最近"), "世界态共享日志窗口元信息应显示运行日志缓冲摘要。");

        if (mapViewport != null)
        {
            _test.True(runtimeLogDock.IsCollapsed(), "共享日志窗口应默认折叠。");
            _test.True(
                Mathf.IsEqualApprox(runtimeLogDock.Size.Y, runtimeLogDock.GetCollapsedHeight()),
                "默认折叠状态应使用折叠高度。"
            );
            _test.True(
                runtimeLogDock.Size.X <= 104.0f && runtimeLogDock.Size.Y <= 40.0f,
                $"世界态默认折叠应采用紧凑胶囊入口，actual={runtimeLogDock.Size}。"
            );
            _test.False(
                runtimeLogDock.ShowWorldTimestamps,
                "世界日志默认应隐藏毫秒时间戳。"
            );
            _test.False(
                runtimeLogDock.log_output.GetParsedText().Contains("[", System.StringComparison.Ordinal),
                $"默认隐藏时间戳时正文不应出现方括号时间前缀，actual={runtimeLogDock.log_output.GetParsedText()}"
            );
            runtimeLogDock.ShowWorldTimestamps = true;
            await ProcessFrames(1);
            _test.True(
                runtimeLogDock.log_output.GetParsedText().Contains("[", System.StringComparison.Ordinal),
                "开启 ShowWorldTimestamps 后世界日志应显示时间戳前缀。"
            );
            runtimeLogDock.ShowWorldTimestamps = false;
            await ProcessFrames(1);
            runtimeLogDock.collapse_button.EmitSignal(Button.SignalName.Pressed);
            await ProcessFrames(2);
            _test.False(runtimeLogDock.IsCollapsed(), "点击展开后应显示完整日志窗口。");
            Rect2 viewportRect = mapViewport.GetGlobalRect();
            Rect2 dockRect = runtimeLogDock.GetGlobalRect();
            Vector2 designPanelSize = runtimeLogDock.GetDesignPanelSize();
            _test.True(Mathf.IsEqualApprox(viewportRect.Size.X, worldMap.Size.X), "世界态 MapViewport 应为全宽，日志窗口浮在地图之上。");
            _test.True(
                viewportRect.Position.X + viewportRect.Size.X > dockRect.Position.X,
                "世界态共享日志窗口应覆盖在地图之上，而不是把地图挤开。"
            );
            _test.True(
                IsVector2Close(dockRect.Size, new Vector2(designPanelSize.X, 360.0f), 1.0f),
                $"世界态展开日志窗口应使用锁定宽度与 360 高度上限。 actual={dockRect.Size}"
            );
            int worldLogFontSize = runtimeLogDock.log_output.GetThemeFontSize("normal_font_size");
            _test.True(
                worldLogFontSize >= 14 && worldLogFontSize <= 15,
                $"共享日志窗口正文输出字体应收敛至 14–15px，actual={worldLogFontSize}。"
            );
            var panelStyle = runtimeLogDock.GetThemeStylebox("panel") as StyleBoxFlat;
            _test.True(panelStyle != null && panelStyle.BgColor.A < 1.0f, "共享日志窗口面板背景应为半透明（alpha < 1）。");
            _test.True(panelStyle != null && panelStyle.BorderWidthTop > 0, "共享日志窗口应有可见描边。");

            int defaultFontSize = runtimeLogDock.log_output.GetThemeFontSize("normal_font_size");
            Vector2I originalRootSize = Root.Size;
            Root.Size = new Vector2I(960, 420);
            worldMap.Size = Root.Size;
            await ProcessFrames(1);
            Rect2 resizedDockRect = runtimeLogDock.GetGlobalRect();
            _test.True(Mathf.IsEqualApprox(resizedDockRect.Size.X, dockRect.Size.X), "世界态共享日志窗口宽度应在窗口缩放时保持锁定。");
            _test.True(resizedDockRect.Size.Y < dockRect.Size.Y, "世界态共享日志窗口高度应随窗口高度缩小。");
            _test.Eq(
                runtimeLogDock.log_output.GetThemeFontSize("normal_font_size"),
                defaultFontSize,
                "共享日志窗口宽度锁定后，正文输出字体不应随高度拉伸变化。"
            );
            Root.Size = originalRootSize;
            worldMap.Size = Root.Size;
            await ProcessFrames(1);
        }

        GameRuntimeFacade runtime = worldMap._runtime;
        _test.True(runtime != null, "runtime log dock 回归前置：world_map 场景应初始化 runtime。");
        if (runtime == null)
        {
            await DisposeNode(worldMap);
            return;
        }

        using GodotProjectionLease<GDictionary> worldDataLease =
            _gameSession.GetWorldDataLease();
        EncounterAnchorData encounterAnchor = FindEncounterAnchorByKind(
            worldDataLease.Value,
            "single"
        );
        _test.True(encounterAnchor != null, "runtime log dock 回归需要至少一个单体野怪遭遇。");
        if (encounterAnchor == null)
        {
            await DisposeNode(worldMap);
            return;
        }

        _gameSession.SetBattleSaveLock(true);
        runtime.StartBattle(encounterAnchor);
        worldMap.RenderFromRuntime(true);
        await ProcessFrames(2);

        _test.Eq(runtimeLogDock.title_label.Text, "战斗日志", "进入战斗后应复用同一个日志窗口切到战斗日志。");
        _test.True(
            runtimeLogDock.log_output.GetParsedText().Contains("战斗开始："),
            "进入战斗后共享日志窗口应切到 battle start 之后的战斗日志。"
        );
        _test.True(runtimeLogDock.meta_label.Text.Contains("战斗记录"), "进入战斗后共享日志窗口元信息应切到战斗记录摘要。");
        _test.False(
            runtimeLogDock.meta_label.TooltipText.Contains("log_entries=")
                || runtimeLogDock.meta_label.TooltipText.Contains("battle_id="),
            $"战斗日志元信息提示不应暴露内部字段 log_entries=/battle_id=，actual={runtimeLogDock.meta_label.TooltipText}"
        );
        int expectedVisibleLogCount = BattleObservedLogProjection.Build(runtime.GetBattleState()).Count;
        _test.True(
            runtimeLogDock.meta_label.TooltipText.Contains($"可见记录：{expectedVisibleLogCount} 条"),
            $"战斗日志元信息提示应以中文披露来自同一可观察日志投影的记录数量（期望 {expectedVisibleLogCount}），actual={runtimeLogDock.meta_label.TooltipText}"
        );
        _test.True(runtimeLogDock.IsCollapsed(), "进入战斗应把世界态展开的日志收成小入口。");
        _test.True(runtimeLogDock.Size.X <= 96 && runtimeLogDock.Size.Y <= 40,
            $"战斗日志默认只占用紧凑按钮空间，actual={runtimeLogDock.Size}。");
        for (int frame = 0; frame < 60 && worldMap.battle_map_panel.IsLoadingBattle(); frame++)
            await ProcessFrames(1);
        _test.False(worldMap.battle_map_panel.IsLoadingBattle(), "点击日志前战场应完成揭示。");
        var input = new E2eInputDriver(this, new E2eWait(this));
        _test.Eq(runtime.GetActiveModalId(), "battle_start_confirm", "进入战斗应先等待玩家确认。");
        await input.ClickAsync(worldMap.submap_entry_window.confirm_button);
        await ProcessFrames(3);
        _test.False(worldMap.submap_entry_window.Visible, "确认进入后应关闭入场弹窗。");
        await input.ClickAsync(runtimeLogDock.collapse_button);
        await ProcessFrames(2);
        _test.False(runtimeLogDock.IsCollapsed(),
            $"真实点击日志入口应展开完整记录；hover={Root.GuiGetHoveredControl()?.GetPath()}。");
        _test.True(runtimeLogDock.log_output.IsVisibleInTree(), "展开后应能查看战斗日志正文。");
        _test.True(
            runtimeLogDock.Size.X >= 340.0f && runtimeLogDock.Size.X <= 412.0f,
            $"1280p 战斗态展开日志应使用响应式可读宽度 [340, 412]，actual={runtimeLogDock.Size.X}。"
        );
        await input.ClickAsync(runtimeLogDock.collapse_button);
        await ProcessFrames(2);
        _test.True(runtimeLogDock.IsCollapsed() && runtimeLogDock.Size.X <= 96,
            $"收起后应恢复紧凑入口：collapsed={runtimeLogDock.IsCollapsed()} size={runtimeLogDock.Size}。");
        if (mapViewport != null)
        {
            Rect2 battleViewportRect = mapViewport.GetGlobalRect();
            Rect2 battleDockRect = runtimeLogDock.GetGlobalRect();
            _test.True(
                battleViewportRect.Position.X + battleViewportRect.Size.X > battleDockRect.Position.X,
                "进入战斗后日志窗口应覆盖在战斗地图上，而不是继续把战斗地图挤开。"
            );
            _test.True(
                Mathf.IsEqualApprox(battleViewportRect.Size.X, Root.Size.X),
                "进入战斗后 MapViewport 应恢复为全宽战斗地图。"
            );
        }

        string captureDirectory = OS.GetEnvironment("MAGIC_BATTLE_HUD_CAPTURE_DIR");
        if (!string.IsNullOrEmpty(captureDirectory) && DisplayServer.GetName() != "headless")
        {
            new DisplaySettingsService().ApplySettings(new(new Vector2I(3840, 2160), false), Root);
            await ProcessFrames(10);
            System.IO.Directory.CreateDirectory(captureDirectory);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using Image capture = Root.GetTexture().GetImage();
            _test.Eq(capture.SavePng(System.IO.Path.Combine(captureDirectory,
                "battle_live_3840x2160.png")), Error.Ok, "实际战斗场景截图应保存成功。");
        }
        await DisposeNode(worldMap);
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
        _test.False(
            GodotObject.IsInstanceValid(node),
            "world_map scene should finish queued deletion before lifecycle shutdown"
        );
    }

    private async Task ProcessFrames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private static EncounterAnchorData FindEncounterAnchorByKind(GDictionary worldData, StringName kind)
    {
        if (worldData == null || !worldData.ContainsKey("encounter_anchors"))
            return null;
        foreach (Variant value in worldData["encounter_anchors"].AsGodotArray())
        {
            EncounterAnchorData anchor = ReadEncounterAnchor(value);
            if (anchor != null && anchor.encounter_kind == kind)
                return anchor;
        }
        return null;
    }

    private static EncounterAnchorData ReadEncounterAnchor(Variant value)
    {
        return value.VariantType == Variant.Type.Dictionary
            ? EncounterAnchorData.FromDictionary(value.AsGodotDictionary())
            : null;
    }

    private static bool IsVector2Close(Vector2 actual, Vector2 expected, float tolerance)
    {
        return Mathf.Abs(actual.X - expected.X) <= tolerance
            && Mathf.Abs(actual.Y - expected.Y) <= tolerance;
    }
}
