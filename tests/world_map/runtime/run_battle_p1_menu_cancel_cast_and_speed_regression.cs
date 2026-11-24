using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_p1_menu_cancel_cast_and_speed_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;

    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory =
                $"user://test_battle_p1_menu_cancel_cast_and_speed/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat")
            );
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享测试世界。");

            _world = EngineAssetAccess
                .ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);

            await StartActiveBattleAsync();
            new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
            await _wait.FramesAsync(2);

            EnsureSystemMenuControlsMounted();

            TestBattleReportSummaryBuilder();
            await TestCancelCastFacadeAndButton();
            await TestSystemMenuModalTwoStepConfirmAndSignals();
            TestFailedBattleLoadPreservesRuntime();
            await TestPlaybackSpeedCycleMovementScalingAndSkipPresentation();
            TestEmptyTuGapAutoFastForwardAndDeterministicHeadlessTick();
            TestBufferedRetreatDoesNotCrossBattleIdentity();
            await TestBattleRetreatResolutionReportAndLatestSaveQuery();
            await TestSuccessfulBattleLoadRetiresOldRuntime();
        }
        catch (Exception ex)
        {
            _test.Fail($"未捕获异常：{ex}");
        }
        finally
        {
            BattleAnimationTemplate.PlaybackSpeedMultiplier = 1.0f;
            _world?.QueueFree();
            if (_wait != null)
                await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
            {
                _test.Eq(
                    (Error)_session.ClearPersistedGame(),
                    Error.Ok,
                    "清理本次测试独享的存档目录。"
                );
            }
            RequestTestExit(_test.Finish("Battle P1 menu, cancel cast, and speed regression"));
        }
    }

    private async Task StartActiveBattleAsync()
    {
        // The direct fixture entry bypasses the world-movement owner that normally locks saves.
        _session.SetBattleSaveLock(true);
        Runtime.StartBattle(
            Runtime
                .GetActiveWorldRuntimeData()
                .EncounterAnchors.First(anchor => anchor.encounter_kind == "single")
        );
        await _wait.UntilAsync(
            () => Runtime.GetBattleState()?.IsEmpty() == false,
            600,
            "战斗生成"
        );
        _world.SetProcess(false);
        Runtime.CommandConfirmBattleStartTyped();
        _state = Runtime.GetBattleState();
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(
            () => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(),
            600,
            "棋盘显示完成"
        );
        await _wait.FramesAsync(2);
    }

    private void EnsureSystemMenuControlsMounted()
    {
        if (Panel.BattleMenuButton == null && Panel.mode_chip?.GetParent() is HBoxContainer rightCell)
            Panel.CreateSystemMenuAndSpeedControls(rightCell);
    }

    private void TestBattleReportSummaryBuilder()
    {
        var state = new BattleState { battle_id = "report_test_battle" };
        state.timeline.current_tu = 65;

        BattleUnitState allyAlive = BattleTestFixture.BuildUnit(
            "ally_1",
            "player",
            new Vector2I(1, 1),
            2,
            100
        );
        allyAlive.SetCurrentHp(72);

        BattleUnitState allyDead = BattleTestFixture.BuildUnit(
            "ally_2",
            "player",
            new Vector2I(1, 2),
            2,
            80
        );
        allyDead.MarkDead();

        BattleUnitState enemyDead = BattleTestFixture.BuildUnit(
            "enemy_1",
            "enemy",
            new Vector2I(4, 1),
            2,
            90
        );
        enemyDead.MarkDead();

        BattleUnitState enemyAlive = BattleTestFixture.BuildUnit(
            "enemy_2",
            "enemy",
            new Vector2I(4, 2),
            2,
            120
        );
        enemyAlive.SetCurrentHp(50);

        BattleTestFixture.InstallUnits(
            state,
            new[] { allyAlive, allyDead },
            new[] { enemyDead, enemyAlive }
        );

        var metrics = new BattleMetricsState { BattleId = "report_test_battle" };
        metrics.Units["ally_1"] = new BattleMetricEntry
        {
            UnitId = "ally_1",
            FactionId = "player",
            TotalDamageDone = 145,
            TotalDamageTaken = 28,
        };
        metrics.Units["ally_2"] = new BattleMetricEntry
        {
            UnitId = "ally_2",
            FactionId = "player",
            TotalDamageDone = 35,
            TotalDamageTaken = 80,
        };

        var victoryResult = new BattleResolutionResult { battle_id = "report_test_battle" };
        victoryResult.SetFinalDecision(
            new BattleFinalDecision(
                BattleObjectiveMode.Elimination,
                BattleOutcomeKind.PlayerSuccess,
                BattleEndReasonKind.EliminationHostilesDefeated,
                70
            )
        );

        BattleReportSummary victoryReport = BattleReportSummary.Build(
            state,
            victoryResult,
            metrics,
            isRetreat: false,
            battleName: "林间伏击"
        );
        _test.False(victoryReport.IsEmpty, "#15 胜利战报摘要不应为空。");
        _test.Eq(victoryReport.OutcomeTitle, "战斗胜利", "#15 胜利战报标题应为“战斗胜利”。");
        _test.True(victoryReport.IsVictory && !victoryReport.IsRetreat && !victoryReport.IsDefeat, "#15 胜利标记应准确。");
        _test.Eq(victoryReport.ElapsedTu, 70, "#15 战报应取最大有效耗时 TU。");
        _test.Eq(victoryReport.EnemiesDefeated, 1, "#15 战报应准确统计击破敌军数。");
        _test.Eq(victoryReport.TotalEnemies, 2, "#15 战报应准确统计敌军总数。");
        _test.Eq(victoryReport.AllySurvivors, 1, "#15 战报应准确统计己方存活数。");
        _test.Eq(victoryReport.TotalAllies, 2, "#15 战报应准确统计己方总数。");
        _test.Eq(victoryReport.TotalDamageDealt, 180, "#15 战报应汇总己方总输出。");
        _test.Eq(victoryReport.TotalDamageTaken, 108, "#15 战报应汇总己方承伤。");
        _test.True(
            victoryReport.SummaryText.Contains("战斗胜利")
                && victoryReport.SummaryText.Contains("70 TU")
                && victoryReport.SummaryText.Contains("1 / 2")
                && victoryReport.SummaryText.Contains("180"),
            $"#15 战报格式化文本应包含核心中文摘要，实际={victoryReport.SummaryText}"
        );

        var defeatResult = new BattleResolutionResult { battle_id = "report_test_battle" };
        defeatResult.SetFinalDecision(
            new BattleFinalDecision(
                BattleObjectiveMode.Elimination,
                BattleOutcomeKind.PlayerFailure,
                BattleEndReasonKind.EliminationAlliesDefeated,
                65
            )
        );
        BattleReportSummary retreatReport = BattleReportSummary.Build(
            state,
            defeatResult,
            isRetreat: true
        );
        _test.Eq(retreatReport.OutcomeTitle, "战斗撤退", "#15 撤退战报标题应为“战斗撤退”。");
        _test.True(retreatReport.IsRetreat && !retreatReport.IsVictory && !retreatReport.IsDefeat, "#15 撤退标记应准确。");
        _test.Eq(retreatReport.TotalDamageDealt, 160, "#15 无 metrics 时应通过敌方掉血回退估算输出（90 + 70 = 160）。");
        _test.Eq(retreatReport.TotalDamageTaken, 108, "#15 无 metrics 时应通过己方掉血回退估算承伤（28 + 80 = 108）。");

        BattleReportSummary defeatReport = BattleReportSummary.Build(state, defeatResult);
        _test.Eq(defeatReport.OutcomeTitle, "战斗败北", "#15 败北战报标题应为“战斗败北”。");
        _test.True(defeatReport.IsDefeat && !defeatReport.IsVictory && !defeatReport.IsRetreat, "#15 败北标记应准确。");
    }

    private async Task TestCancelCastFacadeAndButton()
    {
        BattleUnitState ally = _state.GetUnit(_state.ally_unit_ids.First());
        _test.True(ally != null, "#15 应存在己方战斗单位。");
        if (ally == null)
            return;

        ally.control_mode = "manual";
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = ally.unit_id;
        _state.ModalStateKind = BattleModalStateKind.None;
        ally.ClearPendingCast();

        _test.False(Runtime.CanCancelActiveUnitCast(), "#15 无 pending_cast 时不可取消读条。");
        _test.Eq(Runtime.GetActiveUnitPendingCastLabel(), "", "#15 无 pending_cast 时取消读条标签应为空。");

        // 1) 普通法术读条（可取消）
        var spellCast = new BattlePendingCastState
        {
            SourceUnitId = ally.unit_id,
            SkillId = "mage_fireball",
            StartedCoord = ally.GetAnchorCoord(),
            StartedTu = _state.timeline.current_tu,
            BaseCastingTimeTu = 20,
            RemainingCastProgress = 200,
            LastMaintenanceCheckpointHp = ally.GetCurrentHp(),
            CastSequence = _state.AllocateCastSequence(),
        };
        ally.SetPendingCast(spellCast);

        _test.True(Runtime.CanCancelActiveUnitCast(), "#15 己方手动单位存在普通 pending_cast 时应可取消读条。");
        string cancelLabel = Runtime.GetActiveUnitPendingCastLabel();
        _test.True(
            cancelLabel.Contains("取消读条"),
            $"#15 取消读条标签应包含“取消读条”，实际={cancelLabel}"
        );

        // 验证 UI 按钮绑定与信号发射
        Panel.ApplySystemMenuCommandDock(
            new BattleHudCommandDockSnapshot(
                ResolveEnabled: true,
                ClearSkillEnabled: false,
                PrevVariantEnabled: false,
                NextVariantEnabled: false,
                CanCancelCast: true,
                CancelCastLabel: cancelLabel
            )
        );
        await _wait.FramesAsync(1);
        _test.True(
            Panel.CancelCastButton?.Visible == true && !Panel.CancelCastButton.Disabled,
            "#15 CanCancelCast 为 true 且非演出中时，取消读条按钮应可见且可用。"
        );
        _test.Eq(Panel.CancelCastButton?.Text, cancelLabel, "#15 取消读条按钮文案应同步自 CommandDock。");

        int cancelSignalCount = 0;
        BattleMapPanel.battle_cancel_cast_requestedEventHandler onCancelSignal =
            () => cancelSignalCount++;
        Panel.battle_cancel_cast_requested += onCancelSignal;
        try
        {
            Panel.CancelCastButton?.EmitSignal(BaseButton.SignalName.Pressed);
            await _wait.FramesAsync(1);
        }
        finally
        {
            Panel.battle_cancel_cast_requested -= onCancelSignal;
        }
        _test.Eq(cancelSignalCount, 1, "#15 点击取消读条按钮应触发 battle_cancel_cast_requested 信号。");

        // 2) 蓄力读条（IsWindup == true 不可主动取消）
        var windupCast = new BattlePendingCastState
        {
            SourceUnitId = ally.unit_id,
            SkillId = "warrior_heavy_blow",
            StartedCoord = ally.GetAnchorCoord(),
            StartedTu = _state.timeline.current_tu,
            BaseCastingTimeTu = 15,
            RemainingCastProgress = 150,
            LastMaintenanceCheckpointHp = ally.GetCurrentHp(),
            CastSequence = _state.AllocateCastSequence(),
            WindupSnapshot = new BattleWindupSnapshot(
                1,
                2,
                1,
                15,
                15,
                5,
                2,
                BattleWindupWeaponSignature.Capture(ally)
            ),
        };
        ally.SetPendingCast(windupCast);
        _test.False(Runtime.CanCancelActiveUnitCast(), "#15 蓄力（IsWindup=true）不可主动取消读条。");

        // 3) 恢复普通读条并通过正式命令取消
        ally.SetPendingCast(spellCast);
        RuntimeCommandResult cancelResult = Runtime.CommandBattleCancelCastTyped("");
        _test.True(cancelResult.Ok, $"#15 CommandBattleCancelCastTyped(\"\") 应成功取消读条，message={cancelResult.Message}");
        _test.False(ally.HasPendingCast(), "#15 取消读条后单位 pending_cast 应被清空。");
        _test.False(Runtime.CanCancelActiveUnitCast(), "#15 取消读条后 CanCancelActiveUnitCast() 应恢复为 false。");

        Panel.ApplySystemMenuCommandDock(BattleHudCommandDockSnapshot.Empty);
        _test.False(Panel.CancelCastButton?.Visible == true, "#15 取消读条后按钮应隐藏。");
    }

    private async Task TestSystemMenuModalTwoStepConfirmAndSignals()
    {
        // 验证实装到 WorldMapSystem 的 Esc 键呼出/关闭战中系统菜单
        using (var escOpen = new InputEventKey { Keycode = Key.Escape, Pressed = true })
        {
            _test.True(
                _world._handle_battle_input(escOpen),
                "#15 无选中技能时按 Esc 应打开战中系统菜单。"
            );
        }
        _test.True(Panel.IsBattleSystemMenuOpen, "#15 按 Esc 后战中系统菜单应打开。");
        using (var escClose = new InputEventKey { Keycode = Key.Escape, Pressed = true })
        {
            _test.True(
                _world._handle_battle_input(escClose),
                "#15 系统菜单打开时按 Esc 应关闭菜单。"
            );
        }
        _test.False(Panel.IsBattleSystemMenuOpen, "#15 再次按 Esc 后战中系统菜单应关闭。");

        // 使用独立 BattleMapPanel 验证菜单 5 个按钮与二次确认信号，避免触发 _world 真实撤退/切场景影响后续测试
        BattleMapPanel isolatedPanel = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_map_panel.tscn")
            .Instantiate<BattleMapPanel>();
        Root.AddChild(isolatedPanel);
        await _wait.FramesAsync(2);
        try
        {
            _test.True(isolatedPanel.BattleMenuButton != null, "#15 顶栏菜单按钮 BattleMenuButton 应存在。");
            _test.False(isolatedPanel.IsBattleSystemMenuOpen, "#15 初始状态下战斗系统菜单应关闭。");

            isolatedPanel.BattleMenuButton.EmitSignal(BaseButton.SignalName.Pressed);
            await _wait.FramesAsync(1);
            _test.True(isolatedPanel.IsBattleSystemMenuOpen, "#15 点击菜单按钮应打开 BattleSystemMenuOverlay。");

            Button resumeButton = isolatedPanel.FindChild("BattleSystemMenuResumeButton", true, false) as Button;
            Button displayButton = isolatedPanel.FindChild("BattleSystemMenuDisplaySettingsButton", true, false) as Button;
            Button loadSaveButton = isolatedPanel.FindChild("BattleSystemMenuLoadSaveButton", true, false) as Button;
            Button retreatButton = isolatedPanel.FindChild("BattleSystemMenuRetreatButton", true, false) as Button;
            Button returnTitleButton = isolatedPanel.FindChild("BattleSystemMenuReturnTitleButton", true, false) as Button;

            _test.True(
                resumeButton != null
                    && displayButton != null
                    && loadSaveButton != null
                    && retreatButton != null
                    && returnTitleButton != null,
                "#15 战斗系统菜单应完整包含继续战斗、显示设置、读取存档、撤退/认输、返回标题 5 个按钮。"
            );

            // 继续战斗
            resumeButton.EmitSignal(BaseButton.SignalName.Pressed);
            await _wait.FramesAsync(1);
            _test.False(isolatedPanel.IsBattleSystemMenuOpen, "#15 点击“继续战斗”应关闭系统菜单。");
            _test.False(isolatedPanel.TryCloseBattleSystemMenu(), "#15 已关闭时 TryCloseBattleSystemMenu 应返回 false。");

            int displayCount = 0;
            int loadSaveCount = 0;
            int retreatCount = 0;
            int returnTitleCount = 0;
            BattleMapPanel.battle_display_settings_requestedEventHandler onDisplay =
                () => displayCount++;
            BattleMapPanel.battle_load_save_requestedEventHandler onLoadSave =
                () => loadSaveCount++;
            BattleMapPanel.battle_retreat_requestedEventHandler onRetreat =
                () => retreatCount++;
            BattleMapPanel.battle_return_to_title_requestedEventHandler onReturnTitle =
                () => returnTitleCount++;
            isolatedPanel.battle_display_settings_requested += onDisplay;
            isolatedPanel.battle_load_save_requested += onLoadSave;
            isolatedPanel.battle_retreat_requested += onRetreat;
            isolatedPanel.battle_return_to_title_requested += onReturnTitle;
            try
            {
                // 显示设置
                isolatedPanel.OpenBattleSystemMenu();
                displayButton.EmitSignal(BaseButton.SignalName.Pressed);
                await _wait.FramesAsync(1);
                _test.Eq(displayCount, 1, "#15 点击“显示设置”应发射 battle_display_settings_requested。");
                _test.False(isolatedPanel.IsBattleSystemMenuOpen, "#15 点击“显示设置”后应关闭菜单。");

                // 读取存档
                isolatedPanel.OpenBattleSystemMenu();
                loadSaveButton.EmitSignal(BaseButton.SignalName.Pressed);
                await _wait.FramesAsync(1);
                _test.Eq(loadSaveCount, 1, "#15 点击“读取存档”应发射 battle_load_save_requested。");
                _test.False(isolatedPanel.IsBattleSystemMenuOpen, "#15 点击“读取存档”后应关闭菜单。");

                // 撤退二次确认
                isolatedPanel.OpenBattleSystemMenu();
                _test.Eq(retreatButton.Text, "撤退 / 认输", "#15 撤退按钮默认文案应为“撤退 / 认输”。");
                retreatButton.EmitSignal(BaseButton.SignalName.Pressed);
                await _wait.FramesAsync(1);
                _test.Eq(retreatCount, 0, "#15 首次点击撤退不应直接发射信号，必须进入二次确认。");
                _test.Eq(retreatButton.Text, "确认撤退？", "#15 首次点击撤退后文案应变为“确认撤退？”。");
                _test.True(isolatedPanel.IsBattleSystemMenuOpen, "#15 二次确认阶段菜单应保持打开。");

                retreatButton.EmitSignal(BaseButton.SignalName.Pressed);
                await _wait.FramesAsync(1);
                _test.Eq(retreatCount, 1, "#15 二次点击“确认撤退？”应发射 battle_retreat_requested。");
                _test.False(isolatedPanel.IsBattleSystemMenuOpen, "#15 确认撤退后应关闭菜单。");

                // 返回标题二次确认
                isolatedPanel.OpenBattleSystemMenu();
                _test.Eq(returnTitleButton.Text, "返回标题", "#15 返回标题按钮默认文案应为“返回标题”。");
                returnTitleButton.EmitSignal(BaseButton.SignalName.Pressed);
                await _wait.FramesAsync(1);
                _test.Eq(returnTitleCount, 0, "#15 首次点击返回标题不应直接发射信号。");
                _test.Eq(returnTitleButton.Text, "确认返回标题？", "#15 首次点击返回标题后文案应变为“确认返回标题？”。");

                returnTitleButton.EmitSignal(BaseButton.SignalName.Pressed);
                await _wait.FramesAsync(1);
                _test.Eq(returnTitleCount, 1, "#15 二次点击“确认返回标题？”应发射 battle_return_to_title_requested。");
                _test.False(isolatedPanel.IsBattleSystemMenuOpen, "#15 确认返回标题后应关闭菜单。");

                // TryCloseBattleSystemMenu
                isolatedPanel.OpenBattleSystemMenu();
                _test.True(isolatedPanel.TryCloseBattleSystemMenu(), "#15 菜单打开时 TryCloseBattleSystemMenu 应关闭并返回 true。");
                _test.False(isolatedPanel.IsBattleSystemMenuOpen, "#15 TryCloseBattleSystemMenu 后菜单应关闭。");
            }
            finally
            {
                isolatedPanel.battle_display_settings_requested -= onDisplay;
                isolatedPanel.battle_load_save_requested -= onLoadSave;
                isolatedPanel.battle_retreat_requested -= onRetreat;
                isolatedPanel.battle_return_to_title_requested -= onReturnTitle;
            }
        }
        finally
        {
            isolatedPanel.QueueFree();
            await _wait.FramesAsync(1);
        }
    }

    private async Task TestPlaybackSpeedCycleMovementScalingAndSkipPresentation()
    {
        BattleAnimationTemplate.PlaybackSpeedMultiplier = 1.0f;
        _test.Eq(BattleAnimationTemplate.PlaybackSpeedMultiplier, 1.0f, "#16 默认倍速应为 1×。");

        // 归一化/限幅检查
        BattleAnimationTemplate.PlaybackSpeedMultiplier = 0.25f;
        _test.Eq(BattleAnimationTemplate.PlaybackSpeedMultiplier, 1.0f, "#16 低于 1.5 的值应归位到 1×。");
        BattleAnimationTemplate.PlaybackSpeedMultiplier = 2.2f;
        _test.Eq(BattleAnimationTemplate.PlaybackSpeedMultiplier, 2.0f, "#16 中间档应归位到 2×。");
        BattleAnimationTemplate.PlaybackSpeedMultiplier = 9.0f;
        _test.Eq(BattleAnimationTemplate.PlaybackSpeedMultiplier, 4.0f, "#16 过高值应限幅到 4×。");
        BattleAnimationTemplate.PlaybackSpeedMultiplier = float.NaN;
        _test.Eq(BattleAnimationTemplate.PlaybackSpeedMultiplier, 1.0f, "#16 非有限值应安全回退到 1×。");

        // 倍速按钮循环 1× -> 2× -> 4× -> 1×
        Panel.SetBattlePlaybackSpeed(1.0f);
        _test.Eq(Panel.PlaybackSpeedButton?.Text, "1×", "#16 初始倍速按钮文案应为 1×。");
        Panel.PlaybackSpeedButton.EmitSignal(BaseButton.SignalName.Pressed);
        _test.Eq(BattleAnimationTemplate.PlaybackSpeedMultiplier, 2.0f, "#16 首次点击倍速按钮应切到 2×。");
        _test.Eq(Panel.PlaybackSpeedButton.Text, "2×", "#16 倍速按钮文案应更新为 2×。");
        Panel.PlaybackSpeedButton.EmitSignal(BaseButton.SignalName.Pressed);
        _test.Eq(BattleAnimationTemplate.PlaybackSpeedMultiplier, 4.0f, "#16 再次点击倍速按钮应切到 4×。");
        _test.Eq(Panel.PlaybackSpeedButton.Text, "4×", "#16 倍速按钮文案应更新为 4×。");
        Panel.PlaybackSpeedButton.EmitSignal(BaseButton.SignalName.Pressed);
        _test.Eq(BattleAnimationTemplate.PlaybackSpeedMultiplier, 1.0f, "#16 第三次点击倍速按钮应循环回 1×。");
        _test.Eq(Panel.PlaybackSpeedButton.Text, "1×", "#16 倍速按钮文案应恢复为 1×。");

        // 移动动画按倍速缩放（1× / 2× / 4×）
        BattleUnitState ally = _state.GetUnit(_state.ally_unit_ids.First());
        Vector2I origin = ally.GetAnchorCoord();
        Vector2I stepA = origin + Vector2I.Right;
        if (!_state.ContainsCell(stepA))
            stepA = origin + Vector2I.Left;
        var oneCellPath = new[] { origin, stepA };
        var oneCellFacings = new[] { BattleFacing.East, BattleFacing.East };
        var oneCellLocks = new[] { false, false };
        var movementFact = new BattleMovementPresentation(
            ally.unit_id,
            oneCellPath,
            oneCellFacings,
            oneCellLocks
        );

        int ticks1x = MeasureMovementTicksAtSpeed(movementFact, 1.0f);
        int ticks2x = MeasureMovementTicksAtSpeed(movementFact, 2.0f);
        int ticks4x = MeasureMovementTicksAtSpeed(movementFact, 4.0f);
        _test.True(
            ticks1x > ticks2x && ticks2x > ticks4x && ticks4x > 0,
            $"#16 移动演出步数应随倍速严格缩短：1×={ticks1x}, 2×={ticks2x}, 4×={ticks4x}。"
        );

        // 跳过当前演出动画按钮与 SkipCurrentPresentation()
        BattleAnimationTemplate.PlaybackSpeedMultiplier = 1.0f;
        Panel.SyncSystemMenuAndSpeedControls();
        _test.False(Panel.IsPresentationBusy, "#16 启动演出前 IsPresentationBusy 应为 false。");
        _test.False(
            Panel.SkipPresentationButton?.Visible == true,
            "#16 非演出期间跳过动画按钮应隐藏。"
        );

        BattleMapPanel.PresentationEndReason? syncedReason = null;
        Action<BattleMapPanel.PresentationSynchronizationRequest> onSync = request =>
            syncedReason = request.Reason;
        Panel.PresentationSynchronizationRequested += onSync;
        try
        {
            bool started = Panel.PlayMovements(new[] { movementFact });
            _test.True(started, "#16 PlayMovements 应成功启动移动演出。");
            _test.True(Panel.IsPresentationBusy, "#16 演出播放中 IsPresentationBusy 应为 true。");
            _test.True(
                Panel.SkipPresentationButton?.Visible == true
                    && !Panel.SkipPresentationButton.Disabled,
                "#16 演出播放中跳过动画按钮应可见且启用。"
            );

            Panel.SkipPresentationButton.EmitSignal(BaseButton.SignalName.Pressed);
            await _wait.FramesAsync(1);
            _test.False(Panel.IsPresentationPlaying, "#16 点击跳过动画后 IsPresentationPlaying 应立刻停止。");
            _test.Eq(
                syncedReason,
                BattleMapPanel.PresentationEndReason.Skipped,
                "#16 跳过动画应以 PresentationEndReason.Skipped 请求同步最终快照。"
            );
        }
        finally
        {
            Panel.PresentationSynchronizationRequested -= onSync;
        }

        // 用完整快照释放 AwaitingSnapshot 屏障
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "#16 快照回写后 IsPresentationBusy 应恢复为 false。");
        _test.False(
            Panel.SkipPresentationButton?.Visible == true,
            "#16 演出结束后跳过动画按钮应恢复隐藏。"
        );
    }

    private int MeasureMovementTicksAtSpeed(BattleMovementPresentation movement, float speed)
    {
        BattleAnimationTemplate.PlaybackSpeedMultiplier = speed;
        BattleBoardController controller = Board._controller;
        controller.CancelMovement();
        bool started = controller.PlayMovements(new[] { movement });
        if (!started)
            return -1;
        int ticks = 0;
        const double dt = 0.01;
        while (controller.IsMovementPlaying && ticks < 200)
        {
            controller.AdvanceMovement(dt);
            ticks++;
        }
        controller.CancelMovement();
        return ticks;
    }

    private void TestEmptyTuGapAutoFastForwardAndDeterministicHeadlessTick()
    {
        BattleAnimationTemplate.PlaybackSpeedMultiplier = 1.0f;

        // 构造纯空 TU 间隔（所有单位 action_progress = 0，TimelineRunning，无就绪单位）
        _state.PhaseKind = BattlePhaseKind.TimelineRunning;
        _state.active_unit_id = "";
        _state.ModalStateKind = BattleModalStateKind.None;
        _state.timeline.frozen = false;
        _state.timeline.ready_unit_ids.Clear();
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
        {
            if (unit == null)
                continue;
            unit.ClearPendingCast();
            unit.SetActionProgressTyped(0);
        }

        // 1) 验证确定性无头 API CommandBattleTickTyped(1) 仍精确推进 1 tick (5 TU)
        int tuBeforeHeadlessTick = _state.timeline.current_tu;
        RuntimeCommandResult singleTick = Runtime.CommandBattleTickTyped(1);
        _test.True(singleTick.Ok, "#16 CommandBattleTickTyped(1) 应正常成功。");
        _test.Eq(
            _state.timeline.current_tu - tuBeforeHeadlessTick,
            _state.timeline.tu_per_tick,
            "#16 确定性无头 CommandBattleTickTyped(1) 必须保持单次精确推进 1 个 tick (5 TU)。"
        );

        // 重置所有单位进度，测试空 TU 间隔自动快进
        _state.PhaseKind = BattlePhaseKind.TimelineRunning;
        _state.active_unit_id = "";
        _state.timeline.ready_unit_ids.Clear();
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
            unit?.SetActionProgressTyped(0);

        int tuBeforeAuto = _state.timeline.current_tu;
        bool advanced = Runtime.advance(0.15f);
        int tuAfterAuto = _state.timeline.current_tu;
        _test.True(advanced, "#16 空 TU 间隔中 advance(0.15f) 应无需等待旧 1000ms 即可推进。");
        _test.True(
            tuAfterAuto - tuBeforeAuto > _state.timeline.tu_per_tick,
            $"#16 空 TU 间隔应连续快进多个 5-TU tick（推进前={tuBeforeAuto}，推进后={tuAfterAuto}）。"
        );
        _test.True(
            tuAfterAuto - tuBeforeAuto <= 20 * _state.timeline.tu_per_tick,
            $"#16 空 TU 间隔单步快进应受安全上限约束（推进量={tuAfterAuto - tuBeforeAuto} TU）。"
        );

        // 4× 倍速下空 TU 间隔更小 delta (40ms) 也应触发推进
        _state.PhaseKind = BattlePhaseKind.TimelineRunning;
        _state.active_unit_id = "";
        _state.timeline.ready_unit_ids.Clear();
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
            unit?.SetActionProgressTyped(0);
        BattleAnimationTemplate.PlaybackSpeedMultiplier = 4.0f;
        int tuBefore4x = _state.timeline.current_tu;
        bool advanced4x = Runtime.advance(0.04f);
        _test.True(
            advanced4x && _state.timeline.current_tu > tuBefore4x,
            "#16 4× 倍速下空 TU 间隔自动推进间隔应按倍速缩短，advance(0.04f) 应立即推进。"
        );
        BattleAnimationTemplate.PlaybackSpeedMultiplier = 1.0f;
    }

    private void TestFailedBattleLoadPreservesRuntime()
    {
        GameRuntimeFacade runtime = Runtime;
        PartyState party = _session.GetPartyState();
        BattleState battle = Runtime.GetBattleState();
        Panel.EmitSignal(BattleMapPanel.SignalName.battle_load_save_requested);
        _test.True(_world.save_list_window != null, "战斗读档入口应打开存档列表。");
        _world.save_list_window.Hide();
        _world.save_list_window.EmitSignal(SaveListWindow.SignalName.save_load_requested, "missing_save");
        _test.True(ReferenceEquals(Runtime, runtime), "失败读档必须保留原运行时。");
        _test.True(ReferenceEquals(_session.GetPartyState(), party), "失败读档必须保留原队伍引用。");
        _test.True(ReferenceEquals(Runtime.GetBattleState(), battle), "失败读档必须保留原战斗。");
        _test.True(Runtime.IsBattleActive(), "失败读档后战斗仍应可继续。");
        _test.True(_session.IsBattleSaveLocked(), "失败读档不能提前释放战斗保存锁。");
    }

    private async Task TestSuccessfulBattleLoadRetiresOldRuntime()
    {
        _test.True(Runtime.TryGetLatestSaveId(out string saveId), "成功读档测试需要正式存档。");
        Vector2I savedCoord = _session.GetPlayerCoord();
        await StartActiveBattleAsync();
        Runtime.SetPlayerCoord(savedCoord + Vector2I.Right);
        WorldMapSystem previousWorld = _world;
        CurrentScene = previousWorld;
        Panel.EmitSignal(BattleMapPanel.SignalName.battle_load_save_requested);
        _world.save_list_window.Hide();
        _world.save_list_window.EmitSignal(SaveListWindow.SignalName.save_load_requested, saveId);
        _test.True(previousWorld._runtime == null, "会话发布后必须立即关闭旧运行时，不能等待场景退出再保存。");
        _test.Eq(_session.GetPlayerCoord(), savedCoord, "旧运行时关闭不能覆盖新读档的坐标。");
        _world = null;
        await _wait.UntilAsync(
            () => CurrentScene is WorldMapSystem loaded && loaded != previousWorld && loaded._runtime != null,
            600,
            "读档后的世界场景"
        );
        _world = CurrentScene as WorldMapSystem;
        _world.SetProcess(false);
        _test.Eq(Runtime.GetPlayerCoord(), savedCoord, "新世界场景必须绑定存档中的坐标。");
        _test.False(Runtime.IsBattleActive(), "读档后不应继续旧战斗。");
        _test.False(_session.IsBattleSaveLocked(), "新读档应使用自己的保存锁状态。");
    }

    private bool StartRetreatTestPresentation()
    {
        BattleUnitState ally = _state.GetUnit(_state.ally_unit_ids.First());
        Vector2I origin = ally.GetAnchorCoord();
        Vector2I destination = origin + Vector2I.Right;
        if (!_state.ContainsCell(destination))
            destination = origin + Vector2I.Left;
        return Panel.PlayMovements(new[]
        {
            new BattleMovementPresentation(
                ally.unit_id,
                new[] { origin, destination },
                new[] { BattleFacing.East, BattleFacing.East },
                new[] { false, false }
            ),
        });
    }

    private void TestBufferedRetreatDoesNotCrossBattleIdentity()
    {
        _world.RenderFromRuntime(false);
        _test.True(StartRetreatTestPresentation(), "过期撤退测试应启动真实演出。");
        WorldMapView view = _world.world_map_view;
        StringName battleId = _state.battle_id;
        try
        {
            // Delay the complete board/HUD publication to exercise the pending-input lifetime.
            _world.world_map_view = null;
            Panel.EmitSignal(BattleMapPanel.SignalName.battle_retreat_requested);
            _test.True(Panel.IsPresentationBusy, "快照未发布时必须保留表现屏障。");
            _test.True(Runtime.IsBattleActive(), "快照未发布前不能越过屏障执行撤退。");
            _state.battle_id = "replacement_battle";
            _world.world_map_view = view;
            _world.RenderFromRuntime(false);
            _test.True(Runtime.IsBattleActive(), "旧战斗的撤退不能应用到新战斗标识。");
        }
        finally
        {
            _world.world_map_view = view;
            _state.battle_id = battleId;
            _world.RenderFromRuntime(false);
        }
    }

    private async Task TestBattleRetreatResolutionReportAndLatestSaveQuery()
    {
        _test.True(
            Runtime.HasLatestSaveToLoad(),
            "#15 创建新世界进入战斗后，HasLatestSaveToLoad() 应返回 true。"
        );
        _test.True(
            Runtime.TryGetLatestSaveId(out string latestSaveId)
                && !string.IsNullOrWhiteSpace(latestSaveId),
            $"#15 TryGetLatestSaveId 应返回有效的最近存档 ID，实际={latestSaveId}"
        );

        // 确保主角存活（正常战术撤退，不应触发 Game Over）
        foreach (StringName allyId in _state.ally_unit_ids)
        {
            if (_state.TryGetUnitTyped(allyId, out BattleUnitState ally) && ally != null)
            {
                if (!ally.IsAlive() || ally.GetCurrentHp() <= 0)
                {
                    int hpMax = ally.attribute_snapshot?.GetValue("hp_max") ?? 50;
                    ally.ReviveWithHp(Math.Max(10, hpMax), Math.Max(10, hpMax));
                }
            }
        }

        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(
            () => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle() && !Panel.IsPresentationBusy,
            600,
            "撤退前完整棋盘快照"
        );
        _test.True(StartRetreatTestPresentation(), "撤退确认前应启动真实演出。");
        Panel.OpenBattleSystemMenu();
        Button retreatButton = Panel.FindChild("BattleSystemMenuRetreatButton", true, false) as Button;
        _test.True(retreatButton != null, "真实战斗菜单应存在撤退按钮。");
        retreatButton.EmitSignal(BaseButton.SignalName.Pressed);
        _test.True(Runtime.IsBattleActive(), "首次点击只确认，不应提前撤退。");
        retreatButton.EmitSignal(BaseButton.SignalName.Pressed);
        await _wait.FramesAsync(2);

        _test.False(Panel.IsPresentationBusy, "确认撤退应同步结束表现屏障。");
        _test.False(Runtime.IsBattleActive(), "#15 撤退完成后不应停留在战斗中（不得软锁）。");
        _test.False(_session.IsBattleSaveLocked(), "#15 撤退完成后应解除 battle save lock。");
        _test.False(
            Runtime.GetActiveModalKind() == RuntimeModalKind.GameOver,
            "#15 主角存活时战术撤退不应触发 GameOver。"
        );

        BattleReportSummary report = Runtime.GetLastBattleReportSummary();
        _test.False(report.IsEmpty, "#15 撤退结算后 GetLastBattleReportSummary() 应保留战报摘要。");
        _test.True(report.IsRetreat, "#15 撤退战报 IsRetreat 应为 true。");
        Panel.EmitSignal(BattleMapPanel.SignalName.battle_retreat_requested);
        _world.RenderFromRuntime(false);
        _test.True(ReferenceEquals(report, Runtime.GetLastBattleReportSummary()), "重复撤退信号不能重复结算或替换战报。");
        _test.Eq(report.OutcomeTitle, "战斗撤退", "#15 撤退战报标题应为“战斗撤退”。");
        _test.True(
            report.SummaryText.Contains("战斗撤退") && report.SummaryText.Contains("耗时"),
            $"#15 撤退战报 SummaryText 应包含中文摘要，实际={report.SummaryText}"
        );
        _test.True(
            Runtime.HasLatestSaveToLoad(),
            "#15 撤退结算后仍应可查询最近存档。"
        );
    }
}
