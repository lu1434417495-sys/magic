using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_elf_creation_window_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene CharacterCreationScene = GD.Load<PackedScene>(
        "res://scenes/ui/character_creation_window.tscn"
    );

    private static readonly Dictionary<StringName, int> BaseRoll = new()
    {
        ["strength"] = 8,
        ["agility"] = 10,
        ["constitution"] = 9,
        ["perception"] = 11,
        ["intelligence"] = 7,
        ["willpower"] = 12,
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            await CheckElfLineageCreation();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Elf creation window regression"));
        }
    }

    private async Task CheckElfLineageCreation()
    {
        CharacterCreationWindow window = CharacterCreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        try
        {
            await Frames();
            GameContentCatalog content = Root.GetNode<GameSession>("GameSession").GetContentCatalogTyped();
            _test.True(content != null, "精灵建卡回归应取得正式 content catalog。");
            if (content == null)
                return;

            window.SetContentCatalog(content);
            window.ShowWindow();
            window.name_input.Text = "精灵建卡验证";
            window._on_name_confirmed();
            foreach (var entry in BaseRoll)
                window._rolled_attributes[entry.Key] = entry.Value;
            window._enter_race_phase();

            ProgressionIdentityCatalogData identity = content.GetProgressionIdentityCatalogTyped();
            AssertSubraceOwnership(identity, "elf", new StringName[] { "high_elf", "wood_elf", "gold_elf" });
            AssertSubraceOwnership(identity, "drow", new StringName[] { "lolth_sworn_drow", "seldarine_drow" });
            AssertSubraceOwnership(identity, "half_elf", new StringName[] { "high_half_elf", "wood_half_elf", "drow_half_elf" });
            AssertSubraceOwnership(identity, "dwarf", new StringName[] { "gold_dwarf", "shield_dwarf", "duergar" });
            AssertSubraceOwnership(identity, "tiefling", new StringName[]
            {
                "asmodeus_tiefling", "mephistopheles_tiefling", "zariel_tiefling",
            });
            AssertSubraceOwnership(identity, "dragonborn", DragonbornSubraceIds());

            await CheckSelection(window, "elf", "high_elf", 100,
                new[] { 8, 12, 9, 11, 9, 12 }, expectedHp: 10, expectedAp: 2,
                expectedTraitText: "智力 +2");
            await CheckSelection(window, "elf", "wood_elf", 100,
                new[] { 8, 12, 9, 11, 7, 12 }, expectedHp: 10, expectedAp: 2,
                expectedMoveCapacity: 3, expectedTraitText: "移动点容量 +1");
            await CheckSelection(window, "elf", "gold_elf", 600,
                new[] { 6, 10, 7, 9, 5, 10 }, expectedHp: 8, expectedAp: 2,
                expectedTraitText: "六项基础属性各 -2");
            await CheckSelection(window, "drow", "lolth_sworn_drow", 100,
                new[] { 8, 12, 9, 11, 7, 12 }, expectedHp: 10, expectedAp: 2,
                expectedTraitText: "意志成长：成长度 80 时 +1，100 时 +2");
            await CheckSelection(window, "drow", "seldarine_drow", 100,
                new[] { 8, 12, 9, 11, 7, 12 }, expectedHp: 10, expectedAp: 2,
                expectedTraitText: "意志成长：成长度 80 时 +1，100 时 +2");
            await CheckSelection(window, "half_elf", "high_half_elf", 20,
                new[] { 8, 11, 9, 11, 8, 13 }, expectedHp: 12, expectedAp: 2,
                expectedTraitText: "智力成长：成长度 18 时 +1，20 时 +2");
            await CheckSelection(window, "half_elf", "wood_half_elf", 20,
                new[] { 8, 11, 9, 12, 7, 13 }, expectedHp: 12, expectedAp: 2,
                expectedMoveCapacity: 3, expectedTraitText: "感知成长：成长度 18 时 +1，20 时 +2");
            await CheckSelection(window, "half_elf", "drow_half_elf", 20,
                new[] { 8, 11, 9, 11, 7, 14 }, expectedHp: 12, expectedAp: 2,
                expectedTraitText: "幻术豁免具有优势");
            await CheckSelection(window, "dwarf", "gold_dwarf", 50,
                new[] { 8, 10, 11, 11, 7, 12 }, expectedHp: 19, expectedAp: 2,
                expectedTraitText: "感知成长：成长度 35 时 +1，50 时 +2",
                additionalExpectedTraitTexts: new[]
                {
                    "体质 +2",
                    "黑暗视觉与毒素防护",
                    "稳如磐石：击退、风推与空中牵引距离减少 1 格",
                    "矮人战斗训练与岩石智识",
                    "矮人坚韧：生命上限 +20%",
                },
                expectedSharedTraitText: "",
                unsupportedTraitTexts: DwarfUnsupportedTraitTexts());
            await CheckSelection(window, "dwarf", "shield_dwarf", 50,
                new[] { 8, 10, 11, 11, 7, 12 }, expectedHp: 16, expectedAp: 2,
                expectedTraitText: "力量成长：成长度 35 时 +1，50 时 +2",
                additionalExpectedTraitTexts: new[]
                {
                    "体质 +2",
                    "黑暗视觉与毒素防护",
                    "稳如磐石：击退、风推与空中牵引距离减少 1 格",
                    "矮人战斗训练与岩石智识",
                    "披甲行家：穿着有效身体护甲时护甲 AC +1",
                },
                expectedSharedTraitText: "",
                unsupportedTraitTexts: DwarfUnsupportedTraitTexts());
            await CheckSelection(window, "dwarf", "duergar", 50,
                new[] { 8, 10, 11, 11, 7, 12 }, expectedHp: 16, expectedAp: 2,
                expectedTraitText: "智力成长：成长度 35 时 +1，50 时 +2",
                additionalExpectedTraitTexts: new[]
                {
                    "体质 +2",
                    "黑暗视觉与毒素防护",
                    "稳如磐石：击退、风推与空中牵引距离减少 1 格",
                    "矮人战斗训练与岩石智识",
                    "心灵伤害减半",
                    "魅惑、麻痹与幻术豁免具有优势",
                    "高级黑暗视觉",
                },
                expectedSharedTraitText: "",
                unsupportedTraitTexts: DwarfUnsupportedTraitTexts());

            window._select_race_card("tiefling");
            window._enter_race_phase();
            await Frames(2);
            _test.Eq(window.subrace_variant_button.ItemCount, 3,
                "提夫林种族阶段应提供三支正式亚种候选。");
            await CaptureTieflingSubraceSelection(window);

            await CheckSelection(window, "tiefling", "asmodeus_tiefling", 18,
                new[] { 8, 10, 9, 13, 7, 14 }, expectedHp: 12, expectedAp: 2,
                expectedTraitText: "感知 +2",
                additionalExpectedTraitTexts: new[]
                {
                    "意志 +2",
                    "火焰伤害减半",
                    "魅惑豁免具有优势",
                },
                expectedSharedTraitText: "",
                unsupportedTraitTexts: TieflingUnsupportedTraitTexts(),
                expectedAgeStageId: "adult",
                expectedGrowthStageText: "完全成熟");
            await CheckSelection(window, "tiefling", "mephistopheles_tiefling", 18,
                new[] { 8, 10, 9, 11, 9, 14 }, expectedHp: 12, expectedAp: 2,
                expectedTraitText: "智力 +2",
                additionalExpectedTraitTexts: new[]
                {
                    "意志 +2",
                    "火焰伤害减半",
                },
                expectedSharedTraitText: "",
                unsupportedTraitTexts: TieflingUnsupportedTraitTexts(),
                expectedAgeStageId: "adult",
                expectedGrowthStageText: "完全成熟");
            await CheckSelection(window, "tiefling", "zariel_tiefling", 18,
                new[] { 10, 10, 9, 11, 7, 14 }, expectedHp: 12, expectedAp: 2,
                expectedTraitText: "力量 +2",
                additionalExpectedTraitTexts: new[]
                {
                    "意志 +2",
                    "火焰伤害减半",
                    "体力上限 +10",
                },
                expectedSharedTraitText: "",
                unsupportedTraitTexts: TieflingUnsupportedTraitTexts(),
                expectedAgeStageId: "adult",
                expectedGrowthStageText: "完全成熟");

            window._select_race_card("dragonborn");
            window._enter_race_phase();
            await Frames(2);
            _test.Eq(window.subrace_variant_button.ItemCount, 10,
                "龙裔种族阶段应提供十色正式亚种候选。");
            await CaptureDragonbornSubraceSelection(window);

            await CheckDragonbornSelection(window, "black_dragonborn",
                new[] { 9, 11, 11, 11, 7, 12 }, expectedHp: 18,
                expectedTraitText: "厚鳞", expectedBreathText: "酸蚀直线龙息", expectedResistanceText: "酸蚀抗性");
            await CheckDragonbornSelection(window, "blue_dragonborn",
                new[] { 8, 10, 10, 12, 9, 13 }, expectedHp: 18,
                expectedTraitText: "蓄能", expectedBreathText: "闪电直线龙息", expectedResistanceText: "闪电抗性",
                unsupportedTraitTexts: BlueDragonbornCreationUnsupportedTexts());
            await CheckDragonbornSelection(window, "brass_dragonborn",
                new[] { 8, 11, 10, 11, 8, 14 }, expectedHp: 18,
                expectedTraitText: "心志自守", expectedBreathText: "火焰直线龙息", expectedResistanceText: "火焰抗性");
            await CheckDragonbornSelection(window, "bronze_dragonborn",
                new[] { 10, 10, 11, 12, 7, 12 }, expectedHp: 18,
                expectedTraitText: "稳固身躯", expectedBreathText: "闪电直线龙息", expectedResistanceText: "闪电抗性");
            await CheckDragonbornSelection(window, "copper_dragonborn",
                new[] { 8, 12, 10, 11, 8, 12 }, expectedHp: 18,
                expectedTraitText: "灵巧步伐", expectedBreathText: "酸蚀直线龙息", expectedResistanceText: "酸蚀抗性");
            await CheckDragonbornSelection(window, "gold_dragonborn",
                new[] { 9, 10, 10, 11, 8, 15 }, expectedHp: 18,
                expectedTraitText: "龙威定心", expectedBreathText: "火焰锥形龙息", expectedResistanceText: "火焰抗性");
            await CheckDragonbornSelection(window, "green_dragonborn",
                new[] { 8, 11, 10, 12, 9, 12 }, expectedHp: 18,
                expectedTraitText: "识破幻象", expectedBreathText: "毒素锥形龙息", expectedResistanceText: "毒素抗性");
            await CheckDragonbornSelection(window, "red_dragonborn",
                new[] { 11, 10, 11, 11, 7, 12 }, expectedHp: 18,
                expectedTraitText: "炽热耐力", expectedBreathText: "火焰锥形龙息", expectedResistanceText: "火焰抗性");
            await CheckDragonbornSelection(window, "silver_dragonborn",
                new[] { 8, 10, 11, 12, 7, 14 }, expectedHp: 19,
                expectedTraitText: "霜鳞韧性", expectedBreathText: "寒霜锥形龙息", expectedResistanceText: "寒霜抗性");
            await CheckDragonbornSelection(window, "white_dragonborn",
                new[] { 10, 10, 11, 11, 7, 12 }, expectedHp: 18,
                expectedTraitText: "冰原追猎", expectedBreathText: "寒霜锥形龙息", expectedResistanceText: "寒霜抗性",
                expectedMoveCapacity: 3);
        }
        finally
        {
            window.QueueFree();
            await Frames();
        }
    }

    private Task CheckDragonbornSelection(
        CharacterCreationWindow window,
        StringName subraceId,
        IReadOnlyList<int> expectedAttributes,
        int expectedHp,
        string expectedTraitText,
        string expectedBreathText,
        string expectedResistanceText,
        int expectedMoveCapacity = 2,
        IReadOnlyList<string> unsupportedTraitTexts = null
    ) => CheckSelection(
        window,
        "dragonborn",
        subraceId,
        15,
        expectedAttributes,
        expectedHp,
        expectedAp: 2,
        expectedMoveCapacity: expectedMoveCapacity,
        expectedTraitText: expectedTraitText,
        additionalExpectedTraitTexts: new[] { expectedBreathText, expectedResistanceText },
        expectedSharedTraitText: "",
        unsupportedTraitTexts: unsupportedTraitTexts ?? DragonbornCreationUnsupportedTexts(),
        expectedAgeStageId: "adult",
        expectedGrowthStageText: "完全成熟",
        expectedGrowthPoints: 15
    );

    private void AssertSubraceOwnership(
        ProgressionIdentityCatalogData identity,
        StringName raceId,
        IReadOnlyList<StringName> expectedSubraceIds
    )
    {
        _test.True(identity.RaceDefs.ContainsKey(raceId), $"正式内容应保留真实 race_id={raceId}。");
        foreach (StringName subraceId in expectedSubraceIds)
        {
            _test.True(identity.SubraceDefs.TryGetValue(subraceId, out SubraceDefinition subrace),
                $"正式内容应包含 {subraceId}。");
            if (subrace != null)
                _test.Eq(subrace.ParentRaceId, raceId, $"{subraceId} 应保留真实父种族，不展平为 UI 别名。");
        }
    }

    private async Task CheckSelection(
        CharacterCreationWindow window,
        StringName raceId,
        StringName subraceId,
        int expectedGrowthCap,
        IReadOnlyList<int> expectedAttributes,
        int expectedHp,
        int expectedAp,
        int expectedMoveCapacity = 2,
        string expectedTraitText = "",
        IReadOnlyList<string> additionalExpectedTraitTexts = null,
        string expectedSharedTraitText = "魅惑与睡眠豁免具有优势",
        IReadOnlyList<string> unsupportedTraitTexts = null,
        StringName expectedBodySizeCategory = default,
        int expectedBodySize = 2,
        StringName expectedAgeStageId = default,
        string expectedGrowthStageText = "",
        int expectedGrowthPoints = 18
    )
    {
        window._select_race_card(raceId);
        int subraceIndex = FindOptionIndex(window.subrace_variant_button, subraceId);
        _test.True(subraceIndex >= 0, $"{raceId} 的亚种下拉应自然包含 {subraceId}。");
        if (subraceIndex < 0)
            return;
        window._on_subrace_variant_selected(subraceIndex);
        window._enter_age_phase();
        await Frames(2);

        using GDictionary payload = window._build_selected_identity_payload();
        _test.Eq(window.age_stage_card_flow.GetChildCount(), 1,
            $"{subraceId} 建卡只应提供固定的 18 岁开局选项。");
        _test.Eq(ReadId(payload, "race_id"), raceId, $"{subraceId} 应提交真实 race_id。");
        _test.Eq(ReadId(payload, "subrace_id"), subraceId, $"{subraceId} 应提交真实 subrace_id。");
        _test.Eq(ReadInt(payload, "age_years"), 18, $"{subraceId} 固定以 18 岁开局。");
        _test.Eq(ReadInt(payload, "biological_age_years"), 18, $"{subraceId} 生理年龄固定为 18 岁。");
        if (expectedAgeStageId != default)
        {
            _test.Eq(ReadId(payload, "natural_age_stage_id"), expectedAgeStageId,
                $"{subraceId} 18 岁应解析为指定自然年龄阶段。");
            _test.Eq(ReadId(payload, "effective_age_stage_id"), expectedAgeStageId,
                $"{subraceId} 建卡不得用其他有效阶段替换 18 岁年龄阶段。");
        }
        StringName bodySizeCategory = expectedBodySizeCategory == default
            ? new StringName("medium")
            : expectedBodySizeCategory;
        _test.Eq(ReadId(payload, "body_size_category"), bodySizeCategory,
            $"{subraceId} 应提交正式体型类别。");
        _test.Eq(ReadInt(payload, "body_size"), expectedBodySize,
            $"{subraceId} 应提交与正式体型类别一致的体型值。");
        _test.False(payload.ContainsKey("racial_growth_profile_id")
            || payload.ContainsKey("racial_growth_points")
            || payload.ContainsKey("racial_growth_year_boundary_world_step"),
            "种族成长状态应由创建服务派生，不能由 UI payload 注入。");
        _test.True(window.age_preview_label.Text.Contains($"G {expectedGrowthPoints}/{expectedGrowthCap}"),
            $"{subraceId} 年龄页应显示初始成长度和上限。");
        _test.True(window.age_preview_label.Text.Contains("成熟阶段："),
            $"{subraceId} 年龄页应显示当前成熟阶段。");
        if (!string.IsNullOrWhiteSpace(expectedGrowthStageText))
            _test.True(window.age_preview_label.Text.Contains($"成熟阶段：{expectedGrowthStageText}"),
                $"{subraceId} G {expectedGrowthPoints}/{expectedGrowthCap} 应解析为预期成熟阶段。");
        if (expectedAgeStageId != default)
        {
            foreach (string unsupported in unsupportedTraitTexts ?? Array.Empty<string>())
                _test.False(window.age_preview_label.Text.Contains(
                        unsupported,
                        StringComparison.OrdinalIgnoreCase
                    ),
                    $"{subraceId} 年龄页不应展示未生效的年龄或身份能力：{unsupported}");
        }

        string preview = window._build_attribute_preview_text();
        StringName[] ids = { "strength", "agility", "constitution", "perception", "intelligence", "willpower" };
        for (int index = 0; index < ids.Length; index++)
        {
            int baseValue = BaseRoll[ids[index]];
            int finalValue = expectedAttributes[index];
            string expectedLine = finalValue == baseValue
                ? $"{CharacterAttributeDisplayText.GetLabel(ids[index])}：{baseValue}"
                : $"{CharacterAttributeDisplayText.GetLabel(ids[index])}：{baseValue} -> {finalValue}";
            _test.True(preview.Contains(expectedLine), $"{subraceId} 应用正式属性 context 预览 {ids[index]}。");
        }
        _test.True(preview.Contains($"生命上限：{expectedHp}"), $"{subraceId} 应显示正式出生 HP。");
        _test.True(preview.Contains($"行动点：{expectedAp}"), $"{subraceId} 应显示正式 AP。");
        _test.True(preview.Contains($"移动点容量：{expectedMoveCapacity}"),
            $"{subraceId} 应使用标准战斗容量与通用属性 bonus 显示移动点。");
        _test.False(preview.Contains("MP", StringComparison.OrdinalIgnoreCase)
                    || preview.Contains("魔力", StringComparison.Ordinal)
                    || preview.Contains("法力", StringComparison.Ordinal),
            $"{subraceId} 建卡属性预览不应展示尚未解锁的魔力资源或说明。");

        window._enter_identity_options_phase();
        await Frames(2);
        _test.True(window.identity_options_label.Text.Contains($"G {expectedGrowthPoints}/{expectedGrowthCap}"),
            $"{subraceId} 最终摘要应保留成长度与成熟阶段。");
        if (!string.IsNullOrWhiteSpace(expectedGrowthStageText))
            _test.True(window.identity_options_label.Text.Contains(expectedGrowthStageText),
                $"{subraceId} 最终摘要应显示预期成熟阶段。");
        foreach (string summary in new[] { window._build_race_preview_text(payload), window.identity_options_label.Text })
        {
            _test.True(summary.Contains(expectedTraitText), $"{subraceId} 特性应展示实际收益。");
            foreach (string expected in additionalExpectedTraitTexts ?? Array.Empty<string>())
                _test.True(summary.Contains(expected), $"{subraceId} 完整摘要应包含：{expected}");
            if (!string.IsNullOrWhiteSpace(expectedSharedTraitText))
                _test.True(summary.Contains(expectedSharedTraitText),
                    $"{subraceId} 应说明共享种族特性：{expectedSharedTraitText}");
            _test.True(summary.Contains($"体型：{UiDisplayLabels.BodySize(bodySizeCategory)}（{expectedBodySize}）"),
                $"{subraceId} 摘要应显示正式体型。");
            foreach (string unsupported in unsupportedTraitTexts ?? ElfUnsupportedTraitTexts())
                _test.False(summary.Contains(unsupported, StringComparison.OrdinalIgnoreCase),
                    $"建卡特性不应展示未授予能力或内部标记：{unsupported}");
        }
        await Capture(window, raceId, subraceId);
        window._enter_race_phase();
    }

    private async Task Capture(CharacterCreationWindow window, StringName raceId, StringName subraceId)
    {
        bool isDwarf = raceId == (StringName)"dwarf";
        bool isTiefling = raceId == (StringName)"tiefling";
        bool isDragonborn = raceId == (StringName)"dragonborn";
        string directory = OS.GetEnvironment(
            isDragonborn
                ? "MAGIC_DRAGONBORN_CREATION_CAPTURE_DIR"
                : isTiefling
                ? "MAGIC_TIEFLING_CREATION_CAPTURE_DIR"
                : isDwarf
                    ? "MAGIC_DWARF_CREATION_CAPTURE_DIR"
                    : "MAGIC_ELF_CREATION_CAPTURE_DIR"
        );
        if (DisplayServer.GetName() == "headless" || string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        await Frames(24);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = window.GetViewport().GetTexture().GetImage();
        string prefix = isDragonborn
            ? "dragonborn-creation-confirmation"
            : isTiefling
            ? "tiefling-creation-confirmation"
            : isDwarf
                ? "dwarf-creation"
                : "elf-creation";
        string path = Path.Combine(directory, $"{prefix}-{raceId}-{subraceId}-{image.GetWidth()}x{image.GetHeight()}.png");
        _test.Eq(image.SavePng(path), Error.Ok, $"保存 {raceId}/{subraceId} 原生建卡截图。");
        if (isDwarf)
            ConsoleProcessOutput.WriteStandard($"DWARF_CREATION_SCREENSHOT={path}");
        else if (isTiefling)
            ConsoleProcessOutput.WriteStandard($"TIEFLING_CREATION_SCREENSHOT={path}");
        else if (isDragonborn)
            ConsoleProcessOutput.WriteStandard($"DRAGONBORN_CREATION_SCREENSHOT={path}");
    }

    private async Task CaptureDragonbornSubraceSelection(CharacterCreationWindow window)
    {
        string directory = OS.GetEnvironment("MAGIC_DRAGONBORN_CREATION_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        ScrollContainer scroll = window.race_phase.GetNode<ScrollContainer>("BodyScroll");
        window.subrace_variant_button.GrabFocus();
        scroll.EnsureControlVisible(window.subrace_variant_button);
        await Frames(24);
        Rect2 scrollRect = scroll.GetGlobalRect();
        Rect2 subraceRect = window.subrace_variant_button.GetGlobalRect();
        _test.True(window.subrace_variant_button.IsVisibleInTree(),
            "龙裔亚种截图中的亚种下拉应显示。");
        _test.True(
            subraceRect.Position.X >= scrollRect.Position.X - 1
                && subraceRect.Position.Y >= scrollRect.Position.Y - 1
                && subraceRect.End.X <= scrollRect.End.X + 1
                && subraceRect.End.Y <= scrollRect.End.Y + 1,
            "龙裔亚种截图应将十色亚种下拉滚动到正文可视区内。");
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = window.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(
            directory,
            $"dragonborn-creation-subrace-selection-{image.GetWidth()}x{image.GetHeight()}.png"
        );
        _test.Eq(image.SavePng(path), Error.Ok, "保存龙裔亚种选择页原生建卡截图。");
        ConsoleProcessOutput.WriteStandard($"DRAGONBORN_CREATION_SCREENSHOT={path}");
    }

    private async Task CaptureTieflingSubraceSelection(CharacterCreationWindow window)
    {
        string directory = OS.GetEnvironment("MAGIC_TIEFLING_CREATION_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        ScrollContainer scroll = window.race_phase.GetNode<ScrollContainer>("BodyScroll");
        window.subrace_variant_button.GrabFocus();
        scroll.EnsureControlVisible(window.subrace_variant_button);
        await Frames(24);
        Rect2 scrollRect = scroll.GetGlobalRect();
        Rect2 subraceRect = window.subrace_variant_button.GetGlobalRect();
        _test.True(window.subrace_variant_button.IsVisibleInTree(),
            "提夫林亚种截图中的亚种下拉应显示。");
        _test.True(
            subraceRect.Position.X >= scrollRect.Position.X - 1
                && subraceRect.Position.Y >= scrollRect.Position.Y - 1
                && subraceRect.End.X <= scrollRect.End.X + 1
                && subraceRect.End.Y <= scrollRect.End.Y + 1,
            "提夫林亚种截图应将亚种下拉滚动到正文可视区内。");
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = window.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(
            directory,
            $"tiefling-creation-subrace-selection-{image.GetWidth()}x{image.GetHeight()}.png"
        );
        _test.Eq(image.SavePng(path), Error.Ok, "保存提夫林亚种选择页原生建卡截图。");
        ConsoleProcessOutput.WriteStandard($"TIEFLING_CREATION_SCREENSHOT={path}");
    }

    private static IReadOnlyList<string> ElfUnsupportedTraitTexts() => new[]
    {
        "MP", "魔力", "法力", "戏法", "入定", "武器训练", "卓尔魔法", "荒野面具", "黑暗视觉", "对话身份",
    };

    private static IReadOnlyList<string> DwarfUnsupportedTraitTexts() => new[]
    {
        "MP", "魔力", "法力", "戏法", "入定", "卓尔魔法", "灰矮人魔法", "荒野面具", "对话身份",
    };

    private static IReadOnlyList<string> TieflingUnsupportedTraitTexts() => new[]
    {
        "MP", "魔力", "法力", "10%", "免费", "地狱叱喝", "射线", "炽焰斩", "血统法术",
        "黑暗视觉", "夜视", "视距", "衰老", "老年", "暮年",
    };

    private static IReadOnlyList<StringName> DragonbornSubraceIds() => new StringName[]
    {
        "black_dragonborn", "blue_dragonborn", "brass_dragonborn", "bronze_dragonborn",
        "copper_dragonborn", "gold_dragonborn", "green_dragonborn", "red_dragonborn",
        "silver_dragonborn", "white_dragonborn",
    };

    private static IReadOnlyList<string> DragonbornCreationUnsupportedTexts() => new[]
    {
        "共同力量", "共同体质", "青年", "衰老", "老年", "暮年",
    };

    private static IReadOnlyList<string> BlueDragonbornCreationUnsupportedTexts() => new[]
    {
        "MP", "魔力", "法力", "10%", "百分比", "解锁", "共同力量", "共同体质",
        "青年", "衰老", "老年", "暮年",
    };

    private static int FindOptionIndex(OptionButton button, StringName id)
    {
        for (int index = 0; index < button.ItemCount; index++)
            if (UiOptionButtonUtils.GetIdAt(button, index) == id)
                return index;
        return -1;
    }

    private static StringName ReadId(GDictionary payload, string key) =>
        payload[key].VariantType == Variant.Type.StringName
            ? payload[key].AsStringName()
            : new StringName(payload[key].AsString());

    private static int ReadInt(GDictionary payload, string key) => payload[key].AsInt32();

    private async Task Frames(int count = 6)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SignalName.ProcessFrame);
    }
}
