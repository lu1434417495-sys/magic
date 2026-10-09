using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled scene integration: real production command -> delta -> world/panel/player.
// Optional native captures use the same fixture; this is not an application E2E journey.
public partial class run_shadow_strike_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "warrior_shadow_strike";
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

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_shadow_strike_presentation/{Guid.NewGuid():N}";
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

            foreach (Vector2I size in new[] { new Vector2I(1280, 720), new(3840, 2160) })
            {
                new DisplaySettingsService().ApplySettings(new(size, false), Root);
                foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                    await TestPlayback("rear_" + facing, facing, size);
                foreach (string branch in new[] { "side", "front", "miss", "in_place", "shield", "critical", "kill", "large", "height" })
                    await TestPlayback(branch, BattleFacing.West, size);
            }
            await TestMixedActionQueue();
            await TestCancellation();
            await TestRejectedCommand();
        }
        catch (Exception exception) { _test.Fail($"Shadow strike presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Shadow strike presentation regression"));
        }
    }

    private void Prepare(string branch, BattleFacing facing)
    {
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4);
            cell.SetHeightOffset(0);
            cell.SetTerrain("land");
            cell.SetPassable(true);
            cell.ClearOccupant();
            cell.prop_ids.Clear();
        }
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        Vector2I front = BattleFacingRules.Direction(facing);
        _actor = Unit("shadow_actor", "player", _center + front, "battle.unit.player.assassin");
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacing.North);
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, 0, preserveZero: true);
        _actor.attribute_snapshot.SetValue("base_attack_bonus", 5);
        _actor.attribute_snapshot.SetValue("attack_bonus", 5);
        _actor.attribute_snapshot.SetValue("stamina_max", 100);
        _actor.SetCurrentStamina(100);
        _actor.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped", weapon_item_id = "test_weapon", weapon_profile_type_id = "dagger",
            weapon_range_type = "melee", weapon_family = "sword", weapon_current_grip = "one_handed", weapon_attack_range = 1,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
            weapon_two_handed_dice = new WeaponDice(), weapon_physical_damage_tag = "physical_slash",
        });
        _target = Unit("shadow_target", "enemy", _center, "battle.unit.player.shield_warrior");
        _target.SetFacing(facing);
        _target.attribute_snapshot.SetValue("armor_class", 15);
        var enemies = new List<BattleUnitState> { _target,
            Unit("shadow_sentinel", "enemy", new(0, 0), "battle.unit.player.warrior") };
        if (branch is "side" or "front")
            enemies.Add(Unit("rear_blocker", "enemy", _center - front, "battle.unit.player.warrior"));
        if (branch == "front")
            foreach (Vector2I side in new[] { Vector2I.Up, Vector2I.Down })
                enemies.Add(Unit("side_blocker_" + enemies.Count, "enemy", _center + side, "battle.unit.player.warrior"));
        if (branch == "in_place") _actor.SetAnchorCoord(_center - front);
        if (branch == "kill") _target.SetCurrentHp(8);
        if (branch == "shield") _target.ReplaceShieldStateTyped(40, 40, 100, "test_shield", _target.unit_id, "test");
        if (branch == "large")
        {
            _target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _actor.SetAnchorCoord(_center + Vector2I.Up);
            _state.GetCell(_center + Vector2I.One).SetBaseHeight(5);
        }
        if (branch == "height") _state.GetCell(_center - front).SetBaseHeight(5);
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, enemies);
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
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
        FrameActors();
        await _wait.FramesAsync(2);
        // Drive the production frame callback in deterministic increments, while the
        // SceneTree continues drawing its actual sprites, shaders and viewport.
        Panel.SetProcess(false);
    }

    private void FrameActors()
    {
        // Use the real zoom/pan controls, leaving production framing policy alone.
        // Put the foot anchors below center so complete figures and HP bars fit.
        Vector2 viewport = Board._viewport_size;
        float desiredZoom = Mathf.Clamp(viewport.Y / 720f * 1.25f, 1.25f, 4f);
        int zoomSteps = Mathf.RoundToInt((desiredZoom - Board.GetCameraZoom()) / 0.2f);
        Board.ZoomViewport(zoomSteps, viewport * 0.5f);
        Vector2 midpoint = (Token(_actor.unit_id).Position + Token(_target.unit_id).Position) * 0.5f;
        Vector2 current = Board.Position + midpoint * Board.GetCameraZoom();
        Vector2 desired = new(viewport.X * 0.5f, viewport.Y * 0.66f);
        Board.BeginViewportPan(Vector2.Zero);
        Board.HandleViewportMouseMotion(desired - current, (int)MouseButtonMask.Middle);
        Board.EndViewportPan();
        if (Board.GetViewport() is SubViewport subViewport)
            subViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private async Task TestPlayback(string branch, BattleFacing facing, Vector2I size)
    {
        Prepare(branch, facing);
        await RenderBoard();
        Vector2I origin = _actor.GetAnchorCoord();
        int beforeHp = _target.GetCurrentHp();
        string oldHpText = HpText();
        Node2D actorToken = Token(_actor.unit_id);
        Node2D targetToken = Token(_target.unit_id);
        Vector2 targetBeforePosition = targetToken.Position;
        Sprite2D targetSprite = targetToken.GetNode<Sprite2D>("UnitSprite");
        Color targetColor = targetSprite.Modulate;
        Color targetSelfColor = targetSprite.SelfModulate;
        Vector2 originPosition = actorToken.Position;
        RuntimeCommandResult outcome = _world._runtime_proxy.IssueBattleCommand(Command());
        _test.True(outcome.Ok && Panel.IsPresentationPlaying, branch + " 正式命令自动启动动画。");
        if (!Panel.IsPresentationPlaying) throw new InvalidOperationException(branch + ": no presentation playback");
        _test.False(Panel.IsMovementPlaying, "影袭不伪装成逐格移动。");
        _test.True(actorToken.Position.IsEqualApprox(originPosition), "命令已结算但首帧仍保留原点。");
        _test.True(targetToken.Position.IsEqualApprox(targetBeforePosition),
            "包括跨不同高度格的大体型目标，动画首帧不能跳变。");
        _test.Eq(HpText(), oldHpText, "接触前保留旧血条。");
        int settledHp = _target.GetCurrentHp(), settledAp = _actor.GetCurrentAp(), settledStamina = _actor.GetCurrentStamina();
        BattleBlinkStrikePresentation fact = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleBlinkStrikePresentation>().Single();
        _test.Eq(fact.TargetDied, branch == "kill", "击杀表现依据已冻结的真实死亡事实。");
        _test.Eq(fact.SourceBefore.SpriteAssetId, _actor.battle_sprite_asset_id, "表现复用实际施术者外观。");
        _test.Eq(fact.CriticalHit, branch == "critical", "暴击由真实结算事实提供。");
        if (branch == "large")
        {
            _test.Eq(fact.TargetBefore.FootprintHeights.Count, 4, "大体型快照保存完整四格高度。");
            _test.Eq(fact.TargetBefore.FootprintHeights[3], 5, "大体型保留后角的不同高度。");
        }
        Vector2I settledCoord = _actor.GetAnchorCoord();
        BattleFacing settledFacing = _actor.Facing;
        int tu = _state.timeline.current_tu;
        _test.Eq(Board._pending_snapshot.GetUnit(_actor.unit_id).AnchorCoord, origin, "播放持有命令前 detached 快照。");
        _test.False(_world._runtime_proxy.Advance(10), "播放期间暂停自动推进。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "播放期间拒绝重复命令。");
        _world.RenderFromRuntime(false);
        _test.True(Panel.IsPresentationPlaying, "外部刷新不抢先替换播放快照。");

        var stages = new HashSet<BattleActionPresentationStage>();
        bool sawImpact = false;
        string sequenceMode = System.Environment.GetEnvironmentVariable("MAGIC_SHADOW_STRIKE_CAPTURE_SEQUENCE");
        bool captureSequence = branch == "rear_West"
            && (sequenceMode == "1" || sequenceMode == "720" && size == new Vector2I(1280, 720));
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 160; frame++)
        {
            BattleActionPresentationStage stage = Board._controller.CurrentActionStage;
            bool firstStageFrame = stages.Add(stage);
            if (!Board._controller.PresentationImpactApplied)
            {
                _test.Eq(HpText(), oldHpText, "所有接触前阶段都不提前扣血。");
                _test.True(targetToken.Visible, "死亡目标在接触前仍可见。");
            }
            else
            {
                sawImpact = true;
                if (branch != "kill") _test.Eq(HpText(), $"{settledHp}/100", "接触时显示真实 HP 结果。");
                if (branch == "miss")
                {
                    _test.Eq(targetToken.Modulate, Colors.White, "落空不闪白受击者根节点。");
                    _test.Eq(targetSprite.Modulate, targetColor, "落空不改变受击者贴图颜色。");
                    _test.Eq(targetSprite.SelfModulate, targetSelfColor, "落空不高亮受击者贴图。");
                }
            }
            if (branch == "in_place")
            {
                _test.True(actorToken.Position.IsEqualApprox(originPosition), "原地攻击不移动脚底锚点。");
                _test.True(actorToken.Visible && actorToken.Modulate.A > 0.99f, "原地分支不消失。");
            }
            if (firstStageFrame)
                await SaveCapture($"{branch}_{size.X}x{size.Y}_{stage}");
            if (frame == (origin == settledCoord ? 17 : 32))
                await SaveCapture($"{branch}_{size.X}x{size.Y}_strike_peak");
            if (frame == (origin == settledCoord ? 27 : 40))
                await SaveCapture($"{branch}_{size.X}x{size.Y}_impact_peak");
            if (captureSequence)
                await SaveCapture($"sequence_{size.X}x{size.Y}_{frame:D3}");
            Panel._Process(0.01);
            await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "播放完成释放输入门禁。");
        _test.True(sawImpact && stages.Contains(BattleActionPresentationStage.Strike), "必须实际经过攻击与接触阶段。");
        bool changesCell = origin != settledCoord;
        _test.Eq(stages.Contains(BattleActionPresentationStage.Departure), changesCell, "只有跨格施放播放消失阶段。");
        _test.Eq(stages.Contains(BattleActionPresentationStage.Arrival), changesCell, "只有跨格施放播放现身阶段。");
        _test.Eq(_target.GetCurrentHp(), settledHp, "播放器不二次应用伤害。");
        _test.Eq(_actor.GetCurrentAp(), settledAp, "播放器不再支付 AP。");
        _test.Eq(_actor.GetCurrentStamina(), settledStamina, "播放器不再支付体力。");
        _test.Eq(_actor.GetAnchorCoord(), settledCoord, "播放器不写回坐标。");
        _test.Eq(_actor.Facing, settledFacing, "播放器不写回朝向。");
        _test.Eq(_state.timeline.current_tu, tu, "播放时间不推进 TU。");
        _test.Eq(Board._pending_snapshot.GetUnit(_actor.unit_id).AnchorCoord, settledCoord, "完成回调自动刷新最终快照。");
        if (branch == "miss") _test.Eq(settledHp, beforeHp, "真实未命中分支无伤害。");
        if (branch == "shield") _test.Eq(settledHp, beforeHp, "全吸收分支不伪造 HP 伤害。");
        if (branch == "kill") _test.True(Token(_target.unit_id) == null || !Token(_target.unit_id).Visible,
            "击杀目标在接触后最终消失。");
        await SaveCapture($"{branch}_{size.X}x{size.Y}_finished");
        ConsoleProcessOutput.WriteStandard($"Shadow strike {branch} {size}: {string.Join(",", stages)}");
    }

    private async Task TestMixedActionQueue()
    {
        Prepare("rear", BattleFacing.West);
        await RenderBoard();
        BattleRuntimeModule runtime = Runtime.GetBattleRuntime();
        Vector2I start = _actor.GetAnchorCoord();
        using BattleEventBatch firstMove = runtime.IssueCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.Move, unit_id = _actor.unit_id, target_coord = start + Vector2I.Up,
        });
        _test.Eq(firstMove.Presentations<BattleMovementPresentation>().Count, 1, "混合队列第一段来自真实移动命令。");
        using BattleEventBatch strike = runtime.IssueCommand(Command());
        _test.Eq(strike.Presentations<BattleBlinkStrikePresentation>().Count, 1, "混合队列中段来自真实影袭命令。");
        BattleBlinkStrikePresentation fact = strike.Presentations<BattleBlinkStrikePresentation>().Single();
        // Normal movement locks after moving or acting. Start the already-created
        // fresh sentinel's controlled fixture turn; do not grant a second move to
        // the attacker or fabricate a path that current gameplay would reject.
        BattleUnitState nextActor = _state.GetUnit("shadow_sentinel");
        nextActor.control_mode = "manual";
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = nextActor.unit_id;
        Vector2I nextOrigin = nextActor.GetAnchorCoord();
        using BattleEventBatch lastMove = runtime.IssueCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.Move, unit_id = nextActor.unit_id,
            target_coord = nextOrigin + Vector2I.Right,
        });
        _test.Eq(lastMove.Presentations<BattleMovementPresentation>().Count, 1, "混合队列末段来自下一单位的真实移动命令："
            + string.Join(" | ", lastMove.log_lines));
        using var combined = new BattleEventBatch();
        combined.MergeFrom(firstMove);
        combined.MergeFrom(strike);
        combined.MergeFrom(lastMove);
        BattlePresentationDelta delta = BattlePresentationDeltaFactory.Create(combined);
        _test.Eq(delta.ActionPresentations.Count, 3, "真实命令合并为三段有序表现。");
        Vector2I finalCoord = _actor.GetAnchorCoord();
        Vector2I nextFinal = nextActor.GetAnchorCoord();
        int hp = _target.GetCurrentHp(), stamina = _actor.GetCurrentStamina(), ap = _actor.GetCurrentAp();
        int tu = _state.timeline.current_tu;
        int completions = 0;
        void Completed() => completions++;
        Panel.PresentationPlaybackFinished += Completed;
        try
        {
            _test.True(Panel.PlayPresentation(delta.ActionPresentations), "面板接收真实混合动作队列。");
            var order = new List<string>();
            for (int frame = 0; Panel.IsPresentationPlaying && frame < 120; frame++)
            {
                string kind = Panel.IsMovementPlaying ? "move" : "blink";
                if (order.Count == 0 || order[^1] != kind)
                {
                    order.Add(kind);
                    Vector2I anchor = Token(_actor.unit_id).GetMeta("board_coord").AsVector2I();
                    if (kind == "blink") _test.Eq(anchor, fact.Origin, "前段行走结束后从真实影袭原点起手。");
                    if (order.Count == 3)
                    {
                        _test.Eq(anchor, fact.Destination, "后段行走开始时施术者保留影袭真实落点。");
                        _test.Eq(Token(nextActor.unit_id).GetMeta("board_coord").AsVector2I(), nextOrigin,
                            "后段行走使用下一单位自己的真实原点。");
                    }
                    _test.Eq(completions, 0, "段间切换不提前触发最终刷新。");
                }
                Panel._Process(10); // A stalled frame must not skip a complete action.
                await _wait.NextFrameAsync();
            }
            _test.Eq(string.Join(",", order), "move,blink,move", "实际播放器按行走、影袭、行走顺序执行。");
            _test.False(Panel.IsPresentationPlaying, "混合播放必须完成。");
            _test.Eq(completions, 1, "整个批次只触发一次完成刷新。");
            _test.Eq(Board._pending_snapshot.GetUnit(_actor.unit_id).AnchorCoord, finalCoord, "完成后自动对齐三条命令最终落点。");
            _test.Eq(Board._pending_snapshot.GetUnit(nextActor.unit_id).AnchorCoord, nextFinal, "完成后对齐下一单位的实际落点。");
            _test.Eq(_actor.GetCurrentAp(), ap, "混合播放不重复扣 AP。");
            _test.Eq(_actor.GetCurrentStamina(), stamina, "混合播放不重复扣体力。");
            _test.Eq(_target.GetCurrentHp(), hp, "混合播放不重复伤害。");
            _test.Eq(_state.timeline.current_tu, tu, "混合播放不推进逻辑时间。");
        }
        finally { Panel.PresentationPlaybackFinished -= Completed; }
    }

    private async Task TestCancellation()
    {
        foreach (bool reconfigure in new[] { false, true })
        {
            Prepare("rear", BattleFacing.West);
            await RenderBoard();
            _world._runtime_proxy.IssueBattleCommand(Command());
            for (int step = 0; step < 12; step++) Panel._Process(0.01);
            Node2D token = Token(_actor.unit_id);
            if (reconfigure) Board.Configure(new BattleBoardSnapshotBuilder().Build(_state), _actor.GetAnchorCoord());
            else Panel.HideBattle();
            _test.False(Panel.IsPresentationPlaying, "隐藏和棋盘重建都取消播放。");
            _world.RenderFromRuntime(false);
            await _wait.FramesAsync(2);
            _test.False(Panel.IsPresentationPlaying, "取消后刷新不能重放旧动画。");
            token = Token(_actor.unit_id);
            _test.True(token?.Visible == true && token.Modulate == Colors.White, "取消后人物恢复正常可见性与颜色。");
            _test.True(token?.GetNode<Sprite2D>("UnitSprite").Material == null, "取消后清理临时溶解材质。");
        }
    }

    private async Task TestRejectedCommand()
    {
        Prepare("rear", BattleFacing.West);
        _actor.SetCurrentStamina(0);
        await RenderBoard();
        Vector2I origin = _actor.GetAnchorCoord();
        _world._runtime_proxy.IssueBattleCommand(Command());
        _test.False(Panel.IsPresentationPlaying, "扣费前拒绝不播放成功动画。");
        _test.Eq(_actor.GetAnchorCoord(), origin, "失败命令不移动人物。");
    }

    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());
    private string HpText() => Token(_target.unit_id)?.GetNodeOrNull<Label>("HealthBarRoot/HealthBarTextLabel")?.Text;
    private BattleCommand Command() => new()
    {
        CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id, skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_unit_id = _target.unit_id,
        target_coord = _target.GetAnchorCoord(),
    };
    private static BattleUnitState Unit(string id, string faction, Vector2I coord, StringName sprite)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 100);
        unit.battle_sprite_asset_id = sprite;
        return unit;
    }

    private async Task SaveCapture(string name)
    {
        if (DisplayServer.GetName() == "headless") return;
        if (!name.StartsWith("rear_West_", StringComparison.Ordinal)
            && !name.StartsWith("sequence_", StringComparison.Ordinal)
            && !name.EndsWith("_strike_peak", StringComparison.Ordinal)
            && !name.EndsWith("_impact_peak", StringComparison.Ordinal)) return;
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_SHADOW_STRIKE_CAPTURE_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生影袭画面。");
    }
}
