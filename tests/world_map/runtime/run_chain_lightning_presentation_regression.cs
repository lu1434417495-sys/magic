using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled scene integration: production command -> delta -> world/proxy/panel/player.
// Optional captures render the real scene; this is not a production-main application E2E.
public partial class run_chain_lightning_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_chain_lightning";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor;
    private BattleUnitState _target;
    private List<BattleUnitState> _units;
    private Vector2I _center;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleChainPresentationPlayer ChainPlayer => Board._controller.CurrentActionPlayer as BattleChainPresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_chain_lightning_presentation/{Guid.NewGuid():N}";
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

            await SetResolution(new(1280, 720));
            foreach (string branch in new[] { "single", "multi", "save", "shield", "kill",
                "conductive_large", "barrier", "protected_fumble", "backlash" })
                await TestPlayback(branch, new(1280, 720));
            await TestPlayback("long_chain", new(1280, 720), 0.04);
            await TestPlayback("long_chain", new(1280, 720), 10);
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await TestPlayback("single", new(1280, 720), castFacing: facing);
            await TestMixedActionQueue();
            await TestCancellation();
            await TestRejectedCommand();

            await SetResolution(new(3840, 2160));
            await TestPlayback("multi", new(3840, 2160));
            await TestPlayback("conductive_large", new(3840, 2160));
        }
        catch (Exception exception) { _test.Fail($"Chain lightning presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Chain lightning presentation regression"));
        }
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
            if (fullscreen) _test.Eq(Root.Mode, Window.ModeEnum.Fullscreen, "4K 显示器上以全屏验证。");
            ConsoleProcessOutput.WriteStandard($"Chain lightning native window: {Root.Size}, {Root.Mode}");
        }
    }

    private void Prepare(string branch, BattleFacing? castFacing = null)
    {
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
        _actor = Unit("chain_actor", "player", _center + new Vector2I(-3, 0), "battle.unit.player.mage");
        _actor.control_mode = "manual";
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, branch == "protected_fumble" ? 3 : 0, preserveZero: true);
        _actor.attribute_snapshot.SetValue("mp_max", 240);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 16);
        _actor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
        _actor.attribute_snapshot.SetValue("faith_luck_bonus", 0);
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        _actor.SetCurrentMp(240);
        _target = Unit("chain_target", "enemy", _center, "battle.unit.player.shield_warrior");
        if (castFacing is { } facing)
        {
            _actor.SetAnchorCoord(_center - BattleFacingRules.Direction(facing) * 3);
            _actor.SetFacing((BattleFacing)(((int)facing + 2) % 4));
        }
        _units = new() { _actor, _target,
            Unit("chain_sentinel", "enemy", new(0, _state.map_size.Y - 1), "battle.unit.player.warrior") };
        if (branch == "multi")
        {
            _actor.SetAnchorCoord(_center + new Vector2I(-2, 0));
            _units.Add(Unit("chain_ally", "player", _center + Vector2I.Left, "battle.unit.player.archer"));
            _units.Add(Unit("chain_tail", "enemy", _center + new Vector2I(-2, -1), "battle.unit.player.warrior"));
        }
        if (branch is "barrier" or "conductive_large" or "backlash")
        {
            _units.Add(Unit("chain_secondary", "enemy", _center + new Vector2I(2, 0), "battle.unit.player.archer"));
            _units.Add(Unit("chain_tail", "enemy", _center + new Vector2I(3, 0), "battle.unit.player.warrior"));
            if (branch != "backlash") _state.GetCell(_target.GetAnchorCoord()).terrain_effect_ids.Add("wet");
        }
        if (branch == "conductive_large")
        {
            _actor.SetAnchorCoord(_center + new Vector2I(-3, -1));
            _target.SetAnchorCoord(_center + Vector2I.Left);
            _target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _state.GetCell(_target.GetAnchorCoord()).terrain_effect_ids.Add("wet");
            _state.GetCell(_target.GetAnchorCoord() + Vector2I.One).SetBaseHeight(5);
            _state.GetCell(_center + new Vector2I(2, 0)).SetBaseHeight(6);
        }
        if (branch == "kill")
        {
            _target.SetCurrentHp(8);
            BattleUnitState middle = Unit("chain_middle", "enemy", _center + Vector2I.Right, "battle.unit.player.archer");
            middle.SetCurrentHp(8);
            _units.Add(middle);
            _units.Add(Unit("chain_tail", "enemy", _center + Vector2I.Right * 2, "battle.unit.player.warrior"));
        }
        if (branch == "long_chain")
        {
            // A compact connected fixture supplies eight real targets without requiring
            // an unusually wide generated map. Two conductors die before their outgoing arc.
            _target.SetCurrentHp(8);
            Vector2I[] offsets = { new(1, 0), new(2, 0), new(2, 1), new(1, 1),
                new(0, 1), new(0, 2), new(1, 2) };
            for (int index = 0; index < offsets.Length; index++)
            {
                BattleUnitState conductor = Unit($"chain_conductor_{index}", "enemy", _center + offsets[index],
                    index % 2 == 0 ? "battle.unit.player.warrior" : "battle.unit.player.archer");
                if (index == 1) conductor.SetCurrentHp(8);
                _units.Add(conductor);
            }
        }
        if (branch == "shield") _target.ReplaceShieldStateTyped(40, 40, 100, "test_shield", _target.unit_id, "test");
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "chain_presentation_barrier", ProfileId = "chain_presentation_barrier",
                DisplayName = "连锁屏障", SourceUnitId = "other_unit", AnchorCoord = _center + new Vector2I(2, 0),
                RadiusCells = 0, AreaPattern = "diamond", RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState
                { LayerId = "chain_active_layer", DisplayName = "连锁屏障" } });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state,
            _units.Where(unit => unit.faction_id == "player").ToArray(),
            _units.Where(unit => unit.faction_id != "player").ToArray());
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), branch == "save"
            ? new SuccessfulSaveDamageResolver() : new FixedFailedSaveDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(),
            new FixedHitResolver(branch is "protected_fumble" or "backlash" ? 1 : 10));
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
        Vector2 viewport = Board._viewport_size;
        float desiredZoom = Mathf.Clamp(viewport.Y / 720f, 0.9f, 2f);
        Board.ZoomViewport(Mathf.RoundToInt((desiredZoom - Board.GetCameraZoom()) / 0.2f), viewport * 0.5f);
        Node2D[] tokens = _units.Where(unit => unit.unit_id != "chain_sentinel")
            .Select(unit => Token(unit.unit_id)).Where(token => token != null).ToArray();
        Vector2 midpoint = new(tokens.Average(token => token.Position.X), tokens.Average(token => token.Position.Y));
        Vector2 current = Board.Position + midpoint * Board.GetCameraZoom();
        Board.BeginViewportPan(Vector2.Zero);
        Board.HandleViewportMouseMotion(new Vector2(viewport.X * 0.5f, viewport.Y * 0.68f) - current,
            (int)MouseButtonMask.Middle);
        Board.EndViewportPan();
        if (Board.GetViewport() is SubViewport subViewport)
            subViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await _wait.FramesAsync(2);
        // Advance production playback explicitly while the actual viewport continues drawing.
        Panel.SetProcess(false);
    }

    private async Task TestPlayback(string branch, Vector2I size, double frameDelta = 0.01, BattleFacing? castFacing = null)
    {
        string caseName = branch + (frameDelta >= 1 ? "_stalled" : frameDelta >= 0.04 ? "_40ms" : "");
        if (castFacing != null) caseName += "_" + castFacing;
        Prepare(branch, castFacing);
        await RenderBoard();
        var beforeHp = _units.ToDictionary(unit => unit.unit_id, unit => unit.GetCurrentHp());
        var positions = _units.ToDictionary(unit => unit.unit_id, unit => Token(unit.unit_id).Position);
        var bodyPositions = _units.ToDictionary(unit => unit.unit_id, unit => Token(unit.unit_id).TokenBody().Position);
        Texture2D standing = Token(_actor.unit_id).TokenBody().Texture;
        Transform2D canvas = Board.GetViewport().CanvasTransform;
        RuntimeCommandResult outcome = _world._runtime_proxy.IssueBattleCommand(Command());
        _test.True(outcome.Ok && Panel.IsPresentationPlaying, branch + " 正式命令自动启动播放。");
        if (!Panel.IsPresentationPlaying) throw new InvalidOperationException(branch + ": presentation did not start");
        BattlePresentationDelta delta = Runtime.GetLastCommandBattlePresentationDelta();
        _test.Eq(delta.Presentations<BattleChainPresentation>().Count, 1, "单次施法导出一份完整连锁事实。");
        BattleChainPresentation fact = delta.Presentations<BattleChainPresentation>().Single();
        _test.Eq(fact.AnimationProfileId, "chain_lightning", "正式连锁事实保留预设引用。");
        _test.True(delta.ActionPresentations.Single().As<BattleChainPresentation>() != null, "闪电链进入共同动作队列。");
        _test.False(Panel.IsMovementPlaying, "闪电链不伪装成行走。");
        AssertBranchFacts(branch, fact);
        AssertDisplayedHealth(fact, 0, beforeHp);
        foreach (BattleUnitState unit in _units)
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]),
                "首帧保持施法前位置，包括高差与大体型单位。");
        var settledHp = _units.ToDictionary(unit => unit.unit_id, unit => unit.GetCurrentHp());
        int mp = _actor.GetCurrentMp(), ap = _actor.GetCurrentAp(), tu = _state.timeline.current_tu;
        _test.False(_world._runtime_proxy.Advance(10), "播放时门控暂停战斗推进。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "播放时门控拒绝重复命令。");
        _world.RenderFromRuntime(false);
        _test.True(Panel.IsPresentationPlaying, "外部刷新不会抢先替换旧 HP 快照。");
        AssertDisplayedHealth(fact, 0, beforeHp);

        var stages = new HashSet<BattleActionPresentationStage>();
        var contacts = new HashSet<int>();
        bool sawDeadConductor = false, sawPose = false, checkedLaunch = false, sawRecoil = false, sawShake = false;
        int observedHop = -1;
        BattleChainPresentationPlayer player = ChainPlayer;
        _test.True(player.UsesCastPoses, "法师复用带有水晶锚点的施法帧。");
        if (castFacing != null) _test.Eq(player.CastFacing, castFacing.Value, "四向施法面向目标。");
        BattleUnitAttackFrames frames = Board._controller.ResolvePresentationAttackFrames(fact.SourceBefore, player.CastFacing);
        string sequence = System.Environment.GetEnvironmentVariable("MAGIC_CHAIN_LIGHTNING_CAPTURE_SEQUENCE");
        bool captureSequence = branch == "multi" && (sequence == "1"
            || sequence == "720" && size.X == 1280 || sequence == "4k" && size.X == 3840);
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            BattleActionPresentationStage stage = Board._controller.CurrentActionStage;
            int applied = (ChainPlayer?.AppliedHopCount ?? 0);
            AssertDisplayedHealth(fact, applied, beforeHp);
            if (stage == BattleActionPresentationStage.Anticipation)
            {
                sawPose |= Array.IndexOf(frames.Textures, Token(_actor.unit_id).TokenBody().Texture) >= 0;
                _test.Eq(Token(_actor.unit_id).TokenDirectionMarker().Facing, fact.SourceBefore.Facing,
                    "施法姿态不改变正式防御方向标记。");
            }
            if (!checkedLaunch && player.FirstArcOrigin is { } from)
            {
                checkedLaunch = true;
                Vector2? focus = Board._controller.PresentationCastPoint(Token(_actor.unit_id));
                _test.True(focus.HasValue && from.DistanceTo(focus.Value) < 0.1f,
                    "首跳从当前出手帧的法杖水晶发出。");
            }
            sawShake |= Board.GetViewport().CanvasTransform != canvas;
            if (player.CurrentHopIndex > observedHop)
            {
                observedHop = player.CurrentHopIndex;
                if (observedHop > 0 && !fact.Hops[observedHop].Origin.IsAlive)
                {
                    Node2D conductor = Token(fact.Hops[observedHop].Origin.UnitId);
                    _test.True(conductor.Visible && conductor.Modulate.A > 0, "死亡导体在下一跳出发时仍可见。");
                    sawDeadConductor = true;
                }
            }
            bool firstContact = contacts.Add(applied);
            if (firstContact && applied > 0)
            {
                BattleActionUnitSnapshot contactTarget = fact.Hops[applied - 1].TargetAtImpact;
                if (!fact.Hops[applied - 1].Blocked && !contactTarget.IsAlive)
                {
                    Node2D dyingToken = Token(contactTarget.UnitId);
                    _test.True(dyingToken?.Visible == true && dyingToken.Modulate.A > 0,
                        "死亡接触帧仍显示目标并开始淡出，不能被下一跳提前隐藏。");
                }
                BattleChainPresentationHop hop = fact.Hops[applied - 1];
                if (!hop.Blocked && hop.Damage > 0 && hop.TargetAtImpact.IsAlive)
                    sawRecoil |= Token(hop.TargetAtImpact.UnitId).TokenBody().Position.DistanceTo(
                        bodyPositions[hop.TargetAtImpact.UnitId]) > Board._controller.PresentationTileWidth * 0.01f;
            }
            if (stages.Add(stage) || firstContact)
                await SaveCapture($"{caseName}_{size.X}x{size.Y}_{stage}_contact_{applied}");
            if (captureSequence) await SaveCapture($"sequence_{size.X}x{size.Y}_{frame:D3}");
            Panel._Process(frameDelta);
            await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "连锁播放完成释放输入门控。");
        _test.True(stages.Contains(BattleActionPresentationStage.Anticipation), "实际播放聚电阶段。");
        for (int hop = 1; hop <= fact.Hops.Count; hop++)
            _test.True(contacts.Contains(hop), $"第 {hop} 跳接触必须有独立可见帧。");
        if (branch == "long_chain") _test.True(sawDeadConductor, "长链覆盖死亡导体的继续传导。");
        _test.True(sawPose, "蓄电有实际人物动作。");
        _test.Eq(checkedLaunch, fact.Hops.Count > 0, "只有真实出手才产生法杖电弧。");
        _test.Eq(sawShake, fact.Hops.Count > 0 && !fact.Hops[0].Blocked, "仅首个真实接触触发轻震。");
        _test.Eq(Board.GetViewport().CanvasTransform, canvas, "结束恢复棋盘画布。");
        if (fact.Hops.Any(hop => !hop.Blocked && hop.Damage > 0 && hop.TargetAtImpact.IsAlive))
            _test.True(sawRecoil, "实际伤害有按格宽缩放的抽动。");
        if (_actor.IsAlive() && fact.SourceAfter.Facing == fact.SourceBefore.Facing)
            _test.Eq(Token(_actor.unit_id).TokenBody().Texture, standing, "结束恢复正式朝向站姿。");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
        {
            Sprite2D body = Token(unit.unit_id).TokenBody();
            // The command may change formal facing, whose standing art has a different center.
            // Its authored ground anchor must still land on the same token-local ground point.
            if (body.Texture is BattleUnitSpriteTexture art)
                _test.True((body.Position + (art.GroundAnchor - art.GetSize() * 0.5f) * body.Scale)
                    .IsEqualApprox(Board._controller.PresentationGroundBias),
                    $"{caseName}/{unit.unit_id} 结束恢复人物脚锚，不能残留受击偏移。");
        }
        foreach (BattleUnitState unit in _units)
            _test.Eq(unit.GetCurrentHp(), settledHp[unit.unit_id], "动画不二次应用伤害。");
        _test.Eq(_actor.GetCurrentMp(), mp, "动画不重复支付法力。");
        _test.Eq(_actor.GetCurrentAp(), ap, "动画不重复支付 AP。");
        _test.Eq(_state.timeline.current_tu, tu, "动画播放不推进战斗 TU。");
        if (branch is "kill" or "long_chain") _test.True(Token(_target.unit_id) == null || !Token(_target.unit_id).Visible,
            "接触后的死亡目标最终消失。");
        await _wait.FramesAsync(2);
        _test.Eq(TemporaryEffects(Board), 0, "播放完成清理电弧、电花与浮字节点。");
        await SaveCapture($"{caseName}_{size.X}x{size.Y}_finished");
        ConsoleProcessOutput.WriteStandard($"Chain lightning {caseName} {size}: {fact.Hops.Count} hops; {string.Join(",", stages)}");
    }

    private void AssertBranchFacts(string branch, BattleChainPresentation fact)
    {
        _test.Eq(fact.SourceBefore.SpriteAssetId, _actor.battle_sprite_asset_id, "施法者使用真实外观快照。");
        _test.Eq(fact.ProtectedFumble, branch == "protected_fumble", "受保护大失败读取真实结算事实。");
        _test.Eq(fact.BacklashTriggered, branch == "backlash", "反噬读取真实结算事实。");
        if (branch == "protected_fumble")
        {
            _test.Eq(fact.Hops.Count, 0, "受保护大失败只聚电消散，不伪造成功电弧。");
            _test.Eq(_target.GetCurrentHp(), 100, "受保护大失败不伤害主目标。");
            return;
        }
        _test.Eq(fact.Hops[0].Origin.UnitId, _actor.unit_id, "首跳由施法者发出。");
        _test.Eq(fact.Hops[0].TargetBefore.UnitId, _target.unit_id, "首跳到达真实主目标。");
        if (branch == "single") _test.Eq(fact.Hops.Count, 1, "没有邻居也播放首击。");
        if (branch == "multi")
        {
            _test.Eq(fact.Hops.Count, 4, "连续路线包含主目标、友军、施法者和末目标。");
            _test.True(fact.Hops.Any(hop => hop.TargetBefore.UnitId == "chain_ally"), "动画包含实际波及的友军。");
            _test.True(fact.Hops.Any(hop => hop.TargetBefore.UnitId == _actor.unit_id), "动画包含回击施法者的实际跳跃。");
        }
        if (branch == "save")
        {
            _test.True(fact.Hops[0].SaveSucceeded && !fact.Hops[0].ShockApplied, "豁免成功仍受电击，但不伪造感电。");
            _test.True(fact.Hops[0].Damage > 0 && _target.GetCurrentHp() < 100, "豁免半伤保留真实伤害。");
        }
        if (branch == "shield")
        {
            _test.True(fact.Hops[0].ShieldAbsorbed > 0, "全吸收保留护盾接触事实。");
            _test.Eq(_target.GetCurrentHp(), 100, "全吸收不伪造 HP 伤害。");
        }
        if (branch == "kill")
        {
            _test.False(fact.Hops[0].TargetAtImpact.IsAlive, "死亡仅来自接触时真实状态。");
            _test.Eq(fact.Hops.Count, 3, "主目标和中间目标死亡后仍按已执行路线继续传导。");
            _test.False(fact.Hops[1].TargetAtImpact.IsAlive, "中间目标也实际死亡。");
            _test.Eq(fact.Hops[2].Origin.UnitId, fact.Hops[1].TargetBefore.UnitId,
                "死亡中间目标继续提供下一跳的冻结发射端。");
            _test.Eq(fact.Hops[2].Origin.Anchor, fact.Hops[1].TargetBefore.Anchor,
                "死亡目标的下一跳保持原锚点。");
        }
        if (branch == "long_chain")
        {
            _test.Eq(fact.Hops.Count, 8, "长链包含八个真实目标并进入加速节奏。");
            _test.True(fact.Hops.Count(hop => !hop.TargetAtImpact.IsAlive) >= 2,
                "长链实际击杀首目标和中间导体。");
        }
        if (branch == "conductive_large")
        {
            _test.Eq(fact.Hops[0].TargetBefore.FootprintHeights.Count, 4, "大体型保留所有占格高度。");
            _test.True(fact.Hops[0].TargetBefore.FootprintHeights.Contains(5), "大体型保留脚底不同高度。");
            _test.True(fact.Hops.Skip(1).Any(hop => hop.OriginWasConductive), "导电远跳来自冻结的真实导电状态。");
            _test.True(fact.Hops.Any(hop => hop.TargetBefore.Height == 6), "电弧接入高台目标的真实高度。");
        }
        if (branch == "barrier")
        {
            _test.Eq(fact.Hops.Count, 2, "屏障后的未执行尾段不进入动画。");
            _test.True(fact.Hops[^1].Blocked && fact.Hops[^1].BlockedCoord.HasValue, "被阻断电弧提供真实屏障接触位置。");
            _test.False(fact.Hops.Any(hop => hop.TargetBefore.UnitId == "chain_tail"), "屏障后不播放末目标电弧。");
            _test.Eq(_state.GetUnit("chain_secondary").GetCurrentHp(), 100, "被屏障保护的目标无伤害。");
        }
        if (branch == "backlash") _test.True(fact.Hops.Count >= 3, "反噬扩展跳距对应真实延长路线。");
    }

    private void AssertDisplayedHealth(BattleChainPresentation fact, int applied,
        IReadOnlyDictionary<StringName, int> beforeHp)
    {
        var expected = new Dictionary<StringName, int>(beforeHp);
        var dead = new HashSet<StringName>();
        for (int index = 0; index < Math.Min(applied, fact.Hops.Count); index++)
        {
            var hop = fact.Hops[index];
            if (hop.Blocked) continue;
            expected[hop.TargetAtImpact.UnitId] = hop.TargetAtImpact.Hp;
            if (!hop.TargetAtImpact.IsAlive) dead.Add(hop.TargetAtImpact.UnitId);
        }
        foreach (BattleUnitState unit in _units)
        {
            Node2D token = Token(unit.unit_id);
            if (dead.Contains(unit.unit_id) && token == null) continue;
            _test.Eq(token?.GetNodeOrNull<Label>("HealthBarRoot/HealthBarTextLabel")?.Text,
                $"{expected[unit.unit_id]}/100", $"第 {applied} 跳后 {unit.unit_id} 血条只反映已接触结果。");
            if (!dead.Contains(unit.unit_id))
                _test.True(token?.Visible == true, "尚未死亡的目标保持可见。");
        }
    }

    private async Task TestMixedActionQueue()
    {
        Prepare("single");
        await RenderBoard();
        BattleRuntimeModule runtime = Runtime.GetBattleRuntime();
        using BattleEventBatch firstMove = runtime.IssueCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.Move, unit_id = _actor.unit_id,
            target_coord = _actor.GetAnchorCoord() + Vector2I.Up,
        });
        using BattleEventBatch chain = runtime.IssueCommand(Command());
        _test.Eq(firstMove.Presentations<BattleMovementPresentation>().Count, 1, "混合队列首段为真实行走命令。");
        _test.Eq(chain.Presentations<BattleChainPresentation>().Count, 1, "混合队列中段为真实闪电链命令。");
        BattleUnitState nextActor = _state.GetUnit("chain_sentinel");
        nextActor.control_mode = "manual";
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = nextActor.unit_id;
        using BattleEventBatch lastMove = runtime.IssueCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.Move, unit_id = nextActor.unit_id,
            target_coord = nextActor.GetAnchorCoord() + Vector2I.Right,
        });
        _test.Eq(lastMove.Presentations<BattleMovementPresentation>().Count, 1, "混合队列末段为下一单位真实行走命令。");
        using var combined = new BattleEventBatch();
        combined.MergeFrom(firstMove);
        combined.MergeFrom(chain);
        combined.MergeFrom(lastMove);
        BattlePresentationDelta delta = BattlePresentationDeltaFactory.Create(combined);
        _test.Eq(delta.ActionPresentations.Count, 3, "合并批次保留三个动作条目。");
        int completions = 0;
        void Completed() => completions++;
        Panel.PresentationPlaybackFinished += Completed;
        try
        {
            _test.True(Panel.PlayPresentation(delta.ActionPresentations), "面板接受行走/闪电链混合队列。");
            var order = new List<string>();
            int maximumContacts = 0;
            for (int frame = 0; Panel.IsPresentationPlaying && frame < 140; frame++)
            {
                string kind = Panel.IsMovementPlaying ? "move" : "chain";
                if (order.Count == 0 || order[^1] != kind)
                {
                    order.Add(kind);
                    _test.Eq(completions, 0, "段间切换不提前触发完成刷新。");
                }
                maximumContacts = Math.Max(maximumContacts, (ChainPlayer?.AppliedHopCount ?? 0));
                Panel._Process(10); // A stalled frame must retain the contact beat.
                await _wait.NextFrameAsync();
            }
            _test.Eq(string.Join(",", order), "move,chain,move", "实际播放器保持混合动作顺序。");
            _test.True(maximumContacts > 0, "大帧间隔仍展示接触结果。");
            _test.False(Panel.IsPresentationPlaying, "混合队列最终完成。");
            _test.Eq(completions, 1, "整个混合批次只完成刷新一次。");
        }
        finally { Panel.PresentationPlaybackFinished -= Completed; }
    }

    private async Task TestCancellation()
    {
        foreach (string cancelAt in new[] { "charge", "impact", "reconfigure" })
        {
            Prepare("multi");
            await RenderBoard();
            Texture2D standing = Token(_actor.unit_id).TokenBody().Texture;
            Vector2 standingPosition = Token(_actor.unit_id).TokenBody().Position;
            Transform2D canvas = Board.GetViewport().CanvasTransform;
            _world._runtime_proxy.IssueBattleCommand(Command());
            if (cancelAt == "charge")
            {
                for (int frame = 0; frame < 10; frame++) Panel._Process(0.01);
                _test.False(ChainPlayer.ImpactApplied, "聚电期间取消。");
                _test.True(Token(_actor.unit_id).TokenBody().Texture != standing, "取消前人物处于施法姿势。");
            }
            else
            {
                for (int frame = 0; Panel.IsPresentationPlaying && (ChainPlayer?.AppliedHopCount ?? 0) < 1 && frame < 100; frame++)
                    Panel._Process(0.01);
                _test.True((ChainPlayer?.AppliedHopCount ?? 0) > 0, "至少一跳接触后中断真实连锁。");
                _test.True(Board.GetViewport().CanvasTransform != canvas, "接触时取消覆盖正在进行的镜头震动。");
            }
            if (cancelAt == "reconfigure") Board.Configure(new BattleBoardSnapshotBuilder().Build(_state), _actor.GetAnchorCoord());
            else Panel.HideBattle();
            _test.False(Panel.IsPresentationPlaying, "隐藏面板和重建棋盘都取消连锁队列。");
            _test.Eq(Board.GetViewport().CanvasTransform, canvas, "取消立即恢复棋盘画布。");
            _world.RenderFromRuntime(false);
            await _wait.FramesAsync(2);
            _test.False(Panel.IsPresentationPlaying, "取消后刷新不会重播旧链。");
            _test.Eq(TemporaryEffects(Board), 0, "取消清理所有电弧与接触效果。");
            _test.Eq(Token(_actor.unit_id).TokenBody().Texture, standing, "取消恢复施法者站姿。");
            _test.True(Token(_actor.unit_id).TokenBody().Position.IsEqualApprox(standingPosition), "取消恢复脚锚。");
            foreach (BattleUnitState unit in _units)
            {
                Node2D token = Token(unit.unit_id);
                _test.True(token?.Visible == true && token.Modulate == Colors.White, "取消恢复每名单位正常显示。");
                _test.Eq(token?.GetNode<Sprite2D>("UnitSprite").SelfModulate, Colors.White, "取消清理受击闪白。");
                _test.Eq(token?.GetNode<Label>("HealthBarRoot/HealthBarTextLabel").Text,
                    $"{unit.GetCurrentHp()}/100", "取消后显示最终真实 HP。");
            }
        }
    }

    private async Task TestRejectedCommand()
    {
        Prepare("single");
        _actor.SetCurrentMp(0);
        await RenderBoard();
        BattlePreview preview = _world._runtime_proxy.PreviewBattleCommand(Command());
        _test.False(preview.allowed, "法力不足由正式规则拒绝施放。");
        int ap = _actor.GetCurrentAp(), cooldown = _actor.GetCooldownTyped(SkillId);
        // This proxy's Ok acknowledges dispatch/rendering. Gameplay rejection is
        // carried by the battle batch, so verify the actual no-execution contract.
        _world._runtime_proxy.IssueBattleCommand(Command());
        BattlePresentationDelta delta = Runtime.GetLastCommandBattlePresentationDelta();
        _test.Eq(delta.ActionPresentations.Count, 0, "拒绝施法不产生任何动作表现条目。");
        _test.Eq(delta.Presentations<BattleChainPresentation>().Count, 0, "拒绝施法不产生连锁事实。");
        _test.False(Panel.IsPresentationPlaying, "被拒绝的命令不播放成功电弧。");
        _test.Eq(_target.GetCurrentHp(), 100, "失败命令不伤害目标。");
        _test.Eq(_actor.GetCurrentAp(), ap, "失败命令不支付 AP。");
        _test.Eq(_actor.GetCurrentMp(), 0, "失败命令不改变法力。");
        _test.Eq(_actor.GetCooldownTyped(SkillId), cooldown, "失败命令不进入冷却。");
    }

    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());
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
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        return unit;
    }

    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("ChainLightning", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task SaveCapture(string name)
    {
        if (DisplayServer.GetName() == "headless") return;
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_CHAIN_LIGHTNING_CAPTURE_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生闪电链画面。");
    }

    private sealed partial class SuccessfulSaveDamageResolver : FixedRollDamageResolver
    {
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState sourceUnit,
            BattleUnitState targetUnit, IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context)
            => base.ResolveEffects(sourceUnit, targetUnit, effects,
                (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { 20 }));
    }
}
