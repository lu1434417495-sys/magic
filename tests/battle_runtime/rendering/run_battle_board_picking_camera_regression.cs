using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_board_picking_camera_regression : LifecycleTestSceneTree
{
    private const string BoardScenePath = "res://scenes/ui/battle_board_2d.tscn";
    private const string PanelScenePath = "res://scenes/ui/battle_map_panel.tscn";

    private readonly TestHarness _test = new();
    private readonly BattleBoardSnapshotBuilder _snapshots = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            await TestUpperBodyPickingAndRaisedWallOcclusion();
            await TestSmoothCenterOnCoordAndManualInterruption();
            await TestPanelCameraPresentationAndSkillHeader();
        }
        catch (Exception exception)
        {
            _test.Fail($"Battle board picking/camera regression exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle board picking and camera regression"));
        }
    }

    private async Task TestUpperBodyPickingAndRaisedWallOcclusion()
    {
        BattleBoard2D board = null;
        BattleTestFixture fixture = null;
        try
        {
            var enemyCoord = new Vector2I(5, 5);
            var frontCoord = new Vector2I(6, 5);
            BattleUnitState ally = BattleTestFixture.BuildUnit("ally", "player", new Vector2I(2, 2));
            BattleUnitState enemy = BattleTestFixture.BuildUnit("enemy", "enemy", enemyCoord);
            enemy.battle_sprite_asset_id = "battle.unit.player.warrior";
            BattleUnitState front = BattleTestFixture.BuildUnit("front", "player", frontCoord);
            front.battle_sprite_asset_id = "battle.unit.player.warrior";

            fixture = BattleTestFixture.CreateFlatBattle(
                "picking_wall_occlusion",
                new Vector2I(11, 11),
                new[] { ally, front },
                new[] { enemy }
            );
            board = EngineAssetAccess
                .ResolveCodeAssetBorrowed<PackedScene>(BoardScenePath)
                .Instantiate<BattleBoard2D>();
            Root.AddChild(board);
            await Frames(2);
            board.SetViewportSize(new Vector2(1280, 720));
            board.Configure(_snapshots.Build(fixture.State), enemyCoord);
            await Frames(2);

            // 1. Find an opaque upper-body point above the enemy's ground diamond so
            //    ground-only picking would have resolved a rear tile, then verify hover,
            //    left-click, and right-click all resolve to enemyCoord.
            Vector2 upperBodyLocal = FindUpperBodyPoint(board, enemyCoord);
            _test.True(
                !float.IsNaN(upperBodyLocal.X),
                "应能定位到敌人位于地格上方的上半身可拾取像素。"
            );
            Vector2 upperBodyViewport = BoardLocalToViewport(board, upperBodyLocal);
            _test.Eq(
                board.ResolveHoverCoord(upperBodyViewport),
                enemyCoord,
                "悬停敌人上半身应解析为敌人所在格。"
            );

            Vector2I leftClicked = new(-1, -1);
            Vector2I rightClicked = new(-1, -1);
            void OnLeft(Vector2I coord) => leftClicked = coord;
            void OnRight(Vector2I coord) => rightClicked = coord;
            board.battle_cell_clicked += OnLeft;
            board.battle_cell_right_clicked += OnRight;
            _test.True(
                board.HandleViewportMouseButton(upperBodyViewport, (int)MouseButton.Left),
                "左键点击敌人上半身应被棋盘受理。"
            );
            _test.True(
                board.HandleViewportMouseButton(upperBodyViewport, (int)MouseButton.Right),
                "右键点击敌人上半身应被棋盘受理。"
            );
            board.battle_cell_clicked -= OnLeft;
            board.battle_cell_right_clicked -= OnRight;
            _test.Eq(leftClicked, enemyCoord, "左键点击敌人上半身必须与悬停解析到同一单位格。");
            _test.Eq(rightClicked, enemyCoord, "右键点击敌人上半身必须与悬停解析到同一单位格。");

            // 2. Place foreground RaisedWalls directly in front of enemyCoord and collect
            //    a point that hits the enemy body without walls, then assert the walls occlude it.
            List<Vector2> enemyBodyPointsWithoutWall = CollectUnitHitPoints(board, enemyCoord);
            _test.True(enemyBodyPointsWithoutWall.Count > 0, "无石墙时应能采样到敌人身体命中点。");

            foreach (Vector2I direction in new[] { Vector2I.Right, Vector2I.Down })
            {
                fixture.State.PutTemporaryEdgeFeature(
                    new BattleTemporaryEdgeFeatureState
                    {
                        OriginCoord = enemyCoord,
                        Direction = direction,
                        BindingId = "pick_wall",
                        ActionId = "pick_wall",
                        ExpiresAtTu = 100,
                        Feature = BattleEdgeFeatureState.MakeWall(),
                    },
                    refreshExisting: false,
                    maxActiveEdges: 0
                );
            }
            fixture.State.MarkRuntimeEdgesDirty();
            board.Configure(_snapshots.Build(fixture.State), enemyCoord);
            await Frames(2);

            BattleTerrainPaintLayer[] wallLayers = board
                .GetChildren()
                .OfType<BattleTerrainPaintLayer>()
                .Where(layer =>
                {
                    string name = layer.Name.ToString();
                    return name.StartsWith("RaisedWall_", StringComparison.Ordinal)
                        || name.StartsWith("WallEnd_", StringComparison.Ordinal)
                        || name.StartsWith("WallCap_", StringComparison.Ordinal);
                })
                .ToArray();
            _test.True(wallLayers.Length > 0, "临时石墙应生成 RaisedWall 前景绘制层。");

            Vector2 occludedLocal = new(float.NaN, float.NaN);
            foreach (Vector2 candidate in enemyBodyPointsWithoutWall)
            {
                if (
                    wallLayers.Any(layer =>
                        layer.Patches.Any(patch => Geometry2D.IsPointInPolygon(candidate, patch.Points))
                    )
                )
                {
                    occludedLocal = candidate;
                    break;
                }
            }
            _test.True(
                !float.IsNaN(occludedLocal.X),
                "应能找到同时位于后方敌人身体与前景石墙多边形内的遮挡采样点。"
            );

            Vector2 occludedViewport = BoardLocalToViewport(board, occludedLocal);
            _test.True(
                board.ResolveHoverCoord(occludedViewport) != enemyCoord,
                "被前景 RaisedWall 遮挡的后方单位像素不得穿透被悬停拾取。"
            );
            Vector2I occludedClick = new(-1, -1);
            void OnOccludedClick(Vector2I coord) => occludedClick = coord;
            board.battle_cell_clicked += OnOccludedClick;
            board.HandleViewportMouseButton(occludedViewport, (int)MouseButton.Left);
            board.battle_cell_clicked -= OnOccludedClick;
            _test.True(
                occludedClick != enemyCoord,
                "被前景 RaisedWall 遮挡的后方单位像素不得穿透被左键点击拾取。"
            );

            // 3. A unit standing IN FRONT of the RaisedWall remains pickable.
            Vector2 frontUpperLocal = FindUpperBodyPoint(board, frontCoord);
            _test.True(
                !float.IsNaN(frontUpperLocal.X),
                "位于石墙前方的单位仍应可拾取其上半身。"
            );
            Vector2 frontViewport = BoardLocalToViewport(board, frontUpperLocal);
            _test.Eq(
                board.ResolveHoverCoord(frontViewport),
                frontCoord,
                "石墙前方的单位悬停拾取不受后方石墙干扰。"
            );
        }
        finally
        {
            board?.Free();
            fixture?.Dispose();
        }
    }

    private async Task TestSmoothCenterOnCoordAndManualInterruption()
    {
        BattleBoard2D board = null;
        BattleTestFixture fixture = null;
        try
        {
            var startFocus = new Vector2I(2, 2);
            var farCoord = new Vector2I(11, 11);
            fixture = BattleTestFixture.CreateFlatBattle("smooth_camera", new Vector2I(14, 14));
            board = EngineAssetAccess
                .ResolveCodeAssetBorrowed<PackedScene>(BoardScenePath)
                .Instantiate<BattleBoard2D>();
            Root.AddChild(board);
            await Frames(2);
            board.SetViewportSize(new Vector2(1280, 720));
            board.Configure(_snapshots.Build(fixture.State), startFocus);
            await Frames(1);

            _test.True(board.ZoomViewport(3, new Vector2(640, 360)), "先设置手动缩放倍率。");
            float preservedZoom = board.GetCameraZoom();
            Vector2 startPosition = board.Position;

            _test.True(
                board.CenterOnCoord(farCoord, preserveZoom: true, instant: false),
                "CenterOnCoord 应启动平滑跟镜。"
            );
            _test.True(board.IsCameraSmoothing, "非 instant 调用应进入平滑跟镜状态。");
            _test.True(
                Mathf.IsEqualApprox(board.GetCameraZoom(), preservedZoom),
                "preserveZoom=true 时必须保留当前缩放倍率。"
            );
            _test.True(
                board.Position.IsEqualApprox(startPosition),
                "平滑跟镜在推进帧前不应瞬间瞬移到位。"
            );

            _test.True(board.StepCameraSmoothing(0.05), "推进单步应向目标平滑移动。");
            Vector2 midPosition = board.Position;
            _test.False(midPosition.IsEqualApprox(startPosition), "推进后镜头位置必须发生变化。");
            _test.True(
                Mathf.IsEqualApprox(board.GetCameraZoom(), preservedZoom),
                "平滑移动过程中缩放倍率保持不变。"
            );

            for (int step = 0; step < 60 && board.IsCameraSmoothing; step++)
                board.StepCameraSmoothing(0.05);
            _test.False(board.IsCameraSmoothing, "平滑跟镜最终应收敛并停止。");
            _test.True(board.IsCoordInViewport(farCoord), "收敛后目标格应位于视口内。");
            _test.True(
                Mathf.IsEqualApprox(board.GetCameraZoom(), preservedZoom),
                "收敛后缩放倍率依然保持不变。"
            );

            // Manual drag must immediately interrupt smooth follow and never fight back.
            _test.True(
                board.CenterOnCoord(startFocus, preserveZoom: true, instant: false),
                "再次发起平滑跟镜用于验证手动拖图打断。"
            );
            _test.True(board.IsCameraSmoothing, "打断前处于平滑跟镜状态。");
            board.BeginViewportPan(new Vector2(400, 300));
            _test.False(board.IsCameraSmoothing, "开始中键拖图时必须立即中断平滑跟镜。");
            _test.True(
                board.HandleViewportMouseMotion(new Vector2(480, 340), (int)MouseButtonMask.Middle),
                "拖图移动应正常平移镜头。"
            );
            board.EndViewportPan();
            Vector2 draggedPosition = board.Position;
            _test.False(board.StepCameraSmoothing(0.1), "中断后推进帧不应再拉回平滑目标。");
            _test.True(board.Position.IsEqualApprox(draggedPosition), "镜头不得与玩家抢夺位置。");

            // WASD pan and ResetViewportCamera also interrupt smooth follow.
            _test.True(board.CenterOnCoord(farCoord, preserveZoom: true, instant: false), "再次发起平滑居中到远端格应成功。");
            _test.True(board.IsCameraSmoothing, "发起平滑居中后应处于平滑状态。");
            board.PanViewportDirection(Vector2I.Left);
            _test.False(board.IsCameraSmoothing, "键盘平移必须立即中断平滑跟镜。");

            _test.True(board.CenterOnCoord(startFocus, preserveZoom: true, instant: false), "再次发起平滑居中到起点格应成功。");
            _test.True(board.IsCameraSmoothing, "发起平滑居中后应处于平滑状态。");
            board.ResetViewportCamera();
            _test.False(board.IsCameraSmoothing, "ResetViewportCamera 必须立即中断平滑跟镜。");
        }
        finally
        {
            board?.Free();
            fixture?.Dispose();
        }
    }

    private async Task TestPanelCameraPresentationAndSkillHeader()
    {
        BattleMapPanel panel = null;
        BattleTestFixture fixture = null;
        try
        {
            var allyCoord = new Vector2I(2, 2);
            var enemyCoord = new Vector2I(11, 11);
            var enemyDest = new Vector2I(10, 11);
            BattleUnitState ally = BattleTestFixture.BuildUnit("ally", "player", allyCoord);
            ally.display_name = "主角";
            BattleUnitState enemy = BattleTestFixture.BuildUnit("enemy", "enemy", enemyCoord);
            enemy.display_name = "远端敌兵";
            fixture = BattleTestFixture.CreateFlatBattle(
                "panel_camera_pick_header",
                new Vector2I(14, 14),
                new[] { ally },
                new[] { enemy }
            );
            fixture.State.active_unit_id = ally.unit_id;

            panel = EngineAssetAccess
                .ResolveCodeAssetBorrowed<PackedScene>(PanelScenePath)
                .Instantiate<BattleMapPanel>();
            Root.AddChild(panel);
            Root.Size = new Vector2I(1280, 720);
            panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            panel.ShowBattle(
                fixture.State,
                allyCoord,
                "",
                "",
                "",
                Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(),
                0,
                Array.Empty<StringName>(),
                ""
            );
            await WaitForBattleReveal(panel);

            // 1. Public cross-worker camera methods preserve zoom and focus target / active unit.
            _test.True(
                panel._battle_board.ZoomViewport(4, new Vector2(640, 360)),
                "放大棋盘使远端敌兵移出视口。"
            );
            float highZoom = panel._battle_board.GetCameraZoom();
            _test.True(
                panel.CenterBattleCameraOnActiveUnit(preserveZoom: true, instant: true),
                "CenterBattleCameraOnActiveUnit 应成功聚焦当前行动单位。"
            );
            _test.True(
                panel._battle_board.IsCoordInViewport(allyCoord),
                "聚焦活动单位后友军应在视口内。"
            );
            _test.False(
                panel._battle_board.IsCoordInViewport(enemyCoord),
                "高倍率聚焦 (2,2) 时 (11,11) 应在视口外，便于验证跟镜与队列点击。"
            );
            _test.True(
                Mathf.IsEqualApprox(panel._battle_board.GetCameraZoom(), highZoom),
                "CenterBattleCameraOnActiveUnit(preserveZoom:true) 必须保留缩放。"
            );

            // 2. Clicking timeline entry smoothly centers camera on that unit.
            Button enemyTimelineButton = panel.timeline_row
                .FindChild("TimelineEntryButton_2", recursive: true, owned: false) as Button;
            _test.True(enemyTimelineButton != null, "行动队列单位头像应渲染为可点击按钮。");
            if (enemyTimelineButton != null)
            {
                enemyTimelineButton.EmitSignal(BaseButton.SignalName.Pressed);
                _test.True(
                    panel._battle_board.IsCameraSmoothing,
                    "点击屏外敌方行动队列头像应启动平滑移镜。"
                );
                for (int step = 0; step < 60 && panel._battle_board.IsCameraSmoothing; step++)
                    panel._battle_board.StepCameraSmoothing(0.05);
                _test.True(
                    panel._battle_board.IsCoordInViewport(enemyCoord),
                    "点击行动队列头像收敛后，该敌方单位应进入视口。"
                );
                _test.True(
                    Mathf.IsEqualApprox(panel._battle_board.GetCameraZoom(), highZoom),
                    "点击行动队列头像定位镜头不得重置缩放倍率。"
                );
            }

            // 3. Off-screen movement auto-follows AND IsPresentationBusy allows zoom/drag while blocking clicks/hover.
            _test.True(
                panel.CenterBattleCameraOnCoord(allyCoord, preserveZoom: true, instant: true),
                "先回到友军视角以便触发屏外敌方移动自动跟镜。"
            );
            bool startedMovement = panel.PlayMovements(
                new[]
                {
                    new BattleMovementPresentation(
                        enemy.unit_id,
                        new[] { enemyCoord, enemyDest },
                        new[] { BattleFacing.West, BattleFacing.West },
                        new[] { false, false }
                    ),
                }
            );
            _test.True(startedMovement && panel.IsPresentationBusy, "应成功进入移动演出态。");
            _test.True(
                panel._battle_board.IsCameraSmoothing,
                "屏外敌方移动演出应自动触发平滑跟镜。"
            );
            _test.True(
                Mathf.IsEqualApprox(panel._battle_board.GetCameraZoom(), highZoom),
                "演出自动跟镜不得重置玩家当前缩放。"
            );

            // Wheel zoom during presentation must work.
            float zoomBeforeWheel = panel._battle_board.GetCameraZoom();
            panel.map_viewport_container.EmitSignal(
                Control.SignalName.GuiInput,
                new InputEventMouseButton
                {
                    ButtonIndex = MouseButton.WheelDown,
                    Pressed = true,
                    Position = new Vector2(640, 360),
                }
            );
            _test.True(
                panel._battle_board.GetCameraZoom() < zoomBeforeWheel,
                "演出期滚轮缩放必须放行。"
            );

            // Middle-mouse drag pan during presentation must work.
            Vector2 posBeforePan = panel._battle_board.Position;
            panel.map_viewport_container.EmitSignal(
                Control.SignalName.GuiInput,
                new InputEventMouseButton
                {
                    ButtonIndex = MouseButton.Middle,
                    Pressed = true,
                    Position = new Vector2(500, 400),
                }
            );
            panel.map_viewport_container.EmitSignal(
                Control.SignalName.GuiInput,
                new InputEventMouseMotion
                {
                    Position = new Vector2(420, 340),
                    ButtonMask = MouseButtonMask.Middle,
                }
            );
            panel.map_viewport_container.EmitSignal(
                Control.SignalName.GuiInput,
                new InputEventMouseButton
                {
                    ButtonIndex = MouseButton.Middle,
                    Pressed = false,
                    Position = new Vector2(420, 340),
                }
            );
            _test.False(
                panel._battle_board.Position.IsEqualApprox(posBeforePan),
                "演出期中键拖拽平移必须放行。"
            );

            // Left click and plain hover during presentation must still be blocked.
            int clicksDuringPresentation = 0;
            int hoversDuringPresentation = 0;
            void OnPanelClick(Vector2I _) => clicksDuringPresentation++;
            void OnPanelHover(Vector2I _) => hoversDuringPresentation++;
            panel.battle_cell_clicked += OnPanelClick;
            panel.battle_cell_hovered += OnPanelHover;
            Vector2 allyViewportPos = panel._battle_board.CoordToViewportPosition(allyCoord);
            panel.map_viewport_container.EmitSignal(
                Control.SignalName.GuiInput,
                new InputEventMouseMotion { Position = allyViewportPos }
            );
            panel.map_viewport_container.EmitSignal(
                Control.SignalName.GuiInput,
                new InputEventMouseButton
                {
                    ButtonIndex = MouseButton.Left,
                    Pressed = true,
                    Position = allyViewportPos,
                }
            );
            panel.battle_cell_clicked -= OnPanelClick;
            panel.battle_cell_hovered -= OnPanelHover;
            _test.Eq(clicksDuringPresentation, 0, "演出期不得放行会发命令的棋盘左键点击。");
            _test.Eq(hoversDuringPresentation, 0, "演出期不得放行普通悬停交互。");

            panel.CancelPresentationPlayback(BattleMapPanel.PresentationEndReason.Skipped);

            // 4. #6 SkillHeader & SkillSubtitleLabel visibility decoupled from the 3 equipment options.
            panel._apply_snapshot(BuildSelectedSkillSnapshotWithoutEquipment());
            await Frames(2);
            CheckButton ringToggle = panel.GetNode<CheckButton>("%EquipmentSpellOptionToggle");
            CheckButton preparedToggle = panel.GetNode<CheckButton>("%PreparedSpellOptionToggle");
            Control spellOptionsBox = panel.skill_header.GetNode<Control>("EquipmentSpellOptions");
            _test.True(
                panel.skill_header.Visible && panel.skill_subtitle_label.Visible,
                "未装备任何特殊装备时，选中技能仍应显示 SkillHeader 与 SkillSubtitleLabel。"
            );
            _test.Eq(
                panel.skill_subtitle_label.Text,
                "当前技能 火球术  ·  命中 85%  ·  伤害 6-12",
                "SkillSubtitleLabel 应正确显示当前技能副标题文本。"
            );
            _test.False(ringToggle.Visible, "未装备燃烧戒指时绝不能误显示燃烧戒指强化按钮。");
            _test.False(preparedToggle.Visible, "未触发预习减耗时预习开关必须保持隐藏。");
            _test.False(spellOptionsBox.Visible, "无任何法术装备选项时容器应保持隐藏。");

            panel._apply_snapshot(BuildIdleSnapshotWithoutEquipment());
            await Frames(1);
            _test.False(panel.skill_header.Visible, "未选中技能且无装备选项时 SkillHeader 应隐藏。");
            _test.False(ringToggle.Visible, "清空技能后燃烧戒指按钮仍保持隐藏。");
        }
        finally
        {
            if (panel != null)
            {
                panel.QueueFree();
                await Frames(1);
            }
            fixture?.Dispose();
        }
    }

    private async Task WaitForBattleReveal(BattleMapPanel panel)
    {
        ulong startedAtMsec = Time.GetTicksMsec();
        while (panel.IsLoadingBattle() && Time.GetTicksMsec() - startedAtMsec < 3000)
            await ToSignal(this, SignalName.ProcessFrame);
        await Frames(2);
        _test.False(panel.IsLoadingBattle(), "战斗面板应在限定时间内完成首次加载。");
    }

    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SignalName.ProcessFrame);
    }

    private static Vector2 BoardLocalToViewport(BattleBoard2D board, Vector2 boardLocal) =>
        board.Position + boardLocal * board.Scale;

    private static Vector2 FindUpperBodyPoint(BattleBoard2D board, Vector2I coord)
    {
        Vector2 anchor = board._get_coord_anchor(coord);
        for (float dy = -240.0f; dy <= -12.0f; dy += 4.0f)
        {
            for (float dx = -100.0f; dx <= 100.0f; dx += 4.0f)
            {
                Vector2 local = anchor + new Vector2(dx, dy);
                if (board._render_profile.PointHitsTopSurface(local, anchor))
                    continue;
                if (board._controller.PickHoveredUnit(local) == coord)
                    return local;
            }
        }
        return new Vector2(float.NaN, float.NaN);
    }

    private static List<Vector2> CollectUnitHitPoints(BattleBoard2D board, Vector2I coord)
    {
        var points = new List<Vector2>();
        Vector2 anchor = board._get_coord_anchor(coord);
        for (float dy = -240.0f; dy <= 40.0f; dy += 4.0f)
        {
            for (float dx = -110.0f; dx <= 110.0f; dx += 4.0f)
            {
                Vector2 local = anchor + new Vector2(dx, dy);
                if (board._controller.PickHoveredUnit(local) == coord)
                    points.Add(local);
            }
        }
        return points;
    }

    private static BattleHudSnapshot BuildSelectedSkillSnapshotWithoutEquipment() =>
        new(
            "战斗地图",
            "",
            new BattleHudRoundBadgeSnapshot("TU 12", "READY 1"),
            "手动",
            Array.Empty<BattleHudQueueEntrySnapshot>(),
            null,
            "火球术",
            "",
            "当前技能 火球术  ·  命中 85%  ·  伤害 6-12",
            new[]
            {
                new BattleHudSkillSlotSnapshot(
                    0,
                    false,
                    skillEntryId: "mage_fireball",
                    skillId: "mage_fireball",
                    displayName: "火球术",
                    shortName: "火球",
                    iconKey: "mage_fireball",
                    accentColor: Colors.OrangeRed,
                    isSelected: true
                ),
            },
            "",
            "命中 85%",
            BattlePresentationPayload.Empty,
            "85%",
            Array.Empty<int>(),
            "伤害 6-12",
            6,
            12,
            BattlePresentationPayload.Empty,
            "",
            "",
            Array.Empty<BattleHudFateBadgeSnapshot>(),
            "命中 85% · 伤害 6-12",
            "single_unit",
            1,
            1,
            0,
            false,
            false,
            new BattleHudCommandDockSnapshot(true, true, false, false),
            "左键选择目标释放",
            Array.Empty<string>(),
            new BattleHudEquipmentPanelSnapshot("", "", "", "", 0, false, "", null, null, "")
        );

    private static BattleHudSnapshot BuildIdleSnapshotWithoutEquipment() =>
        new(
            "战斗地图",
            "",
            new BattleHudRoundBadgeSnapshot("TU 12", "READY 1"),
            "手动",
            Array.Empty<BattleHudQueueEntrySnapshot>(),
            null,
            "技能矩阵",
            "",
            "当前单位 主角  ·  已装备技能 1",
            new[]
            {
                new BattleHudSkillSlotSnapshot(
                    0,
                    false,
                    skillEntryId: "mage_fireball",
                    skillId: "mage_fireball",
                    displayName: "火球术",
                    shortName: "火球",
                    iconKey: "mage_fireball",
                    accentColor: Colors.OrangeRed,
                    isSelected: false
                ),
            },
            "",
            "",
            BattlePresentationPayload.Empty,
            "",
            Array.Empty<int>(),
            "",
            0,
            0,
            BattlePresentationPayload.Empty,
            "",
            "",
            Array.Empty<BattleHudFateBadgeSnapshot>(),
            "",
            "single_unit",
            1,
            1,
            0,
            false,
            false,
            BattleHudCommandDockSnapshot.Empty,
            "选择技能或点击地面移动",
            Array.Empty<string>(),
            new BattleHudEquipmentPanelSnapshot("", "", "", "", 0, false, "", null, null, "")
        );
}
