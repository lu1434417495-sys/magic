using System;
using System.Collections.Generic;
using Godot;

// Signal ownership regression: the viewport can exit after its board has already
// left the tree, while the panel and its outward subscriptions are still alive.
public partial class run_battle_hover_teardown_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private static readonly Vector2I HoverCoord = new(2, 3);
    private static readonly Vector2I InvalidCoord = new(-1, -1);

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestLiveAndRemovedBoard();
            TestQueuedPanel();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle hover teardown regression"));
        }
    }

    private BattleMapPanel CreatePanel()
    {
        BattleMapPanel panel = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
            "res://scenes/ui/battle_map_panel.tscn").Instantiate<BattleMapPanel>();
        Root.AddChild(panel);
        return panel;
    }

    private void TestLiveAndRemovedBoard()
    {
        BattleMapPanel panel = CreatePanel();
        BattleBoard2D board = panel._battle_board;
        var forwarded = new List<Vector2I>();
        panel.battle_cell_hovered += coord => forwarded.Add(coord);
        try
        {
            board.EmitSignal(BattleBoard2D.SignalName.battle_cell_hovered, HoverCoord);
            _test.Eq(forwarded.Count, 1, "在树内的棋盘必须正常转发悬停。");
            _test.True(forwarded.Contains(HoverCoord), "转发必须保留悬停坐标。");

            // Establish the hover owned by the board without requiring terrain,
            // unit art, a runtime or pointer picking for this lifetime contract.
            board._hovered_coord = HoverCoord;
            panel.map_viewport_container.EmitSignal(Control.SignalName.MouseExited);
            _test.Eq(forwarded.Count, 2, "正常离开视口必须转发清空悬停，供 HUD 恢复选中预览。");
            _test.True(forwarded.Contains(InvalidCoord), "正常离开视口必须发送无效坐标。");
            _test.Eq(board._hovered_coord, InvalidCoord, "正常离开视口应清空棋盘悬停状态。");

            board._hovered_coord = HoverCoord;
            board.GetParent().RemoveChild(board);
            _test.True(panel.IsInsideTree(), "重现拆卸顺序时父面板仍在树内。");
            _test.False(board.IsInsideTree(), "子棋盘已经退出场景树。");
            _test.True(board._controller == null, "真实棋盘退出应已释放 controller。");

            panel.map_viewport_container.EmitSignal(Control.SignalName.MouseExited);
            _test.Eq(forwarded.Count, 2, "棋盘退出后的 MouseExited 不得启动新的 HUD 刷新。");
            _test.Eq(board._hovered_coord, HoverCoord, "视口退出不得再写已退出棋盘的悬停状态。");
            board.EmitSignal(BattleBoard2D.SignalName.battle_cell_hovered, InvalidCoord);
            _test.Eq(forwarded.Count, 2, "仍接线的已退出棋盘信号不得转发到 runtime。");
        }
        finally
        {
            // Let the panel disconnect from the still-valid detached board first.
            panel.Free();
            if (GodotObject.IsInstanceValid(board))
                board.Free();
        }
    }

    private void TestQueuedPanel()
    {
        BattleMapPanel panel = CreatePanel();
        BattleBoard2D board = panel._battle_board;
        int forwarded = 0;
        panel.battle_cell_hovered += _ => forwarded++;
        try
        {
            board._hovered_coord = HoverCoord;
            panel.QueueFree();
            _test.True(board.IsInsideTree(), "排队删除时棋盘尚未退出，用于独立验证父面板边界。");
            panel.map_viewport_container.EmitSignal(Control.SignalName.MouseExited);
            board.EmitSignal(BattleBoard2D.SignalName.battle_cell_hovered, InvalidCoord);
            _test.Eq(forwarded, 0, "排队删除的面板不得接收或转发新的悬停工作。");
            _test.Eq(board._hovered_coord, HoverCoord, "排队删除的面板不得再修改棋盘悬停状态。");
        }
        finally
        {
            panel.Free();
        }
    }
}
