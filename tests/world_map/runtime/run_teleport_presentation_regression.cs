using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled real-command scene fixture, with optional native phase captures.
// This verifies production rendering and dispatch, not a natural gameplay journey.
public partial class run_teleport_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_blink";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor;
    private Vector2I _destination;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private Node2D Token => Board.unit_layer.GetNodeOrNull<Node2D>(_actor.unit_id.ToString());
    private static readonly string[] Appearances = BattleUnitFacingArt.Appearances
        .Select(id => id.ToString()["battle.unit.player.".Length..]).ToArray();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_teleport_presentation/{Guid.NewGuid():N}";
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

            foreach (var size in new[] { new Vector2I(1280, 720), new(3840, 2160) })
            {
                new DisplaySettingsService().ApplySettings(new(size, false), Root);
                foreach (string appearance in size.X == 1280 ? Appearances : new[] { "mage" })
                    foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                        await CheckPlayback(size, appearance, facing, facing == BattleFacing.East ? 6 : 4);
            }
            await CheckLongFrameAndDetachedFacts();
            await CheckCancellation();
            await CheckRejected();
            await CheckUncompletedRelocation();
        }
        catch (Exception exception) { _test.Fail($"Teleport presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Teleport presentation regression"));
        }
    }

    private void Prepare(string appearance = "mage", BattleFacing facing = BattleFacing.West, int height = 4)
    {
        foreach (var cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
        }
        Vector2I center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        _destination = center + Vector2I.Right;
        _state.GetCell(_destination).SetBaseHeight(height);
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        _actor = BattleTestFixture.BuildUnit("teleport_actor", "player", center - Vector2I.Right * 2, 2, 100);
        _actor.display_name = "闪现术";
        _actor.battle_sprite_asset_id = "battle.unit.player." + appearance;
        _actor.control_mode = "manual";
        _actor.SetFacing(facing);
        _actor.SetKnownActiveSkillIds(new[] { SkillId }); _actor.SetKnownSkillLevelTyped(SkillId, 7);
        _actor.attribute_snapshot.SetValue("mp_max", 300);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 16);
        _actor.UnlockCombatResource("mp"); _actor.SetCurrentMp(300);
        var sentinel = BattleTestFixture.BuildUnit("teleport_sentinel", "enemy", Vector2I.Zero, 2, 100);
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { sentinel });
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), new FixedHitResolver(10));
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard()
    {
        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        var before = BattleActionUnitSnapshotCapture.Snapshot(_state, _actor);
        var after = before with { Anchor = _destination,
            Height = _state.GetCell(_destination).current_height,
            FootprintHeights = new[] { _state.GetCell(_destination).current_height } };
        Vector2 offset = Board._controller.PresentationPosition(after) - Board._controller.PresentationPosition(before);
        BattlePresentationTestFraming.Fit(Board, (Token, Vector2.Zero), (Token, offset));
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
    }

    private BattleCommand Command() => new()
    {
        CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id, skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_coord = _destination,
    };

    private BattleTeleportPresentation Issue()
    {
        _test.True(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "正式规则允许闪现落点。");
        _world._runtime_proxy.IssueBattleCommand(Command());
        var fact = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleTeleportPresentation>().Single();
        _test.True(Panel.IsPresentationPlaying && fact.Relocated, "正式闪现命令自动进入动作队列。");
        _test.False(Panel.IsMovementPlaying, "空间跃迁没有中间行走路径。");
        return fact;
    }

    private async Task CheckPlayback(Vector2I size, string appearance, BattleFacing facing, int height)
    {
        Prepare(appearance, facing, height); await RenderBoard();
        Vector2 originPosition = Token.Position;
        var fact = Issue();
        _test.Eq(fact.SourceBefore.Facing, facing, "起点事实保留真实朝向。");
        _test.Eq(fact.SourceAfter.Facing, facing, "闪现不改变防御面向。");
        _test.Eq(fact.SourceAfter.Height, height, "落点事实冻结真实地形高度。");
        _test.Eq(_actor.GetAnchorCoord(), _destination, "逻辑位移立即结算。");
        _test.Eq(_actor.GetCurrentMp(), 220, "闪现只支付一次正式法力费用。");
        _test.True(Token.Position.IsEqualApprox(originPosition), "首帧继续显示起点。");
        int ap = _actor.GetCurrentAp(), mp = _actor.GetCurrentMp(), tu = _state.timeline.current_tu;
        _test.False(_world._runtime_proxy.Advance(10), "播放期间暂停推进。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "播放期间不能重复施法。");
        _world.RenderFromRuntime(false);
        _test.True(Token.Position.IsEqualApprox(originPosition), "外部刷新不能把人物提前挪到落点。");
        string name = $"{appearance}_{facing}_{size.X}x{size.Y}";
        bool sequence = appearance == "mage" && facing == BattleFacing.West && size.X == 1280
            && System.Environment.GetEnvironmentVariable("MAGIC_TELEPORT_CAPTURE_SEQUENCE") == "1";
        for (int frame = 0; frame <= 60; frame++)
        {
            if (frame == 21)
            {
                _test.True(Token.Position.IsEqualApprox(originPosition), "不可见间隔仍在原点，不沿路滑动。");
                _test.True(Token.TokenHealthBar().Modulate.A < 0.01f, "人物消失时血条也淡出。");
                _test.True((float)((ShaderMaterial)Token.TokenBody().Material).GetShaderParameter("dissolve_amount") > 0.99f,
                    "闪现包含完整消失帧。");
            }
            if (frame == 26)
                _test.True(Token.Position.IsEqualApprox(Board._controller.PresentationPosition(fact.SourceAfter)),
                    "现身时直接使用真实落点与高差。");
            if (sequence || appearance == "mage" && frame is 8 or 16 or 21 or 27 or 34 or 48
                || appearance != "mage" && frame == 34)
                await Capture(sequence ? $"sequence_{frame:D3}" : $"{name}_{frame:D2}");
            Panel._Process(0.01);
            await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "完整播放及最终同步均已结束。");
        _test.Eq(Board._pending_snapshot.GetUnit(_actor.unit_id).AnchorCoord, _destination, "结束对齐正式落点。");
        _test.Eq(_actor.GetCurrentAp(), ap, "播放不再次扣 AP。");
        _test.Eq(_actor.GetCurrentMp(), mp, "播放不再次扣 MP。");
        _test.Eq(_state.timeline.current_tu, tu, "动画时间不推进 TU。");
        CheckClean();
    }

    private async Task CheckLongFrameAndDetachedFacts()
    {
        Prepare(); await RenderBoard();
        var fact = Issue();
        _actor.SetCurrentHp(73);
        _test.Eq(fact.SourceAfter.Hp, 100, "已发布事实不随 live state 改变。");
        Panel._Process(2);
        await _wait.FramesAsync(3);
        _test.False(Panel.IsPresentationBusy, "长帧跨越全部阶段仍完成同步。");
        _test.Eq(Token.TokenHealthText().Text, "73/100", "最终同步包含动作事实之后的新状态。");
        CheckClean();
    }

    private async Task CheckCancellation()
    {
        foreach (double at in new[] { 0.05, 0.16, 0.22, 0.30, 0.46 })
        {
            Prepare(); await RenderBoard(); Issue(); Panel._Process(at);
            if (at == 0.30) Board.Configure(new BattleBoardSnapshotBuilder().Build(_state), _destination);
            else Panel.HideBattle();
            _test.False(Panel.IsPresentationPlaying, "任意阶段隐藏或重建均取消播放。");
            _world.RenderFromRuntime(false); await _wait.FramesAsync(3);
            _test.True(Token.Visible, "取消后人物可见。");
            _test.Eq(Board._pending_snapshot.GetUnit(_actor.unit_id).AnchorCoord, _destination,
                "取消不倒回已结算的坐标。");
            CheckClean();
        }
    }

    private async Task CheckRejected()
    {
        foreach (bool occupied in new[] { false, true })
        {
            Prepare();
            if (occupied) _destination = Vector2I.Zero;
            else _actor.SetCurrentMp(0);
            await RenderBoard();
            Vector2I origin = _actor.GetAnchorCoord(); int ap = _actor.GetCurrentAp();
            _test.False(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "无效落点或法力不足被拒绝。");
            _world._runtime_proxy.IssueBattleCommand(Command());
            _test.False(Panel.IsPresentationPlaying, "被拒绝的命令不播放成功闪现。");
            _test.Eq(_actor.GetAnchorCoord(), origin, "被拒绝的命令没有位移。");
            _test.Eq(_actor.GetCurrentAp(), ap, "被拒绝的命令不扣 AP。");
        }
    }

    private async Task CheckUncompletedRelocation()
    {
        Prepare(); await RenderBoard();
        using var batch = new BattleEventBatch();
        using (var capture = new BattleTeleportPresentationCapture(_state, _actor, batch))
        {
            _actor.SetCurrentHp(80); batch.AddChangedUnitId(_actor.unit_id);
            // A paid boundary reaction without a committed relocation.
        }
        var fact = batch.ActionPresentations.OfType<BattleTeleportPresentation>().Single();
        _test.False(fact.Relocated, "没有落位事实就不能发布成功落点。");
        Vector2 origin = Token.Position;
        Board._controller.PlayPresentation(batch.ActionPresentations);
        Board._controller.AdvancePresentation(0.15);
        _test.True(Token.Position.IsEqualApprox(origin), "未落位只在原地消散符环。");
        _test.False(Board.unit_layer.GetChildren().Any(node => node.Name.ToString().StartsWith("TeleportArrival")),
            "未落位不生成终点特效。");
        Board._controller.AdvancePresentation(1);
        _test.Eq(Token.TokenHealthText().Text, "80/100", "保留实际前置反应结果。");
        CheckClean();
    }

    private void CheckClean()
    {
        _test.True(Token.TokenBody().Material == null, "完成或取消恢复原人物材质。");
        _test.True(Token.TokenHealthBar().Modulate.A > 0.99f, "血条恢复可见。");
        _test.False(Board.unit_layer.GetChildren().Any(node => node.Name.ToString().StartsWith("Teleport")),
            "临时符环、碎片与音源全部清理。");
    }

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_TELEPORT_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生闪现画面。");
    }
}
