using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled production-scene integration, not a production-main application E2E.
public partial class run_combo_strike_presentation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor;
    private BattleUnitState _target;
    private Vector2I _center;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleRepeatAttackPresentationPlayer RepeatPlayer => Board._controller.CurrentActionPlayer as BattleRepeatAttackPresentationPlayer;
    private bool Native => DisplayServer.GetName() != "headless";

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            Root.Title = "连击动画 · 正式棋盘演示";
            _wait = new E2eWait(this);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_combo_presentation/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享演示世界。");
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

            bool record = Native && System.Environment.GetEnvironmentVariable("MAGIC_COMBO_CAPTURE_FRAMES") == "1";
            string appearanceDemo = System.Environment.GetEnvironmentVariable("MAGIC_COMBO_APPEARANCE_DEMO");
            int.TryParse(System.Environment.GetEnvironmentVariable("MAGIC_COMBO_DEMO_SECONDS"), out int demoSeconds);
            if (Native && appearanceDemo == "combo")
            {
                await SetResolution(new(1280, 720));
                foreach (StringName appearance in BattleUnitFacingArt.Appearances)
                    await TestPlayback("combo", BattleFacing.West, new(1280, 720),
                        record: true, appearance: appearance.ToString());
                return;
            }
            if (Native && appearanceDemo == "1")
            {
                await SetResolution(new(1280, 720));
                await TestAppearanceMatrix(record, includeCancellation: false);
                return;
            }
            if (demoSeconds > 0 && Native)
            {
                if (record)
                {
                    await SetResolution(new(1280, 720));
                    foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                        await TestPlayback("combo", facing, new(1280, 720), record: true);
                }
                await RunNativeDemo(Math.Clamp(demoSeconds, 1, 600));
                return;
            }

            await SetResolution(new(1280, 720));
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await TestPlayback("combo", facing, new(1280, 720), record: record);
            await TestAppearanceMatrix(record: false);
            foreach (string branch in new[] { "first_miss", "resource", "shield", "critical", "kill", "large", "long", "locked" })
                await TestPlayback(branch, BattleFacing.East, new(1280, 720));
            await TestStalledFrame();
            await TestDirectCancellationRestoresStandingArt();
            await TestCancellation();
            await TestRejectedCommand();
            await SetResolution(new(3840, 2160));
            await TestPlayback("combo", BattleFacing.East, new(3840, 2160));
            await TestPlayback("large", BattleFacing.South, new(3840, 2160));
        }
        catch (Exception exception) { _test.Fail($"Combo presentation scene: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Combo strike presentation regression"));
        }
    }

    private async Task SetResolution(Vector2I size)
    {
        bool fullscreen = Native && size == new Vector2I(3840, 2160)
            && DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen()) == size;
        new DisplaySettingsService().ApplySettings(new(size, fullscreen), Root);
        await _wait.FramesAsync(4);
        if (Native)
        {
            _test.Eq(Root.Size, size, "原生窗口采用请求的物理分辨率。");
            ConsoleProcessOutput.WriteStandard($"Combo native window: {Root.Size}, {Root.Mode}");
        }
    }

    private void Prepare(string branch, BattleFacing facing = BattleFacing.East,
        string appearance = "battle.unit.player.warrior")
    {
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        _actor = ComboStrikePresentationFixture.Actor(_center + BattleFacingRules.Direction(facing),
            branch == "single_hit" ? 30 : branch == "resource" ? 40 : branch == "long" ? 300 : 100);
        // Appearance coverage keeps the same legal melee equipment and formal skill command.
        _actor.battle_sprite_asset_id = appearance;
        _actor.display_name = AppearanceDisplayName(appearance);
        NativePresentationEquipmentFixture.EquipAuthoredWeapon(
            Runtime, _actor, "combo_presentation_member", "steel_longsword");
        if (branch == "locked")
        {
            _actor.SetFacing(BattleFacing.East);
            _actor.SetStatusEffect(new BattleStatusEffectState { status_id = "facing_locked", stacks = 1,
                duration = 80, lock_facing = true, consume_after_normal_turn = true });
        }
        _target = ComboStrikePresentationFixture.Unit("combo_target", "enemy", _center,
            "battle.unit.player.shield_warrior", branch == "long" ? 1000 : 100);
        _target.display_name = "训练对手";
        _target.SetFacing(facing);
        if (branch == "kill") _target.SetCurrentHp(2);
        if (branch == "shield") _target.ReplaceShieldStateTyped(80, 80, 100, "test_shield", _target.unit_id, "test");
        if (branch == "large")
        {
            _target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _actor.SetAnchorCoord(_center + BattleFacingRules.Direction(facing) * 2);
            _state.GetCell(_target.GetAnchorCoord() + Vector2I.One).SetBaseHeight(5);
        }
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { _target,
            ComboStrikePresentationFixture.Unit("combo_sentinel", "enemy", Vector2I.Zero,
                "battle.unit.player.archer") });
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        ComboStrikePresentationFixture.Configure(Runtime.GetBattleRuntime(),
            branch == "first_miss" ? 0 : branch is "long" or "resource" ? 40 : 3, branch == "critical");
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        BattlePresentationTestFraming.Fit(Board, (Token(_actor), Vector2.Zero), (Token(_target), Vector2.Zero));
        if (Board.GetViewport() is SubViewport viewportNode)
            viewportNode.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
    }

    private async Task TestPlayback(string branch, BattleFacing facing, Vector2I size, bool record = false,
        string appearance = "battle.unit.player.warrior")
    {
        Prepare(branch, facing, appearance); await RenderBoard();
        Vector2 actorPosition = Token(_actor).Position, targetPosition = Token(_target).Position;
        record &= branch is "combo" or "single_hit";
        BattleFacing recordedFacing = BattleFacingRules.FaceVector(
            BattleFacingRules.CenterTwice(_target) - BattleFacingRules.CenterTwice(_actor), _actor.Facing);
        string appearanceName = appearance[(appearance.LastIndexOf('.') + 1)..];
        string framesDirectory = branch == "single_hit" ? $"appearance-{appearanceName}-{recordedFacing}" : $"frames-{appearanceName}-{recordedFacing}";
        string capturePrefix = branch == "single_hit" ? $"{appearanceName}_{branch}" : branch;
        int recordedFrame = 0;
        if (record) for (int i = 0; i < (branch == "single_hit" ? 6 : 12); i++) await Capture($"{framesDirectory}/{recordedFrame++:D4}");
        BattlePreview preview = _world._runtime_proxy.PreviewBattleCommand(Command());
        string previewDiagnostic = $"preview={preview?.allowed}, {string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}";
        BattleTestFixture.DisposeBattlePreview(preview);
        // The preservation contract starts when the command starts, after idle capture frames.
        Vector2 cameraPosition = Board.Position, cameraViewportSize = Board._viewport_size;
        Vector2I cameraRootSize = Root.Size;
        float cameraZoom = Board.GetCameraZoom();
        string CameraDiagnostic() => $"{appearanceName}/{recordedFacing}/{branch}: "
            + $"expected position={cameraPosition}, zoom={cameraZoom:0.###}; "
            + $"actual position={Board.Position}, zoom={Board.GetCameraZoom():0.###}; "
            + $"viewport={cameraViewportSize}->{Board._viewport_size}, root={cameraRootSize}->{Root.Size}";
        var commandResult = _world._runtime_proxy.IssueBattleCommand(Command());
        _test.True(commandResult.Ok && Panel.IsPresentationPlaying, branch + " 正式命令启动连击播放。");
        if (!Panel.IsPresentationPlaying) throw new InvalidOperationException(
            $"{branch}/{facing} did not start playback: command={commandResult.Code}/{commandResult.Message}; "
            + $"visible={Panel.Visible}, loading={Panel.IsLoadingBattle()}, ready={Panel.IsBattleRenderContentReady()}, "
            + $"phase={_state.PhaseKind}, actions={Runtime.GetLastCommandBattlePresentationDelta()?.ActionPresentations.Count}; "
            + $"actor={_actor.GetAnchorCoord()} target={_target.GetAnchorCoord()} stamina={_actor.GetCurrentStamina()}; "
            + previewDiagnostic + "; logs=" + string.Join(" | ", _state.log_entries.TakeLast(4)));
        BattleRepeatAttackPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .ActionPresentations.Single().As<BattleRepeatAttackPresentation>();
        _test.True(fact != null, "正式delta提供连击事实。");
        foreach (BattleRepeatAttackPresentationStage stage in fact.Stages)
            _test.Eq(stage.AttackFacing, recordedFacing,
                $"{appearanceName}/{facing} 每段攻击朝向都指向实际目标，四向矩阵不能重复采样同一朝向。");
        if (branch == "single_hit")
        {
            _test.Eq(fact.Stages.Count, 1, "精简外观展示由正式资源消耗自然停止于一次攻击。");
            _test.True(fact.Stages[0].Hit, "每种外观都实际播放一次正式命中。");
            _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.InsufficientResource,
                "精简演示没有裁断或伪造动作事实。");
        }
        int hp = _target.GetCurrentHp(), stamina = _actor.GetCurrentStamina(), tu = _state.timeline.current_tu;
        _test.Eq(HpText(), $"{fact.TargetBefore.Hp}/{fact.TargetBefore.MaxHp}", "结算已完成但接触前仍显示旧HP。");
        _test.False(_world._runtime_proxy.Advance(10), "动画门控不允许战斗推进。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "动画门控拒绝重复命令。");
        _world.RenderFromRuntime(false);
        _test.Eq(HpText(), $"{fact.TargetBefore.Hp}/{fact.TargetBefore.MaxHp}", "外部刷新不抢先显示最终HP。");
        var seenStages = new HashSet<BattleActionPresentationStage>();
        var seenContacts = new HashSet<int>();
        var sampledAttackPoses = new HashSet<BattleUnitAttackPose>();
        Vector2 attackScale = ActorBody().Scale;
        bool sawLockedAttackFacing = false, sawLockedRecovery = false;
        int previousApplied = 0;
        double step = record ? 1.0 / 60 : 0.01;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 700; frame++)
        {
            BattlePresentationTestFraming.CheckCaptions(_test, Board);
            int applied = (RepeatPlayer?.AppliedRepeatStageCount ?? 0);
            _test.True(applied >= previousApplied, "已消费段游标不能倒退。");
            previousApplied = applied;
            _test.Eq((RepeatPlayer?.RepeatHitCount ?? 0), fact.Stages.Take(applied).Count(stage => stage.Hit),
                "命中计数只包含已接触的真实命中。");
            BattleActionUnitSnapshot expected = applied == 0 ? fact.TargetBefore : fact.Stages[applied - 1].TargetAtImpact;
            if (Token(_target) != null)
            {
                _test.Eq(HpText(), $"{expected.Hp}/{expected.MaxHp}", "展示HP仅随已发生的接触更新。");
                _test.True(Token(_target).Position.IsEqualApprox(targetPosition), "受击姿态不移动目标脚底token。");
            }
            _test.True(Token(_actor).Position.IsEqualApprox(actorPosition), "出手姿态不移动施术者格位。");
            AssertActorFeetGrounded("动作换帧");
            _test.True(ActorBody().Scale.IsEqualApprox(attackScale), "动作使用固定缩放，抬高武器不缩小整个人物。");
            _test.True(Mathf.IsZeroApprox(ActorBody().Rotation) && Mathf.IsZeroApprox(ActorBody().Skew),
                "施术者靠真实姿势帧挥武器，不靠整张图旋转或倾斜。");
            double elapsed = frame * step;
            SampleAttackPoseAt(0.06, BattleUnitAttackPose.Raise);
            if ((RepeatPlayer?.CurrentRepeatStageIndex ?? -1) == 0)
            {
                SampleAttackPoseAt(0.15, BattleUnitAttackPose.Backswing);
                SampleAttackPoseAt(0.215, BattleUnitAttackPose.Contact);
                SampleAttackPoseAt(0.30, BattleUnitAttackPose.Retract);
            }
            void SampleAttackPoseAt(double sampleTime, BattleUnitAttackPose pose)
            {
                if (elapsed + 0.0000001 < sampleTime || !sampledAttackPoses.Add(pose)) return;
                _test.True(BattleUnitAttackArt.TryGetFrames(_actor.battle_sprite_asset_id,
                    recordedFacing, out StringName[] ids), "实际外观提供目标几何方向的动作帧。");
                _test.True(ReferenceEquals(ActorBody().Texture,
                    EngineAssetAccess.ResolveContentAssetBorrowed<BattleUnitSpriteTexture>(ids[(int)pose])),
                    $"{appearanceName}/{facing} 第一次出手在{sampleTime:0.000}秒实际显示{pose}姿势贴图。");
            }
            var stageKind = Board._controller.CurrentActionStage;
            if (branch == "locked")
            {
                _test.Eq(_actor.Facing, BattleFacing.East, "锁向连击不能修改真实防御方向。");
                var marker = Token(_actor).TokenDirectionMarker();
                _test.True(marker.FacingLocked, "连击各段期间保留锁向标记。");
                _test.Eq(marker.Facing, BattleFacing.East, "连击临时转身不能旋转脚下防御标记。");
                BattleFacing visualFacing = (BattleFacing)Token(_actor).GetMeta("facing").AsInt32();
                if (stageKind is BattleActionPresentationStage.Strike or BattleActionPresentationStage.Impact)
                    sawLockedAttackFacing |= visualFacing == BattleFacing.West;
                if (stageKind == BattleActionPresentationStage.Recovery)
                {
                    sawLockedRecovery = true;
                    _test.Eq(visualFacing, BattleFacing.East, "锁向连击进入收招时已恢复真实防御方向。");
                    AssertActorStandingArt("锁向连击刚进入收招");
                }
            }
            bool newStage = seenStages.Add(stageKind), newContact = seenContacts.Add(applied);
            if (newStage || newContact)
                await Capture($"{capturePrefix}_{facing}_{size.X}x{size.Y}_{stageKind}_contact_{applied}");
            if (record) await Capture($"{framesDirectory}/{recordedFrame++:D4}");
            Panel._Process(step);
            if (!Panel.IsPresentationPlaying)
            {
                _test.True(Board.Position.IsEqualApprox(cameraPosition),
                    $"连击完成刷新必须保留玩家镜头位置。{CameraDiagnostic()}");
                _test.True(Mathf.IsEqualApprox(Board.GetCameraZoom(), cameraZoom),
                    $"连击完成刷新必须保留玩家缩放。{CameraDiagnostic()}");
            }
            await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "收招后释放共同播放门控。");
        _test.Eq(sampledAttackPoses.Count, 4, "每个方向都实际采样抬手、蓄挥、接触、回收四种姿势。");
        AssertActorStandingArt("连击完成");
        if (branch == "locked")
        {
            _test.True(sawLockedAttackFacing, "锁向单位可以临时向背后进行真实连击。");
            _test.True(sawLockedRecovery, "锁向连击实际经过恢复防御方向的收招阶段。");
            _test.Eq(Token(_actor).GetMeta("facing").AsInt32(), (int)BattleFacing.East,
                "连击结束后人物仍保持实际防御方向。");
        }
        _test.True(seenStages.Contains(BattleActionPresentationStage.Anticipation), "出现一次短起手。");
        for (int stage = 1; stage <= fact.Stages.Count; stage++)
            _test.True(seenContacts.Contains(stage), $"正常帧率保留第{stage}段可见接触。");
        _test.Eq(_target.GetCurrentHp(), hp, "动画不二次造成伤害。");
        _test.Eq(_actor.GetCurrentStamina(), stamina, "动画不二次扣体力。");
        _test.Eq(_state.timeline.current_tu, tu, "现实播放时间不推进战斗TU。");
        await _wait.FramesAsync(2);
        _test.True(Board.Position.IsEqualApprox(cameraPosition),
            $"完成两帧后镜头仍保持原位，包括击杀与大体型目标。{CameraDiagnostic()}");
        _test.True(Mathf.IsEqualApprox(Board.GetCameraZoom(), cameraZoom),
            $"完成两帧后镜头缩放没有延迟重置。{CameraDiagnostic()}");
        _test.Eq(TemporaryEffects(Board), 0, "收尾清理轨迹、浮字和音频节点。");
        await Capture($"{capturePrefix}_{facing}_{size.X}x{size.Y}_finished");
        if (record) for (int i = 0; i < (branch == "single_hit" ? 12 : 30); i++) await Capture($"{framesDirectory}/{recordedFrame++:D4}");
        if (record) ConsoleProcessOutput.WriteStandard($"Combo recorded {appearanceName}/{recordedFacing}: {framesDirectory}, {recordedFrame} frames at 60 FPS");
        ConsoleProcessOutput.WriteStandard($"Combo {appearanceName} {branch} {facing} {size}: {fact.Stages.Count} stages, {fact.EndReason}");
    }

    private async Task TestAppearanceMatrix(bool record, bool includeCancellation = true)
    {
        foreach (StringName appearance in BattleUnitFacingArt.Appearances)
        {
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await TestPlayback("single_hit", facing, new(1280, 720), record, appearance.ToString());
            if (includeCancellation)
                await TestDirectCancellationRestoresStandingArt(appearance.ToString(), compact: true);
        }
    }

    private async Task TestStalledFrame()
    {
        Prepare("combo"); await RenderBoard();
        _world._runtime_proxy.IssueBattleCommand(Command());
        var fact = Runtime.GetLastCommandBattlePresentationDelta().ActionPresentations.Single().As<BattleRepeatAttackPresentation>();
        Panel._Process(0.20);
        _test.Eq((RepeatPlayer?.AppliedRepeatStageCount ?? 0), 0, "0.20秒仍未达到首次接触。");
        Panel._Process(0.70);
        _test.Eq((RepeatPlayer?.AppliedRepeatStageCount ?? 0), 3, "一次大步进按顺序消费三个接触点。");
        _test.Eq((RepeatPlayer?.RepeatHitCount ?? 0), 3, "跨帧命中没有丢失或重复。");
        _test.Eq(HpText(), $"{fact.Stages[2].TargetAtImpact.Hp}/{fact.TargetBefore.MaxHp}", "大步进应用最后已接触HP。");
        Panel._Process(0);
        _test.Eq((RepeatPlayer?.AppliedRepeatStageCount ?? 0), 3, "零delta不重复应用段事实。");
        Panel._Process(10);
        _test.False(Panel.IsPresentationPlaying, "大步进完成真实剩余段并释放门控。");
    }

    private async Task TestCancellation()
    {
        foreach (bool rebind in new[] { false, true })
        {
            Prepare("combo"); await RenderBoard();
            _world._runtime_proxy.IssueBattleCommand(Command()); Panel._Process(0.24);
            if (rebind) Board.Configure(new BattleBoardSnapshotBuilder().Build(_state), _actor.GetAnchorCoord());
            else Panel.HideBattle();
            _test.False(Panel.IsPresentationPlaying, "隐藏/重建即时取消连击。");
            Panel.CancelPresentationPlayback(); Panel.CancelPresentationPlayback();
            _world.RenderFromRuntime(false); await _wait.FramesAsync(2);
            _test.Eq(TemporaryEffects(Board), 0, "中断清理全部连击临时节点。");
            _test.Eq(HpText(), $"{_target.GetCurrentHp()}/100", "取消后对齐最终正式HP。");
            _test.Eq(Token(_actor).GetNode<Sprite2D>("UnitSprite").SelfModulate, Colors.White, "取消恢复人物颜色。");
        }
    }

    private async Task TestDirectCancellationRestoresStandingArt(
        string appearance = "battle.unit.player.warrior", bool compact = false)
    {
        foreach (BattleFacing direction in Enum.GetValues<BattleFacing>())
        foreach (bool locked in compact ? new[] { true } : new[] { false, true })
        foreach (double elapsed in compact ? new[] { 0.225 } : new[] { 0.15, 0.225 })
        {
            Prepare(locked ? "locked" : "combo", direction, appearance); await RenderBoard();
            Sprite2D original = ActorBody();
            Texture2D originalTexture = original.Texture;
            Vector2 originalPosition = original.Position, originalScale = original.Scale;
            LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _world._runtime_proxy.IssueBattleCommand(Command());
            Panel._Process(elapsed);
            _test.True(Panel.IsPresentationPlaying, "直接取消前实际处于攻击帧播放中。");
            _test.False(ReferenceEquals(ActorBody().Texture, originalTexture), "直接取消用例确实替换了站姿纹理。");
            Panel.CancelPresentationPlayback();
            Panel.CancelPresentationPlayback();
            // No world refresh here: a token rebuild would conceal a stale attack-frame borrower.
            _test.False(Panel.IsPresentationPlaying, "直接取消幂等释放播放门控。");
            AssertActorStandingArt("世界刷新前直接取消");
            if (locked)
            {
                _test.True(ReferenceEquals(ActorBody().Texture, originalTexture), "锁向单位直接恢复原防御方向站姿纹理。");
                _test.True(ActorBody().Position.IsEqualApprox(originalPosition)
                    && ActorBody().Scale.IsEqualApprox(originalScale), "锁向单位取消恢复原站姿脚锚与缩放。");
            }
            await _wait.FramesAsync(2);
            _test.Eq(TemporaryEffects(Board), 0, "直接取消后没有动作轨迹、文字或声音残留。");
            LifecycleAuditSnapshot after = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _test.Eq(after.ActiveOwnerCount, baseline.ActiveOwnerCount, "动作帧借用与取消不增加native owner。");
            _test.Eq(after.ActiveScopeCount, baseline.ActiveScopeCount, "动作帧取消后scope回到基线。");
            _test.Eq(after.ActiveLeaseCount, baseline.ActiveLeaseCount, "动作帧取消后lease回到基线。");
        }
    }

    private async Task TestRejectedCommand()
    {
        Prepare("combo"); _actor.SetCurrentStamina(0); await RenderBoard();
        _world._runtime_proxy.IssueBattleCommand(Command());
        _test.Eq(Runtime.GetLastCommandBattlePresentationDelta().ActionPresentations.Count, 0, "首付失败不进入动作队列。");
        _test.False(Panel.IsPresentationPlaying, "拒绝命令不播放连击。");
    }

    private async Task RunNativeDemo(int seconds)
    {
        await SetResolution(new(3840, 2160));
        ulong endAt = Time.GetTicksMsec() + (ulong)seconds * 1000;
        string[] branches = { "combo", "resource", "shield", "first_miss", "critical", "kill" };
        int cycle = 0;
        while (Time.GetTicksMsec() < endAt)
        {
            string branch = branches[cycle++ % branches.Length];
            Prepare(branch); await RenderBoard();
            Panel.SetProcess(true);
            _world._runtime_proxy.IssueBattleCommand(Command());
            await _wait.UntilAsync(() => !Panel.IsPresentationPlaying, 600, "原生连击播放");
            await ToSignal(CreateTimer(0.7), Timer.SignalName.Timeout);
        }
        ConsoleProcessOutput.WriteStandard("Combo native demonstration completed through repeated controlled production commands.");
    }

    private static string AppearanceDisplayName(string appearance) => appearance[(appearance.LastIndexOf('.') + 1)..] switch
    {
        "warrior" => "战士",
        "mage" => "法师",
        "archer" => "弓箭手",
        "spear_warrior" => "长枪战士",
        "shield_warrior" => "持盾战士",
        "warlock" => "术士",
        "assassin" => "刺客",
        "berserker" => "狂战士",
        "knight" => "骑士",
        _ => appearance,
    };
    private BattleCommand Command() => ComboStrikePresentationFixture.Command(_actor, _target);
    private Node2D Token(BattleUnitState unit) => Board.unit_layer.GetNodeOrNull<Node2D>(unit.unit_id.ToString());
    private Sprite2D ActorBody() => Token(_actor).GetNode<Sprite2D>("UnitSprite");
    private void AssertActorStandingArt(string context)
    {
        _test.True(BattleUnitFacingArt.TryGetFrames(_actor.battle_sprite_asset_id, out StringName[] ids),
            context + "：正式外观具有四向站姿。");
        _test.True(ReferenceEquals(ActorBody().Texture,
            EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(ids[(int)_actor.Facing])),
            context + "：实际Sprite恢复当前正式防御方向的站姿纹理。");
        _test.True(Mathf.IsZeroApprox(ActorBody().Rotation) && Mathf.IsZeroApprox(ActorBody().Skew),
            context + "：站姿没有遗留旋转/倾斜。");
        AssertActorFeetGrounded(context);
    }
    private void AssertActorFeetGrounded(string context)
    {
        Sprite2D body = ActorBody();
        _test.True(body.Texture is BattleUnitSpriteTexture, context + "：实际帧带有 authored 脚点。");
        if (body.Texture is not BattleUnitSpriteTexture art) return;
        Vector2 left = body.ToGlobal(art.LeftFootContact - art.GetSize() * 0.5f);
        Vector2 right = body.ToGlobal(art.RightFootContact - art.GetSize() * 0.5f);
        Vector2 ground = Board.CoordToViewportPosition(_actor.GetAnchorCoord());
        _test.True(((left + right) * 0.5f).DistanceTo(ground) < 1,
            context + "：不同姿势的可见脚点中点仍落在原格表面。");
        var decoration = Token(_actor).GetNode<BattleUnitTokenDecoration>("UnitDecoration");
        _test.True(decoration.ToGlobal(decoration.LeftFootContact).DistanceTo(left) < 1
            && decoration.ToGlobal(decoration.RightFootContact).DistanceTo(right) < 1,
            context + "：脚底阴影与当前动作帧的两脚位置一致。");
    }
    private string HpText() => Token(_target)?.GetNodeOrNull<Label>("HealthBarRoot/HealthBarTextLabel")?.Text;
    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("RepeatAttack", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }
    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_COMBO_CAPTURE_DIR");
        if (!Native || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        bool rawFrame = System.Environment.GetEnvironmentVariable("MAGIC_COMBO_CAPTURE_RAW") == "1"
            && name.Contains('/') && (name.StartsWith("appearance-", StringComparison.Ordinal)
                || name.StartsWith("frames-", StringComparison.Ordinal));
        string path = System.IO.Path.Combine(directory, name + (rawFrame ? ".ppm" : ".png"));
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        using Image image = Root.GetTexture().GetImage();
        if (rawFrame)
        {
            image.Convert(Image.Format.Rgb8);
            byte[] pixels = image.GetData();
            int expectedBytes = checked(image.GetWidth() * image.GetHeight() * 3);
            if (pixels.Length != expectedBytes)
                throw new InvalidOperationException($"Raw viewport frame must contain packed RGB8 pixels: {pixels.Length} != {expectedBytes}.");
            byte[] header = System.Text.Encoding.ASCII.GetBytes($"P6\n{image.GetWidth()} {image.GetHeight()}\n255\n");
            using var stream = System.IO.File.Create(path);
            stream.Write(header);
            stream.Write(pixels);
        }
        else _test.Eq(image.SavePng(path), Error.Ok, "保存正式Godot棋盘画面。");
    }
}
