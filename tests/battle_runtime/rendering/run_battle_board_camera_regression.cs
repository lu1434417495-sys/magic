using System;
using Godot;

public partial class run_battle_board_camera_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private readonly BattleBoardSnapshotBuilder _snapshots = new();
    private readonly Vector2I _focus = new(6, 6);
    private BattleBoard2D _board;
    private BattleTestFixture _fixture;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _fixture = BattleTestFixture.CreateFlatBattle("camera_geometry", new(13, 13));
            foreach (BattleCellState cell in _fixture.State.Cells())
                cell.SetBaseHeight(4);
            _fixture.State.RebuildCellColumns();
            _fixture.State.MarkRuntimeEdgesDirty();
            _board = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/ui/battle_board_2d.tscn").Instantiate<BattleBoard2D>();
            Root.AddChild(_board);
            await ToSignal(this, SignalName.ProcessFrame);
            _board.SetViewportSize(new(1280, 720));
            Configure();

            TestUnchangedBoardPreservesManualFraming();
            TestFocusHeightPreservesScreenPositionAfterManualZoom();
            TestUnfocusedHeightDoesNotRecenter();
            TestFocusAndBattleChangesRecenter();
            TestResizeResetAndClear();
        }
        catch (Exception exception)
        {
            _test.Fail($"Battle board camera: {exception}");
        }
        finally
        {
            _board?.Free();
            _fixture?.Dispose();
            RequestTestExit(_test.Finish("Battle board camera regression"));
        }
    }

    private void TestUnchangedBoardPreservesManualFraming()
    {
        _test.True(_board.PanViewportDirection(Vector2I.Right), "玩家可以水平平移镜头。");
        _test.True(_board.PanViewportDirection(Vector2I.Down), "玩家可以垂直平移镜头。");
        _test.True(_board.ZoomViewport(2, new(520, 280)), "玩家可以改变镜头缩放。");
        Vector2 position = _board.Position;
        float zoom = _board.GetCameraZoom();
        Configure();
        _test.True(_board.Position.IsEqualApprox(position), "同战斗无几何变化的刷新保留玩家平移。");
        _test.True(Mathf.IsEqualApprox(_board.GetCameraZoom(), zoom), "同战斗刷新保留玩家缩放。");
    }

    private void TestFocusHeightPreservesScreenPositionAfterManualZoom()
    {
        // ZoomViewport does not fit the board. A cached zoom from the preceding
        // Configure would therefore introduce an extra displacement here.
        _test.True(_board.ZoomViewport(1, new(580, 320)), "高度变化前再次手动缩放。");
        Vector2 screenPosition = _board.CoordToViewportPosition(_focus);
        float zoom = _board.GetCameraZoom();
        foreach (int height in new[] { 3, 5, 4 })
        {
            SetHeight(_focus, height);
            Configure();
            _test.True(_board.CoordToViewportPosition(_focus).IsEqualApprox(screenPosition),
                $"同格高度变为 {height} 时保持目标原屏幕位置和玩家构图。");
            _test.True(Mathf.IsEqualApprox(_board.GetCameraZoom(), zoom), "地形升降不重置手动缩放。");
            _test.True(_board.IsCoordInViewport(_focus), "原本可见的焦点在地形升降后继续可见。");

            Vector2 position = _board.Position;
            Configure();
            _test.True(_board.Position.IsEqualApprox(position), "重复投影同一高度不能再次补偿镜头。");
        }
    }

    private void TestUnfocusedHeightDoesNotRecenter()
    {
        Vector2 position = _board.Position;
        float zoom = _board.GetCameraZoom();
        SetHeight(new(3, 3), 5);
        Configure();
        _test.True(_board.Position.IsEqualApprox(position), "非焦点的内部格升降不重置玩家镜头。");
        _test.True(Mathf.IsEqualApprox(_board.GetCameraZoom(), zoom), "非焦点高度变化保留缩放。");
    }

    private void TestFocusAndBattleChangesRecenter()
    {
        Vector2I nextFocus = _focus + Vector2I.Right;
        _board.Configure(_snapshots.Build(_fixture.State), nextFocus);
        AssertCentered(nextFocus, new(1280, 720), "焦点格改变仍跟随新焦点。");
        Configure();
        AssertCentered(_focus, new(1280, 720), "重新选择原焦点仍正常居中。");

        _test.True(_board.PanViewportDirection(Vector2I.Right), "新战斗前先移开镜头。");
        _fixture.State.battle_id = "camera_next_battle";
        Configure();
        AssertCentered(_focus, new(1280, 720), "新战斗即使焦点坐标相同也必须重新聚焦。");
    }

    private void TestResizeResetAndClear()
    {
        _board.SetViewportSize(new(3840, 2160));
        _board.PanViewportDirection(Vector2I.Down);
        _board.SetViewportSize(new(1280, 720));
        AssertCentered(_focus, new(1280, 720), "从 4K 缩回 720p 后重新聚焦。");
        _test.True(_board.IsCoordInViewport(_focus), "缩小视口后焦点仍可见。");

        float manualZoom = _board.GetCameraZoom();
        _board.PanViewportDirection(Vector2I.Right);
        _board.ResetViewportCamera();
        AssertCentered(_focus, new(1280, 720), "手动重置后重新聚焦。");
        _test.True(_board.GetCameraZoom() < manualZoom, "手动重置恢复当前视口的适配缩放。");

        _board.ClearBoard();
        SetHeight(_focus, 2);
        Configure();
        AssertCentered(_focus, new(1280, 720), "清空后再次绑定不能继承旧高度补偿。");
    }

    private void AssertCentered(Vector2I coord, Vector2 viewport, string message)
    {
        _test.True(_board.CoordToViewportPosition(coord).IsEqualApprox(viewport * new Vector2(0.5f, 0.44f)),
            message);
    }

    private void Configure() => _board.Configure(_snapshots.Build(_fixture.State), _focus);

    private void SetHeight(Vector2I coord, int height)
    {
        _fixture.State.GetCell(coord).SetBaseHeight(height);
        _fixture.State.RebuildCellColumns();
        _fixture.State.MarkRuntimeEdgesDirty();
    }
}
