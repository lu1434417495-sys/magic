using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled scene integration: production skill -> pending TU -> delta -> world/panel/player.
// Optional native captures use the real scene. This is not a production-main application E2E.
// godot --path . --script res://tests/world_map/runtime/run_heavy_blow_presentation_regression.cs
//   -- --visual --resolution=3840x2160 --capture-dir=<absolute directory>
// Add repeated --branch=hit --branch=height --branch=large for a focused capture run.
public partial class run_heavy_blow_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "warrior_heavy_blow";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor;
    private BattleUnitState _target;
    private BattleUnitState _secondActor;
    private BattleUnitState _secondTarget;
    private Vector2I _center;
    private string _captureDirectory;
    private bool _visual;
    private Vector2I? _requestedResolution;
    private readonly List<string> _requestedBranches = new();
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            ReadCaptureOptions();
            _wait = new E2eWait(this);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_heavy_blow_presentation/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享测试世界。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors
                .First(anchor => anchor.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();
            _center = new(_state.map_size.X / 2, _state.map_size.Y / 2);

            Vector2I size = _requestedResolution ?? new Vector2I(1280, 720);
            await SetResolution(size);
            if (_requestedBranches.Count > 0)
            {
                ConsoleProcessOutput.WriteStandard($"Heavy blow selected branches at {size}: "
                    + string.Join(",", _requestedBranches));
                foreach (string branch in _requestedBranches)
                    await TestRelease(branch, BattleFacing.North, size,
                        tier: branch switch { "tier2" => 2, "tier3" => 3, "tier5" => 5, _ => 1 },
                        frameDelta: branch == "stalled_frame" ? 10 : 0.02);
                return;
            }
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await TestRelease("hit", facing, size);
            foreach (string branch in new[] { "miss", "shield", "critical", "kill", "large", "height", "out_of_range" })
                await TestRelease(branch, BattleFacing.North, size);
            foreach (int tier in new[] { 2, 3, 5 })
                await TestRelease("tier" + tier, BattleFacing.West, size, tier);
            await TestRelease("stalled_frame", BattleFacing.South, size, frameDelta: 10);
            await TestLockedFacingRelease();
            await TestDamagePreservesWindup();
            await TestTemporalProgress();
            await TestInterruption();
            await TestMultiplePendingCasts();
            await TestCancellation();
            await TestRejectedCommand();

            if (_requestedResolution == null)
            {
                await SetResolution(new(3840, 2160));
                await TestRelease("hit", BattleFacing.West, new(3840, 2160), tier: 3);
                await TestRelease("large", BattleFacing.North, new(3840, 2160));
            }
        }
        catch (Exception exception) { _test.Fail($"Heavy blow presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Heavy blow presentation regression"));
        }
    }

    private void ReadCaptureOptions()
    {
        _captureDirectory = System.Environment.GetEnvironmentVariable("MAGIC_HEAVY_BLOW_CAPTURE_DIR");
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            if (argument == "--visual") _visual = true;
            else if (argument.StartsWith("--capture-dir=", StringComparison.Ordinal))
                _captureDirectory = argument["--capture-dir=".Length..];
            else if (argument.StartsWith("--branch=", StringComparison.Ordinal))
            {
                string branch = argument["--branch=".Length..];
                if (branch is not ("hit" or "miss" or "shield" or "critical" or "kill"
                    or "large" or "height" or "out_of_range" or "tier2" or "tier3" or "tier5" or "stalled_frame"))
                    throw new ArgumentException($"Unknown heavy blow release branch: {branch}");
                _requestedBranches.Add(branch);
            }
            else if (argument.StartsWith("--resolution=", StringComparison.Ordinal))
            {
                string[] dimensions = argument["--resolution=".Length..].Split('x');
                if (dimensions.Length != 2 || !int.TryParse(dimensions[0], out int width)
                    || !int.TryParse(dimensions[1], out int height) || width <= 0 || height <= 0)
                    throw new ArgumentException("--resolution must be WIDTHxHEIGHT.");
                _requestedResolution = new(width, height);
            }
        }
        if (_visual && string.IsNullOrEmpty(_captureDirectory))
            _captureDirectory = ProjectSettings.GlobalizePath("user://heavy_blow_native_captures");
        if (_visual && DisplayServer.GetName() == "headless")
            throw new InvalidOperationException("--visual requires a native Godot window.");
    }

    private async Task SetResolution(Vector2I size)
    {
        bool native = DisplayServer.GetName() != "headless";
        bool fullscreen = native && size == new Vector2I(3840, 2160)
            && DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen()) == size;
        new DisplaySettingsService().ApplySettings(new(size, fullscreen), Root);
        await _wait.FramesAsync(4);
        if (native)
        {
            _test.Eq(Root.Size, size, "原生画面采用请求的物理分辨率。");
            if (fullscreen) _test.Eq(Root.Mode, Window.ModeEnum.Fullscreen, "4K 显示器以全屏验证。");
            ConsoleProcessOutput.WriteStandard($"Heavy blow native window: {Root.Size}, {Root.Mode}");
        }
    }

    private void Prepare(string branch, BattleFacing facing = BattleFacing.North)
    {
        Panel.HideBattle();
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4);
            cell.SetHeightOffset(0);
            cell.SetTerrain("land");
            cell.SetPassable(true);
            cell.ClearOccupant();
            cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear();
            cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        _actor = Unit("heavy_actor", "player", _center + Vector2I.Left, "battle.unit.player.warrior");
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, 5);
        _actor.SetFacing(facing);
        _target = Unit("heavy_target", "enemy", _center, "battle.unit.player.shield_warrior");
        _target.SetFacing(BattleFacing.West);
        if (branch == "kill") _target.SetCurrentHp(8);
        if (branch == "shield") _target.ReplaceShieldStateTyped(200, 200, 1000, "test_shield", _target.unit_id, "test");
        if (branch == "large")
        {
            _target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _state.GetCell(_center + Vector2I.One).SetBaseHeight(5);
        }
        if (branch == "height") _state.GetCell(_center).SetBaseHeight(5);
        // Direct fixture authoring must replace the generated stacked columns and
        // invalidate their derived edges before placement or presentation reads.
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        var allies = new List<BattleUnitState> { _actor };
        var enemies = new List<BattleUnitState> { _target,
            Unit("heavy_sentinel", "enemy", new(0, 0), "battle.unit.player.archer") };
        _secondActor = null;
        _secondTarget = null;
        if (branch == "multiple")
        {
            _secondActor = Unit("heavy_second_actor", "player", _center + new Vector2I(-1, -2),
                "battle.unit.player.shield_warrior");
            _secondActor.SetKnownActiveSkillIds(new[] { SkillId });
            _secondActor.SetKnownSkillLevelTyped(SkillId, 5);
            _secondTarget = Unit("heavy_second_target", "enemy", _center + new Vector2I(0, -2),
                "battle.unit.player.warrior");
            allies.Add(_secondActor);
            enemies.Add(_secondTarget);
        }
        BattleTestFixture.InstallUnits(_state, allies, enemies);
        NativePresentationEquipmentFixture.EquipAuthoredWeapon(
            Runtime, _actor, "heavy_blow_presentation_member", "weapon_unique_axe_butcher_094");
        if (_secondActor != null)
            NativePresentationEquipmentFixture.EquipAuthoredWeapon(
                Runtime, _secondActor, "heavy_blow_second_presentation_member",
                "weapon_unique_axe_butcher_094");
        // Prime state-dependent equipment overlays before a windup captures its
        // interruption signature. Later timeline reconciliation must be identical.
        Runtime.GetBattleRuntime().ReconcileEquipmentTemporalState();
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        _state.timeline.tu_per_tick = 5;
        _state.timeline.ready_unit_ids.Clear();
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), new FixedHitMaxDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), branch == "miss"
            ? new FixedMissResolver() : branch == "critical" ? new FixedCriticalHitResolver() : new FixedHitResolver());
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard()
    {
        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        AssertTerrainSnapshotMatchesState();
        FrameActors();
        await _wait.FramesAsync(2);
        // Keep drawing the actual scene while advancing its production callback in
        // explicit increments, so contact checks do not depend on machine speed.
        Panel.SetProcess(false);
    }

    private void AssertTerrainSnapshotMatchesState()
    {
        BattleBoardRenderSnapshot snapshot = Board._pending_snapshot;
        foreach (BattleBoardCellSnapshot cell in snapshot.Cells.Values)
            _test.Eq(cell.Height, _state.GetCell(cell.Coord).current_height,
                "实际棋盘表面快照与夹具当前高度一致。");
        foreach (BattleBoardEdgeSnapshot edge in snapshot.Edges)
        {
            int originHeight = _state.GetCell(edge.OriginCoord).current_height;
            _test.Eq(edge.FromHeight, originHeight, "实际边面快照不能保留生成地图的旧堆叠高度。");
            BattleCellState neighbor = _state.GetCell(edge.NeighborCoord);
            if (neighbor != null && neighbor.current_height == originHeight)
                _test.False(edge.HasDropFace, "当前等高相邻地格之间不能保留旧悬崖面。");
        }
    }

    private void FrameActors()
    {
        Node2D actor = Token(_actor.unit_id);
        Node2D target = Token(_target.unit_id);
        if (actor == null) return;
        Vector2 viewport = Board._viewport_size;
        float zoom = Mathf.Clamp(viewport.Y / 720f * 1.25f, 1.25f, 4f);
        Board.ZoomViewport(Mathf.RoundToInt((zoom - Board.GetCameraZoom()) / 0.2f), viewport * 0.5f);
        Vector2 ground = Board._controller.PresentationGroundBias;
        for (int attempt = 0; attempt < 16; attempt++)
        {
            Vector2 actorFoot = actor.GetGlobalTransformWithCanvas() * ground;
            Vector2 targetFoot = target != null ? target.GetGlobalTransformWithCanvas() * ground : actorFoot;
            Vector2 current = (actorFoot + targetFoot) * 0.5f;
            float halfSpan = Mathf.Abs(actorFoot.Y - targetFoot.Y) * 0.5f;
            float desiredY = Mathf.Min(viewport.Y * 0.80f, viewport.Y - 40f - halfSpan);
            Board.BeginViewportPan(Vector2.Zero);
            Board.HandleViewportMouseMotion(new Vector2(viewport.X * 0.5f, desiredY) - current,
                (int)MouseButtonMask.Middle);
            Board.EndViewportPan();
            actorFoot = actor.GetGlobalTransformWithCanvas() * ground;
            targetFoot = target != null ? target.GetGlobalTransformWithCanvas() * ground : actorFoot;
            if (Mathf.Min(actorFoot.Y, targetFoot.Y) >= 40f
                && Mathf.Max(actorFoot.Y, targetFoot.Y) <= viewport.Y - 40f) break;
            // Keep using the public manual camera controls when production map
            // bounds clamp the pan or the actors span more than the viewport.
            if (!Board.ZoomViewport(-1, viewport * 0.5f)) break;
        }
        if (Board.GetViewport() is SubViewport viewportNode)
            viewportNode.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        foreach (BattleUnitState unit in new[] { _actor, _target })
        {
            Node2D token = Token(unit.unit_id);
            if (token == null) continue;
            Vector2 foot = token.GetGlobalTransformWithCanvas() * Board._controller.PresentationGroundBias;
            _test.True(foot.Y <= token.GetViewportRect().End.Y,
                "下移测试镜头后人物脚底仍位于原生棋盘视口内。");
        }
    }

    private async Task<BattleWindupPresentation> StartAndConfirm(int tier = 1,
        BattleFacing finalFacing = BattleFacing.North, string capture = null)
    {
        RuntimeCommandResult result = _world._runtime_proxy.IssueBattleCommand(Command(_actor, _target, tier));
        _test.True(result.Ok && Panel.IsPresentationPlaying, "真实蓄力确认自动播放短起手。");
        BattleWindupPresentation started = WindupFacts(Runtime.GetLastCommandBattlePresentationDelta()).Single();
        _test.Eq(started.Kind, BattleWindupPresentationKind.Started, "命令只记录实际开始事实。");
        _test.Eq(started.CastSequence, _actor.pending_cast.CastSequence, "起手关联真实 pending 序号。");
        _test.Eq(started.Tier, tier, "事实保留全部挡位，不按视觉强度截断。");
        _test.Eq(_state.PhaseKind, BattlePhaseKind.ChoosingFacing, "蓄力耗尽 AP 后进入朝向选择。");
        await DrainPresentation(capture == null ? null : capture + "_prepare");
        _test.Eq(_state.PhaseKind, BattlePhaseKind.ChoosingFacing, "短起手结束保留朝向选择。");
        _test.True(Visual(_actor.unit_id) != null, "起手结束从正式快照恢复持续蓄力。");
        ConfirmFacing(_actor, finalFacing);
        _test.Eq(_state.PhaseKind, BattlePhaseKind.TimelineRunning, "正式确认朝向后返回时间线。");
        _test.Eq(_actor.Facing, finalFacing, "玩家确认的防御朝向写回 runtime。");
        _test.False(Panel.IsPresentationPlaying, "持续蓄力不占短动作队列。");
        _test.True(Token(_actor.unit_id)?.GetNodeOrNull<Node>("WindupIndicator") != null,
            "持续状态有真实可见指示节点。");
        await _wait.NextFrameAsync();
        FrameActors();
        BattleWindupChargeCells cells = ChargeCells(_actor.unit_id);
        Control healthBar = Token(_actor.unit_id).GetNode<Control>("HealthBarRoot");
        _test.Eq(cells.CellCount, tier * 2, "当前力量每挡十 TU，人物上方每五 TU 对应一格。");
        _test.Eq(cells.FilledCellCount, 0, "刚开始蓄力所有格子为空。");
        _test.Eq(cells.Heat, BattleWindupChargeHeat.Low,
            "即使选择长蓄力，尚未实际积蓄时也不提前显示高压颜色。");
        _test.False(Token(_actor.unit_id).GetNode<Label>("WindupIndicator/WindupLabel").Visible,
            "普通蓄力只显示格子，不再叠加档位和准备量文本。");
        _test.True(cells.GetGlobalRect().End.Y <= healthBar.GetGlobalRect().Position.Y,
            "蓄力格子位于血条上方，不覆盖血条。");
        Rect2 labelCanvas = CanvasRect(cells);
        Rect2 viewport = cells.GetViewportRect();
        _test.True(labelCanvas.Position.X >= viewport.Position.X && labelCanvas.End.X <= viewport.End.X
            && labelCanvas.Position.Y >= viewport.Position.Y + 40 && labelCanvas.End.Y <= viewport.End.Y,
            "蓄力格子完整位于截图画布内，并避开顶部 TU 区域。");
        WriteNativeLayoutDiagnostics(cells, healthBar);
        AssertHeldPoseAnchoredAtFeet(finalFacing);
        if (capture != null) await SaveCapture(capture + "_holding");
        return started;
    }

    private void AssertHeldPoseAnchoredAtFeet(BattleFacing facing)
    {
        var indicator = Token(_actor.unit_id).GetNode<BattleWindupIndicator>("WindupIndicator");
        Sprite2D body = Token(_actor.unit_id).GetNode<Sprite2D>("UnitSprite");
        Transform2D held = body.Transform;
        indicator.Suspend();
        Transform2D standing = body.Transform;
        indicator.Resume();
        Vector2 ground = Board._controller.PresentationGroundBias;
        Vector2 feet = standing.AffineInverse() * ground;
        _test.True((held * feet).DistanceTo(ground) <= 0.5f,
            "蓄力后仰与下沉绕脚底进行，脚底不离开原格。");
        float lean = held.Rotation - standing.Rotation;
        _test.True(Mathf.Abs(lean) >= Mathf.DegToRad(1.5f)
                && Mathf.Sign(lean) == BattleHeavyBlowVisualProfile.LeanBackSign(facing),
            "蓄力姿态朝确认面向的反方向后仰，幅度肉眼可见。");
    }

    private void ConfirmFacing(BattleUnitState unit, BattleFacing facing)
    {
        RuntimeCommandResult result = _world._runtime_proxy.IssueBattleCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.ConfirmFacing, unit_id = unit.unit_id, Facing = facing,
        });
        _test.True(result.Ok, "短动作完成后原生命令允许确认朝向。");
    }

    private async Task TestRelease(string branch, BattleFacing facing, Vector2I size,
        int tier = 1, double frameDelta = 0.02)
    {
        Prepare(branch, facing);
        await RenderBoard();
        string capture = $"{branch}_{facing}_{size.X}x{size.Y}_tier{tier}";
        BattleWindupPresentation started = await StartAndConfirm(tier, facing, capture);
        if (branch == "out_of_range")
        {
            _test.True(Runtime.GetBattleRuntime().GetGridService().MoveUnit(_state, _target, _center + new Vector2I(3, 0)),
                "目标通过真实网格 owner 移出近战范围。");
            Runtime.RefreshBattleRuntimeState();
            _world.RenderFromRuntime(false);
            _test.True(_actor.HasPendingCast(), "目标离开范围不提前中断蓄力。");
        }
        string oldHp = HpText(_target.unit_id);
        Vector2 actorPosition = Token(_actor.unit_id).Position;
        Vector2 targetPosition = Token(_target.unit_id).Position;
        BattleWindupPresentation released = (await AdvanceUntilWindupAction(capture: capture)).Single();
        _test.Eq(released.Kind, BattleWindupPresentationKind.Released, "真实 TU 到期生成释放事实。");
        _test.Eq(released.CastSequence, started.CastSequence, "开始和释放使用同一施法序号。");
        _test.Eq(released.SourceBefore.SpriteAssetId, _actor.battle_sprite_asset_id, "使用实际施术者外观。");
        _test.Eq(released.AttackCompleted, branch != "out_of_range", "超距收招不能伪装成已执行攻击。");
        _test.Eq(released.Hit, branch is not "miss" and not "out_of_range", "命中事实来自实际检定。");
        _test.Eq(released.CriticalHit, branch == "critical", "暴击事实来自实际检定。");
        _test.Eq(released.TargetDied, branch == "kill", "击杀来自真实接触快照。");
        if (released.AttackCompleted)
        {
            BattleWindupChargeCells full = ChargeCells(_actor.unit_id);
            _test.True(full != null && full.FilledCellCount == full.CellCount,
                "实际蓄力到期，挥击起手先显示全部格子填满。");
            await SaveCapture(capture + "_full");
        }
        _test.Eq(HpText(_target.unit_id), oldHp, "逻辑已结算时画面仍保留接触前 HP。");
        if (branch == "large")
        {
            _test.Eq(released.TargetBefore.FootprintHeights.Count, 4, "大体型接触快照保留全部占地。");
            _test.Eq(released.TargetBefore.FootprintHeights[3], 5, "大体型接触快照保留非锚点高度。");
        }
        int settledHp = _target.GetCurrentHp(), settledAp = _actor.GetCurrentAp();
        int settledStamina = _actor.GetCurrentStamina(), tu = _state.timeline.current_tu;
        int completions = 0;
        int hpTransitions = 0;
        string lastHp = oldHp;
        bool sawImpact = false;
        var stages = new HashSet<BattleActionPresentationStage>();
        void Completed() => completions++;
        Panel.PresentationPlaybackFinished += Completed;
        try
        {
            _test.False(_world._runtime_proxy.Advance(1), "短释放播放期间自动推进暂停。");
            _world.RenderFromRuntime(false);
            for (int frame = 0; Panel.IsPresentationPlaying && frame < 120; frame++)
            {
                bool impact = Board._controller.PresentationImpactApplied;
                BattleActionPresentationStage stage = Board._controller.CurrentActionStage;
                bool newStage = stages.Add(stage);
                if (stage == BattleActionPresentationStage.Strike)
                    _test.True(ChargeCells(_actor.unit_id) == null, "挥击开始后清除满格提示。");
                if (!impact)
                {
                    _test.Eq(HpText(_target.unit_id), oldHp, "所有接触前阶段保留旧血条。");
                    _test.True(Token(_target.unit_id)?.Visible == true, "击杀目标接触前仍可见。");
                }
                else
                {
                    sawImpact = true;
                    if (branch != "kill")
                        _test.Eq(HpText(_target.unit_id), $"{settledHp}/100", "接触后显示实际 HP。");
                }
                _test.True(Token(_actor.unit_id).Position.IsEqualApprox(actorPosition), "挥击只改视觉子节点，不移动施术者脚底。");
                _test.True(Token(_target.unit_id).Position.IsEqualApprox(targetPosition), "接触回弹不移动目标占位根节点。");
                _test.Eq(_actor.Facing, facing, "临时攻击朝向不覆盖防御朝向。");
                if (newStage) await SaveCapture(capture + "_" + stage);
                if (frame == 11) await SaveCapture(capture + "_contact_peak");
                Panel._Process(frameDelta);
                await _wait.NextFrameAsync();
                string nowHp = HpText(_target.unit_id);
                // Removing a defeated token is not a second HP application.
                if (nowHp != null && nowHp != lastHp) hpTransitions++;
                if (nowHp != null) lastHp = nowHp;
            }
        }
        finally { Panel.PresentationPlaybackFinished -= Completed; }
        _test.False(Panel.IsPresentationPlaying, "释放收势后解除动作门控。");
        _test.Eq(completions, 1, "包括跨接触的大帧在内，整次播放只完成一次。");
        _test.True(sawImpact || !released.AttackCompleted || frameDelta > 1,
            "实际完成攻击必须经过可观察接触阶段。");
        _test.True(hpTransitions <= 1, "展示血条只提交一次结果，不回退后再扣血。");
        _test.Eq(_target.GetCurrentHp(), settledHp, "播放器不重复结算 HP。");
        _test.Eq(_actor.GetCurrentAp(), settledAp, "播放器不重复支付 AP。");
        _test.Eq(_actor.GetCurrentStamina(), settledStamina, "播放器不重复支付体力。");
        _test.Eq(_state.timeline.current_tu, tu, "短动作帧不会偷偷推进 TU。");
        _test.Eq(Board._pending_snapshot.GetUnit(_actor.unit_id).Facing, facing, "完成重新投影正式防御朝向。");
        _test.True(Visual(_actor.unit_id) == null, "释放完成清除持续状态投影。");
        _test.Eq(Board._controller.ActiveWindupVisualCount, 0, "释放完成清除持续蓄力姿态。");
        if (branch == "shield")
        {
            _test.True(released.ShieldAbsorbed > 0 && released.Damage == 0, "护盾接触事实包含真实吸收，没有虚构 HP 伤害。");
            _test.Eq(settledHp, 100, "护盾全吸收后实际 HP 不变。");
        }
        if (branch is "miss" or "out_of_range") _test.Eq(settledHp, 100, "落空不造成实际伤害。");
        if (branch == "out_of_range")
        {
            _test.False(sawImpact, "无攻击检定的收招不出现接触。");
            _test.True(released.StopReason != BattleWindupStopReason.None, "范围失败保留真实原因。");
        }
        if (branch == "kill") _test.True(Token(_target.unit_id) == null || !Token(_target.unit_id).Visible,
            "接触后最终快照移除或隐藏死亡目标。");
        await SaveCapture(capture + "_finished");
        ConsoleProcessOutput.WriteStandard($"Heavy blow {branch} {facing} tier {tier}: {string.Join(",", stages)}");
    }

    private async Task<IReadOnlyList<BattleWindupPresentation>> AdvanceUntilWindupAction(
        int maximumTicks = 80, string capture = null)
    {
        int initialTu = _state.timeline.current_tu;
        for (int tick = 0; tick < maximumTicks; tick++)
        {
            List<BattleWindupPresentation> facts = WindupFacts(AdvanceOneTimelineTick());
            if (facts.Count > 0)
            {
                _test.True(_state.timeline.current_tu > initialTu,
                    "持续蓄力允许真实时间线在有界推进后生成动作。");
                _test.True(Panel.IsPresentationPlaying, "自动 TU 的动作事实直接进入原生播放器。");
                FrameActors();
                return facts;
            }
            _test.False(Panel.IsPresentationPlaying, "未到期的持续蓄力不锁动作队列。");
            if (capture != null)
            {
                BattleWindupChargeCells cells = ChargeCells(_actor.unit_id);
                _test.Eq(cells.FilledCellCount, tick + 1, "正常时间每推进五 TU 恰好填亮一格。");
                _test.True(_actor.HasPendingCast() && cells.FilledCellCount < cells.CellCount,
                    "格子未满时保持 pending，不提前攻击。");
                if (tick == 1) _test.Eq(cells.Heat, BattleWindupChargeHeat.Low,
                    "实际完成十 TU 仍为初始金色。");
                if (tick == 2 || tick == 4) _test.Eq(cells.Heat, BattleWindupChargeHeat.Medium,
                    "完成十五 TU 后转橙红，在三十 TU 前维持该阶段。");
                if (tick == 5) _test.True(cells.Heat == BattleWindupChargeHeat.High && cells.IsPulsing,
                    "实际积蓄三十 TU 才进入深红脉动阶段。");
                await SaveCapture(capture + $"_charge_{cells.FilledCellCount}");
            }
        }
        throw new InvalidOperationException("Pending windup did not produce an action within the bounded timeline.");
    }

    private BattlePresentationDelta AdvanceOneTimelineTick()
    {
        int initialTu = _state.timeline.current_tu;
        // A manual timeline tick publishes the usual delta through the scene proxy.
        // Realtime advancement can fast-forward an empty gap through the whole windup.
        RuntimeCommandResult tick = _world._runtime_proxy.CommandBattleTick(1);
        int elapsedTu = _state.timeline.current_tu - initialTu;
        if (!tick.Ok || elapsedTu != BattleTimeRules.TuGranularity)
            throw new InvalidOperationException($"Windup required one timeline tick. "
                + $"elapsedTu={elapsedTu}, phase={_state.PhaseKind}, playback={Panel.IsPresentationPlaying}, result={tick.Message}");
        return Runtime.GetLastCommandBattlePresentationDelta();
    }

    private async Task TestDamagePreservesWindup()
    {
        Prepare("hit");
        await RenderBoard();
        BattleWindupPresentation started = await StartAndConfirm(3);
        int progress = _actor.pending_cast.RemainingCastProgress;
        int hp = _actor.GetCurrentHp();
        Sprite2D pendingBody = Token(_actor.unit_id).GetNode<Sprite2D>("UnitSprite");
        Vector2 pendingScale = pendingBody.Scale, pendingPosition = pendingBody.Position;
        StringName basicAttack = Runtime.GetBattleRuntime().GetBasicAttackSkillId();
        _target.SetKnownActiveSkillIds(new[] { basicAttack });
        _target.SetNaturalWeaponProjectionTyped("test_blade", "physical_slash", 1,
            new WeaponDice { dice_count = 1, dice_sides = 4 }, "sword");
        LockFacingForDuration(_target);
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _target.unit_id;
        Runtime.RefreshBattleRuntimeState();
        BattleCommand attack = new()
        {
            CommandKind = BattleCommandKind.Skill, unit_id = _target.unit_id, skill_id = basicAttack,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(basicAttack), target_unit_id = _actor.unit_id,
            target_coord = _actor.GetAnchorCoord(),
        };
        // Two real consecutive attacks exercise the transition before the final
        // world refresh can rebuild tokens and hide an accumulated pose error.
        using BattleEventBatch first = Runtime.GetBattleRuntime().IssueCommand(attack);
        using BattleEventBatch second = Runtime.GetBattleRuntime().IssueCommand(attack);
        using var combined = new BattleEventBatch();
        combined.MergeFrom(first);
        combined.MergeFrom(second);
        BattlePresentationDelta delta = BattlePresentationDeltaFactory.Create(combined);
        _test.Eq(delta.ActionPresentations.Count(entry => entry.As<BattleMeleeStrikePresentation>() != null), 2,
            "两次真实普通攻击产生两段近战表现。");
        _test.Eq(WindupFacts(delta).Count, 0, "普通受击不发出虚假中断或重复起手。");
        Runtime.ApplyBattleBatch(combined);
        _world.RenderFromRuntime(false, delta);
        _test.True(Panel.IsPresentationPlaying, "普通受击必须实际进入短动作播放器。");
        _test.True(_actor.GetCurrentHp() < hp, "普通受击由两次真实武器攻击造成。");
        _test.Eq(_actor.pending_cast?.CastSequence ?? 0UL, started.CastSequence, "普通伤害保留同一次蓄力。");
        _test.Eq(_actor.pending_cast?.RemainingCastProgress ?? -1, progress, "普通伤害不清空准备进度。");
        Vector2 attackScale = Token(_actor.unit_id).GetNode<Sprite2D>("UnitSprite").Scale;
        Vector2 attackPosition = Token(_actor.unit_id).GetNode<Sprite2D>("UnitSprite").Position;
        BattleActionPresentationStage previousStage = BattleActionPresentationStage.None;
        int attacksObserved = 0;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 100; frame++)
        {
            _test.Eq(Board._controller.ActiveWindupVisualCount, 1,
                "受击短动作期间仍保留持续蓄力 owner。");
            _test.True(ChargeCells(_actor.unit_id)?.IsVisibleInTree() == true,
                "受击短动作每一帧都保留蓄力格子。");
            BattleActionPresentationStage stage = Board._controller.CurrentActionStage;
            if (stage == BattleActionPresentationStage.Anticipation && stage != previousStage)
            {
                attacksObserved++;
                Sprite2D body = Token(_actor.unit_id).GetNode<Sprite2D>("UnitSprite");
                _test.True(body.Scale.IsEqualApprox(attackScale),
                    "连续受击换段时身体缩放不重复叠加蓄力压缩。");
                _test.True(body.Position.IsEqualApprox(attackPosition),
                    "连续受击换段时身体位置不累积偏移。");
            }
            previousStage = stage;
            if (frame == 11) await SaveCapture("ordinary_damage_keeps_windup_at_contact");
            Panel._Process(0.02);
            await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "连续普通受击完成全部短动作。");
        _test.Eq(attacksObserved, 2, "实际播放器按序播放了两次普通攻击。");
        _test.Eq(Board._controller.ActiveWindupVisualCount, 1, "普通受击刷新后保留持续姿态。");
        pendingBody = Token(_actor.unit_id).GetNode<Sprite2D>("UnitSprite");
        _test.True(Mathf.IsEqualApprox(pendingBody.Scale.X, pendingScale.X),
            "连续受击结束回到同一蓄力横向缩放基准。");
        // The standing breath moves over wall-clock time, so compare within its
        // small visible excursion rather than making the test depend on a clock.
        _test.True(Mathf.Abs(pendingBody.Scale.Y - pendingScale.Y)
                <= Mathf.Abs(pendingScale.Y) * BattleWindupIndicator.BreathAmplitude * 2.2f,
            "连续受击结束的纵向缩放只允许正常呼吸幅度，不累积压缩。");
        _test.True(pendingBody.Position.DistanceTo(pendingPosition) <= 2f,
            "连续受击结束身体回到原蓄力位置，仅允许小幅呼吸。");
        _test.Eq(_actor.pending_cast?.RemainingCastProgress ?? -1, progress,
            "两段受击动画没有改变真实准备量。");
        await SaveCapture("ordinary_damage_keeps_windup");
    }

    private async Task TestLockedFacingRelease()
    {
        Prepare("hit", BattleFacing.North);
        LockFacingForDuration(_actor);
        await RenderBoard();
        _test.True(_world._runtime_proxy.PreviewBattleCommand(Command(_actor, _target)).allowed,
            "锁向不阻止向其他方向开始重击蓄力。");
        _world._runtime_proxy.IssueBattleCommand(Command(_actor, _target));
        BattleWindupPresentation started = WindupFacts(Runtime.GetLastCommandBattlePresentationDelta()).Single();
        _test.Eq(started.Kind, BattleWindupPresentationKind.Started, "锁向施术者正常产生起手事实。");
        _test.True(_actor.HasPendingCast(), "锁向不会取消新建的蓄力。");
        _test.Eq(_state.PhaseKind, BattlePhaseKind.TimelineRunning,
            "锁向遵守原有规则，跳过无法调整的行动末朝向选择。");
        await DrainPresentation("locked_facing_prepare");
        BattleWindupPresentation released = (await AdvanceUntilWindupAction()).Single();
        _test.Eq(released.Kind, BattleWindupPresentationKind.Released, "持续锁向不打断 TU 到期释放。");
        _test.True(released.AttackCompleted && released.Hit, "锁向施术者仍执行真实武器攻击。");
        _test.True(released.SourceBefore.FacingLocked, "释放捕获时施术者仍处于锁向状态。");
        _test.Eq(released.CastSequence, started.CastSequence, "锁向释放保留同一次 pending 序号。");
        _test.True(released.AttackFacing != released.SourceBefore.Facing,
            "释放临时攻击方向与被锁定的防御朝向分离。");
        int duplicates = Runtime.GetLastAdvanceBattlePresentationDelta().ActionPresentations.Count(entry =>
            entry.As<BattleMeleeStrikePresentation>() != null && entry.As<BattleMeleeStrikePresentation>().SourceBefore.UnitId == _actor.unit_id
            && entry.As<BattleMeleeStrikePresentation>().TargetBefore.UnitId == _target.unit_id);
        _test.Eq(duplicates, 0,
            "同一重击父攻击只由 Windup 播放，不再追加通用 MeleeStrike。");
        int settledHp = _target.GetCurrentHp();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 80; frame++)
        {
            _test.Eq(_actor.Facing, BattleFacing.North, "锁向释放全过程保持真实防御朝向。");
            Panel._Process(0.02);
            await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "锁向释放完成后正常退出动作队列。");
        _test.Eq(_target.GetCurrentHp(), settledHp, "锁向释放不重复结算伤害。");
        _test.Eq(Board._pending_snapshot.GetUnit(_actor.unit_id).Facing, BattleFacing.North,
            "收势恢复被锁定的正式防御朝向。");
        await SaveCapture("locked_facing_finished");
    }

    private async Task TestTemporalProgress()
    {
        foreach (bool paused in new[] { false, true })
        {
            Prepare("hit");
            await RenderBoard();
            await StartAndConfirm(3);
            _test.True(_actor.pending_cast != null, "时间状态测试在施加状态前保留真实蓄力 owner。");
            if (_actor.pending_cast == null)
                throw new InvalidOperationException("Temporal progress requires an active pending windup.");
            _actor.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = paused ? BattleStatusSemanticTable.STATUS_TIME_STASIS : BattleStatusSemanticTable.STATUS_TIME_SLOW,
                source_unit_id = _target.unit_id, power = 1, duration = 30, stacks = 1,
                status_tags = new List<StringName> { BattleTemporalStatusService.TemporalStatusTag },
            });
            Runtime.RefreshBattleRuntimeState();
            _world.RenderFromRuntime(false);
            BattleWindupVisualSnapshot before = Visual(_actor.unit_id);
            _test.True(before != null, "时间状态刷新后仍投影真实蓄力快照。");
            if (before == null)
                throw new InvalidOperationException("Temporal status refresh removed the windup visual snapshot.");
            _test.Eq(before.IsPaused, paused, "静滞标志来自实际状态。");
            _test.Eq(before.IsSlowed, !paused, "减速标志来自实际状态。");
            for (int i = 0; i < 6; i++) Panel._Process(1);
            _test.Eq(Visual(_actor.unit_id).RemainingProgress, before.RemainingProgress,
                "墙钟和人物呼吸不伪造准备进度。");
            AdvanceOneTimelineTick();
            BattleWindupVisualSnapshot after = Visual(_actor.unit_id);
            _test.True(after != null && _actor.pending_cast != null,
                "时间推进后蓄力 owner 与展示快照继续存在。");
            if (after == null || _actor.pending_cast == null)
                throw new InvalidOperationException("Temporal timeline tick unexpectedly cleared the pending windup.");
            _test.Eq(after.RemainingProgress, _actor.pending_cast.RemainingCastProgress,
                "每次 TU 刷新按 pending owner 投影剩余准备量。");
            _test.Eq(after.RemainingProgress, before.RemainingProgress - (paused ? 0 : 250),
                "五 TU 在静滞时不推进，在减速时只推进一半准备量。");
            _test.Eq(before.RemainingProgress, 3000, "先前 detached 快照不会被后续 TU 改写。");
            _test.Eq(ChargeCells(_actor.unit_id).FilledCellCount, 0,
                "减速只完成半格或静滞未推进时，不提前填亮格子。");
            AdvanceOneTimelineTick();
            _test.Eq(ChargeCells(_actor.unit_id).FilledCellCount, paused ? 0 : 1,
                "减速累计完成五 TU 准备量才填一格，静滞始终保留空格。");
            _test.Eq(ChargeCells(_actor.unit_id).Heat, BattleWindupChargeHeat.Low,
                "时间效果下不会按流逝时间或帧数提前提高蓄力颜色阶段。");
            _test.False(Panel.IsPresentationPlaying, "减速与静滞都不占动作队列。");
            await SaveCapture(paused ? "temporal_paused" : "temporal_slowed");
            _actor.ClearStatusEffects();
            AdvanceOneTimelineTick();
            _test.True(Visual(_actor.unit_id).RemainingProgress < after.RemainingProgress,
                "时间效果解除后的 TU 恢复实际蓄力进展。");
        }
    }

    private async Task TestInterruption()
    {
        foreach (string cause in new[] { "controlled", "weapon", "moved" })
        {
            Prepare("hit");
            await RenderBoard();
            BattleWindupPresentation started = await StartAndConfirm(3);
            int hp = _target.GetCurrentHp();
            if (cause == "controlled") _actor.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = "stunned", duration = 20, stacks = 1,
            });
            else if (cause == "weapon") ReplaceWeaponForInterruption(_actor);
            else _test.True(Runtime.GetBattleRuntime().GetGridService().MoveUnit(_state, _actor,
                _actor.GetAnchorCoord() + Vector2I.Up), "施术者位移由网格 owner 完成。");
            BattleWindupPresentation interrupted = (await AdvanceUntilWindupAction()).Single();
            _test.Eq(interrupted.Kind, BattleWindupPresentationKind.Interrupted, "失效条件产生中断事实。");
            _test.Eq(interrupted.CastSequence, started.CastSequence, "中断只作用于原蓄力序号。");
            _test.Eq(interrupted.StopReason, cause == "controlled" ? BattleWindupStopReason.Controlled
                : cause == "weapon" ? BattleWindupStopReason.WeaponChanged : BattleWindupStopReason.SourceMoved,
                "展示中断原因由实际生命周期 owner 提供。");
            _test.False(interrupted.AttackCompleted, "中断没有攻击检定。");
            await DrainPresentation("interrupted_" + cause);
            _test.Eq(_target.GetCurrentHp(), hp, "中断不补做伤害。");
            _test.False(_actor.HasPendingCast(), "中断由 runtime 清除 pending。");
            _test.Eq(Board._controller.ActiveWindupVisualCount, 0, "中断散势后清理持续姿态。");
        }
    }

    private async Task TestMultiplePendingCasts()
    {
        Prepare("multiple");
        await RenderBoard();
        await StartAndConfirm(2);
        BattleUnitState firstActor = _actor, firstTarget = _target;
        _actor = _secondActor;
        _target = _secondTarget;
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        Runtime.RefreshBattleRuntimeState();
        _world.RenderFromRuntime(false);
        await StartAndConfirm(2, BattleFacing.West);
        _test.Eq(Board._controller.ActiveWindupVisualCount, 2, "不同单位同时持有独立蓄力姿态。");
        for (int i = 0; i < 3; i++) _world.RenderFromRuntime(false);
        _test.Eq(Board._controller.ActiveWindupVisualCount, 2, "重复刷新不会增加重复持续效果。");
        await SaveCapture("multiple_holding");
        IReadOnlyList<BattleWindupPresentation> released = await AdvanceUntilWindupAction();
        _test.Eq(released.Count, 2, "同一 TU 的两个真实释放保留在同一批次。");
        _test.True(released.Select(fact => fact.SourceBefore.UnitId).Distinct().Count() == 2,
            "两个释放分别归属各自施术者。");
        int firstHp = firstTarget.GetCurrentHp(), secondHp = _secondTarget.GetCurrentHp();
        int completions = 0;
        void Completed() => completions++;
        Panel.PresentationPlaybackFinished += Completed;
        try { await DrainPresentation("multiple_releases", frameDelta: 10); }
        finally { Panel.PresentationPlaybackFinished -= Completed; }
        _test.Eq(completions, 1, "同批次多释放只在全部结束后刷新一次。");
        _test.Eq(Board._controller.ActiveWindupVisualCount, 0, "多释放结束不残留持续效果。");
        _test.Eq(firstTarget.GetCurrentHp(), firstHp, "前段播放不重复结算第一目标。");
        _test.Eq(_secondTarget.GetCurrentHp(), secondHp, "后段播放不重复结算第二目标。");
        _actor = firstActor;
        _target = firstTarget;
    }

    private async Task TestCancellation()
    {
        foreach (bool reconfigure in new[] { false, true })
        {
            foreach (bool releasing in new[] { false, true })
            {
                Prepare("hit");
                await RenderBoard();
                await StartAndConfirm();
                if (releasing)
                {
                    await AdvanceUntilWindupAction();
                    Panel._Process(0.1);
                }
                bool pending = _actor.HasPendingCast();
                if (reconfigure)
                    Board.Configure(new BattleBoardSnapshotBuilder().Build(_state,
                        Runtime.GetBattleRuntime().GetSkillDefinitionTyped), _actor.GetAnchorCoord());
                else Panel.HideBattle();
                _test.False(Panel.IsPresentationPlaying, "隐藏或棋盘重建取消短动作门控。");
                if (!reconfigure) _test.Eq(Board._controller.ActiveWindupVisualCount, 0, "隐藏时释放持续视觉 owner。");
                _test.Eq(_actor.HasPendingCast(), pending, "展示清理不会取消真实蓄力。");
                _world.RenderFromRuntime(false);
                await _wait.FramesAsync(2);
                _test.False(Panel.IsPresentationPlaying, "恢复视图只恢复现状，不重放旧起手或释放。");
                _test.Eq(Board._controller.ActiveWindupVisualCount, pending ? 1 : 0, "恢复视图只投影当前 pending 状态。");
                _test.True(Token(_actor.unit_id)?.Visible == true, "清理后施术者仍可见。");
                _test.Eq(Token(_actor.unit_id).Modulate, Colors.White, "清理后还原人物根节点颜色。");
                if (!pending)
                {
                    Sprite2D sprite = Token(_actor.unit_id).GetNode<Sprite2D>("UnitSprite");
                    _test.True(Mathf.IsZeroApprox(sprite.Rotation), "释放取消后清除临时身体倾斜。");
                    _test.Eq(TemporaryEffects(Board), 0, "释放取消后不保留瞬时斩击或冲击节点。");
                }
            }
        }
    }

    private async Task TestRejectedCommand()
    {
        Prepare("hit");
        _actor.SetCurrentStamina(0);
        await RenderBoard();
        _test.False(_world._runtime_proxy.PreviewBattleCommand(Command(_actor, _target)).allowed,
            "正式预览拒绝体力不足。");
        _world._runtime_proxy.IssueBattleCommand(Command(_actor, _target));
        _test.Eq(WindupFacts(Runtime.GetLastCommandBattlePresentationDelta()).Count, 0,
            "未提交的技能没有起手事实。");
        _test.False(_actor.HasPendingCast(), "拒绝命令不创建 pending。");
        _test.False(Panel.IsPresentationPlaying, "拒绝命令不播放成功起手。");
        _test.Eq(Board._controller.ActiveWindupVisualCount, 0, "拒绝命令不显示持续蓄力。");
    }

    private async Task DrainPresentation(string capture = null, double frameDelta = 0.02)
    {
        var stages = new HashSet<BattleActionPresentationStage>();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 160; frame++)
        {
            BattleActionPresentationStage stage = Board._controller.CurrentActionStage;
            if (stages.Add(stage) && capture != null) await SaveCapture(capture + "_" + stage);
            Panel._Process(frameDelta);
            await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "有界时间内完成短动作。");
    }

    private static List<BattleWindupPresentation> WindupFacts(BattlePresentationDelta delta) =>
        delta.ActionPresentations.Where(entry => entry.As<BattleWindupPresentation>() != null).Select(entry => entry.As<BattleWindupPresentation>()).ToList();

    private BattleWindupVisualSnapshot Visual(StringName unitId) => Board._pending_snapshot?.GetUnit(unitId)?.Windup;

    private BattleWindupChargeCells ChargeCells(StringName unitId) =>
        Token(unitId)?.GetNodeOrNull<BattleWindupChargeCells>("WindupIndicator/WindupCells");
    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());
    private string HpText(StringName id) => Token(id)?.GetNodeOrNull<Label>("HealthBarRoot/HealthBarTextLabel")?.Text;

    private static BattleCommand Command(BattleUnitState actor, BattleUnitState target, int tier = 1)
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = actor.unit_id, skill_id = SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(), windup_tier = tier,
        };
        command.AddTargetUnitId(target.unit_id);
        return command;
    }

    private static BattleUnitState Unit(string id, string faction, Vector2I coord, StringName sprite)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 3, 100);
        unit.control_mode = "manual";
        unit.battle_sprite_asset_id = sprite;
        unit.attribute_snapshot.SetValue("stamina_max", 200);
        unit.attribute_snapshot.SetValue("strength", 16);
        unit.attribute_snapshot.SetValue("strength_modifier", 3);
        unit.attribute_snapshot.SetValue("constitution", 20);
        unit.attribute_snapshot.SetValue("constitution_modifier", 10);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetCurrentStamina(200);
        unit.SetActionThresholdTyped(1_000_000);
        return unit;
    }

    // Deliberate post-confirm mutation: unlike setup, this must replace the captured
    // authored instance without updating the member equipment owner.
    private static void ReplaceWeaponForInterruption(BattleUnitState unit) =>
        unit.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped", weapon_item_id = "test_heavy_greatsword",
            weapon_instance_id = "different_instance", weapon_profile_type_id = "greatsword", weapon_family = "greatsword",
            weapon_current_grip = "two_handed", weapon_range_type = "melee", weapon_attack_range = 1,
            weapon_one_handed_dice = new WeaponDice(),
            weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6, flat_bonus = 2 },
            weapon_uses_two_hands = true, weapon_is_heavy = true, weapon_physical_damage_tag = "physical_slash",
        });

    private static void LockFacingForDuration(BattleUnitState unit) => unit.SetStatusEffect(new BattleStatusEffectState
    {
        status_id = "facing_locked", duration = 80, stacks = 1, lock_facing = true,
    });

    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("HeavyBlow", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task SaveCapture(string name)
    {
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(_captureDirectory)) return;
        // Full runtime refreshes intentionally restore production camera focus.
        // Reapply this runner's manual pan after those refreshes, before capture.
        FrameActors();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(_captureDirectory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(_captureDirectory, name + ".png")), Error.Ok,
            "保存原生蓄力重击画面。");
    }

    private static Rect2 CanvasRect(Control control)
    {
        Transform2D transform = control.GetGlobalTransformWithCanvas();
        Vector2 first = transform * Vector2.Zero;
        Vector2 last = transform * control.Size;
        return new Rect2(first, last - first).Abs();
    }

    private void WriteNativeLayoutDiagnostics(Control windupCells, Control healthBar)
    {
        if (DisplayServer.GetName() == "headless") return;
        string children = string.Join(",", healthBar.GetChildren().Select(node => node.Name.ToString()));
        var sourceTokens = Board.unit_layer.GetChildren().OfType<Node2D>().Where(node =>
            node.GetNodeOrNull<Control>("HealthBarRoot") != null && node.HasMeta("board_coord")
            && node.GetMeta("board_coord").AsVector2I() == _actor.GetAnchorCoord()).ToList();
        Label hpLabel = healthBar.GetNode<Label>("HealthBarTextLabel");
        ConsoleProcessOutput.WriteStandard($"Heavy blow native layout: sourceTokens={sourceTokens.Count} "
            + $"names={string.Join(",", sourceTokens.Select(node => node.Name.ToString()))} "
            + $"healthChildren={children} hpText={hpLabel.Text} hpRect={CanvasRect(hpLabel)} "
            + $"windupCellsRect={CanvasRect(windupCells)} boardViewport={Board._viewport_size} "
            + $"camera={Board.Position} zoom={Board.GetCameraZoom()}");
    }
}
