using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>Controlled fixture rendered by the production BattleMapPanel and tooltip.</summary>
public partial class capture_rusted_gear_native : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private RustedGearRuntimeFixture _fixture;
    private BattleMapPanel _panel;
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
            DisplayServer.WindowSetSize(new(3840, 2160)); Root.ContentScaleSize = new(1920, 1080);
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
            _fixture = new RustedGearRuntimeFixture();
            SnapshotTestRuntime context = _fixture.HudContext(); adapter.SetupRuntimeContext(context);
            _session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            _facade = new GameRuntimeFacade(); _facade.Setup(_session);
            _panel = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_map_panel.tscn").Instantiate<BattleMapPanel>();
            Root.AddChild(_panel); _panel.SetupRuntimeContext(null, _facade); _panel.SetupHudContext(context);
            _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _panel.ShowBattle(_fixture.State, _fixture.Source.GetAnchorCoord(), "", "", "",
                Array.Empty<Vector2I>(), Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
            ulong deadline = Time.GetTicksMsec() + 10000;
            while (_panel.IsLoadingBattle() && Time.GetTicksMsec() < deadline) await Frames(1);
            _test.False(_panel.IsLoadingBattle(), "Production battle panel finishes loading.");
            _test.True(_panel.IsBattleRenderContentReady(), "The actual battle board is render ready.");
            Apply(adapter, "pressure_guard");
            await Capture(directory, "01-initial-pressure-high-guard.png", "压力 2/6");
            _fixture.Execute("prime"); _fixture.Advance(60); _fixture.Execute("prime"); _fixture.Prime();
            _fixture.Execute("overdrive"); _fixture.Prime();
            Apply(adapter, "pressure_guard");
            _test.True(_tooltip != null, "A production resource tooltip is present.");
            await Capture(directory, "02-overdrive-discounted-guard.png", "过载余 180 TU", "压力 2/6");
            _fixture.Advance(240);
            Apply(adapter, "prime");
            await Capture(directory, "03-cooling-loading-available.png", "暂停承伤产压，仍可装填和消耗压力");
            _fixture.Execute("prime"); _fixture.Prime();
            Vector2I east = _fixture.Source.GetAnchorCoord() + Vector2I.Right;
            BattleCommand ventCommand = _fixture.Command("pressure_vent", east);
            BattlePreview ventPreview = _fixture.Runtime.PreviewCommand(ventCommand);
            if (ventPreview?.allowed != true || ventPreview.TargetCoordsTyped.Count == 0)
                throw new InvalidOperationException($"Formal eastward vent preview failed: {string.Join(" | ", ventPreview?.LogLinesTyped ?? Array.Empty<string>())}");
            _test.True(ventPreview.TargetCoordsTyped.All(coord => _fixture.Runtime.GetGridService().IsInside(_fixture.State, coord)),
                "The displayed effect cells come from the clipped canonical preview.");
            Apply(adapter, "pressure_vent");
            _tooltip.Position = new(30, 105);
            _panel.RefreshOverlayWithPreview(_fixture.State, east, "equipment_rusted_gear_pressure_vent", "破城排汽", "",
                new[] { east }, Array.Empty<Vector2I>(), 1, Array.Empty<StringName>(), "", ventPreview);
            var renderedArea = _panel._battle_board?._controller?._effect_preview_coords;
            _test.True(renderedArea != null && renderedArea.ToHashSet().SetEquals(ventPreview.TargetCoordsTyped),
                "The production board receives exactly the canonical barrier-clipped effect cells.");
            _test.True(_panel._battle_board?._controller?._target_highlight_layer?.GetChildren()
                .OfType<Polygon2D>().Count(node => node.Name.ToString().StartsWith("EffectPreview_", StringComparison.Ordinal))
                == ventPreview.TargetCoordsTyped.Count,
                "The production board draws a highlight for each actual effect cell.");
            await Capture(directory, "04-vent-cone.png", "压力 4/6");
            ConsoleProcessOutput.WriteStandard($"Rusted gear native captures: {directory}");
        }
        catch (Exception error) { _test.Fail($"Native rusted-gear capture failed: {error}"); exitCode = 1; }
        finally
        {
            if (_panel != null && GodotObject.IsInstanceValid(_panel)) { Root.RemoveChild(_panel); _panel.Free(); }
            _panel = null; _tooltip = null;
            try { await Frames(1); } catch (Exception error) { _test.Fail(error.ToString()); }
            _fixture?.Dispose(); _fixture = null; _facade?.Dispose(); _facade = null;
            _session?.UnloadActiveWorld(); _session?.Dispose(); _session = null;
            RequestTestExit(_test.Finish("Rusted gear production HUD native capture", exitCode));
        }
    }
    private void Apply(BattleHudAdapter adapter, string suffix)
    {
        if (_tooltip != null && GodotObject.IsInstanceValid(_tooltip)) { _panel.RemoveChild(_tooltip); _tooltip.Free(); }
        BattleHudSnapshot snapshot = run_equipment_battle_resource_hud_regression.Snapshot(adapter, _fixture);
        _panel._apply_snapshot(snapshot);
        BattleHudSkillSlotSnapshot slot = snapshot.SkillSlots.Single(value => value.SkillId == "equipment_rusted_gear_" + suffix);
        _tooltip = BattleSkillTooltipPanel.Create(slot, null, new(510, 730));
        _tooltip.Position = new(1370, 105); _panel.AddChild(_tooltip);
    }
    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++) await ToSignal(this, SignalName.ProcessFrame);
    }
    private async Task Capture(string directory, string name, params string[] fragments)
    {
        await Frames(8);
        Label summary = _panel.GetNode<Label>("%EquipmentMeleeStatusLabel");
        _test.True(summary.IsVisibleInTree(), "The formal equipment status row is visible.");
        foreach (string fragment in fragments) _test.True(summary.Text.Contains(fragment, StringComparison.Ordinal), $"Native HUD contains {fragment}.");
        Rect2 viewport = new(Vector2.Zero, Root.ContentScaleSize);
        _test.True(viewport.Encloses(summary.GetGlobalRect()), "Resource summary remains within the native viewport.");
        _test.True(viewport.Encloses(_tooltip.GetGlobalRect()), "Full resource tooltip remains within the native viewport.");
        float textWidth = summary.GetThemeFont("font").GetStringSize(summary.Text, HorizontalAlignment.Left,
            -1, summary.GetThemeFontSize("font_size")).X;
        _test.True(!summary.ClipText || textWidth <= summary.Size.X + 1, "The resource status summary is readable without clipped text.");
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.GetWidth(), 3840, "Capture uses native 3840 width.");
        _test.Eq(image.GetHeight(), 2160, "Capture uses native 2160 height.");
        _test.Eq(image.SavePng(Path.Combine(directory, name)), Error.Ok, "The capture saves only in the external owned directory.");
    }
    private static string RequireExternalCaptureDirectory()
    {
        string value = System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
            throw new InvalidOperationException("Supply an absolute external MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR.");
        string directory = Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string project = Path.GetFullPath(ProjectSettings.GlobalizePath("res://")).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (directory.Equals(project, StringComparison.OrdinalIgnoreCase) || directory.StartsWith(project + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Native captures must remain outside this checkout.");
        return directory;
    }
}
