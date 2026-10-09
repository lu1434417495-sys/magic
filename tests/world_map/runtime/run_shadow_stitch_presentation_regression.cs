using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled production command -> facts -> actual scene. Not a full application journey.
public partial class run_shadow_stitch_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "warrior_shadow_stitch";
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
            string dir = $"user://test_shadow_stitch_presentation/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(new GameSessionPersistenceOptions(dir, $"{dir}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独立测试世界");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();
            _center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
            foreach (Vector2I size in new[] { new Vector2I(1280, 720), new(3840, 2160) })
            {
                new DisplaySettingsService().ApplySettings(new(size, false), Root);
                foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                    await TestStrike("hit", facing, size);
                foreach (string branch in new[] { "miss", "shield", "immune", "kill", "reapply", "locked_attack", "locked_basic" })
                    await TestStrike(branch, BattleFacing.East, size);
                await TestLockedMove(size);
            }
            await TestCleanup();
        }
        catch (Exception ex) { _test.Fail($"影缝表现异常: {ex}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理测试存档");
            RequestTestExit(_test.Finish("Shadow stitch presentation regression"));
        }
    }

    private void Prepare(string branch, BattleFacing facing)
    {
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
        }
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        _actor = Unit("stitch_actor", "player", _center + BattleFacingRules.Direction(facing), "battle.unit.player.assassin");
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacing.East);
        _actor.SetKnownActiveSkillIds(new StringName[] { SkillId, "basic_attack" });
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
        _target = Unit("stitch_target", "enemy", _center, "battle.unit.player.shield_warrior");
        _target.SetFacing(facing);
        _target.attribute_snapshot.SetValue("armor_class", 15);
        if (branch == "kill") _target.SetCurrentHp(2);
        if (branch == "shield") _target.ReplaceShieldStateTyped(40, 40, 100, "test_shield", _target.unit_id, "test");
        if (branch == "reapply") Lock(_target);
        if (branch == "immune") _target.AddSaveImmunityTagTyped("facing_lock");
        if (branch is "locked_attack" or "locked_basic") Lock(_actor);
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { _target,
            Unit("stitch_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.warrior") });
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _actor.unit_id; _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), new FixedHitMaxDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), branch == "miss" ? new FixedMissResolver() : new FixedHitResolver());
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task Render()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘呈现");
        await _wait.FramesAsync(3);
        Vector2 viewport = Board._viewport_size;
        float zoom = Mathf.Clamp(viewport.Y / 720f * 1.35f, 1.25f, 4f);
        Board.ZoomViewport(Mathf.RoundToInt((zoom - Board.GetCameraZoom()) / 0.2f), viewport * 0.5f);
        Vector2 middle = (Token(_actor).Position + Token(_target).Position) * 0.5f;
        Board.BeginViewportPan(Vector2.Zero);
        Board.HandleViewportMouseMotion(viewport * new Vector2(0.5f, 0.65f) - Board.Position - middle * Board.GetCameraZoom(), (int)MouseButtonMask.Middle);
        Board.EndViewportPan();
        if (Board.GetViewport() is SubViewport sv) sv.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private async Task TestStrike(string branch, BattleFacing facing, Vector2I size)
    {
        Prepare(branch, facing); await Render();
        BattleFacing defense = _actor.Facing;
        bool beforeLock = DirectionMarker(_target).FacingLocked;
        string oldHp = HpText();
        BattleCommand command = Command(branch == "locked_basic");
        var outcome = _world._runtime_proxy.IssueBattleCommand(command);
        _test.True(outcome.Ok && Panel.IsPresentationPlaying, branch + " 正式命令启动短刺");
        if (!Panel.IsPresentationPlaying) return;
        BattleMeleeStrikePresentation fact = Runtime.GetLastCommandBattlePresentationDelta().ActionPresentations
            .Select(e => e.As<BattleMeleeStrikePresentation>()).First(v => v != null);
        bool shouldApply = branch is "hit" or "shield" or "locked_attack";
        _test.Eq(fact.FacingLockApplied, shouldApply, "新增针线事实只随真实新增锁向");
        _test.Eq(DirectionMarker(_target).FacingLocked, beforeLock, "接触前不显示新锁向");
        _test.Eq(HpText(), oldHp, "接触前不扣展示血条");
        _test.False(_world._runtime_proxy.IssueBattleCommand(command).Ok, "播放阻止重复指令");
        _test.False(_world._runtime_proxy.Advance(10), "播放不推进时间");
        bool impact = false, sawAttackFacing = false;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 80; frame++)
        {
            if (branch is "locked_attack" or "locked_basic")
            {
                _test.Eq(_actor.Facing, defense, "出手期间真实防御朝向不变");
                _test.Eq(DirectionMarker(_actor).Facing, defense, "脚下防御方向标记不跟随攻击贴图");
                if (Token(_actor).GetMeta("facing").AsInt32() == (int)fact.AttackFacing) sawAttackFacing = true;
            }
            if (Board._controller.PresentationImpactApplied)
            {
                impact = true;
                _test.Eq(DirectionMarker(_target).FacingLocked, fact.TargetAtImpact.IsAlive && fact.TargetAtImpact.FacingLocked,
                    "接触按实际状态更新锁向标记");
                _test.Eq(Token(_target).GetNodeOrNull<Node2D>("ShadowStitchThreads") != null, shouldApply,
                    "未命中/免疫/死亡/重复不伪造新增针线");
            }
            if (frame is 10 or 23 or 36) await Capture($"{branch}_{facing}_{size.X}x{size.Y}_{frame}");
            Panel._Process(0.01); await _wait.NextFrameAsync();
        }
        _test.True(impact, "实际进入接触阶段");
        if (branch is "locked_attack" or "locked_basic")
        {
            _test.True(sawAttackFacing && fact.AttackFacing != defense, "被锁向者可临时向背后出手");
            _test.Eq(Token(_actor).GetMeta("facing").AsInt32(), (int)_actor.Facing, "收招恢复实际防御朝向");
        }
        _test.False(Panel.IsPresentationPlaying, "收招释放门控");
        if (_target.IsAlive())
        {
            bool wasLocked = BattleFacingRules.IsFacingLocked(_target);
            _target.EraseStatusEffect("facing_locked"); Runtime.RefreshBattleRuntimeState(); _world.RenderFromRuntime(true);
            _test.False(DirectionMarker(_target).FacingLocked, "净化后移除锁向标记");
            _test.Eq(Board._controller.FacingLockReleaseVisualCount > 0, wasLocked,
                "仅实际锁向到解除的快照变化播放松线");
            if (wasLocked)
            {
                await Capture($"release_{branch}_{size.X}x{size.Y}");
                for (int frame = 0; frame < 24; frame++) { Panel._Process(0.01); await _wait.NextFrameAsync(); }
                _test.Eq(Board._controller.FacingLockReleaseVisualCount, 0, "短暂松线后释放特效节点");
            }
        }
    }

    private async Task TestLockedMove(Vector2I size)
    {
        Prepare("locked_attack", BattleFacing.East); _actor.SetFacing(BattleFacing.North); await Render();
        Vector2I destination = _actor.GetAnchorCoord() + Vector2I.Right;
        var result = _world._runtime_proxy.IssueBattleCommand(new BattleCommand
            { CommandKind = BattleCommandKind.Move, unit_id = _actor.unit_id, target_coord = destination });
        _test.True(result.Ok && Panel.IsMovementPlaying, "真实锁向移动启动");
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 50; frame++)
        {
            _test.Eq(Token(_actor).GetMeta("facing").AsInt32(), (int)BattleFacing.North, "移动贴图消费真实锁定朝向");
            _test.True(DirectionMarker(_actor).FacingLocked, "锁向针线附着于移动单位");
            if (frame == 7) await Capture($"locked_move_{size.X}x{size.Y}");
            Panel._Process(0.01); await _wait.NextFrameAsync();
        }
        _test.Eq(_actor.GetAnchorCoord(), destination, "锁向不禁止真实位移");
        _test.Eq(DirectionMarker(_actor).Facing, BattleFacing.North, "移动收尾标记仍为真实防御方向");
    }

    private async Task TestCleanup()
    {
        Prepare("hit", BattleFacing.East); await Render();
        _world._runtime_proxy.IssueBattleCommand(Command()); Panel._Process(0.04);
        Panel.CancelPresentationPlayback();
        _test.False(Panel.IsPresentationPlaying, "取消幂等释放动作队列");
        Panel.CancelPresentationPlayback(); _world.RenderFromRuntime(true);
        _test.Eq(Token(_actor).GetMeta("facing").AsInt32(), (int)_actor.Facing, "取消恢复正式朝向");
        _target.EraseStatusEffect("facing_locked"); Runtime.RefreshBattleRuntimeState(); _world.RenderFromRuntime(true);
        _test.True(Board._controller.FacingLockReleaseVisualCount > 0, "解除真实锁向启动松线反馈");
        Panel.CancelPresentationPlayback();
        _test.Eq(Board._controller.FacingLockReleaseVisualCount, 0, "取消立即清理松线反馈");
        _test.True(Token(_target).GetNodeOrNull<Node2D>("FacingLockRelease") == null, "取消移除松线节点");
    }

    private Node2D Token(BattleUnitState unit) => Board.unit_layer.GetNode<Node2D>(unit.unit_id.ToString());
    private BattleDirectionMarker DirectionMarker(BattleUnitState unit) => Token(unit).TokenDirectionMarker();
    private string HpText() => Token(_target).GetNode<Label>("HealthBarRoot/HealthBarTextLabel").Text;
    private BattleCommand Command(bool basic = false)
    {
        StringName skillId = basic ? new StringName("basic_attack") : SkillId;
        return new() { CommandKind = BattleCommandKind.Skill,
            unit_id = _actor.unit_id, skill_id = skillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId),
            target_unit_id = _target.unit_id, target_coord = _target.GetAnchorCoord() };
    }
    private static BattleUnitState Unit(string id, string faction, Vector2I coord, StringName sprite)
    { var unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 100); unit.battle_sprite_asset_id = sprite; return unit; }
    private static void Lock(BattleUnitState unit) => unit.SetStatusEffect(new BattleStatusEffectState
        { status_id = "facing_locked", stacks = 1, duration = 80, lock_facing = true, consume_after_normal_turn = true });
    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_SHADOW_STITCH_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生影缝画面");
    }
}
