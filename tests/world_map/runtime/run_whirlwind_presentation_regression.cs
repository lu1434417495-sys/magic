using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled production-scene integration; not a production-main application E2E.
public partial class run_whirlwind_presentation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _target;
    private Vector2I _center, _destination;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattlePathSweepPresentationPlayer PathSweepPlayer => Board._controller.CurrentActionPlayer as BattlePathSweepPresentationPlayer;
    private bool Native => DisplayServer.GetName() != "headless";

    public override void _Initialize() => RunAfterProcessStartup(Run);
    private async void Run()
    {
        try
        {
            Root.Title = "旋风斩 · 正式棋盘演示";
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_whirl_presentation/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享测试存档。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();
            _center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
            await SetResolution(new(1280, 720));
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await Playback("hit", facing);
            foreach (string kind in new[] { "berserker", "knight", "shield_warrior", "spear_warrior", "assassin" })
                await Playback("hit", BattleFacing.East, kind);
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await Playback("hit", facing, "greatsword_warrior");
            await Playback("locked", BattleFacing.East, "greatsword_warrior");
            await Playback("cancel", BattleFacing.East, "greatsword_warrior");
            foreach (string branch in new[] { "miss", "critical", "shield", "kill", "locked", "push", "blocked", "trap", "unknown", "cancel", "stall" })
                await Playback(branch, BattleFacing.East);
            await Playback("empty", BattleFacing.East, count: 1);
            await Playback("empty", BattleFacing.East, count: 6);
            await SetResolution(new(3840, 2160));
            await Playback("hit", BattleFacing.East);
            await Playback("push", BattleFacing.South);
            await Playback("hit", BattleFacing.East, "greatsword_warrior");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Whirlwind presentation scene regression"));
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
            _test.Eq(Root.Size, size, "原生物理窗口分辨率。");
            ConsoleProcessOutput.WriteStandard($"Whirlwind native window: {Root.Size}, {Root.Mode}");
        }
    }

    private void Prepare(string branch, BattleFacing facing, string kind, int count)
    {
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        Vector2I direction = BattleFacingRules.Direction(facing);
        _actor = WhirlwindPresentationFixture.Actor(_center - direction * 3,
            $"battle.unit.player.{(branch == "unknown" ? "mage" : kind)}");
        if (kind == "greatsword_warrior")
        {
            _actor.display_name = "巨剑战士";
            _actor.source_member_id = "greatsword_art_fixture";
            _actor.battle_sprite_asset_id = "";
            _actor.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "iron_greatsword",
                weapon_profile_type_id = "greatsword", weapon_family = "sword", weapon_range_type = "melee",
                weapon_current_grip = "two_handed", weapon_uses_two_hands = true, weapon_attack_range = 1,
                weapon_one_handed_dice = new WeaponDice(), weapon_two_handed_dice = new WeaponDice { dice_count = 2, dice_sides = 6 },
                weapon_physical_damage_tag = "physical_slash",
            });
            _test.Eq(_actor.GetFootprintSize(), Vector2I.One, "普通巨剑战士保持单格占地。");
        }
        _actor.SetFacing(branch == "locked" ? BattleFacing.North : facing);
        if (branch == "locked") _actor.SetStatusEffect(new BattleStatusEffectState
        { status_id = "facing_locked", stacks = 1, duration = 100, lock_facing = true });
        _destination = _actor.GetAnchorCoord() + direction * count;
        Vector2I targetCoord = _actor.GetAnchorCoord() + direction * 2 + new Vector2I(-direction.Y, direction.X);
        if (branch == "push") targetCoord = _actor.GetAnchorCoord() + direction;
        if (branch == "empty") targetCoord = Vector2I.One;
        _target = ComboStrikePresentationFixture.Unit("whirl_target", "enemy", targetCoord,
            "battle.unit.player.shield_warrior", 500);
        _target.display_name = "训练对手";
        if (branch == "kill") _target.SetCurrentHp(1);
        if (branch == "shield") _target.ReplaceShieldStateTyped(500, 500, 100, "test", _target.unit_id, "test");
        if (branch == "blocked") _state.GetCell(_actor.GetAnchorCoord() + direction * 2).SetBaseHeight(8);
        if (branch == "trap") _state.GetCell(_actor.GetAnchorCoord() + direction * 2).terrain_effect_ids.Add("trap_test");
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { _target,
            ComboStrikePresentationFixture.Unit("whirl_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.archer") });
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        ComboStrikePresentationFixture.Configure(Runtime.GetBattleRuntime(), branch == "miss" ? 0 : 100, branch == "critical");
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        Vector2 endOffset = Board._controller.PresentationGroundPosition(_destination, 4) - Token(_actor).Position;
        BattlePresentationTestFraming.Fit(Board, (Token(_actor), Vector2.Zero), (Token(_target), Vector2.Zero),
            (Token(_actor), endOffset));
        Redraw(); await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private async Task Playback(string branch, BattleFacing facing, string kind = "warrior", int count = 3)
    {
        Prepare(branch, facing, kind, count); await RenderBoard();
        Vector2 start = Token(_actor).Position, camera = Board.Position;
        float zoom = Board.GetCameraZoom();
        Texture2D original = Body().Texture;
        var result = _world._runtime_proxy.IssueBattleCommand(WhirlwindPresentationFixture.Command(_actor, _destination));
        _test.True(result.Ok && Panel.IsPresentationPlaying, $"{branch}/{facing}/{kind}: 正式命令启动路径旋斩；{result.Message}");
        if (!Panel.IsPresentationPlaying) throw new InvalidOperationException("Whirlwind playback did not start.");
        var fact = Runtime.GetLastCommandBattlePresentationDelta().ActionPresentations.Single().As<BattlePathSweepPresentation>();
        int hp = _target.GetCurrentHp(), aura = _actor.GetCurrentAura(), tu = _state.timeline.current_tu;
        _test.Eq(HpText(), $"{fact.UnitsBefore.Single(u => u.UnitId == _target.unit_id).Hp}/500", "接触前保留旧HP。");
        _test.False(_world._runtime_proxy.Advance(10), "演出门控阻止战斗推进。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(WhirlwindPresentationFixture.Command(_actor, _destination)).Ok,
            "演出门控拒绝重复指令。");
        _world.RenderFromRuntime(false);
        var textures = new HashSet<Texture2D>();
        bool interpolated = false;
        int previous = 0;
        bool record = Native && branch == "hit" && kind is "warrior" or "greatsword_warrior" && facing == BattleFacing.East
            && Root.Size.X == 1280 && System.Environment.GetEnvironmentVariable("MAGIC_WHIRL_CAPTURE_FRAMES") == "1";
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 150; frame++)
        {
            BattlePresentationTestFraming.CheckCaptions(_test, Board);
            int applied = (PathSweepPlayer?.AppliedStepCount ?? 0);
            _test.True(applied >= previous, "进格事件游标不倒退。"); previous = applied;
            var moved = fact.Steps.Where(s => s.Moved).ToArray();
            var expectedUnits = applied == 0 ? fact.UnitsBefore : moved[applied - 1].After;
            var target = expectedUnits.Single(u => u.UnitId == _target.unit_id);
            if (Token(_target) != null) _test.Eq(HpText(), $"{target.Hp}/{target.MaxHp}", "HP严格随真实接触更新。");
            _test.True(Mathf.IsZeroApprox(Body().Rotation) && Mathf.IsZeroApprox(Token(_actor).Rotation), "人物使用姿势帧，token和血条不随身体旋转。");
            if (frame > 8 && frame < 22) textures.Add(Body().Texture);
            Vector2 p = Token(_actor).Position;
            interpolated |= p.DistanceTo(start) > .1f && moved.All(s => p.DistanceTo(Board._controller.PresentationPosition(s.SourceAtEntry)) > .1f);
            if (branch == "locked")
            {
                var marker = Token(_actor).TokenDirectionMarker();
                _test.Eq(marker.Facing, BattleFacing.North, "旋转期间保留锁定防御方向。");
                _test.True(marker.FacingLocked, "保留锁向标记。");
            }
            if (Body().Texture is BattleUnitSpriteTexture art)
            {
                if (kind == "greatsword_warrior")
                    _test.True(art.Atlas.ResourcePath.Contains("greatsword_warrior", StringComparison.Ordinal),
                        "装备推断外观从起手、回旋到收势都保持同一巨剑角色。");
                Vector2 feet = Body().ToGlobal(art.GroundAnchor - art.GetSize() * .5f);
                _test.True(feet.DistanceTo(Token(_actor).ToGlobal(Board._controller.PresentationGroundBias)) < 1,
                    "动作帧脚锚贴住移动中的格面。");
            }
            if (record) await Capture($"{(kind == "warrior" ? "frames" : "frames-greatsword")}/{frame:0000}");
            if (frame == 21 && branch is "hit" or "shield" or "push")
                await Capture($"{kind}_{facing}_{branch}_{Root.Size.X}x{Root.Size.Y}");
            if (branch == "cancel" && frame == 12) { Panel.CancelPresentationPlayback(); Panel.CancelPresentationPlayback(); break; }
            Panel._Process(branch == "stall" ? 10 : .02);
            Redraw();
        }
        _test.False(Panel.IsPresentationPlaying, "有限路径自动结束且释放门控。");
        if (branch is not ("cancel" or "stall"))
        {
            _test.True(interpolated, "实际相邻格之间插值移动。");
            if (branch == "unknown") _test.True(textures.All(t => ReferenceEquals(t, original)), "没有旋转帧的外观保留原角色。");
            else _test.True(textures.Count > 1, "真实切换多个旋转姿势帧。");
        }
        _test.Eq(_target.GetCurrentHp(), hp, "播放不再次扣HP。");
        _test.Eq(_actor.GetCurrentAura(), aura, "播放不再次消耗斗气。");
        _test.Eq(_state.timeline.current_tu, tu, "播放不推进TU。");
        _test.True(Token(_actor).Position.IsEqualApprox(Board._controller.PresentationPosition(fact.UnitsAfter.Single(u => u.UnitId == _actor.unit_id))),
            "结束或取消恢复真实最终格位。");
        StringName expectedAppearance = kind == "greatsword_warrior" ? "battle.unit.player.greatsword_warrior" : _actor.battle_sprite_asset_id;
        _test.True(BattleUnitFacingArt.TryGetFrames(expectedAppearance, out StringName[] ids)
            && ReferenceEquals(Body().Texture, EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(ids[(int)_actor.Facing])),
            "结束或取消直接恢复真实方向站姿。");
        _test.True(Board.Position.IsEqualApprox(camera) && Mathf.IsEqualApprox(Board.GetCameraZoom(), zoom), "演出保持玩家镜头。");
        await _wait.FramesAsync(2);
        _test.Eq(TemporaryEffects(Board), 0, "结束清理刀光、数字、命中效果和声音。");
    }

    private Node2D Token(BattleUnitState unit) => Board.unit_layer.GetNodeOrNull<Node2D>(unit.unit_id.ToString());
    private Sprite2D Body() => Token(_actor).GetNode<Sprite2D>("UnitSprite");
    private string HpText() => Token(_target)?.GetNodeOrNull<Label>("HealthBarRoot/HealthBarTextLabel")?.Text;
    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("Whirl", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }
    private void Redraw()
    {
        if (Board.GetViewport() is SubViewport viewport) viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }
    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_WHIRL_CAPTURE_DIR");
        if (!Native || string.IsNullOrEmpty(directory)) return;
        Redraw();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string path = System.IO.Path.Combine(directory, name + ".png");
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(path), Error.Ok, "保存正式Godot场景画面。");
    }
}
