using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>Controlled production-content fixture for the actual board and hover overlay.</summary>
public partial class capture_lightbringer_healing_native : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private LightbringerHealingPreviewFixture _fixture;
    private BattleBoard2D _board;
    private CanvasLayer _hudLayer;
    private BattleHoverPreviewOverlay _overlay;
    private Label _title;
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        int exitCode = 0;
        try
        {
            string directory = System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
                throw new InvalidOperationException("Supply an absolute external MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR.");
            directory = Path.GetFullPath(directory);
            string project = Path.GetFullPath(ProjectSettings.GlobalizePath("res://")).TrimEnd(Path.DirectorySeparatorChar);
            if (directory.Equals(project, StringComparison.OrdinalIgnoreCase)
                || directory.StartsWith(project + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Native preview captures must be outside this checkout.");
            if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("Native rendering is required.");
            Directory.CreateDirectory(directory);
            DisplayServer.WindowSetSize(new(1600, 900));
            Root.ContentScaleSize = new(1600, 900);
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
            _fixture = new LightbringerHealingPreviewFixture();
            _board = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_board_2d.tscn")
                .Instantiate<BattleBoard2D>();
            Root.AddChild(_board);
            _board.MinimumCameraZoom = .35f; _board.SetViewportSize(new(1600, 900));
            _board.Configure(new BattleBoardSnapshotBuilder().Build(_fixture.State), _fixture.Source.GetAnchorCoord());
            _hudLayer = new CanvasLayer(); Root.AddChild(_hudLayer);
            _title = new Label { Position = new(28, 24), Text = "圣光使者 · 正式战斗悬停预览" };
            _title.AddThemeFontSizeOverride("font_size", 26); _hudLayer.AddChild(_title);
            _overlay = new BattleHoverPreviewOverlay { Position = new(1040, 40), CustomMinimumSize = new(520, 0) };
            _hudLayer.AddChild(_overlay);
            _overlay._Ready(); _overlay.CustomMinimumSize = new(520, 0);

            BattlePreview rescue = _fixture.Preview("rescue", _fixture.Ally);
            _overlay.ApplyPreview(_fixture.Hover("rescue", _fixture.Ally.GetAnchorCoord(), rescue));
            _title.Text = "持灯人救护 · 25% 最大生命、恐惧与中毒净化";
            await Capture(directory, "01-rescue.png");

            BattlePreview burst = _fixture.Preview("burst_exalted", _fixture.Source.GetAnchorCoord());
            _overlay.ApplyPreview(_fixture.Hover("burst_exalted", _fixture.Source.GetAnchorCoord(), burst));
            _title.Text = "极盛圣光爆发 · 敌方 8D6 光耀与四名友方 30% 治疗";
            await Capture(directory, "02-burst.png");

            var port = new LightbringerHealingSelectionPort(_fixture);
            using var selection = new GameRuntimeBattleSelection();
            selection.Setup(port);
            _test.True(port.Select(selection, "burst_exalted").Ok, "The formal upgraded burst slot is selectable.");
            selection.AttemptBattleMoveTo(_fixture.Source.GetAnchorCoord());
            _test.True(!_fixture.Source.HasStatusEffect("lightbringer_domain"), "Burst never creates the independent daily domain.");
            ReadySource();
            using var adapter = new BattleHudAdapter();
            adapter.SetupRuntimeContext(port);
            BattleHudSnapshot hud = adapter.BuildSnapshot(_fixture.State, _fixture.Source.GetAnchorCoord(), "", "", "",
                Array.Empty<Vector2I>(), 1, Array.Empty<StringName>(), "", "最后的持灯人", null);
            BattleHudSkillSlotSnapshot spentBurst = hud.SkillSlots.Single(slot => slot.SkillId == "equipment_lightbringer_burst_exalted");
            BattleHudSkillSlotSnapshot dailyDomain = hud.SkillSlots.Single(slot => slot.SkillId == "equipment_lightbringer_domain");
            _test.Eq(spentBurst.Tooltip?.Usage?.Remaining ?? -1, 0, "The real tooltip projects spent battle usage.");
            _test.Eq(dailyDomain.Tooltip?.Usage?.Remaining ?? -1, 1, "The daily domain remains unused after burst.");
            _overlay.Visible = false;
            var burstPanel = BattleSkillTooltipPanel.Create(spentBurst, null, new(520, 680));
            burstPanel.Position = new(90, 140); _hudLayer.AddChild(burstPanel);
            var domainPanel = BattleSkillTooltipPanel.Create(dailyDomain, null, new(520, 680));
            domainPanel.Position = new(850, 140); _hudLayer.AddChild(domainPanel);
            _title.Text = "正式技能说明 · 每战爆发 0/1 · 每日灯域 1/1";
            await Capture(directory, "03-independent-usage.png", requireOverlay: false);
            burstPanel.Free(); domainPanel.Free();

            _fixture.Enemy.ConcealmentState.DarknessFields.Add(new()
            { SourceKey = "native_darkness", ExpiresAtTu = 1000,
                Cells = new() { new(4, 3), new(5, 3), new(6, 3), new(7, 3) } });
            _board.Configure(new BattleBoardSnapshotBuilder().Build(_fixture.State), _fixture.Source.GetAnchorCoord());
            _title.Text = "普通圣光 · 魔法黑暗仍遮蔽覆盖格";
            _overlay.ApplyPreview(adapter.BuildHoverPreview(_fixture.State, new(6, 3), "", "",
                Array.Empty<Vector2I>(), null));
            await Capture(directory, "04-magical-darkness.png");
            _test.True(port.Select(selection, "domain").Ok, "The independent daily domain slot is selectable.");
            selection.AttemptBattleMoveTo(_fixture.Source.GetAnchorCoord());
            _test.True(_fixture.Source.HasStatusEffect("lightbringer_domain"), "The real daily command activates its source-bound domain.");
            _board.Configure(new BattleBoardSnapshotBuilder().Build(_fixture.State), _fixture.Source.GetAnchorCoord());
            _title.Text = "不灭灯域 · 仅压制半径三格内的魔法黑暗";
            _overlay.ApplyPreview(adapter.BuildHoverPreview(_fixture.State, new(6, 3), "", "",
                Array.Empty<Vector2I>(), null));
            await Capture(directory, "05-domain-suppression.png");
            ConsoleProcessOutput.WriteStandard($"Lightbringer healing native captures: {directory}");
        }
        catch (Exception ex) { _test.Fail($"Native Lightbringer healing capture crashed: {ex}"); exitCode = 1; }
        finally
        {
            if (_hudLayer != null && GodotObject.IsInstanceValid(_hudLayer)) { Root.RemoveChild(_hudLayer); _hudLayer.Free(); }
            _hudLayer = null; _overlay = null; _title = null;
            if (_board != null && GodotObject.IsInstanceValid(_board)) { Root.RemoveChild(_board); _board.Free(); }
            _board = null; _fixture?.Dispose(); _fixture = null;
            RequestTestExit(_test.Finish("Lightbringer healing native capture", exitCode));
        }
    }

    private void ReadySource()
    {
        _fixture.Source.SetCurrentAp(3);
        _fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        _fixture.State.active_unit_id = _fixture.Source.unit_id;
    }

    private async Task Capture(string directory, string name, bool requireOverlay = true)
    {
        for (int index = 0; index < 8; index++) await ToSignal(this, SignalName.ProcessFrame);
        if (requireOverlay)
        {
            _test.True(_overlay.Visible, "The actual hover overlay is visible before capture.");
            _test.True(new Rect2(Vector2.Zero, Root.Size).Encloses(_overlay.GetGlobalRect()),
                "The full healing preview fits inside the native viewport.");
        }
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(Path.Combine(directory, name)), Error.Ok, "The native frame saves to the external task capture directory.");
    }
}
