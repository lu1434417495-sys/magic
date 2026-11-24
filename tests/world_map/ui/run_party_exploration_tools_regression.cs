using System;
using System.IO;
using System.Linq;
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
            AbilityCheckKind submittedKind = AbilityCheckKind.Unknown;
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
                        new()
                        {
                            ModifierId = "bulwark_trinket_athletics",
                            BindingId = "iron_bulwark_trinket_rally",
                            CheckKind = AbilityCheckKind.Athletics,
                            Bonus = 2,
                            ReplacementGroupId = "bulwark_athletics",
                        },
                        new()
                        {
                            ModifierId = "bulwark_trinket_persuasion",
                            BindingId = "iron_bulwark_trinket_rally",
                            CheckKind = AbilityCheckKind.Persuasion,
                            Bonus = 2,
                            ReplacementGroupId = "bulwark_persuasion",
                        },
                        new()
                        {
                            ModifierId = "bulwark_badge_persuasion",
                            BindingId = "iron_bulwark_badge_checks",
                            CheckKind = AbilityCheckKind.Persuasion,
                            Bonus = 2,
                            ReplacementGroupId = "bulwark_persuasion",
                        },
                    },
                },
                (_, kind, dc) =>
                {
                    checkCalls++;
                    submittedKind = kind;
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
            RichTextLabel detail = window.GetNode<RichTextLabel>(
                rootPath + "ExplorationCheckDetailLabel"
            );
            OptionButton checkKind = window.FindChild(
                "ExplorationCheckKindOption",
                recursive: true,
                owned: false
            ) as OptionButton;
            _test.True(roll != null, "探索页应提供正式手动检定按钮。 ");
            _test.True(checkKind != null, "探索页应提供程序创建的正式检定类型控件。");
            if (checkKind == null)
                throw new InvalidOperationException("ExplorationCheckKindOption was not created under PartyManagementWindow.");
            foreach (AbilityCheckKind kind in Enum.GetValues<AbilityCheckKind>())
            {
                if (kind == AbilityCheckKind.Unknown)
                    continue;
                int kindIndex = FindCheckKindIndex(checkKind, kind);
                _test.True(
                    kindIndex >= 0,
                    $"探索页 ExplorationCheckKindOption 必须包含所有 AbilityCheckKind：{kind}。"
                );
                string displayName = AbilityCheckService.GetDisplayName(kind);
                _test.True(
                    !string.IsNullOrWhiteSpace(displayName)
                        && displayName != kind.ToString()
                        && displayName != "未知检定",
                    $"AbilityCheckService.GetDisplayName({kind}) 应返回中文展示名，实际={displayName}。"
                );
                StringName modifierId = AbilityCheckService.GetAttributeModifierId(kind);
                _test.True(
                    modifierId != (StringName)"",
                    $"AbilityCheckService.GetAttributeModifierId({kind}) 不得为空。"
                );
                _test.Eq(
                    AbilityCheckService.Parse(AbilityCheckService.ToStringName(kind)),
                    kind,
                    $"AbilityCheckService.Parse(ToStringName({kind})) 应可往返解析。"
                );
            }
            _test.True(
                FindCheckKindIndex(checkKind, AbilityCheckKind.Insight) >= 0
                    && FindCheckKindIndex(checkKind, AbilityCheckKind.Deception) >= 0,
                "探索页必须显式包含洞悉（Insight）与欺瞒（Deception）检定选项。"
            );
            int athleticsIndex = FindCheckKindIndex(checkKind, AbilityCheckKind.Athletics);
            _test.True(athleticsIndex >= 0, "探索页应提供正式运动检定选项。");
            checkKind.Selected = athleticsIndex;
            checkKind.EmitSignal(OptionButton.SignalName.ItemSelected, (long)athleticsIndex);
            await NextFrame();
            _test.True(detail.Text.Contains("属性调整来源：力量") && detail.Text.Contains("装备检定加值：+2"),
                "运动检定应显示力量调整来源与铁壁运动+2。");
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
            _test.Eq(submittedKind, AbilityCheckKind.Athletics, "点击运动检定应向正式提交入口传递Athletics kind。");
            _test.True(result.Text.Contains("d20 10"), "检定页应展示 d20 与总值明细。 ");

            int persuasionIndex = FindCheckKindIndex(checkKind, AbilityCheckKind.Persuasion);
            _test.True(persuasionIndex >= 0, "探索页应保留正式说服检定选项。");
            checkKind.Selected = persuasionIndex;
            checkKind.EmitSignal(OptionButton.SignalName.ItemSelected, (long)persuasionIndex);
            await NextFrame();
            _test.True(detail.Text.Contains("装备检定加值：+2") && !detail.Text.Contains("装备检定加值：+4"),
                "同属bulwark_persuasion的两个+2来源，面板详情应只显示择优后的+2。");
            AbilityCheckEquipmentBonus[] persuasionApplied = AbilityCheckService.GetAppliedEquipmentBonuses(
                AbilityCheckKind.Persuasion,
                new AbilityCheckEquipmentBonus[]
                {
                    new() { ModifierId = "a", BindingId = "a", CheckKind = AbilityCheckKind.Persuasion, Bonus = 2, ReplacementGroupId = "bulwark_persuasion" },
                    new() { ModifierId = "b", BindingId = "b", CheckKind = AbilityCheckKind.Persuasion, Bonus = 2, ReplacementGroupId = "bulwark_persuasion" },
                },
                Array.Empty<StringName>()
            ).ToArray();
            _test.Eq(persuasionApplied.Sum(entry => entry.Bonus), 2,
                "production AbilityCheckService应与面板一致，对同组说服来源只应用最高+2。");
            foreach (var newKind in new[] { AbilityCheckKind.Stealth, AbilityCheckKind.SleightOfHand,
                AbilityCheckKind.Acrobatics, AbilityCheckKind.AnimalHandling, AbilityCheckKind.Investigation })
            {
                int newIndex = FindCheckKindIndex(checkKind, newKind);
                _test.True(newIndex >= 0, $"探索页应提供{newKind}正式选项。");
                if (newIndex < 0) continue;
                checkKind.Selected = newIndex;
                checkKind.EmitSignal(OptionButton.SignalName.ItemSelected, (long)newIndex);
                await NextFrame();
                roll.EmitSignal(Button.SignalName.Pressed);
                await NextFrame();
                _test.Eq(submittedKind, newKind, "新增检定选择应通过既有正式提交入口发送typed kind。");
                if (newKind is AbilityCheckKind.Stealth or AbilityCheckKind.SleightOfHand or AbilityCheckKind.Acrobatics)
                    _test.True(detail.Text.Contains("属性调整来源：敏捷"), "敏捷类检定应展示正确的属性调整来源。");
                if (newKind == AbilityCheckKind.AnimalHandling)
                    _test.True(detail.Text.Contains("属性调整来源：意志"), "驯兽检定应展示意志调整来源。");
                if (newKind == AbilityCheckKind.Investigation)
                    _test.True(detail.Text.Contains("属性调整来源：智力"), "调查检定应展示智力调整来源。");
                if (newKind is AbilityCheckKind.Acrobatics or AbilityCheckKind.AnimalHandling or AbilityCheckKind.Investigation)
                {
                    var checkScroll = window.GetNode<ScrollContainer>(
                        "CenterContainer/Panel/MarginContainer/Content/Body/DetailsTabs/探索");
                    checkScroll.EnsureControlVisible(result);
                    await Frames(3);
                    await CaptureIfRequested($"party_{AbilityCheckService.ToStringName(newKind)}.png");
                    checkScroll.ScrollVertical = 0;
                    await NextFrame();
                }
            }
            var agilityAttributes = new AttributeSnapshot();
            agilityAttributes.SetValue("agility_modifier", 3);
            var sleight = AbilityCheckService.Resolve(AbilityCheckKind.SleightOfHand, 23, agilityAttributes,
                new AbilityCheckEquipmentBonus[]
                {
                    new() { ModifierId = "gloves", CheckKind = AbilityCheckKind.SleightOfHand, Bonus = 7 },
                    new() { ModifierId = "toolbox", CheckKind = AbilityCheckKind.SleightOfHand, Bonus = 3 },
                }, Array.Empty<StringName>(), new TenRoller());
            _test.Eq(sleight.EquipmentBonus, 10, "巧手+7与+3由正式检定owner合计+10。");
            _test.Eq(sleight.Total, 23, "巧手实际检定包括d20、敏捷调整与装备加值。");
            _test.True(sleight.Success, "巧手达到DC时成功。");
            checkKind.Selected = athleticsIndex;
            checkKind.EmitSignal(OptionButton.SignalName.ItemSelected, (long)athleticsIndex);
            await NextFrame();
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

    private static int FindCheckKindIndex(OptionButton option, AbilityCheckKind kind)
    {
        if (option == null)
            return -1;
        for (int index = 0; index < option.ItemCount; index++)
            if ((AbilityCheckKind)option.GetItemMetadata(index).AsInt32() == kind)
                return index;
        return -1;
    }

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

    private sealed class TenRoller : IAbilityCheckD20Roller
    {
        public int RollD20() => 10;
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
