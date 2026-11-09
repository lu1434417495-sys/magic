using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

public partial class capture_bonus_step_native : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private BonusStepRuntimeFixture _fixture;
    private BattleMapPanel _panel;
    private GameSession _session;
    private GameRuntimeFacade _facade;
    private bool _presentationSynchronized;
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private async void Run()
    {
        using var adapter = new BattleHudAdapter();
        try
        {
            string output = RequireExternalDirectory();
            Directory.CreateDirectory(output);
            if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("Native rendering is required.");
            DisplayServer.WindowSetSize(new(3840, 2160)); Root.ContentScaleSize = new(1920, 1080);
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
            _fixture = new();
            _fixture.Actor.SetCurrentStamina(_fixture.Actor.attribute_snapshot.GetValue(AttributeService.STAMINA_MAX));
            _fixture.Hit();
            var context = _fixture.HudContext(); adapter.SetupRuntimeContext(context);
            _session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            _facade = new(); _facade.Setup(_session);
            _panel = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_map_panel.tscn").Instantiate<BattleMapPanel>();
            Root.AddChild(_panel); _panel.SetupRuntimeContext(null, _facade); _panel.SetupHudContext(context);
            _panel.PresentationSynchronizationRequested += SynchronizePresentation;
            _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _panel.ShowBattle(_fixture.State, _fixture.Actor.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
            ulong deadline = Time.GetTicksMsec() + 10000;
            while (_panel.IsLoadingBattle() && Time.GetTicksMsec() < deadline) await Frames(1);
            _test.True(_panel.IsBattleRenderContentReady(), "The production board reaches its native rendering state.");
            Apply(adapter);
            await Frames(8);
            var step = _panel.FindChild("BonusStepButton", true, false) as MenuButton;
            var skip = _panel.FindChild("SkipBonusStepButton", true, false) as Button;
            _test.True(step?.IsVisibleInTree() == true && !step.Disabled, "The exhausted activation displays its usable step menu.");
            _test.True(skip?.IsVisibleInTree() == true && !skip.Disabled, "The exclusive stage displays a usable skip action.");
            await Capture(output, "01-ap-zero-bonus-step.png");
            using var stepBatch = _fixture.IssueStep(new(3, 4));
            BattlePresentationDelta delta = BattlePresentationDeltaFactory.Create(stepBatch);
            bool playing = _panel.PlayPresentation(delta.ActionPresentations);
            _test.True(playing && _panel.IsMovementPlaying, "The actual command batch starts production movement playback.");
            if (!playing) throw new InvalidOperationException("The production panel refused the actual retreat movement batch.");
            deadline = Time.GetTicksMsec() + 10000;
            while (_panel.IsPresentationBusy && Time.GetTicksMsec() < deadline) await Frames(1);
            _test.True(_presentationSynchronized && !_panel.IsPresentationBusy,
                "Playback completion requests and receives a complete production board/HUD snapshot.");
            if (!_presentationSynchronized || _panel.IsPresentationBusy)
                throw new InvalidOperationException("Retreat playback did not complete its production synchronization barrier.");
            while (_panel.IsLoadingBattle() && Time.GetTicksMsec() < deadline) await Frames(1);
            _test.True(_panel.IsBattleRenderContentReady(), "The synchronized production board finishes rendering before capture.");
            await Frames(8);
            _test.Eq(_fixture.State.PhaseKind, BattlePhaseKind.ChoosingFacing, "The real step returns to original facing completion.");
            _test.True(step?.Visible == false, "The consumed step menu disappears.");
            var token = _panel._battle_board.FindChild(_fixture.Actor.unit_id.ToString(), true, false) as Node2D;
            _test.True(token?.HasMeta("board_coord") == true && token.GetMeta("board_coord").AsVector2I() == _fixture.Actor.GetAnchorCoord(),
                "The visible production token is synchronized to the actual retreat endpoint.");
            var endpoint = _fixture.Actor.GetAnchorCoord();
            var smoke = _panel._battle_board.FindChild($"ConcealmentSmoke_{endpoint.X}_{endpoint.Y}", true, false) as Polygon2D;
            _test.True(smoke?.IsVisibleInTree() == true && smoke.Color.A > 0,
                "The production concealment renderer draws visible smoke at the real endpoint.");
            await Capture(output, "02-actual-endpoint-smoke-facing.png");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally
        {
            if (_panel != null && GodotObject.IsInstanceValid(_panel))
            {
                _panel.PresentationSynchronizationRequested -= SynchronizePresentation;
                Root.RemoveChild(_panel); _panel.Free();
            }
            _panel = null;
            try { await Frames(1); } catch (Exception error) { _test.Fail(error.ToString()); }
            _fixture?.Dispose(); _fixture = null; _facade?.Dispose(); _facade = null;
            _session?.UnloadActiveWorld(); _session?.Dispose(); _session = null;
            RequestTestExit(_test.Finish("Bonus-step production HUD native capture"));
        }
    }
    private void Apply(BattleHudAdapter adapter) => _panel._apply_snapshot(adapter.BuildSnapshot(_fixture.State,
        _fixture.Actor.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "", "沙漠之蝎", null));
    private void SynchronizePresentation(BattleMapPanel.PresentationSynchronizationRequest request)
    {
        if (_panel?.IsPresentationSynchronizationCurrent(request) != true) return;
        // WorldMapSystem uses this same completion callback to redraw the full board
        // and HUD. Overlay-only refresh cannot synchronize unit placement or smoke.
        _panel.Refresh(_fixture.State, _fixture.Actor.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(),
            Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
        _presentationSynchronized = true;
    }
    private async Task Frames(int count)
    { for (int i = 0; i < count; i++) await ToSignal(this, SignalName.ProcessFrame); }
    private async Task Capture(string output, string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = Root.GetTexture().GetImage();
        _test.Eq(image.GetWidth(), 3840, "Native width is 3840.");
        _test.Eq(image.GetHeight(), 2160, "Native height is 2160.");
        _test.Eq(image.SavePng(Path.Combine(output, name)), Error.Ok, "Capture writes to the external task directory.");
    }
    private static string RequireExternalDirectory()
    {
        string value = System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
            throw new InvalidOperationException("Supply an absolute external MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR.");
        string output = Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar);
        string project = Path.GetFullPath(ProjectSettings.GlobalizePath("res://")).TrimEnd(Path.DirectorySeparatorChar);
        if (output.Equals(project, StringComparison.OrdinalIgnoreCase) || output.StartsWith(project + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Native captures must remain outside the checkout.");
        return output;
    }
}
