using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled battle setup, followed by real HUD input and per-frame visual checks.
// This is scene integration, not a complete application/player-journey E2E.
public partial class run_battle_movement_presentation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private E2eInputDriver _input;
    private BattleState _state;
    private BattleUnitState _mover;
    private Vector2I _start;
    private Vector2I _target;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            _input = new E2eInputDriver(this, _wait);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string saveDirectory = $"user://test_battle_movement/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(saveDirectory, $"{saveDirectory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"),
                Error.Ok, "创建测试世界。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors
                .First(anchor => anchor.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false);
            _state = Runtime.GetBattleState();
            _mover = _state.GetUnit(_state.GetAllyUnitIdsTyped()[0]);
            Runtime.CommandConfirmBattleStartTyped();
            _start = new(_state.map_size.X / 2 - 2, _state.map_size.Y / 2);
            _target = _start + new Vector2I(3, 0);

            foreach (Vector2I size in new[] { new Vector2I(1280, 720), new(3840, 2160) })
            {
                new DisplaySettingsService().ApplySettings(new(size, false), Root);
                PrepareTurn();
                await RenderBoard();
                await TestMoveThroughHud(size);
                await TestFacingChooserThroughHud(size);
            }
            await TestMixedQueueFinalSynchronization();
            await TestPlaybackCancellationAndBatchOrder();
        }
        catch (Exception exception) { _test.Fail($"Movement presentation: {exception}"); }
        finally
        {
            if (_input != null) await _input.ReleaseAllAsync();
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理本次测试独享的存档目录。");
            RequestTestExit(_test.Finish("Battle movement presentation regression"));
        }
    }

    private void PrepareTurn()
    {
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4);
            cell.SetHeightOffset(0);
            cell.SetTerrain("land");
            cell.prop_ids.Clear();
        }
        // A two-level ledge forces a detour; both shortest routes contain turns.
        _state.GetCell(_start + Vector2I.Right).SetBaseHeight(6);
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _mover.unit_id;
        _state.timeline.frozen = false;
        _mover.control_mode = "manual";
        _mover.battle_sprite_asset_id = "battle.unit.player.warrior";
        _mover.ResetTurnStateForTurnStartTyped();
        _mover.attribute_snapshot.SetValue(AttributeContentRules.MovePointCapacityBonus, 8);
        _mover.SetCurrentMovePoints(10);
        _mover.SetCurrentAp(2);
        _mover.SetFacing(BattleFacing.North);
        _test.True(Runtime.GetBattleRuntime()._grid_service.PlaceUnit(_state, _mover, _start, true),
            "移动者放在测试起点。");
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_start);
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();
        _test.Eq(_mover.GetMovePointCapacity(), 10, "移动展示案例应显式提供10点移动力容量。");
        _test.Eq(_mover.GetCurrentMovePoints(), 10, "刷新后的移动点应保留足够支付绕路路径的10点预算。");
    }

    private async Task RenderBoard()
    {
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(),
            600, "棋盘显示");
        await _wait.FramesAsync(4);
    }

    private async Task TestMoveThroughHud(Vector2I size)
    {
        BattleMovePathResult preview = Runtime.GetBattleRuntime()._movement_service
            .ResolveMovePathResultTyped(_mover, _target);
        _test.True(preview.Allowed && preview.Path.Count > 4, "目标必须通过带转弯的多格路线可达。");
        if (!preview.Allowed) throw new InvalidOperationException(preview.Message);
        Vector2[] anchors = preview.Path.Select(coord => Board._get_coord_anchor(coord)
            + Board._render_profile.unit_anchor_bias).ToArray();
        Node2D token = Board.unit_layer.GetNode<Node2D>(_mover.unit_id.ToString());
        await SaveCapture($"start_{size.X}x{size.Y}");
        Vector2 click = Board.CoordToViewportPosition(_target)
            + new Vector2(0, Board._render_profile.tile_half_size.Y * 0.6f * Board.GetCameraZoom());
        Task input = _input.ClickAtAsync(Panel.map_viewport_container, click);
        await _wait.UntilAsync(() => Panel.IsMovementPlaying, 120, "真实鼠标触发逐格移动");
        _test.Eq(_mover.GetAnchorCoord(), _target, "运行时仍同步完成正式规则结算。");
        _test.False(token.Position.IsEqualApprox(anchors[^1]), "播放开始时人物不能直接出现在终点。");
        _test.Eq(Board._pending_snapshot.GetUnit(_mover.unit_id).AnchorCoord, _start,
            "移动期间棋盘保留命令前的 detached 快照。");
        int tu = _state.timeline.current_tu;
        _test.False(_world._runtime_proxy.Advance(10), "播放中暂停自动时间推进。");
        _test.Eq(_state.timeline.current_tu, tu, "播放不能消耗额外 TU。");
        _test.False(_world._runtime_proxy.CommandBattleWaitOrResolve().Ok, "播放期间阻止连续行动。");
        _world.RenderFromRuntime(false);
        _test.True(Panel.IsMovementPlaying, "普通刷新不能截断路径。");

        var reached = new HashSet<int> { 0 };
        bool sawInterpolation = false;
        bool capturedMiddle = false;
        for (int frame = 0; Panel.IsMovementPlaying && frame < 900; frame++)
        {
            Vector2 position = token.Position;
            int atAnchor = Array.FindIndex(anchors, anchor => anchor.DistanceTo(position) < 0.05f);
            if (atAnchor >= 0) reached.Add(atAnchor);
            else sawInterpolation = true;
            if (atAnchor < 0)
            {
                int segment = Enumerable.Range(1, anchors.Length - 1).First(index =>
                    Geometry2D.GetClosestPointToSegment(position, anchors[index - 1], anchors[index])
                        .DistanceTo(position) < 0.05f);
                BattleFacing expectedFacing = BattleFacingRules.FaceVector(
                    preview.Path[segment] - preview.Path[segment - 1], BattleFacing.North);
                _test.Eq(token.GetMeta("facing").AsInt32(), (int)expectedFacing,
                    "移动的每一段在插值之前切换到该段面向。");
                BattleUnitFacingArt.TryGetFrames("battle.unit.player.warrior", out StringName[] frames);
                _test.True(ReferenceEquals(token.GetNode<Sprite2D>("UnitSprite").Texture,
                    EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(frames[(int)expectedFacing])),
                    "路径面向必须落实到真实贴图。");
            }
            bool onPath = Enumerable.Range(1, anchors.Length - 1).Any(index =>
                Geometry2D.GetClosestPointToSegment(position, anchors[index - 1], anchors[index])
                    .DistanceTo(position) < 0.05f);
            _test.True(onPath, "每一帧人物必须位于真实路径的相邻格线段上，不能穿过拐角。");
            if (!capturedMiddle && reached.Contains(2))
            {
                capturedMiddle = true;
                await SaveCapture($"middle_{size.X}x{size.Y}");
            }
            await _wait.NextFrameAsync();
        }
        await input;
        _test.False(Panel.IsMovementPlaying, "路径必须完成并释放输入门禁。");
        _test.True(sawInterpolation, "格子之间应有连续可见的位置变化。");
        for (int index = 1; index < anchors.Length - 1; index++)
            _test.True(reached.Contains(index), $"必须依次经过中间格 {preview.Path[index]}。");
        Node2D finalToken = Board.unit_layer.GetNode<Node2D>(_mover.unit_id.ToString());
        _test.True(finalToken.Position.IsEqualApprox(anchors[^1]), "最终人物与正式落点一致。");
        _test.Eq(Board._pending_snapshot.GetUnit(_mover.unit_id).AnchorCoord, _target,
            "播放完成后自动刷新最终快照。");
        _test.Eq(_mover.GetCurrentMovePoints(), 10 - preview.Cost, "移动力只支付一次正式费用。");
        _test.Eq(_mover.Facing, BattleFacingRules.FaceVector(preview.Path[^1] - preview.Path[^2], BattleFacing.North),
            "正式停止面向等于最后成功路径方向。");
        await SaveCapture($"finished_{size.X}x{size.Y}");
        ConsoleProcessOutput.WriteStandard($"Movement HUD {size}: {string.Join(" -> ", preview.Path)}; intermediate cells={reached.Count - 1}");
    }

    private async Task TestFacingChooserThroughHud(Vector2I size)
    {
        BattleFacing original = _mover.Facing;
        int ap = _mover.GetCurrentAp();
        int tu = _state.timeline.current_tu;
        await _input.TapKeyAsync(Key.Enter);
        await _wait.FramesAsync(3);
        _test.Eq(_state.PhaseKind, BattlePhaseKind.ChoosingFacing, "Enter进入结束面向选择。");
        Control chooser = Panel.FindChild("FacingChooser", true, false) as Control;
        _test.True(chooser?.IsVisibleInTree() == true, "实际界面显示脚边四向选择器。");
        AssertFacingChooserAlignment(chooser);
        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
        {
            Button button = chooser.GetNode<Button>($"Face{facing}");
            using (var motion = new InputEventMouseMotion { Position = button.GetGlobalRect().GetCenter(),
                GlobalPosition = button.GetGlobalRect().GetCenter() })
                button.GetViewport().PushInput(motion, inLocalCoords: true);
            await _wait.FramesAsync(2);
            _test.Eq(_mover.Facing, original, "悬停按钮不写入运行时面向。");
            _test.Eq(Board.unit_layer.GetNode<Node2D>(_mover.unit_id.ToString()).GetMeta("facing").AsInt32(),
                (int)facing, "四向悬停都可以预览贴图。");
            _test.False(Board.unit_layer.GetNode<Node2D>(_mover.unit_id.ToString()).TokenDirectionMarker().Visible,
                "四向选择期间不叠加脚下单箭头。");
            await SaveCapture($"facing_preview_{facing}_{size.X}x{size.Y}");
        }
        float originalZoom = Board.GetCameraZoom();
        int zoomStep = originalZoom < 3 ? 2 : -2;
        Board.ZoomViewport(zoomStep, Board.CoordToViewportPosition(_mover.GetAnchorCoord()));
        await _wait.FramesAsync(2);
        AssertFacingChooserAlignment(chooser);
        await SaveCapture($"facing_zoom_{size.X}x{size.Y}");
        Board.ZoomViewport(-zoomStep, Board.CoordToViewportPosition(_mover.GetAnchorCoord()));
        await _wait.FramesAsync(2);
        _test.True(Mathf.IsEqualApprox(Board.GetCameraZoom(), originalZoom), "对齐检查后恢复原缩放。");
        Board.ZoomViewport(-100, Board.CoordToViewportPosition(_mover.GetAnchorCoord()));
        await _wait.FramesAsync(2);
        AssertFacingChooserAlignment(chooser);
        await SaveCapture($"facing_minimum_zoom_{size.X}x{size.Y}");
        Board.ResetViewportCamera();
        await _wait.FramesAsync(2);
        using (var leave = new InputEventMouseMotion { Position = new Vector2(20, 300),
            GlobalPosition = new Vector2(20, 300) })
            chooser.GetViewport().PushInput(leave, inLocalCoords: true);
        await _wait.FramesAsync(2);
        await _input.TapKeyAsync(Key.Escape);
        _test.Eq(_state.PhaseKind, BattlePhaseKind.UnitActing, "Esc返回未结束行动。");
        _test.Eq(_mover.Facing, original, "取消预览保留真实面向。");
        _test.True(Board.unit_layer.GetNode<Node2D>(_mover.unit_id.ToString()).TokenDirectionMarker().Visible,
            "取消方向选择恢复脚下标记。");
        await _input.TapKeyAsync(Key.Enter);
        await _input.ClickAsync(chooser.GetNode<Button>("FaceNorth"));
        _test.Eq(_mover.Facing, BattleFacing.North, "点击方向按钮提交新面向。");
        _test.Eq(_state.PhaseKind, BattlePhaseKind.TimelineRunning, "方向提交才结束行动。");
        _test.Eq(_mover.GetCurrentAp(), ap, "选择面向不另外消费AP。");
        _test.Eq(_state.timeline.current_tu, tu, "UI选择不消耗TU。");
        await SaveCapture($"facing_confirmed_{size.X}x{size.Y}");
        ConsoleProcessOutput.WriteStandard($"Facing HUD {size}: hover, cancel, click confirmation PASS");
    }

    private void AssertFacingChooserAlignment(Control chooser)
    {
        Vector2 origin = chooser.GlobalPosition;
        Transform2D container = Panel.map_viewport_container.GetGlobalTransform();
        Vector2 ground = container * Board.CoordToViewportPosition(_mover.GetAnchorCoord());
        _test.True(origin.DistanceTo(ground) < .1f, "四向选择器中心跟随当前高度的真实脚锚。");
        Transform2D grid = Board.input_layer.GetGlobalTransform();
        Vector2 gridOrigin = container * (grid * Board.input_layer.MapToLocal(Vector2I.Zero));
        var buttonRects = new List<Rect2>();
        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
        {
            Vector2 gridEnd = container * (grid * Board.input_layer.MapToLocal(BattleFacingRules.Direction(facing)));
            Vector2 expected = (gridEnd - gridOrigin).Normalized();
            Rect2 rect = chooser.GetNode<Button>($"Face{facing}").GetGlobalRect();
            Vector2 actual = rect.GetCenter() - origin;
            _test.True(actual.Length() > 8 && actual.Normalized().Dot(expected) > .99999f,
                $"{facing} 方向按钮沿实际棋盘轴布置，缩放和显示比例不能改变角度。");
            _test.False(buttonRects.Any(other => other.Intersects(rect)), "四向按钮点击区域不能互相覆盖。");
            buttonRects.Add(rect);
        }
    }

    // This fixture controls already-settled runtime facts; it tests the scene's
    // projection protocol, independently of combat RNG and action capture.
    private async Task TestMixedQueueFinalSynchronization()
    {
        BattleUnitState firstTarget = BattleTestFixture.BuildUnit("cancel_first", "enemy", _start + Vector2I.Down, 2, 100);
        BattleUnitState queuedTarget = BattleTestFixture.BuildUnit("cancel_queued", "enemy", _start + new Vector2I(2, 2), 2, 100);
        _state.SetUnit(firstTarget);
        _state.SetUnit(queuedTarget);
        _state.enemy_unit_ids.Add(firstTarget.unit_id);
        _state.enemy_unit_ids.Add(queuedTarget.unit_id);
        Panel.SetProcess(false);
        try
        {
            foreach (string ending in new[] { "skip_before", "skip_after", "complete", "partial", "hidden", "replace" })
            {
                PrepareTurn();
                _mover.SetCurrentHp(BattleSkillTargetPlanRules.GetUnitMaxHp(_mover));
                firstTarget.SetCurrentHp(100);
                queuedTarget.SetCurrentHp(100);
                Runtime.GetBattleRuntime()._grid_service.PlaceUnit(_state, firstTarget, _start + Vector2I.Down, true);
                Runtime.GetBattleRuntime()._grid_service.PlaceUnit(_state, queuedTarget, _start + new Vector2I(2, 2), true);
                await RenderBoard();
                BattleActionUnitSnapshot sourceBefore = BattleActionUnitSnapshotCapture.Snapshot(_state, _mover);
                BattleActionUnitSnapshot firstBefore = BattleActionUnitSnapshotCapture.Snapshot(_state, firstTarget);
                BattleActionUnitSnapshot queuedBefore = BattleActionUnitSnapshotCapture.Snapshot(_state, queuedTarget);
                _mover.SetCurrentHp(sourceBefore.Hp - 3);
                firstTarget.SetCurrentHp(90);
                BattleActionUnitSnapshot sourceAfterContact = BattleActionUnitSnapshotCapture.Snapshot(_state, _mover);
                BattleActionUnitSnapshot firstAfter = BattleActionUnitSnapshotCapture.Snapshot(_state, firstTarget);
                Vector2I finalCoord = _start + new Vector2I(0, 2);
                Runtime.GetBattleRuntime()._grid_service.PlaceUnit(_state, _mover, finalCoord, true);
                Runtime.GetBattleRuntime()._grid_service.PlaceUnit(_state, queuedTarget, _start + new Vector2I(3, 2), true);
                queuedTarget.SetCurrentHp(0);
                BattleActionUnitSnapshot sourceFinal = BattleActionUnitSnapshotCapture.Snapshot(_state, _mover);
                BattleActionUnitSnapshot queuedFinal = BattleActionUnitSnapshotCapture.Snapshot(_state, queuedTarget);
                BattleActionPresentation[] facts =
                {
                    new BattleMeleeStrikePresentation(BattleMeleeStrikePresentationStyle.WeaponAttack,
                        sourceBefore, firstBefore, sourceAfterContact, firstAfter, firstAfter,
                        BattleFacing.South, true, false, false, 10, 0),
                    new BattleMovementPresentation(_mover.unit_id,
                        new[] { _start, _start + Vector2I.Down, finalCoord },
                        new[] { BattleFacing.North, BattleFacing.South, BattleFacing.South }, new[] { false, false, false }),
                    new BattleMeleeStrikePresentation(BattleMeleeStrikePresentationStyle.WeaponAttack,
                        sourceFinal, queuedBefore, sourceFinal, queuedFinal, queuedFinal,
                        BattleFacing.East, true, false, false, 100, 0),
                };
                int completed = 0;
                int requests = 0;
                BattleMapPanel.PresentationSynchronizationRequest oldRequest = default;
                void Requested(BattleMapPanel.PresentationSynchronizationRequest request) { requests++; oldRequest = request; }
                void Completed()
                {
                    completed++;
                    _test.False(Panel.IsPresentationBusy, ending + ": 完整投影后才通知结束并解锁。");
                    AssertFinalProjection();
                }
                void AssertFinalProjection()
                {
                    _test.Eq(Board._pending_snapshot.GetUnit(_mover.unit_id).AnchorCoord, finalCoord, ending + ": 未播放的移动也应用最终坐标。");
                    _test.Eq(Board._pending_snapshot.GetUnit(firstTarget.unit_id).CurrentHp, 90, ending + ": 当前动作目标HP对齐。");
                    _test.Eq(Board._pending_snapshot.GetUnit(queuedTarget.unit_id).CurrentHp, 0, ending + ": 队尾目标HP对齐。");
                    _test.False(Board._pending_snapshot.GetUnit(queuedTarget.unit_id).IsAlive, ending + ": 队尾死亡状态对齐。");
                    _test.True(Board.unit_layer.GetNodeOrNull<Node2D>(queuedTarget.unit_id.ToString())?.Visible != true,
                        ending + ": 未播死亡目标不留可见token。");
                    Node2D actorToken = Board.unit_layer.GetNode<Node2D>(_mover.unit_id.ToString());
                    _test.True(actorToken.Position.IsEqualApprox(Board._controller.PresentationPosition(sourceFinal)), ending + ": 当前参与者最终位置对齐。");
                    _test.Eq(actorToken.GetNode<Label>("HealthBarRoot/HealthBarTextLabel").Text,
                        $"{sourceFinal.Hp}/{sourceFinal.MaxHp}", ending + ": 当前参与者最终血条对齐。");
                    _test.Eq((int)Panel.hp_bar.Value, sourceFinal.Hp, ending + ": HUD在放行前与棋盘一起同步。");
                }
                Panel.PresentationPlaybackFinished += Completed;
                Panel.PresentationSynchronizationRequested += Requested;
                try
                {
                    _world.RenderFromRuntime(false, new BattlePresentationDelta(
                        BattlePresentationDirtyFlags.Hud | BattlePresentationDirtyFlags.Units,
                        new[] { _mover.unit_id, firstTarget.unit_id, queuedTarget.unit_id }, Array.Empty<Vector2I>(), facts));
                    _test.True(Panel.IsPresentationPlaying, ending + ": 混合队列实际开始。");
                    int tu = _state.timeline.current_tu;
                    if (ending == "skip_after")
                        for (int i = 0; i < 5; i++) Panel._Process(0.04);
                    if (ending == "hidden")
                    {
                        Panel.Visible = false;
                        _test.False(Panel.Visible, "隐藏取消不得回调重新显示面板。");
                        _test.False(Panel.IsPresentationPlaying, "隐藏清理播放器。");
                        _test.True(Panel.IsPresentationBusy, "隐藏期间保持待同步屏障。");
                        _test.Eq(requests, 0, "隐藏不请求会重新显示面板的世界刷新。");
                        _test.False(_world._runtime_proxy.Advance(10), "等待同步仍阻止TU推进。");
                        _test.False(_world._runtime_proxy.CommandBattleWaitOrResolve().Ok, "等待同步仍阻止命令。");
                        Panel.Visible = true;
                    }
                    else if (ending == "partial") Panel.RefreshUnits(_state, new[] { firstTarget.unit_id });
                    else if (ending == "replace")
                        Panel.ShowBattle(_state, _start, "", "", "", Array.Empty<Vector2I>(), Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
                    else if (ending == "complete")
                        for (int i = 0; i < 100 && Panel.IsPresentationPlaying; i++) Panel._Process(0.04);
                    else Panel.CancelPresentationPlayback();
                    // No test-side world refresh: the production completion protocol owns it.
                    _test.False(Panel.IsPresentationBusy, ending + ": 结束已完成最终同步。");
                    _test.Eq(completed, 1, ending + ": 一批动作只完成一次。");
                    _test.Eq(requests, ending == "replace" ? 0 : 1, ending + ": 只请求一次最终投影。");
                    _test.False(Panel.IsPresentationSynchronizationCurrent(oldRequest), ending + ": 完成后旧ticket失效。");
                    Panel.CancelPresentationPlayback();
                    _test.Eq(completed, 1, ending + ": 重复取消不重复完成。");
                    _test.Eq(_state.timeline.current_tu, tu, ending + ": 最终同步不推进TU。");
                    _test.Eq(_mover.GetCurrentHp(), sourceFinal.Hp, ending + ": 展示不重复结算伤害。");
                    AssertFinalProjection();
                }
                finally
                {
                    Panel.PresentationPlaybackFinished -= Completed;
                    Panel.PresentationSynchronizationRequested -= Requested;
                }
            }
        }
        finally { Panel.SetProcess(true); }
    }

    private async Task TestPlaybackCancellationAndBatchOrder()
    {
        PrepareTurn();
        await RenderBoard();
        Vector2I middle = _start + Vector2I.Down;
        var paths = new[]
        {
            new BattleMovementPresentation(_mover.unit_id, new[] { _start, middle },
                new[] { _mover.Facing, BattleFacing.South }, new[] { false, false }),
            new BattleMovementPresentation(_mover.unit_id, new[] { middle, middle + Vector2I.Right },
                new[] { BattleFacing.South, BattleFacing.East }, new[] { false, false }),
        };
        _test.True(Panel.PlayMovements(paths), "同一 batch 的多条路径可以顺序播放。");
        Node2D token = Board.unit_layer.GetNode<Node2D>(_mover.unit_id.ToString());
        for (int frame = 0; frame < 3; frame++) Board._controller.AdvanceMovement(10);
        _test.True(Panel.IsMovementPlaying, "大帧耗时也不能跳过整条批次。");
        _test.Eq(token.GetMeta("board_coord").AsVector2I(), middle, "第二段必须从第一段终点开始。");
        Panel.HideBattle();
        _test.False(Panel.IsMovementPlaying, "隐藏棋盘清理播放与节点引用。");
        await RenderBoard();
        _test.False(Panel.IsMovementPlaying, "重入棋盘不能重播旧路径。");
        Panel.PlayMovements(paths);
        Board.Configure(new BattleBoardSnapshotBuilder().Build(_state), _start);
        _test.False(Panel.IsMovementPlaying, "直接重新配置棋盘取消旧播放。");
        _test.True(Panel.IsPresentationBusy, "仅重建棋盘尚未证明HUD也已同步。");
        Panel._Process(0);
        _test.False(Panel.IsPresentationBusy, "宿主检测停止后完成棋盘与HUD同步。");
        _test.True(Panel.PlayMovements(paths), "退出测试必须处于真实播放中。");
        int closedCompletions = 0;
        Panel.PresentationPlaybackFinished += () => closedCompletions++;
        _world.QueueFree();
        await _wait.FramesAsync(2);
        _test.Eq(closedCompletions, 0, "关闭运行时不得回调已经销毁的宿主投影。");
        _world = null;
    }

    private async Task SaveCapture(string name)
    {
        if (DisplayServer.GetName() == "headless") return;
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_BATTLE_MOVEMENT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok,
            "保存原生移动画面。");
    }
}
