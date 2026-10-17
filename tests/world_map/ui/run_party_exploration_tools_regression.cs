using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

public partial class run_party_exploration_tools_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene PartyWindowScene = GD.Load<PackedScene>(
        "res://scenes/ui/party_management_window.tscn"
    );
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        PartyManagementWindow window = PartyWindowScene.Instantiate<PartyManagementWindow>();
        BattleMapPanel battlePanel = null;
        BattleTestFixture battleFixture = null;
        try
        {
            Root.Size = new Vector2I(1920, 1080);
            Root.AddChild(window);
            await NextFrame();
            PartyState party = BuildParty();
            WorldWeatherQuery query = new()
            {
                WorldSeed = 42,
                WorldCoord = new Vector2I(2, 3),
                WorldStep = 7,
                TerrainTag = "overworld",
                LocationKind = WorldWeatherLocationKind.Outdoors,
            };
            int checkCalls = 0;
            window.SetExplorationToolProviders(
                _ => new ExplorationToolSnapshot
                {
                    CurrentWeather = WorldWeatherScheduleService.Resolve(query),
                    CanForecastWeather = false,
                },
                (_, _, _) => AbilityCheckResult.Invalid
            );
            window.ShowParty(PartyManagementViewBuilder.Capture(party));
            window.SelectMember("hero");
            await NextFrame();

            TabContainer detailsTabs = window.GetNode<TabContainer>(
                "CenterContainer/Panel/MarginContainer/Content/Body/DetailsTabs"
            );
            for (int tabIndex = 0; tabIndex < detailsTabs.GetTabCount(); tabIndex++)
            {
                if (detailsTabs.GetTabTitle(tabIndex) == "探索")
                {
                    detailsTabs.CurrentTab = tabIndex;
                    break;
                }
            }
            string rootPath =
                "CenterContainer/Panel/MarginContainer/Content/Body/DetailsTabs/探索/ExplorationMargin/ExplorationContent/";
            Label weather = window.GetNode<Label>(rootPath + "ExplorationWeatherLabel");
            RichTextLabel forecast = window.GetNode<RichTextLabel>(
                rootPath + "ExplorationForecastLabel"
            );
            _test.True(weather.Text.Contains("当前天气"), "人物窗口探索页应显示当前天气。 ");
            _test.True(
                forecast.Text.Contains("未获得天气预测能力"),
                "没有装备授予时不得显示未来天气序列。 "
            );

            window.SetExplorationToolProviders(
                _ => new ExplorationToolSnapshot
                {
                    CurrentWeather = WorldWeatherScheduleService.Resolve(query),
                    CanForecastWeather = true,
                    WeatherForecast = WorldWeatherScheduleService.ForecastNextSteps(query),
                    AbilityCheckBonuses = new AbilityCheckEquipmentBonus[]
                    {
                        new()
                        {
                            ModifierId = "test_bonus",
                            CheckKind = AbilityCheckKind.Strength,
                            Bonus = 2,
                        },
                    },
                },
                (_, kind, dc) =>
                {
                    checkCalls++;
                    return new AbilityCheckResult
                    {
                        IsValid = true,
                        CheckKind = kind,
                        NaturalRoll = 10,
                        EquipmentBonus = 2,
                        Total = 12,
                        DifficultyClass = dc,
                        Success = 12 >= dc,
                    };
                }
            );
            await NextFrame();

            Button roll = window.FindChild(
                "ExplorationRollButton",
                recursive: true,
                owned: false
            ) as Button;
            RichTextLabel result = window.GetNode<RichTextLabel>(
                rootPath + "ExplorationCheckResultLabel"
            );
            _test.True(roll != null, "探索页应提供正式手动检定按钮。 ");
            _test.True(forecast.Text.Contains("未来 15 步"), "获得能力后应显示未来 15 步预测。 ");
            _test.Eq(
                WorldWeatherScheduleService.ForecastNextSteps(query).Count,
                WorldWeatherScheduleService.WorldStepsPerDay,
                "探索页使用的正式预测应覆盖完整一世界日。"
            );
            Rect2 forecastRect = forecast.GetGlobalRect();
            _test.True(
                forecastRect.Size.Y >= forecast.CustomMinimumSize.Y
                    && new Rect2(Vector2.Zero, Root.Size).Encloses(forecastRect),
                "未来 15 步预测应在人物窗口原生视口内完整排版。"
            );
            roll?.EmitSignal(Button.SignalName.Pressed);
            await NextFrame();
            _test.Eq(checkCalls, 1, "玩家点击应提交一次正式手动检定。 ");
            _test.True(result.Text.Contains("d20 10"), "检定页应展示 d20 与总值明细。 ");
            await CaptureIfRequested("party_exploration_tools.png");

            ScrollContainer explorationScroll = window.GetNode<ScrollContainer>(
                "CenterContainer/Panel/MarginContainer/Content/Body/DetailsTabs/探索"
            );
            explorationScroll.EnsureControlVisible(result);
            await Frames(3);
            _test.True(
                new Rect2(Vector2.Zero, Root.Size).Encloses(result.GetGlobalRect()),
                "滚动后手动检定控件与结果应完整位于原生视口内。"
            );
            await CaptureIfRequested("party_ability_check.png");
            explorationScroll.ScrollVertical = 0;
            await NextFrame();

            window.Hide();
            BattleUnitState ally = BattleTestFixture.BuildUnit(
                "storm_surface_ally",
                "player",
                new Vector2I(2, 2)
            );
            StringName meleeSkillId = "storm_surface_melee_attack";
            ally.ControlModeKind = BattleUnitControlMode.Manual;
            ally.AddKnownActiveSkill(meleeSkillId);
            ally.SetKnownSkillLevelTyped(meleeSkillId, 1);
            BattleUnitState enemy = BattleTestFixture.BuildUnit(
                "storm_surface_enemy",
                "enemy",
                new Vector2I(5, 2)
            );
            battleFixture = BattleTestFixture.CreateFlatBattle(
                "storm_walker_surface",
                new Vector2I(8, 5),
                new[] { ally },
                new[] { enemy }
            );
            battleFixture.State.active_unit_id = ally.unit_id;
            battleFixture.State.PhaseKind = BattlePhaseKind.UnitActing;
            battleFixture.State.ModalStateKind = BattleModalStateKind.None;
            battlePanel = GD.Load<PackedScene>(
                "res://scenes/ui/battle_map_panel.tscn"
            ).Instantiate<BattleMapPanel>();
            Root.AddChild(battlePanel);
            battlePanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            battlePanel.ShowBattle(
                battleFixture.State,
                ally.GetAnchorCoord(),
                meleeSkillId,
                "测试近战攻击",
                "",
                Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(),
                0,
                Array.Empty<StringName>(),
                ""
            );
            long revealDeadlineMsec = (long)Time.GetTicksMsec() + 5000L;
            while (
                battlePanel.IsLoadingBattle()
                && (long)Time.GetTicksMsec() < revealDeadlineMsec
            )
            {
                await NextFrame();
            }
            _test.False(
                battlePanel.IsLoadingBattle(),
                "实际 BattleMapPanel 应完成正式揭示后再显示近战装备选项。"
            );
            battlePanel.ApplyEquipmentMeleeSelectionForTest(
                new BattleEquipmentMeleeSelectionSnapshot(
                    "storm_charge",
                    2,
                    1,
                    true,
                    "storm_ring_burst",
                    3,
                    2
                ),
                new BattleHudEquipmentMeleeStatusSnapshot(
                    true,
                    2,
                    1,
                    2,
                    0,
                    "蓄电 2 可用 · 1 待成熟 · 装备移动 +2 待生效"
                )
            );
            await Frames(4);
            VBoxContainer meleeRow = battlePanel.GetNode<VBoxContainer>(
                "%EquipmentMeleeOptionRow"
            );
            CheckButton discharge = battlePanel.GetNode<CheckButton>(
                "%EquipmentDischargeToggle"
            );
            OptionButton burst = battlePanel.GetNode<OptionButton>(
                "%EquipmentMeleeBurstSelector"
            );
            Label meleeStatus = battlePanel.GetNode<Label>(
                "%EquipmentMeleeStatusLabel"
            );
            int dischargeSignalCount = 0;
            bool lastDischargeEnabled = true;
            int burstSignalCount = 0;
            int lastBurstSegments = -1;
            battlePanel.battle_equipment_discharge_toggled += enabled =>
            {
                dischargeSignalCount++;
                lastDischargeEnabled = enabled;
            };
            battlePanel.battle_equipment_melee_burst_segments_selected += segments =>
            {
                burstSignalCount++;
                lastBurstSegments = segments;
            };
            if (!meleeRow.IsVisibleInTree())
            {
                _test.Fail(
                    "正式选择近战技能后应显示装备选项行。 "
                    + BuildMeleeVisibilityDiagnostics(
                        battlePanel,
                        meleeRow,
                        battleFixture.State,
                        ally,
                        meleeSkillId
                    )
                );
            }
            _test.True(discharge.ButtonPressed, "实际 BattleMapPanel 应显示已选放电。");
            _test.Eq(burst.Selected, 2, "实际 BattleMapPanel 应显示已选两段附伤。");
            _test.True(
                meleeStatus.Text.Contains("1 待成熟")
                    && meleeStatus.Text.Contains("待生效"),
                "战斗HUD应显示待成熟蓄电与尚未生效的装备移动加成。"
            );
            Rect2 viewportRect = new(Vector2.Zero, Root.Size);
            _test.True(
                meleeRow.GetGlobalRect().Size.Y > 0
                    && viewportRect.Encloses(meleeRow.GetGlobalRect()),
                "近战装备选项行应完整位于原生视口内。"
            );
            discharge.ButtonPressed = false;
            burst.EmitSignal(OptionButton.SignalName.ItemSelected, 3L);
            _test.True(
                dischargeSignalCount == 1 && !lastDischargeEnabled
                    && burstSignalCount == 1 && lastBurstSegments == 3,
                "实际 HUD 控件应发出玩家放电与追击段数信号。"
            );
            battlePanel.ApplyEquipmentMeleeSelectionForTest(
                new BattleEquipmentMeleeSelectionSnapshot(
                    "storm_charge",
                    2,
                    1,
                    true,
                    "storm_ring_burst",
                    3,
                    2
                ),
                new BattleHudEquipmentMeleeStatusSnapshot(
                    true,
                    2,
                    1,
                    2,
                    0,
                    "蓄电 2 可用 · 1 待成熟 · 装备移动 +2 待生效"
                )
            );
            await CaptureIfRequested("battle_melee_options.png");
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exploration surface exception: {exception}");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(battlePanel))
                battlePanel.QueueFree();
            if (GodotObject.IsInstanceValid(window))
                window.QueueFree();
            try
            {
                await NextFrame();
            }
            catch (Exception cleanupException)
            {
                _test.Fail($"Exploration surface node cleanup failed: {cleanupException}");
            }
            try
            {
                battleFixture?.Dispose();
            }
            catch (Exception fixtureException)
            {
                _test.Fail($"Exploration surface fixture cleanup failed: {fixtureException}");
            }
            RequestTestExit(_test.Finish("Party exploration tools regression"));
        }
    }

    private static PartyState BuildParty()
    {
        PartyMemberState hero = new()
        {
            member_id = "hero",
            display_name = "主角",
            current_hp = 20,
            current_mp = 5,
        };
        hero.progression.unit_id = "hero";
        hero.progression.display_name = "主角";
        PartyState party = new()
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
            active_member_ids = new StringNameList { "hero" },
            reserve_member_ids = new StringNameList(),
        };
        party.SetMemberState(hero);
        return party;
    }

    private async Task NextFrame() =>
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++)
            await NextFrame();
    }

    private static string BuildMeleeVisibilityDiagnostics(
        BattleMapPanel panel,
        Control meleeRow,
        BattleState battleState,
        BattleUnitState activeUnit,
        StringName selectedSkillId
    )
    {
        var chain = new System.Text.StringBuilder();
        for (Node current = meleeRow; current != null; current = current.GetParent())
        {
            if (chain.Length > 0)
                chain.Append(" -> ");
            if (current is Control control)
            {
                chain.Append(control.Name)
                    .Append("{Visible=").Append(control.Visible)
                    .Append(",Tree=").Append(control.IsVisibleInTree())
                    .Append(",Alpha=").Append(control.Modulate.A.ToString("0.###"))
                    .Append('}');
            }
            else
            {
                chain.Append(current.Name).Append('{').Append(current.GetType().Name).Append('}');
            }
        }

        Control commandDock = panel.FindChild(
            "CommandDock",
            recursive: true,
            owned: false
        ) as Control;
        using var adapter = new BattleHudAdapter();
        BattleHudSnapshot snapshot = adapter.BuildSnapshot(
            battleState,
            activeUnit.GetAnchorCoord(),
            selectedSkillId,
            "测试近战攻击",
            "",
            Array.Empty<Vector2I>(),
            0,
            Array.Empty<StringName>(),
            "",
            "",
            null,
            BattleSkillEntryIds.KnownSkill(selectedSkillId)
        );
        BattleHudCommandDockSnapshot dock = snapshot.CommandDock;
        return $"chain={chain}; panelVisible={panel.Visible}; loading={panel.IsLoadingBattle()}; "
            + $"phase={battleState?.phase}; modal={battleState?.modal_state}; "
            + $"active={battleState?.active_unit_id}; unit={activeUnit?.unit_id}; "
            + $"control={activeUnit?.control_mode}; selectedSkill={selectedSkillId}; "
            + $"skillGridChildren={panel.skill_grid?.GetChildCount()}; "
            + $"commandDockVisible={commandDock?.Visible}; commandDockTree={commandDock?.IsVisibleInTree()}; "
            + $"clearVisible={panel.clear_skill_button?.Visible}; clearDisabled={panel.clear_skill_button?.Disabled}; "
            + $"computedResolve={dock.ResolveEnabled}; computedClear={dock.ClearSkillEnabled}; "
            + $"computedChoosingFacing={dock.ChoosingFacing}.";
    }

    private async Task CaptureIfRequested(string fileName)
    {
        string directory = OS.GetEnvironment(
            "MAGIC_STORM_WALKER_SURFACES_CAPTURE_DIR"
        ).Trim();
        if (string.IsNullOrEmpty(directory) || DisplayServer.GetName() == "headless")
            return;
        if (!Path.IsPathRooted(directory))
            throw new InvalidOperationException(
                "MAGIC_STORM_WALKER_SURFACES_CAPTURE_DIR must be absolute."
            );
        string repositoryRoot = ProjectSettings.GlobalizePath("res://").TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar
        );
        string fullDirectory = Path.GetFullPath(directory);
        if (fullDirectory.StartsWith(repositoryRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Storm Walker native captures must stay outside the repository."
            );
        Directory.CreateDirectory(fullDirectory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image capture = Root.GetTexture().GetImage();
        _test.Eq(
            capture.SavePng(Path.Combine(fullDirectory, fileName)),
            Error.Ok,
            $"native player surface capture should save: {fileName}"
        );
    }
}
