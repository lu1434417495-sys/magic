using System;
using System.Collections.Generic;
using Godot;

public partial class PartyManagementWindow
{
    private Func<StringName, ExplorationToolSnapshot> _explorationSnapshotProvider;
    private Func<StringName, AbilityCheckKind, int, AbilityCheckResult>
        _manualAbilityCheckProvider;
    private Label _explorationWeatherLabel;
    private RichTextLabel _explorationForecastLabel;
    private OptionButton _explorationCheckKindOption;
    private SpinBox _explorationCheckDc;
    private Button _explorationRollButton;
    private RichTextLabel _explorationCheckDetailLabel;
    private RichTextLabel _explorationCheckResultLabel;

    public void SetExplorationToolProviders(
        Func<StringName, ExplorationToolSnapshot> snapshotProvider,
        Func<StringName, AbilityCheckKind, int, AbilityCheckResult> checkProvider
    )
    {
        _explorationSnapshotProvider = snapshotProvider;
        _manualAbilityCheckProvider = checkProvider;
        if (Visible)
            RefreshExplorationTab(_resolve_member_state(_selected_member_id));
    }

    public bool SelectExplorationTab()
    {
        if (_details_tabs == null)
            return false;
        int tabCount = _details_tabs.GetTabCount();
        for (int idx = 0; idx < tabCount; idx++)
        {
            Control tabControl = _details_tabs.GetTabControl(idx);
            if (tabControl != null && tabControl.Name == "探索")
            {
                _details_tabs.CurrentTab = idx;
                return true;
            }
        }
        return false;
    }

    private void SetupExplorationTab()
    {
        if (_details_tabs == null || _details_tabs.HasNode("探索"))
            return;

        var scroll = new ScrollContainer
        {
            Name = "探索",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        var margin = new MarginContainer
        {
            Name = "ExplorationMargin",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_bottom", 12);

        var content = new VBoxContainer
        {
            Name = "ExplorationContent",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        content.AddThemeConstantOverride("separation", 10);

        // --- Weather Section ---
        HBoxContainer weatherHeader = PartyUiStyleFactory.CreateSectionHeader(
            "世界天气",
            "环境态势",
            PartyUiStyleFactory.AccentAzure
        );

        _explorationWeatherLabel = new Label
        {
            Name = "ExplorationWeatherLabel",
            Text = "当前天气：未知",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        _explorationWeatherLabel.AddThemeFontSizeOverride("font_size", 16);
        _explorationWeatherLabel.AddThemeColorOverride("font_color", PartyUiStyleFactory.TextIvory);
        _explorationWeatherLabel.AddThemeStyleboxOverride(
            "normal",
            PartyUiStyleFactory.CreateCardStyle(
                bg: PartyUiStyleFactory.CardHighlightBg,
                leftAccentWidth: 3,
                leftAccentColor: PartyUiStyleFactory.BorderGold,
                padH: 14,
                padV: 11
            )
        );

        _explorationForecastLabel = new RichTextLabel
        {
            Name = "ExplorationForecastLabel",
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            CustomMinimumSize = new Vector2(0, 96),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
            Text = "天气预测：需由装备授予预测能力。",
        };
        _explorationForecastLabel.AddThemeFontSizeOverride("normal_font_size", 14);
        _explorationForecastLabel.AddThemeColorOverride(
            "default_color",
            PartyUiStyleFactory.TextIvory
        );
        _explorationForecastLabel.AddThemeStyleboxOverride(
            "normal",
            PartyUiStyleFactory.CreateCardStyle(
                bg: PartyUiStyleFactory.CardBg,
                leftAccentWidth: 3,
                leftAccentColor: PartyUiStyleFactory.AccentAzure,
                padH: 14,
                padV: 11
            )
        );

        // --- Manual Ability Check Section ---
        HBoxContainer checkHeader = PartyUiStyleFactory.CreateSectionHeader(
            "手动能力检定",
            "d20 试掷",
            PartyUiStyleFactory.BorderGold
        );

        var checkConsoleCard = new PanelContainer
        {
            Name = "CheckConsoleCard",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        checkConsoleCard.AddThemeStyleboxOverride(
            "panel",
            PartyUiStyleFactory.CreateCardStyle(
                bg: PartyUiStyleFactory.RecessBg,
                border: PartyUiStyleFactory.BorderSubtle,
                padH: 14,
                padV: 11
            )
        );

        var consoleBody = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        consoleBody.AddThemeConstantOverride("separation", 8);
        checkConsoleCard.AddChild(consoleBody);

        var checkDescription = new Label
        {
            Text = "选择检定与 DC 后掷一次 d20。此工具只显示结果，不发放奖励或消耗资源。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        checkDescription.AddThemeFontSizeOverride("font_size", 13);
        checkDescription.AddThemeColorOverride("font_color", PartyUiStyleFactory.TextMuted);
        consoleBody.AddChild(checkDescription);

        var checkRow = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        checkRow.AddThemeConstantOverride("separation", 10);

        var kindTag = new Label
        {
            Text = "检定项",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        kindTag.AddThemeFontSizeOverride("font_size", 13);
        kindTag.AddThemeColorOverride("font_color", PartyUiStyleFactory.TextGold);

        _explorationCheckKindOption = new OptionButton
        {
            Name = "ExplorationCheckKindOption",
            CustomMinimumSize = new Vector2(180, 36),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        foreach (AbilityCheckKind kind in Enum.GetValues<AbilityCheckKind>())
        {
            if (kind == AbilityCheckKind.Unknown)
                continue;
            _explorationCheckKindOption.AddItem(AbilityCheckService.GetDisplayName(kind));
            _explorationCheckKindOption.SetItemMetadata(
                _explorationCheckKindOption.ItemCount - 1,
                (int)kind
            );
        }
        _explorationCheckDc = new SpinBox
        {
            Name = "ExplorationCheckDc",
            MinValue = 1,
            MaxValue = 40,
            Step = 1,
            Value = 12,
            CustomMinimumSize = new Vector2(116, 36),
            Prefix = "DC ",
        };
        _explorationRollButton = new Button
        {
            Name = "ExplorationRollButton",
            Text = "进行检定",
            ThemeTypeVariation = "ChroniclePrimary",
            CustomMinimumSize = new Vector2(124, 36),
        };

        checkRow.AddChild(kindTag);
        checkRow.AddChild(_explorationCheckKindOption);
        checkRow.AddChild(_explorationCheckDc);
        checkRow.AddChild(_explorationRollButton);
        consoleBody.AddChild(checkRow);

        _explorationCheckDetailLabel = new RichTextLabel
        {
            Name = "ExplorationCheckDetailLabel",
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            CustomMinimumSize = new Vector2(0, 68),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        _explorationCheckDetailLabel.AddThemeFontSizeOverride("normal_font_size", 14);
        _explorationCheckDetailLabel.AddThemeColorOverride(
            "default_color",
            PartyUiStyleFactory.TextIvory
        );
        _explorationCheckDetailLabel.AddThemeStyleboxOverride(
            "normal",
            PartyUiStyleFactory.CreateCardStyle(
                bg: PartyUiStyleFactory.CardBg,
                leftAccentWidth: 3,
                leftAccentColor: PartyUiStyleFactory.BorderGold,
                padH: 14,
                padV: 10
            )
        );

        _explorationCheckResultLabel = new RichTextLabel
        {
            Name = "ExplorationCheckResultLabel",
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            CustomMinimumSize = new Vector2(0, 68),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        _explorationCheckResultLabel.AddThemeFontSizeOverride("normal_font_size", 14);
        _explorationCheckResultLabel.AddThemeColorOverride(
            "default_color",
            PartyUiStyleFactory.TextIvory
        );
        ApplyExplorationResultCardStyle(PartyUiStyleFactory.BorderMuted, PartyUiStyleFactory.CardMutedBg);

        // Preserve exact direct children of ExplorationContent required by regression tests:
        // ExplorationWeatherLabel, ExplorationForecastLabel, ExplorationCheckDetailLabel, ExplorationCheckResultLabel.
        content.AddChild(weatherHeader);
        content.AddChild(_explorationWeatherLabel);
        content.AddChild(_explorationForecastLabel);
        content.AddChild(checkHeader);
        content.AddChild(checkConsoleCard);
        content.AddChild(_explorationCheckDetailLabel);
        content.AddChild(_explorationCheckResultLabel);
        margin.AddChild(content);
        scroll.AddChild(margin);
        _details_tabs.AddChild(scroll);

        _explorationCheckKindOption.ItemSelected += _ =>
            RefreshExplorationCheckDetail(
                _explorationSnapshotProvider?.Invoke(_selected_member_id)
                    ?? ExplorationToolSnapshot.Empty
            );
        _explorationRollButton.Pressed += RunSelectedExplorationCheck;
    }

    private void RefreshExplorationTab(PartyMemberState member)
    {
        if (_explorationWeatherLabel == null)
            return;
        if (member == null || _explorationSnapshotProvider == null)
        {
            _explorationWeatherLabel.Text = "当前天气：未知";
            _explorationWeatherLabel.AddThemeStyleboxOverride(
                "normal",
                PartyUiStyleFactory.CreateCardStyle(
                    bg: PartyUiStyleFactory.CardMutedBg,
                    leftAccentWidth: 3,
                    leftAccentColor: PartyUiStyleFactory.BorderMuted,
                    padH: 14,
                    padV: 11
                )
            );
            _explorationForecastLabel.Text = "[color=#b2ada0]天气预测：需选择有效队伍成员。[/color]";
            _explorationForecastLabel.AddThemeStyleboxOverride(
                "normal",
                PartyUiStyleFactory.CreateCardStyle(
                    bg: PartyUiStyleFactory.CardMutedBg,
                    leftAccentWidth: 3,
                    leftAccentColor: PartyUiStyleFactory.BorderMuted,
                    padH: 14,
                    padV: 11
                )
            );
            _explorationCheckDetailLabel.Text = "";
            _explorationCheckResultLabel.Text = "";
            ApplyExplorationResultCardStyle(
                PartyUiStyleFactory.BorderMuted,
                PartyUiStyleFactory.CardMutedBg
            );
            _explorationRollButton.Disabled = true;
            return;
        }

        ExplorationToolSnapshot snapshot =
            _explorationSnapshotProvider(member.member_id) ?? ExplorationToolSnapshot.Empty;
        string weatherNote = snapshot.CurrentWeather.AllowsNaturalWeather
            ? ""
            : "（当前位置无自然天气）";
        _explorationWeatherLabel.Text =
            $"当前天气：{snapshot.CurrentWeather.DisplayName}{weatherNote}  |  世界步 {snapshot.CurrentWeather.WorldStep}";
        Color weatherAccent = ResolveWeatherAccentColor(snapshot.CurrentWeather);
        _explorationWeatherLabel.AddThemeStyleboxOverride(
            "normal",
            PartyUiStyleFactory.CreateCardStyle(
                bg: snapshot.CurrentWeather.AllowsNaturalWeather
                    ? PartyUiStyleFactory.CardHighlightBg
                    : PartyUiStyleFactory.CardMutedBg,
                leftAccentWidth: 3,
                leftAccentColor: weatherAccent,
                padH: 14,
                padV: 11
            )
        );

        if (snapshot.CanForecastWeather)
        {
            _explorationForecastLabel.Text = BuildForecastText(snapshot.WeatherForecast);
            _explorationForecastLabel.AddThemeStyleboxOverride(
                "normal",
                PartyUiStyleFactory.CreateCardStyle(
                    bg: PartyUiStyleFactory.CardBg,
                    leftAccentWidth: 3,
                    leftAccentColor: PartyUiStyleFactory.AccentAzure,
                    padH: 14,
                    padV: 11
                )
            );
        }
        else
        {
            _explorationForecastLabel.Text =
                "[color=#b2ada0]天气预测：当前人物未获得天气预测能力。[/color]\n"
                + "[color=#8a877d]装备具备天象预测词条的装备后，可查看未来一世界日的精确天气变化。[/color]";
            _explorationForecastLabel.AddThemeStyleboxOverride(
                "normal",
                PartyUiStyleFactory.CreateCardStyle(
                    bg: PartyUiStyleFactory.CardMutedBg,
                    leftAccentWidth: 3,
                    leftAccentColor: PartyUiStyleFactory.BorderMuted,
                    padH: 14,
                    padV: 11
                )
            );
        }

        _explorationRollButton.Disabled = _manualAbilityCheckProvider == null;
        _explorationCheckResultLabel.Text =
            "[color=#8a877d]尚未掷骰。选择检定项与 DC 后点击「进行检定」查看结果明细。[/color]";
        ApplyExplorationResultCardStyle(
            PartyUiStyleFactory.BorderMuted,
            PartyUiStyleFactory.CardMutedBg
        );
        RefreshExplorationCheckDetail(snapshot);
    }

    private void RefreshExplorationCheckDetail(ExplorationToolSnapshot snapshot)
    {
        if (_explorationCheckDetailLabel == null)
            return;
        AbilityCheckKind selectedKind = GetSelectedExplorationCheckKind();
        int unconditional = 0;
        var conditional = new List<string>();
        foreach (
            AbilityCheckEquipmentBonus bonus in
            AbilityCheckService.GetAppliedEquipmentBonuses(
                selectedKind,
                snapshot?.AbilityCheckBonuses,
                snapshot?.CurrentWeather.EnvironmentTags
            )
        )
        {
            if (bonus == null || bonus.CheckKind != selectedKind)
                continue;
            if (bonus.EnvironmentTag == "")
                unconditional += bonus.Bonus;
            else
                conditional.Add(
                    $"{FormatSigned(bonus.Bonus)}（{FormatExplorationEnvironment(bonus.EnvironmentTag)}）"
                );
        }
        string modifierId = AbilityCheckService.GetAttributeModifierId(selectedKind).ToString();
        string attributeName = modifierId switch
        {
            "strength_modifier" => "力量",
            "agility_modifier" => "敏捷",
            "perception_modifier" => "感知",
            "intelligence_modifier" => "智力",
            "willpower_modifier" => "意志",
            _ => "无",
        };
        string bonusText = unconditional == 0 ? "无" : FormatSigned(unconditional);
        if (conditional.Count > 0)
            bonusText += "；" + string.Join("；", conditional);

        string bonusColorHex =
            unconditional > 0 || conditional.Count > 0 ? "#82cf9a" : "#b2ada0";
        // Keep "属性调整来源：{attributeName}" and "装备检定加值：{bonusText}" contiguous for test assertions.
        _explorationCheckDetailLabel.Text =
            $"[color=#d2b073]◆[/color] [color=#ebe3d1]属性调整来源：{attributeName}[/color]\n"
            + $"[color=#d2b073]◆[/color] [color={bonusColorHex}]装备检定加值：{bonusText}[/color]";
    }

    private static string FormatExplorationEnvironment(StringName environmentTag) =>
        environmentTag.ToString() switch
        {
            "storm" => "雷暴时",
            "rain" => "雨天时",
            "clear" => "晴天时",
            "night" => "夜间",
            "forest" => "森林中",
            _ => "特定环境中",
        };

    private void RunSelectedExplorationCheck()
    {
        if (
            _selected_member_id == ""
            || _manualAbilityCheckProvider == null
            || _explorationCheckResultLabel == null
        )
        {
            return;
        }
        AbilityCheckResult result = _manualAbilityCheckProvider(
            _selected_member_id,
            GetSelectedExplorationCheckKind(),
            Mathf.RoundToInt(_explorationCheckDc.Value)
        );
        if (result == null)
        {
            _explorationCheckResultLabel.Text = "[color=#b2ada0]检定不可用。[/color]";
            ApplyExplorationResultCardStyle(
                PartyUiStyleFactory.BorderMuted,
                PartyUiStyleFactory.CardMutedBg
            );
            return;
        }

        string detailText = result.BuildDetailText();
        if (!result.IsValid)
        {
            _explorationCheckResultLabel.Text = $"[color=#d9a659]◆ {detailText}[/color]";
            ApplyExplorationResultCardStyle(
                PartyUiStyleFactory.AccentAmber,
                PartyUiStyleFactory.CardBg
            );
            return;
        }

        if (result.Success)
        {
            _explorationCheckResultLabel.Text =
                $"[color=#79cf94]◆ 检定成功[/color]\n[color=#ebe3d1]{detailText}[/color]";
            ApplyExplorationResultCardStyle(
                PartyUiStyleFactory.AccentEmerald,
                PartyUiStyleFactory.CardBg
            );
        }
        else
        {
            _explorationCheckResultLabel.Text =
                $"[color=#e2786d]◆ 检定失败[/color]\n[color=#ebe3d1]{detailText}[/color]";
            ApplyExplorationResultCardStyle(
                PartyUiStyleFactory.AccentCrimson,
                PartyUiStyleFactory.CardBg
            );
        }
    }

    private void ApplyExplorationResultCardStyle(Color accentColor, Color bgColor)
    {
        if (_explorationCheckResultLabel == null)
            return;
        _explorationCheckResultLabel.AddThemeStyleboxOverride(
            "normal",
            PartyUiStyleFactory.CreateCardStyle(
                bg: bgColor,
                leftAccentWidth: 3,
                leftAccentColor: accentColor,
                padH: 14,
                padV: 10
            )
        );
    }

    private AbilityCheckKind GetSelectedExplorationCheckKind()
    {
        if (
            _explorationCheckKindOption == null
            || _explorationCheckKindOption.Selected < 0
        )
        {
            return AbilityCheckKind.Unknown;
        }
        return (AbilityCheckKind)_explorationCheckKindOption.GetItemMetadata(
            _explorationCheckKindOption.Selected
        ).AsInt32();
    }

    private static string BuildForecastText(IReadOnlyList<WorldWeatherSnapshot> forecast)
    {
        if (forecast == null || forecast.Count == 0)
            return "[color=#b2ada0]未来 15 步：无可用预测。[/color]";
        var segments = new List<string>();
        int start = forecast[0].WorldStep;
        int end = start;
        WorldWeatherKind kind = forecast[0].Kind;
        for (int index = 1; index < forecast.Count; index++)
        {
            WorldWeatherSnapshot entry = forecast[index];
            if (entry.Kind == kind && entry.WorldStep == end + 1)
            {
                end = entry.WorldStep;
                continue;
            }
            segments.Add(FormatForecastSegment(start, end, kind));
            start = entry.WorldStep;
            end = entry.WorldStep;
            kind = entry.Kind;
        }
        segments.Add(FormatForecastSegment(start, end, kind));
        return "[color=#e5c88a]未来 15 步（精确）：[/color]\n" + string.Join("\n", segments);
    }

    private static string FormatForecastSegment(
        int start,
        int end,
        WorldWeatherKind kind
    )
    {
        string weatherColor = ResolveWeatherHexColor(kind);
        string stepRange = start == end ? $"第 {start} 步" : $"第 {start}–{end} 步";
        string weatherName = WorldWeatherScheduleService.GetDisplayName(kind);
        return $"[color=#b2ada0]· {stepRange}：[/color][color={weatherColor}]{weatherName}[/color]";
    }

    private static Color ResolveWeatherAccentColor(WorldWeatherSnapshot weather)
    {
        if (!weather.AllowsNaturalWeather)
            return PartyUiStyleFactory.AccentSlate;
        return weather.Kind switch
        {
            WorldWeatherKind.Rain => PartyUiStyleFactory.AccentAzure,
            WorldWeatherKind.Thunderstorm => PartyUiStyleFactory.AccentAmber,
            _ => PartyUiStyleFactory.BorderGold,
        };
    }

    private static string ResolveWeatherHexColor(WorldWeatherKind kind) =>
        kind switch
        {
            WorldWeatherKind.Rain => "#7bb8eb",
            WorldWeatherKind.Thunderstorm => "#e8ad58",
            _ => "#e8d6a8",
        };

    private static string FormatSigned(int value) => value >= 0 ? $"+{value}" : value.ToString();
}
