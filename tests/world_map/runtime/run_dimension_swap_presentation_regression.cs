using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled real-command scene fixture for the production renderer, not a natural player journey.
public partial class run_dimension_swap_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_dimension_swap";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _caster, _target;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private Node2D Token(BattleUnitState unit) => Board.unit_layer.GetNodeOrNull<Node2D>(unit.unit_id.ToString());

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_dimension_swap_presentation/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享测试世界。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();

            new DisplaySettingsService().ApplySettings(new(new(1280, 720), false), Root);
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await CheckSuccessfulPlayback(facing, facing is BattleFacing.East or BattleFacing.West ? 4 : 2,
                    facing is BattleFacing.North or BattleFacing.South ? 7 : 3, captureSequence: facing == BattleFacing.East);
            await CheckEnemyNaturalFailureSwaps();
            await CheckEnemyResistance();
            await CheckEnemyMagicImmunity();
            new DisplaySettingsService().ApplySettings(new(new(3840, 2160), false), Root);
            await CheckSuccessfulPlayback(BattleFacing.East, 4, 7, captureSequence: false);
            await CheckLongFrameAndCancellation();
        }
        catch (Exception exception) { _test.Fail($"Dimension swap presentation: {exception}"); }
        finally
        {
            TrueRandomSeedService.ClearDeterministicForTests();
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Dimension swap presentation regression"));
        }
    }

    private void Prepare(BattleFacing facing, int distance, int targetHeight, StringName faction = default, bool immune = false)
    {
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
        }
        Vector2I center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        Vector2I targetCoord = center + BattleFacingRules.Direction(facing) * distance;
        _state.GetCell(targetCoord).SetBaseHeight(targetHeight);
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        _caster = BattleTestFixture.BuildUnit("swap_mage", "player", center, 2, 100);
        _caster.display_name = "换位法师"; _caster.control_mode = "manual";
        _caster.battle_sprite_asset_id = "battle.unit.player.mage"; _caster.SetFacing(facing);
        _caster.SetKnownActiveSkillIds(new[] { SkillId }); _caster.SetKnownSkillLevelTyped(SkillId, 7);
        _caster.attribute_snapshot.SetValue("mp_max", 300); _caster.attribute_snapshot.SetValue("stamina_max", 200);
        _caster.attribute_snapshot.SetValue("intelligence", 16); _caster.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _caster.UnlockCombatResource("mp"); _caster.UnlockCombatResource("stamina");
        _caster.SetCurrentMp(300); _caster.SetCurrentStamina(200);
        _target = BattleTestFixture.BuildUnit("swap_warrior", faction == null || faction == (StringName)"" ? "player" : faction, targetCoord, 2, 100);
        _target.display_name = "换位战士"; _target.battle_sprite_asset_id = "battle.unit.player.shield_warrior";
        _target.SetFacing(facing switch
        {
            BattleFacing.North => BattleFacing.South,
            BattleFacing.South => BattleFacing.North,
            BattleFacing.East => BattleFacing.West,
            _ => BattleFacing.East,
        });
        if (immune) _target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "swap_magic_immunity", stacks = 1, duration = 60,
            save_immunity_tags = new List<StringName> { "magic" },
        });
        BattleUnitState sentinel = BattleTestFixture.BuildUnit("swap_sentinel", "enemy", Vector2I.Zero, 2, 100);
        BattleTestFixture.InstallUnits(_state,
            new[] { _caster }.Concat(_target.faction_id == "player" ? new[] { _target } : Array.Empty<BattleUnitState>()).ToArray(),
            new[] { sentinel }.Concat(_target.faction_id == "player" ? Array.Empty<BattleUnitState>() : new[] { _target }).ToArray());
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _caster.unit_id; _state.timeline.frozen = false;
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_caster.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        BattlePresentationTestFraming.Fit(Board, (Token(_caster), Vector2.Zero), (Token(_target), Vector2.Zero));
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private BattleCommand Command() => new()
    {
        CommandKind = BattleCommandKind.Skill, unit_id = _caster.unit_id, skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_unit_id = _target.unit_id,
        target_coord = _target.GetAnchorCoord(),
    };

    private BattlePositionSwapPresentation Issue(BattlePositionSwapOutcome expected)
    {
        _test.True(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "正式规则允许换位目标。");
        _test.True(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "正式换位命令执行成功。");
        IReadOnlyList<BattlePositionSwapPresentation> facts = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattlePositionSwapPresentation>();
        _test.Eq(facts.Count, 1, "正式命令只发布一条换位展示事实。");
        BattlePositionSwapPresentation fact = facts.Single();
        _test.Eq(fact.Outcome, expected, "展示结果与正式结算一致。");
        _test.True(Panel.IsPresentationPlaying, "正式命令自动进入公共动作队列。");
        return fact;
    }

    private async Task CheckSuccessfulPlayback(BattleFacing facing, int distance, int height, bool captureSequence)
    {
        Prepare(facing, distance, height); await RenderBoard();
        Vector2 casterOrigin = Token(_caster).Position, targetOrigin = Token(_target).Position;
        int hp = _caster.GetCurrentHp(), mp = _caster.GetCurrentMp(), stamina = _caster.GetCurrentStamina();
        BattlePositionSwapPresentation fact = Issue(BattlePositionSwapOutcome.Swapped);
        _test.Eq(fact.SourceAfter.Height, height, "施法者落位事实保存目标高度。");
        _test.Eq(_caster.GetAnchorCoord(), fact.SourceAfter.Anchor, "正式状态先原子提交施法者落点。");
        _test.Eq(_target.GetAnchorCoord(), fact.TargetAfter.Anchor, "正式状态先原子提交目标落点。");
        _test.Eq(_caster.GetCurrentHp(), hp, "换位不改变生命。");
        _test.Eq(_caster.GetCurrentMp(), mp - 70, "7级换位支付一次正式法力费用。");
        _test.Eq(_caster.GetCurrentStamina(), stamina - 12, "7级换位支付一次正式体力费用。");
        int settledTu = _state.timeline.current_tu;
        _test.False(_world._runtime_proxy.Advance(10), "播放期间冻结战斗时间推进。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "播放期间不能重复发起换位。");
        _world.RenderFromRuntime(false);
        _test.True(Token(_caster).Position.IsEqualApprox(casterOrigin) && Token(_target).Position.IsEqualApprox(targetOrigin),
            "外部刷新在落位拍前不泄露已结算交换。");
        bool sequence = captureSequence && System.Environment.GetEnvironmentVariable("MAGIC_DIMENSION_SWAP_CAPTURE_SEQUENCE") == "1"
            && DisplayServer.WindowGetSize().X == 1280;
        int frames = (int)Math.Ceiling((BattlePositionSwapPresentationPlayer.Duration + 0.2) * 60);
        for (int frame = 0; frame <= frames; frame++)
        {
            double elapsed = frame / 60.0;
            if (elapsed >= BattlePositionSwapPresentationPlayer.HiddenAt && elapsed < BattlePositionSwapPresentationPlayer.ArrivalAt)
            {
                _test.True(Token(_caster).Position.IsEqualApprox(casterOrigin) && Token(_target).Position.IsEqualApprox(targetOrigin),
                    "不可见区间不沿两端之间滑动。");
                _test.True(Token(_caster).TokenHealthBar().Modulate.A < 0.01f && Token(_target).TokenHealthBar().Modulate.A < 0.01f,
                    "双方血条在不可见区间同时淡出。");
                foreach (BattleUnitState unit in new[] { _caster, _target })
                    _test.True((float)((ShaderMaterial)Token(unit).TokenBody().Material)
                        .GetShaderParameter("dissolve_amount") > 0.99f, "双方身体均完全消隐。");
            }
            if (elapsed >= BattlePositionSwapPresentationPlayer.ArrivalAt && elapsed < BattlePositionSwapPresentationPlayer.VisibleAt)
            {
                _test.True(Token(_caster).Position.IsEqualApprox(Board._controller.PresentationPosition(fact.SourceAfter))
                    && Token(_target).Position.IsEqualApprox(Board._controller.PresentationPosition(fact.TargetAfter)),
                    "成功落位拍同步投影双方真实终点和高差。");
            }
            if (sequence || frame is 0 or 19 or 30 or 35 or 45 or 62)
                await Capture(sequence ? $"sequence_{frame:D3}" : $"{facing}_{distance}_{height}_{frame:D3}");
            Panel._Process(1.0 / 60.0); await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationBusy, "Duration 后完成终态同步。");
        _test.Eq(_state.timeline.current_tu, settledTu, "展示时钟不推进战斗 TU。");
        AssertCleanAndSettled(fact);
    }

    private async Task CheckEnemyNaturalFailureSwaps()
    {
        Prepare(BattleFacing.East, 3, 6, "enemy"); await RenderBoard();
        TrueRandomSeedService.ConfigureDeterministicForTests(29); // first saved die is natural 1.
        BattlePositionSwapPresentation fact = Issue(BattlePositionSwapOutcome.Swapped);
        TrueRandomSeedService.ClearDeterministicForTests();
        _test.Eq(fact.SourceAfter.Anchor, fact.TargetBefore.Anchor, "敌方豁免自然 1 失败时执行真实交换。");
        Panel._Process(BattlePositionSwapPresentationPlayer.Duration + 0.1); await _wait.FramesAsync(2);
        AssertCleanAndSettled(fact);
    }

    private async Task CheckEnemyMagicImmunity()
    {
        Prepare(BattleFacing.West, 3, 4, "enemy", immune: true); await RenderBoard();
        BattlePositionSwapPresentation fact = Issue(BattlePositionSwapOutcome.Immune);
        _test.Eq(fact.SourceAfter.Anchor, fact.SourceBefore.Anchor, "魔法豁免不提交施法者位移。");
        _test.Eq(fact.TargetAfter.Anchor, fact.TargetBefore.Anchor, "魔法豁免不提交敌方位移。");
        Panel._Process(0.60); await Capture("enemy_immune_060");
        Panel._Process(0.60); await _wait.FramesAsync(2);
        AssertCleanAndSettled(fact);
    }

    private async Task CheckEnemyResistance()
    {
        Prepare(BattleFacing.East, 3, 4, "enemy"); await RenderBoard();
        TrueRandomSeedService.ConfigureDeterministicForTests(17); // First save die is natural 20.
        BattlePositionSwapPresentation fact = Issue(BattlePositionSwapOutcome.Resisted);
        TrueRandomSeedService.ClearDeterministicForTests();
        Panel._Process(0.60);
        _test.True(Token(_caster).Position.IsEqualApprox(Board._controller.PresentationPosition(fact.SourceBefore))
            && Token(_target).Position.IsEqualApprox(Board._controller.PresentationPosition(fact.TargetBefore)),
            "普通抵抗不交换双方画面位置。");
        await Capture("enemy_resisted_060");
        Panel._Process(0.60); await _wait.FramesAsync(2);
        AssertCleanAndSettled(fact);
    }

    private async Task CheckLongFrameAndCancellation()
    {
        Prepare(BattleFacing.South, 2, 7); await RenderBoard();
        BattlePositionSwapPresentation fact = Issue(BattlePositionSwapOutcome.Swapped);
        Panel._Process(2); await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "长帧跨越全部拍点仍完成双方终态同步。");
        AssertCleanAndSettled(fact);

        foreach (double at in new[] { 0.1, 0.4, 0.53, 0.65, 0.9 })
        {
            Prepare(BattleFacing.North, 2, 3); await RenderBoard(); fact = Issue(BattlePositionSwapOutcome.Swapped);
            Panel._Process(at);
            if (at == 0.65) Board.Configure(new BattleBoardSnapshotBuilder().Build(_state), _caster.GetAnchorCoord());
            else Panel.HideBattle();
            _world.RenderFromRuntime(false); await _wait.FramesAsync(3);
            _test.False(Panel.IsPresentationPlaying, "各阶段隐藏或重建棋盘均取消换位播放。");
            AssertCleanAndSettled(fact);
        }
    }

    private void AssertCleanAndSettled(BattlePositionSwapPresentation fact)
    {
        _test.True(Token(_caster).TokenBody().Material == null && Token(_target).TokenBody().Material == null,
            "完成或取消恢复双方原始材质。");
        _test.True(Token(_caster).Visible && Token(_target).Visible, "完成或取消恢复双方显隐。");
        _test.True(Token(_caster).TokenHealthBar().Modulate.A > 0.99f && Token(_target).TokenHealthBar().Modulate.A > 0.99f,
            "完成或取消恢复双方血条。");
        _test.Eq(Board._pending_snapshot.GetUnit(_caster.unit_id).AnchorCoord, fact.SourceAfter.Anchor, "最终快照对齐施法者事实。");
        _test.Eq(Board._pending_snapshot.GetUnit(_target.unit_id).AnchorCoord, fact.TargetAfter.Anchor, "最终快照对齐目标事实。");
        _test.False(Board.unit_layer.GetChildren().Any(node => node.Name.ToString().StartsWith("PositionSwap")), "临时换位特效和音源全部清理。");
    }

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_DIMENSION_SWAP_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生换位画面。");
    }
}
