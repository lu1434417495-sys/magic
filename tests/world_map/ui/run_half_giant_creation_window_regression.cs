using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_half_giant_creation_window_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene CreationScene = GD.Load<PackedScene>(
        "res://scenes/ui/character_creation_window.tscn");

    private static readonly Dictionary<StringName, int> RawRoll = new()
    {
        ["strength"] = 10, ["agility"] = 10, ["constitution"] = 10,
        ["perception"] = 10, ["intelligence"] = 10, ["willpower"] = 10,
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            await TestWindowAndSubmission();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Half-giant creation window regression"));
        }
    }

    private async Task TestWindowAndSubmission()
    {
        CharacterCreationWindow window = CreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        try
        {
            await Frames();
            GameContentCatalog content = Root.GetNode<GameSession>("GameSession")
                .GetContentCatalogTyped();
            _test.True(content != null, "建卡窗口应取得正式内容目录。");
            if (content == null)
                return;
            window.SetContentCatalog(content);
            window.ShowWindow();
            window.name_input.Text = "半巨人建卡验证";
            window._on_name_confirmed();
            foreach ((StringName id, int value) in RawRoll)
                window._rolled_attributes[id] = value;
            window._enter_race_phase();
            await Frames(2);

            bool raceCardVisible = false;
            foreach (Node child in window.race_card_flow.GetChildren())
            {
                Button select = child.GetNodeOrNull<Button>("Select");
                if (select?.AccessibilityName == "半巨人")
                    raceCardVisible = true;
            }
            _test.True(raceCardVisible, "半巨人应显示为正式种族卡。");

            window._select_race_card("half_giant");
            window._enter_race_phase();
            await Frames(2);
            _test.Eq(window._selected_subrace_id, new StringName("standard_half_giant"),
                "应自动选择唯一标准半巨人亚种。");
            _test.Eq(window.subrace_variant_button.ItemCount, 1,
                "亚种选择只应有标准半巨人。");
            _test.Eq(UiOptionButtonUtils.GetIdAt(window.subrace_variant_button, 0),
                new StringName("standard_half_giant"), "亚种候选应使用正式ID。");
            await CaptureIfRequested(window, "half-giant-race");

            window._enter_age_phase();
            await Frames(2);
            await CaptureIfRequested(window, "half-giant-age");
            _test.Eq(window.age_stage_card_flow.GetChildCount(), 1,
                "年龄页只能选择18岁child阶段。");
            using GDictionary identityPayload = window._build_selected_identity_payload();
            _test.True(identityPayload.Count > 0, "年龄页应生成有效身份payload。");
            if (identityPayload.Count == 0)
                return;
            _test.Eq(ReadId(identityPayload, "race_id"), new StringName("half_giant"),
                "身份payload应携带真实种族ID。");
            _test.Eq(ReadId(identityPayload, "subrace_id"), new StringName("standard_half_giant"),
                "身份payload应携带真实亚种ID。");
            _test.Eq(identityPayload["age_years"].AsInt32(), 18,
                "身份payload应固定18岁。");
            _test.Eq(ReadId(identityPayload, "natural_age_stage_id"), new StringName("child"),
                "18岁应解析为child。");
            _test.True(window.age_preview_label.Text.Contains("G 18", StringComparison.Ordinal),
                "年龄预览应显示出生G18。");
            _test.True(window.age_preview_label.Text.Contains("当前种族生命骰：2d4", StringComparison.Ordinal),
                "年龄预览应只把2d4列为当前种族生命骰。");
            _test.True(window.age_preview_label.Text.Contains("下一阶段：G 100", StringComparison.Ordinal)
                && window.age_preview_label.Text.Contains("3d4", StringComparison.Ordinal),
                "年龄预览应标明下一阈值与未来骰池。");
            _test.True(window.age_preview_label.Text.Contains("未来收益（达到 G 100 后）：力量 +1", StringComparison.Ordinal),
                "未来力量收益应明确属于下一阶段。");

            string racePreview = window._build_race_preview_text(identityPayload);
            _test.True(racePreview.Contains("厚重身躯", StringComparison.Ordinal),
                "种族预览应显示正式被动特性。");
            _test.False(racePreview.Contains("titan", StringComparison.OrdinalIgnoreCase),
                "种族预览不得声称自动获得titan。");
            _test.True(racePreview.Contains("当前种族生命骰：2d4", StringComparison.Ordinal)
                && racePreview.Contains("下一阶段：G 100", StringComparison.Ordinal),
                "种族页应显示当前骰池和下一阶段。");
            string attributePreview = window._build_attribute_preview_text();
            _test.True(attributePreview.Contains("力量：10 -> 11", StringComparison.Ordinal),
                "属性预览应展示父种族力量加值。");
            _test.True(attributePreview.Contains("体质：10 -> 11", StringComparison.Ordinal),
                "属性预览应展示父种族体质加值。");
            _test.True(attributePreview.Contains("生命上限：14", StringComparison.Ordinal),
                "属性预览应展示2D4出生HP14。");

            window._enter_identity_options_phase();
            await Frames(2);
            _test.True(window.identity_options_label.Text.Contains("当前种族生命骰：2d4", StringComparison.Ordinal)
                && window.identity_options_label.Text.Contains("未来收益（达到 G 100 后）", StringComparison.Ordinal),
                "最终身份预览应分开当前生命骰与未来收益。");
            await CaptureIfRequested(window, "half-giant-final-preview");
            GDictionary submitted = null;
            window.character_confirmed += payload => submitted = payload;
            window._on_confirm_pressed();
            _test.True(submitted != null, "最终确认应发出建卡payload。");
            if (submitted == null)
                return;
            foreach ((StringName id, int value) in RawRoll)
                _test.Eq(submitted[id].AsInt32(), value,
                    $"最终payload应保留原始掷骰：{id}。");
            PartyMemberState member =
                CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                    "half_giant_ui", submitted, content.GetProgressionIdentityCatalogTyped());
            _test.True(member != null, "最终payload应被正式建卡服务接受。");
            if (member != null)
            {
                _test.Eq(member.GetCurrentHp(), 14, "窗口提交应得到14HP。");
                _test.Eq(member.racial_growth_points, 18, "窗口提交应初始化G18。");
            }
        }
        finally
        {
            window.QueueFree();
            await Frames();
        }
    }

    private static StringName ReadId(GDictionary payload, string key) =>
        payload[key].VariantType == Variant.Type.StringName
            ? payload[key].AsStringName()
            : new StringName(payload[key].AsString());

    private async Task CaptureIfRequested(CharacterCreationWindow window, string stem)
    {
        string directory = OS.GetEnvironment("MAGIC_HALF_GIANT_CREATION_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrWhiteSpace(directory))
            return;
        if (!Path.IsPathFullyQualified(directory))
            throw new InvalidOperationException("半巨人建卡截图目录必须是显式绝对路径。");
        string captureDirectory = Path.GetFullPath(directory);
        string projectDirectory = Path.GetFullPath(ProjectSettings.GlobalizePath("res://"));
        if (captureDirectory.StartsWith(
                projectDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)
            || string.Equals(captureDirectory, projectDirectory,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("半巨人建卡截图目录必须位于项目外。");

        Directory.CreateDirectory(captureDirectory);
        await Frames(24);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = window.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(captureDirectory,
            $"{stem}-{image.GetWidth()}x{image.GetHeight()}.png");
        _test.Eq(image.SavePng(path), Error.Ok, $"保存半巨人原生建卡截图：{stem}。");
        ConsoleProcessOutput.WriteStandard($"HALF_GIANT_CREATION_SCREENSHOT={path}");
    }

    private async Task Frames(int count = 6)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SignalName.ProcessFrame);
    }
}
