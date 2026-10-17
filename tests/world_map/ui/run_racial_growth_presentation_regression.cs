using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_racial_growth_presentation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            TestCurrentAndFutureProjection(content.IdentityCatalog);
            await TestPartyMemberPanel(content);
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Racial growth presentation regression"));
        }
    }

    private void TestCurrentAndFutureProjection(ProgressionIdentityCatalogData catalog)
    {
        RacialGrowthDisplaySnapshot birth = RacialGrowthPresentation.Build(
            catalog, "half_giant", "standard_half_giant", 18);
        _test.True(birth != null, "G18应投影半巨人当前成长档。");
        if (birth == null)
            return;
        _test.Eq(birth.CurrentHitDieCount, 2, "G18当前种族骰数应为2。");
        _test.Eq(birth.HitDieSides, 4, "G18种族骰面数应为4。");
        _test.Eq(birth.NextStage?.MinimumPoints ?? -1, 100, "下一阈值应为G100。");
        _test.Eq(birth.NextHitDieCount, 3, "G100未来骰数应为3。");
        _test.True(birth.FutureAttributeDeltas.Any(delta =>
            delta.AttributeId == (StringName)"strength" && delta.Value == 1),
            "未来属性应只计算当前档到下一档的力量增量。");
        _test.False(birth.FutureAttributeDeltas.Any(delta =>
            delta.AttributeId == (StringName)"constitution"),
            "G100不应预告不存在的体质收益。");
        var birthLines = new List<string>();
        RacialGrowthPresentation.AppendLines(birthLines, birth);
        string birthText = string.Join("\n", birthLines);
        _test.True(birthText.Contains("当前种族生命骰：2d4", StringComparison.Ordinal),
            "当前骰池应单列。");
        _test.True(birthText.Contains("下一阶段：G 100", StringComparison.Ordinal)
            && birthText.Contains("3d4", StringComparison.Ordinal),
            "未来阈值和骰池应单列。");
        _test.True(birthText.Contains("未来收益（达到 G 100 后）：力量 +1；种族生命骰 +1d4", StringComparison.Ordinal),
            "未来增量不得混入已拥有的数值。");

        RacialGrowthDisplaySnapshot at220 = RacialGrowthPresentation.Build(
            catalog, "half_giant", "standard_half_giant", 220);
        _test.Eq(at220?.CurrentHitDieCount ?? 0, 5, "G220当前应为5d4。");
        _test.Eq(at220?.NextStage?.MinimumPoints ?? -1, 260, "G220下一阈值应为G260。");
        _test.Eq(at220?.NextHitDieCount ?? 0, 5, "G260仍应为5d4。");
        var at220Lines = new List<string>();
        RacialGrowthPresentation.AppendLines(at220Lines, at220);
        _test.False(string.Join("\n", at220Lines).Contains("种族生命骰 +", StringComparison.Ordinal),
            "G260没有新生命骰时不得声称骰池增加。");

        RacialGrowthDisplaySnapshot at260 = RacialGrowthPresentation.Build(
            catalog, "half_giant", "standard_half_giant", 260);
        _test.Eq(at260?.NextStage?.MinimumPoints ?? -1, 300, "G260下一阈值应为G300。");
        _test.Eq(at260?.NextHitDieCount ?? 0, 6, "G300未来应为6d4。");
        _test.True(at260?.FutureAttributeDeltas.Any(delta =>
            delta.AttributeId == (StringName)"constitution" && delta.Value == 1) == true,
            "G300的体质+1应只归入未来收益。");

        RacialGrowthDisplaySnapshot complete = RacialGrowthPresentation.Build(
            catalog, "half_giant", "standard_half_giant", 300);
        _test.True(complete?.NextStage == null, "G300应无下一阶段。");
        var completeLines = new List<string>();
        RacialGrowthPresentation.AppendLines(completeLines, complete);
        _test.True(completeLines.Contains("下一阶段：已达成长上限"),
            "封顶后应明确显示已完成成长。");
        _test.True(RacialGrowthPresentation.Build(catalog, "human", "common_human", 0) == null,
            "无G档案的种族不应显示空成长面板。");
    }

    private async Task TestPartyMemberPanel(ContentSnapshot content)
    {
        PartyMemberState member = CharacterCreationService
            .CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "half_giant_panel", BuildCreationPayload(), content.IdentityCatalog);
        _test.True(member != null, "人物面板回归前置：正式半巨人建卡应成功。");
        if (member == null)
            return;
        var party = new PartyState
        {
            leader_member_id = member.member_id,
            main_character_member_id = member.member_id,
            active_member_ids = new StringNameList { member.member_id },
        };
        party.SetMemberState(member);
        using var manager = new CharacterManagementModule();
        manager.setup(party, content.Skills, content.Professions, content.Achievements,
            content.Items, content.Quests, content.Traits, null, content.IdentityCatalog,
            content.GearSets);
        PartyManagementWindow window = GD.Load<PackedScene>(
            "res://scenes/ui/party_management_window.tscn").Instantiate<PartyManagementWindow>();
        Root.AddChild(window);
        try
        {
            window.SetItemDefs(content.Items);
            window.SetAchievementDefs(content.Achievements);
            window.SetSkillDefinitions(content.Skills);
            window.SetProfessionDefs(content.Professions);
            window.SetTraitDefs(content.Traits);
            window.SetIdentityCatalog(content.IdentityCatalog);
            window.ShowParty(PartyManagementViewBuilder.Capture(party, manager));
            window.GetNode<TabContainer>("%DetailsTabs").CurrentTab = 2;
            await Frames();
            _test.True(window.race_label.Text.Contains("种族成长度：G 18/300", StringComparison.Ordinal)
                && window.race_label.Text.Contains("当前种族生命骰：2d4", StringComparison.Ordinal),
                "人物种族页应显示当前G与实际种族生命骰。");
            _test.True(window.race_label.Text.Contains("下一阶段：G 100", StringComparison.Ordinal)
                && window.race_label.Text.Contains("未来收益（达到 G 100 后）", StringComparison.Ordinal),
                "人物种族页应分开显示下一阈值与未来收益。");
            await CaptureIfRequested(window, "half-giant-party-g18");

            member.SetRacialGrowth("half_giant_growth", 260, 0);
            window.SetPartyView(PartyManagementViewBuilder.Capture(party, manager));
            window.SelectMember(member.member_id);
            await Frames();
            _test.True(window.race_label.Text.Contains("当前种族生命骰：5d4", StringComparison.Ordinal)
                && window.race_label.Text.Contains("下一阶段：G 300", StringComparison.Ordinal)
                && window.race_label.Text.Contains("6d4", StringComparison.Ordinal),
                "刷新人物种族页后应按G260显示当前5d4与未来G300的6d4。");
            await CaptureIfRequested(window, "half-giant-party-g260");
        }
        finally
        {
            window.Free();
        }
    }

    private async Task CaptureIfRequested(PartyManagementWindow window, string stem)
    {
        string directory = OS.GetEnvironment("MAGIC_HALF_GIANT_PARTY_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrWhiteSpace(directory))
            return;
        if (!Path.IsPathFullyQualified(directory))
            throw new InvalidOperationException("半巨人人物截图目录必须是显式绝对路径。");
        string captureDirectory = Path.GetFullPath(directory);
        string projectDirectory = Path.GetFullPath(ProjectSettings.GlobalizePath("res://"));
        if (captureDirectory.StartsWith(
                projectDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)
            || string.Equals(captureDirectory, projectDirectory,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("半巨人人物截图目录必须位于项目外。");
        Directory.CreateDirectory(captureDirectory);
        await Frames(24);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = window.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(captureDirectory,
            $"{stem}-{image.GetWidth()}x{image.GetHeight()}.png");
        _test.Eq(image.SavePng(path), Error.Ok, $"保存半巨人人物面板截图：{stem}。");
        ConsoleProcessOutput.WriteStandard($"HALF_GIANT_PARTY_SCREENSHOT={path}");
    }

    private static GDictionary BuildCreationPayload() => new()
    {
        ["display_name"] = "Half-Giant Panel", ["race_id"] = "half_giant",
        ["subrace_id"] = "standard_half_giant", ["age_years"] = 18,
        ["biological_age_years"] = 18, ["astral_memory_years"] = 0,
        ["birth_at_world_step"] = 0, ["age_profile_id"] = "half_giant_age_profile",
        ["natural_age_stage_id"] = "child", ["effective_age_stage_id"] = "child",
        ["effective_age_stage_source_type"] = "", ["effective_age_stage_source_id"] = "",
        ["strength"] = 10, ["agility"] = 10, ["constitution"] = 10,
        ["perception"] = 10, ["intelligence"] = 10, ["willpower"] = 10,
        ["action_threshold"] = 30, ["reroll_count"] = 0,
    };

    private async Task Frames(int count = 6)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SignalName.ProcessFrame);
    }
}
