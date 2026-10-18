using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>Native production-board fixture; captures only to an explicitly supplied external directory.</summary>
public partial class capture_battle_concealment_native : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private BattleBoard2D _board;
    private BattleGridService _grid;
    private BattleMapPanel _panel;
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            string directory = System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
                throw new InvalidOperationException("Set MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR to an absolute external task capture directory.");
            string resolved = Path.GetFullPath(directory);
            string project = Path.GetFullPath(ProjectSettings.GlobalizePath("res://"));
            if (resolved.StartsWith(project, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Native concealment captures must be outside the checkout.");
            Directory.CreateDirectory(resolved);
            if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("This fixture requires native rendering.");
            DisplayServer.WindowSetSize(new(1600, 900));
            Root.ContentScaleSize = new(1600, 900);
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
            var state = new BattleState { battle_id = "concealment_native", map_size = new(8, 6),
                timeline = new() { current_tu = 0 }, terrain_profile_id = "default" };
            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "day" }));
            for (int y = 0; y < 6; y++) for (int x = 0; x < 8; x++)
            {
                Vector2I coord = new(x, y);
                var cell = new BattleCellState { coord = coord };
                cell.SetBaseTerrain("land"); state.SetCell(coord, cell);
            }
            var player = Unit(state, "player", "player", "友方隐形轮廓", new(1, 2));
            var enemy = Unit(state, "enemy", "enemy", "隐形敌人", new(5, 2));
            var reference = Unit(state, "reference", "enemy", "可见参照", new(5, 4));
            state.ally_unit_ids.Add(player.unit_id);
            state.enemy_unit_ids.Add(enemy.unit_id);
            state.enemy_unit_ids.Add(reference.unit_id);
            state.active_unit_id = player.unit_id;
            _grid = new();
            var service = new BattleConcealmentService(state, _grid, () => 20);
            service.GrantInvisibility(player, "friendly_veil");
            service.GrantInvisibility(enemy, "enemy_veil");
            _board = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_board_2d.tscn")
                .Instantiate<BattleBoard2D>();
            Root.AddChild(_board);
            _board.MinimumCameraZoom = .35f;
            _board.SetViewportSize(new(1600, 900));
            var builder = new BattleBoardSnapshotBuilder();
            _board.Configure(builder.Build(state), player.GetAnchorCoord());
            await Capture(resolved, "01-friendly-outline-enemy-unknown.png");
            enemy.SetAnchorCoord(new(2, 2)); service.OnPositionChanged(enemy, false);
            _board.Configure(builder.Build(state), player.GetAnchorCoord());
            await Capture(resolved, "02-adjacent-located-invisible.png");
            service.PlaceSmoke(player, "smoke", new(3, 3), 2, 60);
            _board.Configure(builder.Build(state), player.GetAnchorCoord());
            await Capture(resolved, "03-smoke-boundary.png");
            service.Reveal(enemy);
            _board.Configure(builder.Build(state), player.GetAnchorCoord());
            await Capture(resolved, "04-revealed-enemy.png");
            Root.RemoveChild(_board); _board.Free(); _board = null;
            service.GrantInvisibility(enemy, "enemy_veil");
            state.GetCell(enemy.GetAnchorCoord()).SetOccupant(enemy.unit_id);
            player.ControlModeKind = BattleUnitControlMode.Manual;
            state.PhaseKind = BattlePhaseKind.UnitActing;
            _panel = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_map_panel.tscn")
                .Instantiate<BattleMapPanel>();
            Root.AddChild(_panel);
            _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _panel.ShowBattle(state, player.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
            ulong deadline = Time.GetTicksMsec() + 5000;
            while (_panel.IsLoadingBattle() && Time.GetTicksMsec() < deadline)
                await ToSignal(this, SignalName.ProcessFrame);
            _test.False(_panel.IsLoadingBattle(), "正式战斗面板完成揭示。");
            _panel.UpdateHoverPreview(state, enemy.GetAnchorCoord(), Array.Empty<Vector2I>(), "", "");
            for (int i = 0; i < 4; i++) await ToSignal(this, SignalName.ProcessFrame);
            var search = _panel.FindChildren("SearchButton", "Button", true, false).OfType<Button>().Single();
            _test.True(search.IsVisibleInTree() && search.Text.Contains("搜索"), "真实战斗面板显示正式搜索按钮。");
            _test.True(new Rect2(Vector2.Zero, Root.Size).Encloses(search.GetGlobalRect()), "搜索按钮完整位于原生视口内。");
            _test.True(_panel.hover_overlay.Visible, "近身定位的隐形目标显示正式目标悬停视图。");
            using (var adapter = new BattleHudAdapter())
            {
                var hover = adapter.BuildHoverPreview(state, enemy.GetAnchorCoord(), "", "", Array.Empty<Vector2I>(), null);
                _test.True(hover.TargetUnit?.AttributesText.Contains("被定位（隐形）") == true, "目标状态文本来自正式HUD定位投影。");
            }
            await Capture(resolved, "05-production-panel-search-and-invisible-target.png");
            _panel.UpdateHoverPreview(state, player.GetAnchorCoord(), Array.Empty<Vector2I>(), "", "");
            using (var adapter = new BattleHudAdapter())
            {
                var hover = adapter.BuildHoverPreview(state, player.GetAnchorCoord(), "", "", Array.Empty<Vector2I>(), null);
                _test.True(hover.TargetUnit?.AttributesText.Contains("隐形：剩余 60 TU") == true
                    && hover.TargetUnit.AttributesText.Contains("被定位"), "友方正式HUD显示隐形期限与被定位状态。");
            }
            await Capture(resolved, "06-production-panel-friendly-concealment-timers.png");
            ConsoleProcessOutput.WriteStandard($"Native concealment captures: {resolved}");
            Cleanup();
            RequestTestExit(_test.Finish("Battle concealment native"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure($"Battle concealment native crashed: {exception}");
            Cleanup();
            RequestTestExit(_test.Finish("Battle concealment native", 1));
        }
    }

    private async Task Capture(string directory, string name)
    {
        for (int i = 0; i < 8; i++) await ToSignal(this, SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(Path.Combine(directory, name)), Error.Ok, "原生截屏保存成功。");
    }

    private void Cleanup()
    {
        if (_panel != null && GodotObject.IsInstanceValid(_panel)) { Root.RemoveChild(_panel); _panel.Free(); }
        _panel = null;
        if (_board != null && GodotObject.IsInstanceValid(_board)) { Root.RemoveChild(_board); _board.Free(); }
        _board = null; _grid?.Dispose(); _grid = null;
    }

    private static BattleUnitState Unit(BattleState state, string id, string faction, string name, Vector2I coord)
    {
        var unit = new BattleUnitState { unit_id = id, faction_id = faction, display_name = name,
            battle_sprite_asset_id = "battle.unit.player.warrior" }.WithCombatResourcesForTest(hp: 100, ap: 3, isAlive: true);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        unit.attribute_snapshot.SetValue("action_points", 3);
        unit.SetAnchorCoord(coord); state.SetUnit(unit); return unit;
    }
}
