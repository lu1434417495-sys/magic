using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled production-scene integration for final forced-move projection.
// Forced moves currently synchronize their settled endpoint without an
// interpolated path fact, so this runner deliberately does not claim transit
// animation coverage.
public partial class run_forced_move_resistance_presentation_regression
    : LifecycleTestSceneTree
{
    private static readonly StringName DwarfSteadfastTraitId = "dwarf_steadfast";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _source;
    private BattleUnitState _target;
    private Vector2I _sourceCoord;
    private Vector2I _targetCoord;
    private Vector2I _viewportSize;

    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private Node2D Token(BattleUnitState unit) =>
        Board.unit_layer.GetNodeOrNull<Node2D>(unit.unit_id.ToString());

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            Root.Title = "推拉抵抗 · 正式棋盘终点对照";
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_forced_move_resistance_presentation/{Guid.NewGuid():N}";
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
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false,
                600, "战斗生成");
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();
            _test.True(_state.map_size.X >= 8 && _state.map_size.Y >= 3,
                "正式战斗棋盘应容纳四格推离对照。");

            bool fourK = Environment.GetEnvironmentVariable(
                "MAGIC_FORCED_MOVE_RESISTANCE_4K") == "1";
            _viewportSize = fourK ? new Vector2I(3840, 2160) : new Vector2I(1280, 720);
            new DisplaySettingsService().ApplySettings(new(_viewportSize, false), Root);
            await _wait.FramesAsync(4);

            await CheckFinalEndpoint(1, resisted: false);
            await CheckFinalEndpoint(1, resisted: true);
            await CheckFinalEndpoint(4, resisted: false);
            await CheckFinalEndpoint(4, resisted: true);
        }
        catch (Exception exception)
        {
            _test.Fail($"Forced move resistance presentation: {exception}");
        }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Forced move resistance presentation regression"));
        }
    }

    private void Prepare(int requestedDistance, bool resisted)
    {
        Panel.CancelPresentationPlayback();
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

        int row = _state.map_size.Y / 2;
        _sourceCoord = new Vector2I(1, row);
        _targetCoord = new Vector2I(3, row);
        _source = BattleTestFixture.BuildUnit(
            $"forced_source_{requestedDistance}_{resisted}",
            "player",
            _sourceCoord,
            currentAp: 2,
            currentHp: 100
        );
        _source.display_name = "推离来源";
        _source.battle_sprite_asset_id = "battle.unit.player.mage";
        _source.control_mode = "manual";
        _target = BattleTestFixture.BuildUnit(
            $"forced_target_{requestedDistance}_{resisted}",
            "enemy",
            _targetCoord,
            currentAp: 2,
            currentHp: 100
        );
        _target.display_name = resisted ? "矮人目标（R1）" : "普通目标（R0）";
        _target.battle_sprite_asset_id = "battle.unit.player.shield_warrior";
        _target.SetBodySizeProjection(1);

        if (resisted)
        {
            _target.ReplaceEffectiveTraitsTyped(
                TraitTestData.EffectiveTraits(
                    TraitTestData.EffectiveTrait(
                        DwarfSteadfastTraitId,
                        "dwarf_steadfast_presentation",
                        "passive",
                        "none",
                        "none",
                        effectType: "generic",
                        sourceType: "identity",
                        sourceId: "dwarf"
                    )
                )
            );
        }
        else
        {
            _target.ReplaceEffectiveTraitsTyped(
                Array.Empty<BattleEffectiveTraitInstanceState>()
            );
        }
        BattleTraitPassiveProjectionService.ProjectEffectiveTraitPassives(
            _target,
            _session.GetTraitDefsTyped()
        );

        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, new[] { _source }, new[] { _target });
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _source.unit_id;
        _state.timeline.frozen = false;
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_sourceCoord);
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();

        BattleStatusEffectState status = _target.GetStatusEffect(
            BattleForcedMoveResistanceRules.TraitDerivedStatusId
        );
        _test.Eq(status?.power ?? 0, resisted ? 1 : 0,
            resisted
                ? "正式 dwarf_steadfast trait 应投影 R1 派生状态。"
                : "无抗分支不得带入推拉抵抗派生状态。");
        _test.Eq(
            BattleForcedMoveResistanceRules.ResolveDistance(
                _target,
                BattleForcedMoveMode.Knockback,
                requestedDistance
            ),
            Math.Max(requestedDistance - (resisted ? 1 : 0), 0),
            "棋盘对照前应由正式抵抗规则得到实际距离。"
        );
    }

    private async Task RenderBoard(Vector2I expectedDestination)
    {
        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(
            () => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(),
            600,
            "棋盘显示"
        );
        await _wait.FramesAsync(3);

        BattleActionUnitSnapshot before = BattleActionUnitSnapshotCapture.Snapshot(
            _state,
            _target
        );
        BattleActionUnitSnapshot expected = before with
        {
            Anchor = expectedDestination,
            Height = _state.GetCell(expectedDestination).current_height,
            FootprintHeights = new[] { _state.GetCell(expectedDestination).current_height },
        };
        Vector2 endpointOffset = Board._controller.PresentationPosition(expected)
            - Board._controller.PresentationPosition(before);
        BattlePresentationTestFraming.Fit(
            Board,
            (Token(_source), Vector2.Zero),
            (Token(_target), Vector2.Zero),
            (Token(_target), endpointOffset)
        );
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
    }

    private async Task CheckFinalEndpoint(int requestedDistance, bool resisted)
    {
        int expectedDistance = Math.Max(requestedDistance - (resisted ? 1 : 0), 0);
        Vector2I expectedDestination = new(3 + expectedDistance, _state.map_size.Y / 2);
        Prepare(requestedDistance, resisted);
        await RenderBoard(expectedDestination);

        string branch = $"d{requestedDistance}_{(resisted ? "dwarf_r1" : "no_resistance")}";
        Node2D tokenBefore = Token(_target);
        _test.True(tokenBefore != null, branch + ": 正式棋盘应生成目标 token。");
        Vector2 originPosition = tokenBefore?.Position ?? Vector2.Zero;
        await SaveCapture(branch + "_before");

        using var batch = new BattleEventBatch();
        int moved = Runtime.GetBattleRuntime()._special_skill_resolver.ApplyForcedMoveEffect(
            _source,
            _target,
            ForcedMoveEffect(requestedDistance),
            batch,
            BattleForcedMoveContext.Empty
        );
        _test.Eq(moved, expectedDistance, branch + ": 正式结算距离应等于请求距离减抵抗。");
        _test.Eq(_target.GetAnchorCoord(), expectedDestination, branch + ": 运行时终点应正确。");
        _test.Eq(
            batch.Presentations<BattleMovementPresentation>().Count,
            0,
            branch + ": 当前强制位移生产路径只同步结算终点，不发布途中轨迹事实。"
        );

        Panel.SetProcess(true);
        _world.RenderFromRuntime(false, BattlePresentationDeltaFactory.Create(batch));
        await _wait.FramesAsync(4);
        Panel.SetProcess(false);
        Node2D tokenAfter = Token(_target);
        _test.True(tokenAfter != null, branch + ": 结算刷新后目标 token 仍存在。");
        Vector2 expectedPosition = Board._controller.PresentationPosition(
            BattleActionUnitSnapshotCapture.Snapshot(_state, _target)
        );
        _test.True(tokenAfter?.Position.IsEqualApprox(expectedPosition) == true,
            branch + ": production board token 应同步到正式终点。");
        _test.Eq(
            Board._pending_snapshot.GetUnit(_target.unit_id).AnchorCoord,
            expectedDestination,
            branch + ": detached 棋盘快照应同步正式终点。"
        );
        _test.Eq(tokenAfter?.Position.IsEqualApprox(originPosition) == true,
            expectedDistance == 0,
            branch + ": 只有实际0格结果可保留原渲染位置。");
        await SaveCapture(branch + "_after");
    }

    private static CombatEffectDefinition ForcedMoveEffect(int distance) =>
        TestSkillDefinitionProjection.BuildEffect(
            "forced_move",
            effectTargetTeamFilter: "enemy",
            forcedMoveMode: "knockback",
            forcedMoveDistance: distance,
            forcedMoveMaxTargetBodySize: 4
        );

    private async Task SaveCapture(string name)
    {
        if (DisplayServer.GetName() == "headless")
            return;
        string directory = Environment.GetEnvironmentVariable(
            "MAGIC_FORCED_MOVE_RESISTANCE_CAPTURE_DIR"
        );
        if (string.IsNullOrWhiteSpace(directory))
            return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        string path = Path.Combine(
            directory,
            $"{name}_{image.GetWidth()}x{image.GetHeight()}.png"
        );
        _test.Eq(image.SavePng(path), Error.Ok, "保存原生推拉抵抗终点画面。");
        ConsoleProcessOutput.WriteStandard(
            $"FORCED_MOVE_RESISTANCE_SCREENSHOT={path}; viewport={_viewportSize.X}x{_viewportSize.Y}"
        );
    }
}
