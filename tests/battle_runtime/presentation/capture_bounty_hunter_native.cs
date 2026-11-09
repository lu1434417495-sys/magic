using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

/// <summary>Production content and BattleMapPanel; controlled P/HP fixture, not natural acquisition E2E.</summary>
public partial class capture_bounty_hunter_native : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private BountyHunterRuntimeFixture _fixture;
    private BattleMapPanel _panel;
    private GameSession _session;
    private GameRuntimeFacade _facade;
    private GameRuntimeBattleSelection _selection;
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
            DisplayServer.WindowSetSize(new(3840, 2160)); Root.ContentScaleSize = new(1920, 1080);
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
            _fixture = new BountyHunterRuntimeFixture();
            _fixture.Source.battle_sprite_asset_id = "battle.unit.player.warrior";
            var context = _fixture.HudContext(); adapter.SetupRuntimeContext(context);
            var port = new BountyHunterSelectionPort(_fixture);
            _selection = new GameRuntimeBattleSelection(); _selection.Setup(port);
            _test.True(port.Select(_selection, "basic_attack").Ok, "The native fixture selects the normal production weapon attack.");
            _session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            _facade = new GameRuntimeFacade(); _facade.Setup(_session);
            _panel = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_map_panel.tscn").Instantiate<BattleMapPanel>();
            Root.AddChild(_panel); _panel.SetupRuntimeContext(null, _facade); _panel.SetupHudContext(context);
            _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _panel.battle_hunt_capture_mode_selected += mode => _selection.SetHuntCaptureMode((EquipmentHuntCaptureMode)mode);
            _panel.ShowBattle(_fixture.State, _fixture.Source.GetAnchorCoord(), "basic_attack", "普通攻击", "",
                Array.Empty<Vector2I>(), Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
            ulong deadline = Time.GetTicksMsec() + 10000;
            while (_panel.IsLoadingBattle() && Time.GetTicksMsec() < deadline) await Frames(1);
            _test.False(_panel.IsLoadingBattle(), "The real battle panel finishes loading.");
            _test.True(_panel.IsBattleRenderContentReady(), "The production board is ready to render.");
            Apply(adapter); await Capture(directory, "01-marked-progress-zero.png", "缉捕 0/3");
            _fixture.SetPoints(3); Apply(adapter);
            _test.Eq(_panel.GetNode<OptionButton>("%HuntCaptureSelector").ItemCount, 3,
                "Native production menu offers none/complete/quick at half HP and P3.");
            await Capture(directory, "02-progress-three-both-modes.png", "条件 AC +2", "缉捕 3/3");
            _selection.SetHuntCaptureMode(EquipmentHuntCaptureMode.Quick); Apply(adapter);
            var selector = _panel.GetNode<OptionButton>("%HuntCaptureSelector");
            _test.True(selector.GetItemText(selector.Selected).Contains("支付后 P=1", StringComparison.Ordinal),
                "The selected quick-capture quote displays progress after payment.");
            await Capture(directory, "03-quick-selected-cost-defense.png", "缉捕 3/3");
            _selection.AttemptBattleMoveTo(_fixture.Prey.GetAnchorCoord()); _fixture.Prime(); Apply(adapter);
            _test.Eq(BattleEquipmentHuntRules.GetProgress(_fixture.State, _fixture.Source, _fixture.Group).Points, 1,
                "The real production command pays two progress.");
            await Capture(directory, "04-paid-progress-one-defense-lost.png", "缉捕 1/3", "本目标已用");
            ConsoleProcessOutput.WriteStandard($"Bounty hunter native captures (controlled production fixture): {directory}");
        }
        catch (Exception error) { _test.Fail(error.ToString()); exitCode = 1; }
        finally
        {
            if (_panel != null && GodotObject.IsInstanceValid(_panel)) { Root.RemoveChild(_panel); _panel.Free(); }
            _panel = null;
            try { await Frames(1); } catch (Exception error) { _test.Fail(error.ToString()); }
            _selection?.Dispose(); _selection = null; _fixture?.Dispose(); _fixture = null;
            _facade?.Dispose(); _facade = null; _session?.UnloadActiveWorld(); _session?.Dispose(); _session = null;
            RequestTestExit(_test.Finish("Bounty hunter native production HUD fixture", exitCode));
        }
    }

    private void Apply(BattleHudAdapter adapter)
    {
        BattleHudSnapshot snapshot = adapter.BuildSnapshot(_fixture.State, _fixture.Source.GetAnchorCoord(), "basic_attack", "普通攻击", "",
            Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "", "锁链契约·赏金猎人 · 正式 HUD 受控验证", null);
        _panel._apply_snapshot(snapshot);
        _panel.ApplyHuntCaptureSelection(_selection.GetHuntCaptureSelection());
    }
    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++) await ToSignal(this, SignalName.ProcessFrame);
    }
    private async Task Capture(string directory, string filename, params string[] fragments)
    {
        await Frames(8);
        var summary = _panel.GetNode<Label>("%EquipmentMeleeStatusLabel");
        _test.True(summary.IsVisibleInTree(), "The production Hunt status is visible.");
        foreach (string fragment in fragments) _test.True(summary.Text.Contains(fragment, StringComparison.Ordinal), "Native summary contains " + fragment);
        Rect2 viewport = new(Vector2.Zero, Root.ContentScaleSize);
        _test.True(viewport.Encloses(summary.GetGlobalRect()), "The full wrapped Hunt summary fits in the native viewport.");
        var selector = _panel.GetNode<OptionButton>("%HuntCaptureSelector");
        _test.True(selector.IsVisibleInTree() && viewport.Encloses(selector.GetGlobalRect()), "The actual capture menu fits in the native viewport.");
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.GetWidth(), 3840, "Native capture width is 3840.");
        _test.Eq(image.GetHeight(), 2160, "Native capture height is 2160.");
        _test.Eq(image.SavePng(Path.Combine(directory, filename)), Error.Ok, "The frame saves in the explicit external capture directory.");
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
            throw new InvalidOperationException("Native capture output must remain outside the checkout.");
        return directory;
    }
}
