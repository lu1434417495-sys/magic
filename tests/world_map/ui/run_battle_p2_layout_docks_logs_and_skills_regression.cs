using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_p2_layout_docks_logs_and_skills_regression : LifecycleTestSceneTree
{
    private const string BATTLE_MAP_PANEL_SCENE_PATH = "res://scenes/ui/battle_map_panel.tscn";
    private const string RUNTIME_LOG_DOCK_SCENE_PATH = "res://scenes/ui/runtime_log_dock.tscn";

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        Vector2I originalRootSize = Root.Size;
        try
        {
            await TestBattleLogProjectionAndRuntimeLogDock();
            await TestBattleMapPanelLayoutDocksAndOverlays();
            await TestSkillCategoryTabsSemanticAccentsAndSharedTooltip();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            BattleSkillSlotButton.CloseActiveTooltipForViewport(Root);
            Root.Size = originalRootSize;
            RequestTestExit(
                _test.Finish("Battle P2 layout, docks, logs, and skills regression")
            );
        }
    }

    private async Task TestBattleLogProjectionAndRuntimeLogDock()
    {
        BattleUnitState ally = BattleTestFixture.BuildUnit("p2_log_ally", "player", new Vector2I(1, 1));
        ally.display_name = "友方战士";
        BattleUnitState hiddenEnemy = BattleTestFixture.BuildUnit(
            "p2_log_concealed",
            "enemy",
            new Vector2I(6, 1)
        );
        hiddenEnemy.display_name = "隐影刺客";

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "p2_log_overhaul",
            new Vector2I(8, 5),
            new[] { ally },
            new[] { hiddenEnemy }
        );
        BattleState state = fixture.State;
        state.PhaseKind = BattlePhaseKind.UnitActing;
        using var grid = new BattleGridService();
        var concealment = new BattleConcealmentService(state, grid, () => 20);
        concealment.GrantInvisibility(fixture.Enemies[0], "veil", 60);

        state.AppendLogEntry("AI[aggro/chase/attack] reason=debug_ai_line");
        state.AppendLogEntry("  AI[support/heal/wait] leading_space_debug");
        state.AppendLogEntry("隐影刺客 移动了 2 格。");
        state.AppendLogEntry("[TU 120] 友方战士 对 目标 造成 18 点伤害（暴击）。");
        state.AppendLogEntry("友方战士 获得状态 护盾术，恢复 12 点生命。");
        state.AppendLogEntry("轮到 友方战士 行动。");
        state.AppendLogEntry("战斗开始：遭遇巡逻队。");

        IReadOnlyList<string> projectedLines = BattleObservedLogProjection.Build(state);
        _test.Eq(projectedLines.Count, 4, "#21 Build 应剥离 AI[...] 调试行并保持未观察单位抑制。");
        _test.False(
            projectedLines.Any(line => line.Contains("AI[", StringComparison.Ordinal)),
            "#21 玩家战斗日志投影不得包含 AI[...] 调试行。"
        );
        _test.False(
            projectedLines.Any(line => line.Contains("隐影刺客", StringComparison.Ordinal)),
            "#21 玩家战斗日志投影不得泄漏隐形/未观察单位。"
        );

        IReadOnlyList<BattleObservedLogEntry> categorized =
            BattleObservedLogProjection.BuildCategorizedEntries(state);
        _test.Eq(categorized.Count, 4, "#21 BuildCategorizedEntries 应与 Build 过滤结果一致。");
        _test.Eq(categorized[0].Category, BattleLogCategory.Damage, "#21 暴击伤害行应归类为 Damage。");
        _test.Eq(categorized[0].TuPrefix, "[TU 120]", "#21 应正确提取 TU 前缀。");
        _test.Eq(
            categorized[0].Text,
            "友方战士 对 目标 造成 18 点伤害（暴击）。",
            "#21 去除 TU 前缀后的正文应完整保留。"
        );
        _test.Eq(categorized[1].Category, BattleLogCategory.Status, "#21 状态/护盾/恢复行应归类为 Status。");
        _test.Eq(categorized[2].Category, BattleLogCategory.Action, "#21 轮到行动行应归类为 Action。");
        _test.Eq(categorized[3].Category, BattleLogCategory.System, "#21 战斗开始行应归类为 System。");

        RuntimeLogDock dock = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(RUNTIME_LOG_DOCK_SCENE_PATH)
            .Instantiate<RuntimeLogDock>();
        Root.AddChild(dock);
        dock.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        dock.Size = new Vector2(360.0f, 220.0f);
        await ProcessFrames(2);

        try
        {
            _test.Eq(
                dock.meta_label.MouseFilter,
                Control.MouseFilterEnum.Pass,
                "#21 RuntimeLogDock.meta_label 必须保持 MouseFilter=Pass 以承载 Tooltip。"
            );
            _test.True(dock.log_output.BbcodeEnabled, "#21 log_output 必须启用 BBCode 渲染。");

            // World mode expanded: battle filter bar stays hidden.
            dock.collapse_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ProcessFrames(1);
            _test.False(dock.IsCollapsed(), "展开世界日志后应处于非折叠状态。");
            _test.True(
                dock.filter_bar != null && !dock.filter_bar.Visible,
                "#21 非战斗模式下分类筛选栏必须隐藏。"
            );

            // Switch to battle logs: collapsed by default, filter bar hidden until expanded.
            dock.ShowBattleLogs(state);
            await ProcessFrames(2);
            _test.True(dock.IsCollapsed(), "进入战斗日志默认折叠为紧凑入口。");
            _test.False(dock.filter_bar.Visible, "#21 折叠态下战斗筛选栏必须隐藏。");
            _test.True(
                Mathf.IsEqualApprox(dock.GetResponsivePanelWidth(1280.0f), 72.0f),
                $"#17 战斗折叠态响应宽度应为 72，actual={dock.GetResponsivePanelWidth(1280.0f)}"
            );

            // Expand battle logs.
            dock.collapse_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ProcessFrames(2);
            _test.False(dock.IsCollapsed(), "点击展开后应展示完整战斗日志。");
            _test.True(dock.filter_bar.Visible, "#21 战斗展开态应显示分类筛选栏。");

            float width1280 = dock.GetResponsivePanelWidth(1280.0f);
            float width1920 = dock.GetResponsivePanelWidth(1920.0f);
            _test.True(
                width1280 >= 260.0f && width1280 <= 360.0f,
                $"#17 1280px 下战斗展开宽度应在 [260, 360]，actual={width1280}"
            );
            _test.True(
                width1920 <= 412.0f && width1920 >= 400.0f,
                $"#17 1920px 下战斗展开宽度应封顶 412，actual={width1920}"
            );

            // BBCode formatting & escaping parity.
            _test.True(
                dock.LastRenderedBbcode.Contains("[color=", StringComparison.Ordinal),
                "#21 战斗日志应输出带色彩标签的 BBCode 富文本。"
            );
            string parsedAll = dock.log_output.GetParsedText();
            _test.True(
                parsedAll.Contains("[TU 120] 友方战士 对 目标 造成 18 点伤害（暴击）。", StringComparison.Ordinal),
                $"#21 含方括号的 TU 前缀经 BBCode 转义后应完整还原显示，actual={parsedAll}"
            );
            _test.False(
                parsedAll.Contains("AI[", StringComparison.Ordinal)
                    || parsedAll.Contains("隐影刺客", StringComparison.Ordinal),
                "#21 日志正文不得出现 AI[...] 或未观察单位。"
            );

            // Clean player-facing Chinese tooltip on meta_label.
            string battleTooltip = dock.meta_label.TooltipText ?? "";
            _test.True(
                !string.IsNullOrWhiteSpace(battleTooltip)
                    && battleTooltip.Contains("4 条", StringComparison.Ordinal),
                $"#21 战斗日志元信息提示应为中文且包含可见条数，actual={battleTooltip}"
            );
            _test.False(
                battleTooltip.Contains("battle_id=", StringComparison.Ordinal)
                    || battleTooltip.Contains("log_entries=", StringComparison.Ordinal),
                $"#21 战斗日志元信息提示不得暴露内部 battle_id=/log_entries= 字段，actual={battleTooltip}"
            );

            // Filter bar mouse filter + category filtering accuracy.
            foreach (Button filterButton in new[]
            {
                dock.filter_all_button,
                dock.filter_damage_button,
                dock.filter_status_button,
                dock.filter_action_button,
            })
            {
                _test.True(filterButton != null, "#21 筛选栏应包含全部/伤害/状态/行动四个按钮。");
                if (filterButton != null)
                {
                    _test.Eq(
                        filterButton.MouseFilter,
                        Control.MouseFilterEnum.Stop,
                        $"#21 筛选按钮 {filterButton.Name} 应设置 MouseFilter=Stop。"
                    );
                }
            }

            dock.filter_damage_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ProcessFrames(1);
            string damageText = dock.log_output.GetParsedText();
            _test.True(
                damageText.Contains("造成 18 点伤害", StringComparison.Ordinal)
                    && !damageText.Contains("护盾术", StringComparison.Ordinal)
                    && !damageText.Contains("轮到 友方战士 行动", StringComparison.Ordinal),
                $"#21 伤害筛选应仅显示伤害条目，actual={damageText}"
            );

            dock.filter_status_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ProcessFrames(1);
            string statusText = dock.log_output.GetParsedText();
            _test.True(
                statusText.Contains("护盾术", StringComparison.Ordinal)
                    && !statusText.Contains("造成 18 点伤害", StringComparison.Ordinal),
                $"#21 状态筛选应仅显示状态/恢复条目，actual={statusText}"
            );

            dock.filter_action_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ProcessFrames(1);
            string actionText = dock.log_output.GetParsedText();
            _test.True(
                actionText.Contains("轮到 友方战士 行动", StringComparison.Ordinal)
                    && !actionText.Contains("护盾术", StringComparison.Ordinal),
                $"#21 行动筛选应仅显示行动条目，actual={actionText}"
            );

            dock.filter_all_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ProcessFrames(1);
            _test.True(
                dock.log_output.GetParsedText().Contains("战斗开始：遭遇巡逻队。", StringComparison.Ordinal),
                "#21 切回全部后应恢复全部可见战斗日志。"
            );

            // Background-only opacity cycling (Modulate.A stays 1.0f while StyleBox alpha drops).
            var panelStyle = dock.GetThemeStylebox("panel") as StyleBoxFlat;
            _test.True(panelStyle != null, "#21 面板应挂载 StyleBoxFlat 背景样式。");
            float alpha100 = panelStyle?.BgColor.A ?? 0.0f;
            _test.True(Mathf.IsEqualApprox(dock.Modulate.A, 1.0f), "#21 100% 档 Modulate.A 应保持 1.0。");

            dock.opacity_button.EmitSignal(BaseButton.SignalName.Pressed);
            float alpha60 = (dock.GetThemeStylebox("panel") as StyleBoxFlat)?.BgColor.A ?? 0.0f;
            _test.Eq(dock.opacity_button.Text, "60%", "#21 第一次点击透明度按钮应切至 60%。");
            _test.True(Mathf.IsEqualApprox(dock.Modulate.A, 1.0f), "#21 60% 档不得衰减 Modulate.A。");
            _test.True(alpha60 < alpha100, $"#21 60% 档应降低背景 StyleBox alpha，100%={alpha100}, 60%={alpha60}");

            dock.opacity_button.EmitSignal(BaseButton.SignalName.Pressed);
            float alpha20 = (dock.GetThemeStylebox("panel") as StyleBoxFlat)?.BgColor.A ?? 0.0f;
            _test.Eq(dock.opacity_button.Text, "20%", "#21 第二次点击透明度按钮应切至 20%。");
            _test.True(Mathf.IsEqualApprox(dock.Modulate.A, 1.0f), "#21 20% 档不得衰减 Modulate.A，保证文字清晰。");
            _test.True(alpha20 < alpha60 && alpha20 > 0.0f, $"#21 20% 档背景 alpha 应低于 60% 且 >0，60%={alpha60}, 20%={alpha20}");

            // Sticky-bottom auto-scroll + JumpToBottomButton.
            for (int index = 0; index < 36; index++)
                state.AppendLogEntry($"[TU {130 + index}] 友方战士 对 目标 造成 {10 + index} 点伤害。");
            dock.ShowBattleLogs(state);
            await ProcessFrames(3);

            VScrollBar vbar = dock.log_output.GetVScrollBar();
            _test.True(vbar != null, "#21 RichTextLabel 应提供垂直滚动条。");
            double maxScrollBefore = Math.Max(vbar.MaxValue - vbar.Page, vbar.MinValue);
            _test.True(maxScrollBefore > 40.0, $"#21 40 条日志在 220px 高度下应可滚动，maxScroll={maxScrollBefore}");
            _test.True(
                vbar.Value >= maxScrollBefore - 24.0,
                $"#21 初始跟随底部时应自动滚至末尾，value={vbar.Value}, maxScroll={maxScrollBefore}"
            );
            _test.False(
                dock.jump_to_bottom_button.Visible,
                "#21 处于底部跟随时回到底部按钮应隐藏。"
            );

            // User scrolls up to read history -> new log entries must NOT yank scroll back down.
            vbar.Value = 0.0;
            await ProcessFrames(2);
            _test.True(
                dock.jump_to_bottom_button.Visible,
                "#21 向上滚动阅读历史时应显示回到底部入口按钮。"
            );

            state.AppendLogEntry("[TU 200] 友方战士 对 目标 造成 99 点伤害（暴击）。");
            dock.ShowBattleLogs(state);
            await ProcessFrames(3);
            double maxScrollAfter = Math.Max(vbar.MaxValue - vbar.Page, vbar.MinValue);
            _test.True(
                vbar.Value < maxScrollAfter - 24.0,
                $"#21 阅读历史时新增日志不得强行拉回底部，value={vbar.Value}, maxScroll={maxScrollAfter}"
            );
            _test.True(
                dock.jump_to_bottom_button.Visible
                    && dock.jump_to_bottom_button.Text.Contains("新日志", StringComparison.Ordinal),
                $"#21 阅读历史期间收到新日志应显示“↓ 新日志”提示，visible={dock.jump_to_bottom_button.Visible}, text={dock.jump_to_bottom_button.Text}"
            );

            // Clicking JumpToBottomButton jumps to bottom and resumes auto-follow.
            dock.jump_to_bottom_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ProcessFrames(2);
            double maxScrollFinal = Math.Max(vbar.MaxValue - vbar.Page, vbar.MinValue);
            _test.True(
                vbar.Value >= maxScrollFinal - 24.0,
                $"#21 点击“↓ 新日志”后应立即跳回底部，value={vbar.Value}, maxScroll={maxScrollFinal}"
            );
            _test.False(
                dock.jump_to_bottom_button.Visible,
                "#21 跳回底部恢复跟随模式后按钮应隐藏。"
            );
        }
        finally
        {
            dock.QueueFree();
            await ProcessFrames(2);
        }
    }

    private async Task TestBattleMapPanelLayoutDocksAndOverlays()
    {
        Root.Size = new Vector2I(1280, 720);
        await ProcessFrames(2);

        BattleUnitState ally = BattleTestFixture.BuildUnit("p2_layout_ally", "player", new Vector2I(1, 2));
        ally.display_name = "测试先锋";
        BattleUnitState enemy = BattleTestFixture.BuildUnit("p2_layout_enemy", "enemy", new Vector2I(6, 0));
        enemy.display_name = "高地斥候";

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "p2_layout_battle",
            new Vector2I(8, 5),
            new[] { ally },
            new[] { enemy }
        );
        fixture.State.RestoreObjectiveState(new BattleEliminationObjectiveRuntimeState(), null);
        fixture.State.active_unit_id = fixture.Allies[0].unit_id;
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;

        BattleMapPanel panel = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(BATTLE_MAP_PANEL_SCENE_PATH)
            .Instantiate<BattleMapPanel>();
        Root.AddChild(panel);
        panel.Visible = true;
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        await ProcessFrames(2);

        try
        {
            var objectiveProgress = new BattleHudObjectiveProgressSnapshot(
                BattleObjectiveProgressSnapshot.Capture(fixture.State)
            );
            BattleHudSkillSlotSnapshot[] wideSlots = Enumerable.Range(0, 12)
                .Select(index => BuildSyntheticSlot(
                    index,
                    $"wide_skill_{index}",
                    $"技能{index + 1}",
                    $"技{index + 1}",
                    index < 4 ? BattleHudSkillCategory.Weapon : BattleHudSkillCategory.Profession
                ))
                .ToArray();

            BattleHudSnapshot baseSnapshot = BuildHudSnapshot(
                skillSlots: wideSlots,
                objectiveProgress: objectiveProgress,
                recentBattleLogLines: new[]
                {
                    "测试先锋 施放 火焰箭。",
                    "测试先锋 对 高地斥候 造成 14 点伤害。",
                },
                hintText: "点选技能或移动；Enter 结束行动"
            );
            panel._apply_snapshot(baseSnapshot);
            await ProcessFrames(3);

            // #18: TopBar RightCell clean (no ResolveBattleButton or SearchButton).
            Control rightCell = panel.mode_chip.GetParent() as Control;
            _test.True(rightCell != null, "#18 TopBar 应包含 ModeChip 所在的 RightCell。");
            if (rightCell != null)
            {
                _test.True(
                    rightCell.FindChild("ResolveBattleButton", true, false) == null,
                    "#18 TopBar RightCell 不得再放置 ResolveBattleButton。"
                );
                _test.True(
                    rightCell.FindChild("SearchButton", true, false) == null,
                    "#18 TopBar RightCell 不得再放置 SearchButton。"
                );
            }

            // #18: RightActionDock in BottomBand holds resolve_button + TacticalActionStrip.
            HBoxContainer bottomBand = panel.bottom_panel.GetNodeOrNull<HBoxContainer>("BottomBand");
            _test.True(
                panel.right_action_dock != null && panel.right_action_dock.GetParent() == bottomBand,
                "#18 BottomBand 应包含 RightActionDock。"
            );
            _test.True(
                panel.resolve_button != null
                    && panel.right_action_dock != null
                    && panel.right_action_dock.IsAncestorOf(panel.resolve_button),
                "#18 resolve_button 应归位至 RightActionDock。"
            );
            HFlowContainer tacticalStrip = panel.GetNodeOrNull<HFlowContainer>("%TacticalActionStrip");
            _test.True(
                tacticalStrip != null
                    && panel.right_action_dock != null
                    && panel.right_action_dock.IsAncestorOf(tacticalStrip),
                "#18 RightActionDock 应托管 TacticalActionStrip。"
            );
            _test.True(
                tacticalStrip?.FindChild("SearchButton", true, false) != null,
                "#18 SearchButton 应挂载在 TacticalActionStrip 内。"
            );

            // #18: ObjectiveStatusLabel has visible capsule StyleBox backdrop.
            _test.True(panel.objective_status_label.Visible, "#18 有效战斗目标应显示 ObjectiveStatusLabel。");
            var objectiveStyle = panel.objective_status_label.GetThemeStylebox("normal") as StyleBoxFlat;
            _test.True(
                objectiveStyle != null && objectiveStyle.BgColor.A > 0.5f,
                $"#18 ObjectiveStatusLabel 应有高对比度暗底 StyleBox，alpha={objectiveStyle?.BgColor.A}"
            );

            // #19: CastModifierStrip auto-shows/hides with active equipment modifiers.
            HFlowContainer castModifierStrip = panel.GetNodeOrNull<HFlowContainer>("%CastModifierStrip");
            _test.True(castModifierStrip != null, "#19 SkillPanel 应提供数据驱动的 CastModifierStrip。");
            _test.False(
                castModifierStrip?.Visible ?? true,
                "#19 无激活装备修正时 CastModifierStrip 应自动隐藏。"
            );
            var activeRangedSelection = new BattleEquipmentRangedAugmentSelectionSnapshot(
                new BattleEquipmentRangedAugmentOptionSnapshot
                {
                    ModifierId = "p2_test_moon_hunt",
                    Available = true,
                    RemainingUses = 2,
                    MainDirectDamageMultiplierPercent = 120,
                    ScatterRadius = 2,
                    AdditionalTargetLimit = 2,
                },
                BattleEquipmentRangedAugmentMode.Focus,
                "",
                "",
                Array.Empty<StringName>(),
                GameRuntimeBattleSelectionStage.Target
            );
            panel.ApplyEquipmentRangedAugmentSelectionForTest(activeRangedSelection);
            await ProcessFrames(2);
            _test.True(
                castModifierStrip?.Visible ?? false,
                "#19 激活装备远程增幅后 CastModifierStrip 应自动显现。"
            );
            panel.ApplyEquipmentRangedAugmentSelectionForTest(
                BattleEquipmentRangedAugmentSelectionSnapshot.Empty
            );
            await ProcessFrames(2);
            _test.False(
                castModifierStrip?.Visible ?? true,
                "#19 清空装备修正后 CastModifierStrip 应自动隐藏。"
            );

            // #17 / #19: BottomPanel width shrinks when SetLogDockRightInset(360, true) is applied.
            // #21: MiniBattleFeedPanel visible when !isExpanded, hidden when isExpanded.
            PanelContainer miniFeedPanel =
                panel.GetNodeOrNull<PanelContainer>("HudRoot/MiniBattleFeedPanel");
            _test.True(miniFeedPanel != null, "#21 HudRoot 应包含 MiniBattleFeedPanel 速览战报面板。");
            _test.True(
                miniFeedPanel?.Visible ?? false,
                "#21 日志面板折叠（!isExpanded）且有最近战报时 MiniBattleFeedPanel 应可见。"
            );

            float bottomWidthNoInset = panel.bottom_panel.Size.X;
            panel.SetLogDockRightInset(360.0f, true);
            await ProcessFrames(2);
            float bottomWidthWithInset = panel.bottom_panel.Size.X;
            _test.True(
                bottomWidthWithInset < bottomWidthNoInset,
                $"#17/#19 SetLogDockRightInset(360, true) 应收缩 BottomPanel 宽度，before={bottomWidthNoInset}, after={bottomWidthWithInset}"
            );
            _test.True(
                panel.bottom_panel.OffsetRight <= 1280.0f - 360.0f + 1.0f,
                $"#17 BottomPanel 右边缘应避让 360px 日志停靠区，offsetRight={panel.bottom_panel.OffsetRight}"
            );
            _test.False(
                miniFeedPanel?.Visible ?? true,
                "#21 展开完整日志面板（isExpanded=true）时 MiniBattleFeedPanel 应自动隐藏。"
            );

            // #17: Hover overlay clamps below GetTopBarBottomY() and left of _log_dock_right_inset.
            using var topRightMotion = new InputEventMouseMotion
            {
                Position = new Vector2(1240.0f, 10.0f),
            };
            panel.map_viewport_container.EmitSignal(Control.SignalName.GuiInput, topRightMotion);
            panel.UpdateHoverPreview(
                fixture.State,
                fixture.Enemies[0].GetAnchorCoord(),
                Array.Empty<Vector2I>(),
                "",
                ""
            );
            await ProcessFrames(2);
            _test.True(panel.hover_overlay.Visible, "#17 悬停敌方单位应显示 hover_overlay。");
            float topBarBottom = panel.GetTopBarBottomY();
            _test.True(
                panel.hover_overlay.Position.Y >= topBarBottom + 7.5f,
                $"#17 hover_overlay 顶部应被钳制在 TopBar 下方，overlayY={panel.hover_overlay.Position.Y}, topBarBottom={topBarBottom}"
            );
            _test.True(
                panel.hover_overlay.Position.X + panel.hover_overlay.Size.X <= 1280.0f - 360.0f,
                $"#17 hover_overlay 右缘应避让 360px 日志区，overlayRight={panel.hover_overlay.Position.X + panel.hover_overlay.Size.X}"
            );
            panel.ClearHoverPreview();

            // Reset inset -> MiniBattleFeedPanel reappears.
            panel.SetLogDockRightInset(0.0f, false);
            await ProcessFrames(2);
            _test.True(
                miniFeedPanel?.Visible ?? false,
                "#21 收起完整日志面板后 MiniBattleFeedPanel 应恢复可见。"
            );

            // #19: HintLabel keeps min width >= 460 even when skill_panel is hidden (ChoosingFacing) and has backdrop style.
            BattleHudSnapshot facingSnapshot = BuildHudSnapshot(
                skillSlots: wideSlots,
                objectiveProgress: objectiveProgress,
                commandDock: new BattleHudCommandDockSnapshot(
                    ResolveEnabled: true,
                    ClearSkillEnabled: true,
                    PrevVariantEnabled: false,
                    NextVariantEnabled: false,
                    ChoosingFacing: true,
                    Facing: BattleFacing.East,
                    FacingUnitId: fixture.Allies[0].unit_id,
                    FacingCoord: fixture.Allies[0].GetAnchorCoord()
                ),
                hintText: "方向键或点击选择朝向，Enter 确认"
            );
            panel._apply_snapshot(facingSnapshot);
            await ProcessFrames(2);
            ScrollContainer facingSkillScroll = panel.GetNodeOrNull<ScrollContainer>("%SkillScroll");
            _test.False(
                facingSkillScroll?.Visible == true,
                "#19 ChoosingFacing 阶段应隐藏技能滚动网格。"
            );
            _test.True(panel.hint_label.Visible, "#19 ChoosingFacing 阶段 HintLabel 应保持可见。");
            _test.True(
                panel.hint_label.Size.X >= 460.0f,
                $"#19 ChoosingFacing 阶段 HintLabel 仍应保持 >= 460px 独立宽度，actual={panel.hint_label.Size.X}"
            );
            var hintStyle = panel.hint_label.GetThemeStylebox("normal") as StyleBoxFlat;
            _test.True(
                hintStyle != null && hintStyle.BgColor.A > 0.5f,
                $"#19 HintLabel 应配置暗底胶囊 StyleBox 背景，alpha={hintStyle?.BgColor.A}"
            );

            // Also verify HintLabel stays >= 460px when SkillPanel is completely hidden (empty skill slots).
            BattleHudSnapshot noSkillSnapshot = BuildHudSnapshot(
                skillSlots: Array.Empty<BattleHudSkillSlotSnapshot>(),
                objectiveProgress: objectiveProgress,
                hintText: "没有可用技能，请移动或结束行动。"
            );
            panel._apply_snapshot(noSkillSnapshot);
            await ProcessFrames(2);
            _test.False(panel.skill_panel.Visible, "#19 空技能集时 SkillPanel 应隐藏。");
            _test.True(
                panel.hint_label.Size.X >= 460.0f,
                $"#19 技能面板隐藏时 HintLabel 仍应保持 >= 460px 独立宽度，actual={panel.hint_label.Size.X}"
            );
        }
        finally
        {
            panel.QueueFree();
            await ProcessFrames(2);
        }
    }

    private async Task TestSkillCategoryTabsSemanticAccentsAndSharedTooltip()
    {
        Root.Size = new Vector2I(1280, 720);
        await ProcessFrames(2);

        // #22: Semantic non-hash accent colors from BattleHudSkillMatrixProjector.
        SkillDefinition damageA = BuildSyntheticSkillDefinition(
            "p2_sem_damage_alpha",
            "烈焰斩",
            "damage"
        );
        SkillDefinition damageB = BuildSyntheticSkillDefinition(
            "p2_sem_damage_zeta_completely_different_id",
            "寒冰刺",
            "damage"
        );
        SkillDefinition healSkill = BuildSyntheticSkillDefinition(
            "p2_sem_heal_light",
            "圣光愈合",
            "heal"
        );
        SkillDefinition statusSkill = BuildSyntheticSkillDefinition(
            "p2_sem_control_bind",
            "寒冰束缚",
            "apply_status"
        );

        Color colorDamageA = BattleHudSkillMatrixProjector.BuildSemanticSkillAccentColor(
            BattleHudSkillCategory.Profession,
            damageA,
            1
        );
        Color colorDamageB = BattleHudSkillMatrixProjector.BuildSemanticSkillAccentColor(
            BattleHudSkillCategory.Profession,
            damageB,
            1
        );
        Color colorHeal = BattleHudSkillMatrixProjector.BuildSemanticSkillAccentColor(
            BattleHudSkillCategory.Profession,
            healSkill,
            1
        );
        Color colorStatus = BattleHudSkillMatrixProjector.BuildSemanticSkillAccentColor(
            BattleHudSkillCategory.Profession,
            statusSkill,
            1
        );
        Color colorTemp = BattleHudSkillMatrixProjector.BuildSemanticSkillAccentColor(
            BattleHudSkillCategory.Temporary,
            damageA,
            1
        );
        Color colorEquip = BattleHudSkillMatrixProjector.BuildSemanticSkillAccentColor(
            BattleHudSkillCategory.Equipment,
            damageA,
            1
        );

        _test.Eq(
            colorDamageA,
            colorDamageB,
            "#22 不同 ID 的同类伤害职业技能应映射同一语义色而非哈希随机色。"
        );
        _test.True(
            colorHeal != colorDamageA && colorStatus != colorDamageA && colorStatus != colorHeal,
            "#22 伤害、治疗、控制状态技能应具备可区分的语义强调色。"
        );
        _test.True(
            colorTemp != colorDamageA && colorEquip != colorDamageA,
            "#22 临时技能与装备技能应使用各自的分类语义强调色。"
        );

        // #22: Unified SkillCategoryTabs without 20-item paging + programmatic auto-switch.
        BattleMapPanel panel = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(BATTLE_MAP_PANEL_SCENE_PATH)
            .Instantiate<BattleMapPanel>();
        Root.AddChild(panel);
        panel.Visible = true;
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        await ProcessFrames(2);

        try
        {
            var multiCategorySlots = new List<BattleHudSkillSlotSnapshot>();
            for (int index = 0; index < 24; index++)
            {
                BattleHudSkillCategory category = index switch
                {
                    < 4 => BattleHudSkillCategory.Weapon,
                    < 18 => BattleHudSkillCategory.Profession,
                    < 21 => BattleHudSkillCategory.Equipment,
                    _ => BattleHudSkillCategory.Temporary,
                };
                multiCategorySlots.Add(
                    BuildSyntheticSlot(
                        index,
                        $"p2_skill_{index}",
                        $"测试技能{index + 1}",
                        $"技{index + 1}",
                        category
                    )
                );
            }

            panel._apply_snapshot(BuildHudSnapshot(skillSlots: multiCategorySlots));
            await ProcessFrames(2);

            _test.True(
                panel.skill_panel.FindChild("SkillPageControls", true, false) == null,
                "#22 不得再存在旧 20 格分页控件 SkillPageControls。"
            );
            HBoxContainer tabs = panel.skill_panel.FindChild("SkillCategoryTabs", true, false) as HBoxContainer;
            _test.True(tabs != null && tabs.Visible, "#22 多分类技能应显示 SkillCategoryTabs。");
            _test.Eq(panel.skill_grid.GetChildCount(), 24, "#22 “全部”标签下 24 个技能应全部落在单滚动网格中，不再 20 格分页。");

            Button weaponTab = tabs?.GetNodeOrNull<Button>("SkillCategoryTab_Weapon");
            Button tempTab = tabs?.GetNodeOrNull<Button>("SkillCategoryTab_Temporary");
            Button allTab = tabs?.GetNodeOrNull<Button>("SkillCategoryTab_All");
            _test.True(
                allTab != null && weaponTab != null && tempTab != null,
                "#22 分类标签栏应为非空分类生成对应标签按钮。"
            );

            weaponTab?.EmitSignal(BaseButton.SignalName.Pressed);
            await ProcessFrames(1);
            _test.Eq(panel.skill_grid.GetChildCount(), 4, "#22 切换至“武器”分类后应仅显示 4 个武器技能。");

            // Programmatic selection of a Temporary slot (index 22) auto-switches back to All.
            var selectedSlots = multiCategorySlots
                .Select(slot => BuildSyntheticSlot(
                    slot.Index,
                    slot.SkillId,
                    slot.DisplayName,
                    slot.ShortName,
                    slot.SkillCategory,
                    isSelected: slot.Index == 22
                ))
                .ToList();
            panel._apply_snapshot(BuildHudSnapshot(skillSlots: selectedSlots));
            await ProcessFrames(2);
            _test.Eq(
                panel.skill_grid.GetChildCount(),
                24,
                "#22 程序选中当前过滤外分类的技能时应自动切回“全部”使选中槽可见。"
            );
            Button allTabAfterSwitch = tabs?.GetNodeOrNull<Button>("SkillCategoryTab_All");
            _test.True(
                allTabAfterSwitch?.ButtonPressed == true,
                "#22 自动切回全部后“全部”标签按钮应处于选中态。"
            );

            // Single-category skill set hides SkillCategoryTabs automatically.
            var singleCategorySlots = Enumerable.Range(0, 6)
                .Select(index => BuildSyntheticSlot(
                    index,
                    $"p2_single_{index}",
                    $"职业技{index + 1}",
                    $"职{index + 1}",
                    BattleHudSkillCategory.Profession
                ))
                .ToArray();
            panel._apply_snapshot(BuildHudSnapshot(skillSlots: singleCategorySlots));
            await ProcessFrames(2);
            _test.False(
                tabs?.Visible ?? true,
                "#22 所有技能仅归属单一分类时应自动隐藏 SkillCategoryTabs。"
            );
        }
        finally
        {
            panel.QueueFree();
            await ProcessFrames(2);
        }

        // #22: Single shared adaptive tooltip on BattleSkillSlotButton.
        var tooltipHost = new Control
        {
            Name = "P2TooltipHost",
            Size = new Vector2(1280.0f, 720.0f),
        };
        Root.AddChild(tooltipHost);
        try
        {
            var shortSlotSnapshot = BuildSyntheticSlot(
                0,
                "p2_tip_short",
                "疾风刺",
                "疾刺",
                BattleHudSkillCategory.Weapon,
                tooltipBody: "造成 1D6 穿刺伤害。"
            );
            string longBody = string.Join(
                "\n",
                Enumerable.Range(1, 18).Select(line =>
                    $"第 {line} 段效果说明：对目标区域内的所有敌方单位施加寒霜烙印，并在结算阶段根据距离与高度差触发额外元素连锁伤害。"
                )
            );
            var longSlotSnapshot = BuildSyntheticSlot(
                1,
                "p2_tip_long",
                "极寒终焉咏唱",
                "终焉",
                BattleHudSkillCategory.Profession,
                tooltipBody: longBody
            );

            var slotA = new BattleSkillSlotButton
            {
                Name = "SlotA",
                Position = new Vector2(200.0f, 620.0f),
                Size = new Vector2(56.0f, 56.0f),
            };
            var slotB = new BattleSkillSlotButton
            {
                Name = "SlotB",
                Position = new Vector2(270.0f, 620.0f),
                Size = new Vector2(56.0f, 56.0f),
            };
            tooltipHost.AddChild(slotA);
            tooltipHost.AddChild(slotB);
            slotA.SetSnapshot(shortSlotSnapshot);
            slotB.SetSnapshot(longSlotSnapshot);
            await ProcessFrames(2);

            OpenTooltipSynchronously(slotA);
            await ProcessFrames(1);
            BattleSkillTooltipPanel tipA = slotA.FindChild("BattleSkillTooltip", true, false) as BattleSkillTooltipPanel;
            _test.True(tipA != null && tipA.Visible, "#22 悬停 SlotA 应打开自适应技能详情卡。");
            float heightA = tipA?.Size.Y ?? 0.0f;
            float widthA = tipA?.Size.X ?? 0.0f;
            _test.True(
                widthA >= 340.0f && widthA <= 440.0f,
                $"#22 技能详情卡宽度应在响应式区间 [340, 440]，actual={widthA}"
            );
            _test.True(
                heightA >= 220.0f && heightA <= 520.0f,
                $"#22 短技能详情卡高度应在 [220, 520]，actual={heightA}"
            );

            // Opening SlotB immediately closes SlotA's tooltip (single shared tooltip owner).
            OpenTooltipSynchronously(slotB);
            await ProcessFrames(2);
            BattleSkillTooltipPanel tipB = slotB.FindChild("BattleSkillTooltip", true, false) as BattleSkillTooltipPanel;
            _test.True(tipB != null && tipB.Visible, "#22 悬停 SlotB 应打开 SlotB 的技能详情卡。");
            CanvasLayer layerA = slotA.GetNodeOrNull<CanvasLayer>("SkillTooltipLayer");
            _test.True(
                layerA == null || !layerA.Visible || layerA.IsQueuedForDeletion(),
                "#22 单一共享 Tooltip：打开 SlotB 时必须立即关闭 SlotA 的 Tooltip。"
            );
            float heightB = tipB?.Size.Y ?? 0.0f;
            _test.True(
                heightB <= 520.0f && heightB > heightA,
                $"#22 长文本技能详情卡应自适应增高且不超过 520px 上限，shortH={heightA}, longH={heightB}"
            );
        }
        finally
        {
            BattleSkillSlotButton.CloseActiveTooltipForViewport(Root);
            tooltipHost.QueueFree();
            await ProcessFrames(2);
        }
    }

    private static void OpenTooltipSynchronously(BattleSkillSlotButton slot)
    {
        slot.EmitSignal(Control.SignalName.MouseEntered);
        Timer showTimer = slot.GetChildren().OfType<Timer>().FirstOrDefault();
        showTimer?.Stop();
        showTimer?.EmitSignal(Timer.SignalName.Timeout);
    }

    private static SkillDefinition BuildSyntheticSkillDefinition(
        string skillId,
        string displayName,
        string effectKind
    )
    {
        return TestSkillDefinitionProjection.BuildSkill(
            skillId: skillId,
            displayName: displayName,
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                skillId: skillId,
                effects: new[] { TestSkillDefinitionProjection.BuildEffect(effectKind, power: 8) }
            )
        );
    }

    private static BattleHudSkillSlotSnapshot BuildSyntheticSlot(
        int index,
        string skillId,
        string displayName,
        string shortName,
        BattleHudSkillCategory category,
        bool isSelected = false,
        string tooltipBody = "造成 1D8 点伤害。"
    )
    {
        return new BattleHudSkillSlotSnapshot(
            index: index,
            isEmpty: false,
            skillEntryId: $"entry:{skillId}",
            skillId: skillId,
            skillLevel: 1,
            displayName: displayName,
            shortName: shortName,
            isSelected: isSelected,
            tooltip: new BattleHudSkillTooltipSnapshot(
                Costs: new CombatSkillResourceCosts(1, 0, 0, 0, 0),
                Range: 3,
                CastingTimeTu: 0,
                LevelEffect: tooltipBody,
                UsesTargetSlotCosts: false,
                Mastery: null,
                CastTimingLabel: "即时施放"
            ),
            compactCostText: "1AP",
            skillCategory: category
        );
    }

    private static BattleHudSnapshot BuildHudSnapshot(
        IReadOnlyList<BattleHudSkillSlotSnapshot> skillSlots = null,
        BattleHudObjectiveProgressSnapshot objectiveProgress = null,
        BattleHudCommandDockSnapshot commandDock = null,
        IEnumerable<string> recentBattleLogLines = null,
        string hintText = "点选技能或移动；Enter 结束行动"
    )
    {
        var focusUnit = new BattleHudFocusUnitSnapshot(
            "测试先锋",
            "我方 · 手动 · 体型 2",
            new BattleHudResourceInfoSnapshot(
                new(60, 80, 0.75f, "HP", true),
                new(30, 50, 0.6f, "MP", true),
                new(40, 60, 0.66f, "体力", true),
                new(0, 1, 0.0f, "斗气", false),
                new(2, 3, 0.66f, "AP", true),
                new(4, 5, 0.8f, "移动", true)
            ),
            "先",
            "ally_0",
            Colors.CornflowerBlue,
            Colors.DarkSlateBlue,
            Colors.Gold,
            60,
            80,
            30,
            50,
            40,
            60,
            0,
            1,
            2,
            3,
            4,
            5,
            BattleHudReactionBudgetSnapshot.Hidden,
            StatusEffects: Array.Empty<BattleHudStatusEffectSnapshot>(),
            UnitId: "p2_layout_ally",
            Coord: new Vector2I(1, 2)
        );

        return new BattleHudSnapshot(
            headerTitle: "P2布局回归",
            headerSubtitle: "阶段 Unit Acting  |  友军 1  |  敌军 1",
            roundBadge: new BattleHudRoundBadgeSnapshot("TU 30", "READY 1"),
            modeText: "手动",
            queueEntries: Array.Empty<BattleHudQueueEntrySnapshot>(),
            focusUnit: focusUnit,
            skillTitle: "技能矩阵",
            selectedSkillVariantName: "",
            skillSubtitle: "",
            skillSlots: skillSlots ?? Array.Empty<BattleHudSkillSlotSnapshot>(),
            tileText: "",
            selectedSkillHitPreviewText: "",
            hitPreviewPayload: BattlePresentationPayload.Empty,
            selectedSkillHitBadgeText: "",
            selectedSkillHitStageRates: Array.Empty<int>(),
            selectedSkillDamagePreviewText: "",
            selectedSkillDamageMin: 0,
            selectedSkillDamageMax: 0,
            saveBranchPreviewPayload: BattlePresentationPayload.Empty,
            selectedSkillSaveBranchPreviewText: "",
            selectedSkillFatePreviewText: "",
            selectedSkillFateBadges: Array.Empty<BattleHudFateBadgeSnapshot>(),
            selectedSkillPreviewTooltipText: "",
            selectedSkillTargetSelectionMode: "single_unit",
            selectedSkillTargetMinCount: 1,
            selectedSkillTargetMaxCount: 1,
            selectedSkillTargetCount: 0,
            selectedSkillConfirmReady: false,
            selectedSkillAutoCastReady: false,
            commandDock: commandDock ?? BattleHudCommandDockSnapshot.Empty,
            hintText: hintText,
            recentBattleLogLines: recentBattleLogLines ?? Array.Empty<string>(),
            equipmentPanel: new BattleHudEquipmentPanelSnapshot(
                "p2_layout_ally", "", "", "", 0, false, "", null, null, ""
            ),
            objectiveProgress: objectiveProgress
        );
    }

    private async Task ProcessFrames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
