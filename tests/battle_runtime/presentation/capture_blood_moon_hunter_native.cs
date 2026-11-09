using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using HunterFixture = run_blood_moon_retarget_regression.Fixture;

/// <summary>Controlled production-content fixture rendered by the actual BattleMapPanel.</summary>
public partial class capture_blood_moon_hunter_native : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private BattleMapPanel _panel;
    private HunterFixture _fixture;
    private GameSession _session;
    private GameRuntimeFacade _facade;
    private BattleSkillTooltipPanel _tooltip;
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        int exitCode = 0;
        using var adapter = new BattleHudAdapter();
        try
        {
            string directory = RequireExternalCaptureDirectory();
            if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("Native rendering is required.");
            Directory.CreateDirectory(directory);
            DisplayServer.WindowSetSize(new(3840, 2160));
            Root.ContentScaleSize = new(1920, 1080);
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
            _fixture = new HunterFixture();
            _fixture.Source.display_name = "血月猎人";
            _fixture.Ally.display_name = "银牙同伴";
            _fixture.Prey.display_name = "当前猎物";
            _fixture.NextPrey.display_name = "接猎目标";
            foreach (BattleUnitState unit in _fixture.State.GetUnitsTyped())
                unit.battle_sprite_asset_id = "battle.unit.player.warrior";
            _fixture.Begin(_fixture.Source);
            using (_fixture.Runtime.IssueCommand(_fixture.Command("designate_prey", _fixture.Prey))) { }
            var snapshot = GameSessionTestFactory.GetProcessSnapshot();
            var context = new SnapshotTestRuntime
            {
                BattleState = _fixture.State, BattleRuntime = _fixture.Runtime,
                SkillDefinitions = snapshot.Skills, ItemDefinitions = snapshot.Items,
                GearSetDefinitions = snapshot.GearSets, TraitDefinitions = snapshot.Traits,
                EquipmentAbilityBindings = snapshot.EquipmentAbilityBindings, WorldStep = 0,
            };
            adapter.SetupRuntimeContext(context);
            _session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            _facade = new GameRuntimeFacade();
            _facade.Setup(_session);
            _panel = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_map_panel.tscn")
                .Instantiate<BattleMapPanel>();
            Root.AddChild(_panel);
            _panel.SetupRuntimeContext(null, _facade);
            _panel.SetupHudContext(context);
            _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _panel.ShowBattle(_fixture.State, _fixture.Source.GetAnchorCoord(), "", "", "",
                Array.Empty<Vector2I>(), Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
            ulong deadline = Time.GetTicksMsec() + 10000;
            while (_panel.IsLoadingBattle() && Time.GetTicksMsec() < deadline) await NextFrame();
            _test.False(_panel.IsLoadingBattle(), "The production battle panel finishes its native reveal.");
            _test.True(_panel.IsBattleRenderContentReady(), "The actual board has finished loading its render content.");

            BattleHudSnapshot marked = adapter.BuildSnapshot(_fixture.State, _fixture.Source.GetAnchorCoord(), "", "", "",
                Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "", "血月猎人 · 正式战斗 HUD 受控验证", null);
            _test.True(marked.EquipmentMeleeStatus.SummaryText.Contains("猎物：当前猎物", StringComparison.Ordinal)
                && marked.EquipmentMeleeStatus.SummaryText.Contains("条件 AC +1", StringComparison.Ordinal),
                "Production HUD projection reports the current prey and its conditional defense.");
            _panel._apply_snapshot(marked);
            await Capture(directory, "01-current-prey-conditional-ac.png", "猎物：当前猎物", "条件 AC +1");

            _fixture.KillWithAlly(_fixture.Prey);
            _fixture.Prime(_fixture.Source);
            _test.True(_fixture.Source.EquipmentTemporalState.HasRetargetToken(HunterFixture.Group),
                "The actual allied final kill grants a continuation token.");
            BattleCommand designation = _fixture.Command("designate_prey", _fixture.NextPrey);
            BattlePreview free = _fixture.Runtime.PreviewCommand(designation);
            _test.True(free.allowed && free.HuntDesignation?.ApCost == 0,
                "The real next-prey command previews zero AP without consuming the token.");
            var entry = _fixture.Entry("designate_prey");
            StringName skillId = entry.EntryRef.SkillId;
            string name = snapshot.Skills[skillId].DisplayName;
            _panel.ShowBattle(_fixture.State, _fixture.Source.GetAnchorCoord(), skillId, name, "",
                new[] { _fixture.NextPrey.GetAnchorCoord() }, new[] { _fixture.NextPrey.GetAnchorCoord() }, 1,
                new[] { _fixture.NextPrey.unit_id }, "");
            BattleHudSnapshot continuation = adapter.BuildSnapshot(_fixture.State, _fixture.Source.GetAnchorCoord(), skillId, name, "",
                new[] { _fixture.NextPrey.GetAnchorCoord() }, 1, new[] { _fixture.NextPrey.unit_id }, "",
                "血月猎人 · 正式战斗 HUD 受控验证", free, entry.EntryRef.SkillEntryId);
            BattleHudSkillSlotSnapshot slot = continuation.SkillSlots.Single(value => value.SkillEntryId == entry.EntryRef.SkillEntryId);
            _test.Eq(slot.Tooltip?.Costs.ApCost ?? -1, 0, "The production skill tooltip projects the ready token's zero AP cost.");
            _panel._apply_snapshot(continuation);
            _tooltip = BattleSkillTooltipPanel.Create(slot, null, new(480, 680));
            _tooltip.Position = new(1390, 145);
            _panel.AddChild(_tooltip);
            await Frames(4);
            _test.True(new Rect2(Vector2.Zero, Root.ContentScaleSize).Encloses(_tooltip.GetGlobalRect()),
                "The production zero-AP skill tooltip fits inside the native viewport.");
            await Capture(directory, "02-free-retarget-zero-ap.png", "接猎凭证", "0 AP");
            ConsoleProcessOutput.WriteStandard($"Blood moon hunter native captures: {directory}");
        }
        catch (Exception exception) { _test.Fail($"Native blood moon hunter capture crashed: {exception}"); exitCode = 1; }
        finally
        {
            if (_panel != null && GodotObject.IsInstanceValid(_panel)) { Root.RemoveChild(_panel); _panel.Free(); }
            _panel = null; _tooltip = null;
            try { await NextFrame(); }
            catch (Exception exception) { _test.Fail($"Blood moon HUD cleanup failed: {exception}"); }
            _fixture?.Dispose(); _fixture = null;
            _facade?.Dispose(); _facade = null;
            _session?.UnloadActiveWorld(); _session?.Dispose(); _session = null;
            RequestTestExit(_test.Finish("Blood moon hunter native HUD capture", exitCode));
        }
    }

    private static string RequireExternalCaptureDirectory()
    {
        string value = System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
            throw new InvalidOperationException("Supply an absolute external MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR.");
        string directory = Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string project = Path.GetFullPath(ProjectSettings.GlobalizePath("res://")).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (directory.Equals(project, StringComparison.OrdinalIgnoreCase)
            || directory.StartsWith(project + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Native HUD captures must remain outside the checkout.");
        return directory;
    }
    private async Task NextFrame() => await ToSignal(this, SignalName.ProcessFrame);
    private async Task Frames(int count) { for (int index = 0; index < count; index++) await NextFrame(); }
    private async Task Capture(string directory, string name, params string[] requiredSummaryFragments)
    {
        await Frames(8);
        Label summary = _panel.GetNode<Label>("%EquipmentMeleeStatusLabel");
        _test.True(summary.IsVisibleInTree(), "The actual production equipment-status row is visible.");
        foreach (string fragment in requiredSummaryFragments)
            _test.True(summary.Text.Contains(fragment, StringComparison.Ordinal), $"Native status row contains {fragment}.");
        _test.True(new Rect2(Vector2.Zero, Root.ContentScaleSize).Encloses(summary.GetGlobalRect()),
            "The actual status row stays inside the native viewport.");
        if (summary.ClipText)
        {
            float width = summary.GetThemeFont("font").GetStringSize(summary.Text, HorizontalAlignment.Left,
                -1, summary.GetThemeFontSize("font_size")).X;
            _test.True(width <= summary.Size.X + 1, "The actual prey/continuation summary is fully readable without clipping.");
        }
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.GetWidth(), 3840, "Native capture uses the declared viewport width.");
        _test.Eq(image.GetHeight(), 2160, "Native capture uses the declared viewport height.");
        _test.Eq(image.SavePng(Path.Combine(directory, name)), Error.Ok, "The native frame saves to the owned external directory.");
    }
}
