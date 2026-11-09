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
        var margin = new MarginContainer { Name = "ExplorationMargin" };
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_top", 14);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        var content = new VBoxContainer { Name = "ExplorationContent" };
        content.AddThemeConstantOverride("separation", 12);
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var weatherTitle = new Label { Text = "世界天气" };
        weatherTitle.AddThemeFontSizeOverride("font_size", 20);
        _explorationWeatherLabel = new Label
        {
            Name = "ExplorationWeatherLabel",
            Text = "当前天气：未知",
        };
        _explorationForecastLabel = new RichTextLabel
        {
            Name = "ExplorationForecastLabel",
            BbcodeEnabled = true,
            FitContent = true,
            CustomMinimumSize = new Vector2(0, 96),
            Text = "天气预测：需由装备授予预测能力。",
        };

        var separator = new HSeparator();
        var checkTitle = new Label { Text = "手动能力检定" };
        checkTitle.AddThemeFontSizeOverride("font_size", 20);
        var checkDescription = new Label
        {
            Text = "选择检定与 DC 后掷一次 d20。此工具只显示结果，不发放奖励或消耗资源。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        var checkRow = new HBoxContainer();
        checkRow.AddThemeConstantOverride("separation", 10);
        _explorationCheckKindOption = new OptionButton
        {
            Name = "ExplorationCheckKindOption",
            CustomMinimumSize = new Vector2(180, 40),
        };
        foreach (
            AbilityCheckKind kind in new[]
            {
                AbilityCheckKind.Strength,
                AbilityCheckKind.Perception,
                AbilityCheckKind.Arcana,
                AbilityCheckKind.Nature,
                AbilityCheckKind.Survival,
                AbilityCheckKind.Medicine,
                AbilityCheckKind.Intimidation,
                AbilityCheckKind.Persuasion,
                AbilityCheckKind.Performance,
                AbilityCheckKind.Religion,
                AbilityCheckKind.Athletics,
                AbilityCheckKind.Stealth,
                AbilityCheckKind.SleightOfHand,
            }
        )
        {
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
            CustomMinimumSize = new Vector2(110, 40),
            Prefix = "DC ",
        };
        _explorationRollButton = new Button
        {
            Name = "ExplorationRollButton",
            Text = "进行检定",
            CustomMinimumSize = new Vector2(120, 40),
        };
        _explorationCheckDetailLabel = new RichTextLabel
        {
            Name = "ExplorationCheckDetailLabel",
            BbcodeEnabled = true,
            FitContent = true,
            CustomMinimumSize = new Vector2(0, 72),
        };
        _explorationCheckResultLabel = new RichTextLabel
        {
            Name = "ExplorationCheckResultLabel",
            BbcodeEnabled = true,
            FitContent = true,
            CustomMinimumSize = new Vector2(0, 72),
        };

        checkRow.AddChild(_explorationCheckKindOption);
        checkRow.AddChild(_explorationCheckDc);
        checkRow.AddChild(_explorationRollButton);
        content.AddChild(weatherTitle);
        content.AddChild(_explorationWeatherLabel);
        content.AddChild(_explorationForecastLabel);
        content.AddChild(separator);
        content.AddChild(checkTitle);
        content.AddChild(checkDescription);
        content.AddChild(checkRow);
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
            _explorationForecastLabel.Text = "天气预测：需选择有效队伍成员。";
            _explorationCheckDetailLabel.Text = "";
            _explorationCheckResultLabel.Text = "";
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
        _explorationForecastLabel.Text = snapshot.CanForecastWeather
            ? BuildForecastText(snapshot.WeatherForecast)
            : "天气预测：当前人物未获得天气预测能力。";
        _explorationRollButton.Disabled = _manualAbilityCheckProvider == null;
        _explorationCheckResultLabel.Text = "";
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
            AbilityCheckService.GetAppliedEquipmentBonuses(selectedKind,
                snapshot?.AbilityCheckBonuses,
                snapshot?.CurrentWeather.EnvironmentTags)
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
            "perception_modifier" => "感知",
            "intelligence_modifier" => "智力",
            "willpower_modifier" => "意志",
            _ => "无",
        };
        string bonusText = unconditional == 0 ? "无" : FormatSigned(unconditional);
        if (conditional.Count > 0)
            bonusText += "；" + string.Join("；", conditional);
        _explorationCheckDetailLabel.Text =
            $"属性调整来源：{attributeName}\n装备检定加值：{bonusText}";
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
        _explorationCheckResultLabel.Text = result?.BuildDetailText() ?? "检定不可用。";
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
            return "未来 15 步：无可用预测。";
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
        return "未来 15 步（精确）：\n" + string.Join("\n", segments);
    }

    private static string FormatForecastSegment(
        int start,
        int end,
        WorldWeatherKind kind
    ) =>
        start == end
            ? $"- 第 {start} 步：{WorldWeatherScheduleService.GetDisplayName(kind)}"
            : $"- 第 {start}–{end} 步：{WorldWeatherScheduleService.GetDisplayName(kind)}";

    private static string FormatSigned(int value) => value >= 0 ? $"+{value}" : value.ToString();
}
