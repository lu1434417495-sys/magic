using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled fixture: actual commands -> world queue -> native production board.
public partial class run_arcane_orbit_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_arcane_orbit", ReadyId = "arcane_orbit_ready", ShotId = "archer_aimed_shot";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _mage, _archer;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private Node2D Token(BattleUnitState unit) => Board.unit_layer.GetNodeOrNull<Node2D>(unit.unit_id.ToString());
    private int OrbCount => Token(_mage)?.GetNodeOrNull<BattleOrbitVisual>("OrbitVisual")?.Count ?? 0;
    private IBattleActionPresentationPlayer Current => Board._controller.CurrentActionPlayer is BattleReactionSequencePresentationPlayer sequence
        ? sequence.Current : Board._controller.CurrentActionPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);
    private async void Run()
    {
        try
        {
            _wait = new(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_arcane_orbit/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session); _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享世界。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world); await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false); Runtime.CommandConfirmBattleStartTyped(); _state = Runtime.GetBattleState();
            bool high = System.Environment.GetEnvironmentVariable("MAGIC_ORBIT_4K") == "1";
            new DisplaySettingsService().ApplySettings(new(high ? new(3840, 2160) : new(1280, 720), false), Root);
            await _wait.FramesAsync(3);
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await CheckPlayback("hit", facing, facing == BattleFacing.North ? 0 : facing == BattleFacing.West ? 3 : 7);
            foreach (string branch in new[] { "miss", "shield", "kill", "last", "refill", "stall" })
                await CheckPlayback(branch, BattleFacing.East, 7);
            foreach (int phase in new[] { 0, 1, 2 }) await CheckCancellation(phase);
            await CheckRemovalAndRejected();
        }
        catch (Exception exception) { _test.Fail($"Arcane orbit presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed) _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理测试存档。");
            RequestTestExit(_test.Finish("Arcane orbit presentation regression"));
        }
    }

    private void Prepare(string branch, BattleFacing facing, int level)
    {
        foreach (var cell in _state.Cells())
        {
            cell.SetBaseHeight(3); cell.SetHeightOffset(0); cell.SetTerrain("land"); cell.SetPassable(true);
            cell.ClearOccupant(); cell.prop_ids.Clear(); cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        Vector2I center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        _mage = BattleTestFixture.BuildUnit("orbit_mage", "player", center, 2, 500);
        _mage.display_name = "轨道法珠"; _mage.battle_sprite_asset_id = "battle.unit.player.mage"; _mage.control_mode = "manual";
        _mage.SetFacing(facing); _mage.SetKnownActiveSkillIds(new[] { SkillId }); _mage.SetKnownSkillLevelTyped(SkillId, level);
        _mage.attribute_snapshot.SetValue("mp_max", 500); _mage.attribute_snapshot.SetValue("intelligence", 18);
        _mage.UnlockCombatResource("mp"); _mage.SetCurrentMp(500);
        _archer = BattleTestFixture.BuildUnit("orbit_archer", "enemy", center + BattleFacingRules.Direction(facing) * 3, 2, branch == "kill" ? 1 : 200);
        _archer.display_name = "弓箭手"; _archer.battle_sprite_asset_id = "battle.unit.player.archer"; _archer.control_mode = "manual";
        _archer.SetFacing((BattleFacing)(((int)facing + 2) % 4));
        _archer.SetKnownActiveSkillIds(new[] { ShotId }); _archer.SetKnownSkillLevelTyped(ShotId, 1);
        _archer.attribute_snapshot.SetValue("stamina_max", 300); _archer.UnlockCombatResource("stamina"); _archer.SetCurrentStamina(300);
        _archer.ApplyWeaponProjectionTyped(new WeaponProjection { weapon_profile_kind = "equipped", weapon_item_id = "test_bow",
            weapon_profile_type_id = "shortbow", weapon_family = "bow", weapon_range_type = "ranged", weapon_attack_range = 8,
            weapon_current_grip = "one_handed", weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
            weapon_physical_damage_tag = "physical_pierce" });
        foreach (var unit in new[] { _mage, _archer }) unit.attribute_snapshot.SetValue("armor_class", 10);
        if (branch == "shield") _archer.ReplaceShieldStateTyped(100, 100, 100, "test_shield", _archer.unit_id, "test");
        _state.GetCell(_archer.GetAnchorCoord()).SetBaseHeight(facing == BattleFacing.North ? 4 : 3);
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        var sentinel = BattleTestFixture.BuildUnit("orbit_sentinel", "enemy", Vector2I.Zero, 2, 100);
        BattleTestFixture.InstallUnits(_state, new[] { _mage }, new[] { _archer, sentinel });
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), new FixedHitMaxDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), branch == "miss" ? new MissResolver() : new FixedHitResolver());
        Activate(_mage);
    }

    private void Activate(BattleUnitState unit)
    {
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = unit.unit_id; _state.timeline.frozen = false;
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(unit.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task Render()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        BattlePresentationTestFraming.Fit(Board, (Token(_mage), Vector2.Zero), (Token(_archer), Vector2.Zero));
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private BattleCommand Command(bool shot = false)
    {
        var source = shot ? _archer : _mage;
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = source.unit_id,
            skill_id = shot ? ShotId : SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(shot ? ShotId : SkillId),
            target_unit_id = _mage.unit_id, target_coord = _mage.GetAnchorCoord() };
        command.AddTargetUnitId(_mage.unit_id); return command;
    }

    private void Issue(bool shot)
    {
        var command = Command(shot);
        var preview = _world._runtime_proxy.PreviewBattleCommand(command);
        _test.True(preview.allowed, $"正式预览通过: {string.Join(" | ", preview.LogLinesTyped)}");
        _test.True(_world._runtime_proxy.IssueBattleCommand(command).Ok, "正式命令执行成功。");
        _test.True(Panel.IsPresentationPlaying, "自动进入公共播放队列。");
    }

    private async Task Cast(string label, int beforeCount = 0)
    {
        Issue(false);
        var fact = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleOrbitFormationPresentation>().Single();
        int expected = _mage.GetStatusEffect(ReadyId).stacks;
        var poses = new HashSet<Texture2D>();
        for (int i = 0; Panel.IsPresentationPlaying && i < 100; i++)
        {
            if (Current is BattleOrbitFormationPresentationPlayer player)
                _test.Eq(OrbCount, player.ImpactApplied ? expected : beforeCount, "结珠接触之前保持旧珠数。");
            if (Token(_mage).TokenBody()?.Texture is { } texture) poses.Add(texture);
            if (i % 3 == 0) await Capture($"cast_{label}_{i:D3}");
            Panel._Process(0.02); await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "召唤完成解除播放屏障。");
        _test.Eq(OrbCount, expected, "常驻环绕数量匹配实际层数。");
        _test.True(poses.Count >= 5, "四向实际施法动作覆盖起手和收势。");
        _test.Eq(Token(_mage).GetChildren().OfType<BattleOrbitVisual>().Count(), 1, "重施仍只有一组环绕。");
    }

    private async Task CheckPlayback(string branch, BattleFacing facing, int level)
    {
        Prepare(branch, facing, level); await Render(); await Cast($"{branch}_{facing}");
        if (branch is "last" or "refill")
        {
            _mage.GetStatusEffect(ReadyId).stacks = 1;
            if (branch == "refill")
            {
                _mage.SetCooldownTyped(SkillId, 0); _mage.ResetTurnStateForTurnStartTyped();
                Activate(_mage); await Render(); await Cast("refill", 1);
            }
        }
        Activate(_archer); await Render(); Issue(true);
        var main = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleRangedShotPresentation>().Single();
        _test.Eq(main.FollowUps.Count, 1, "弓击只保留一次独立反击，嵌套聚合不能吞掉法珠。");
        var reaction = (BattleOrbitReactionPresentation)main.FollowUps.Single();
        int startCount = reaction.SourceBefore.StatusVisuals.Single(s => s.StatusId == ReadyId).Count;
        int hpMage = _mage.GetCurrentHp(), hpArcher = _archer.GetCurrentHp(), mp = _mage.GetCurrentMp(), tu = _state.timeline.current_tu;
        _test.False(_world._runtime_proxy.Advance(10), "反击播放期间冻结战斗时间。");
        bool sawArrowContact = false, sawFlight = false, sawImpact = false;
        int flightFrames = 0;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 200; frame++)
        {
            bool keyFrame = false;
            if (Current is BattleRangedShotPresentationPlayer arrow)
            {
                _test.Eq(OrbCount, startCount, "来袭箭阶段不能提前扣珠。");
                _test.Eq(Token(_archer).TokenHealthText().Text, $"{reaction.TargetBefore.Hp}/{reaction.TargetBefore.MaxHp}", "来袭箭阶段不能提前显示反击伤害。");
                _test.False(arrow.ImpactApplied, "来袭接触后立即交给反击，不能停留在收势等待。");
            }
            if (Current is BattleOrbitReactionPresentationPlayer orb)
            {
                keyFrame = !sawFlight || !sawImpact && orb.ImpactApplied;
                if (!orb.ImpactApplied) flightFrames++;
                _test.True(flightFrames * 0.02 <= 0.16, "近距反击在160ms以内抵达，无独立起手等待。");
                bool launched = orb.Stage != BattleActionPresentationStage.Anticipation;
                _test.Eq(OrbCount, launched ? startCount - 1 : startCount, "飞出时恰好消耗一珠。");
                var target = orb.ImpactApplied ? reaction.TargetAfter : reaction.TargetBefore;
                _test.Eq(Token(_archer).TokenHealthText().Text, $"{target.Hp}/{target.MaxHp}", "法珠接触才更新目标生命。");
                sawFlight |= orb.Stage == BattleActionPresentationStage.Strike; sawImpact |= orb.ImpactApplied;
            }
            if (frame % 3 == 0 || Current is BattleOrbitReactionPresentationPlayer)
                await Capture($"reaction_{branch}_{facing}_{frame:D3}", keyFrame);
            var previous = Current;
            Panel._Process(branch == "stall" ? 2 : 0.02);
            if (previous is BattleRangedShotPresentationPlayer incoming && incoming.ImpactApplied)
            {
                sawArrowContact = true;
                _test.True(Current is BattleOrbitReactionPresentationPlayer { Stage: BattleActionPresentationStage.Strike },
                    "弓箭接触同一帧已经飞出红色反击。");
                _test.Eq(OrbCount, startCount - 1, "接触同帧已消费法珠。");
                _test.True(Board.unit_layer.GetNodeOrNull<BattleDamageCaption>("RangedShotResult")?.Visible == true,
                    "接触交接不能吞掉来袭伤害飘字。");
            }
            await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.True(sawArrowContact && sawFlight && sawImpact, "来袭箭接触、独立法珠飞行和命中依次可见。");
        _test.False(Panel.IsPresentationBusy, "完整序列结束解除屏障。");
        _test.Eq(OrbCount, startCount - 1, "最终剩余珠数正确。");
        _test.Eq(_mage.GetCurrentHp(), hpMage, "播放不重复施加来袭伤害。");
        _test.Eq(_archer.GetCurrentHp(), hpArcher, "播放不重复施加反击伤害。");
        _test.Eq(_mage.GetCurrentMp(), mp, "播放不消耗额外法力。"); _test.Eq(_state.timeline.current_tu, tu, "播放不推进TU。");
        if (branch == "miss") _test.False(reaction.Hit, "反击未命中事实保留。");
        if (branch == "shield") _test.True(reaction.ShieldAbsorbed > 0 && reaction.Damage == 0, "护盾结果保留。");
        if (branch == "kill") _test.False(reaction.TargetAfter.IsAlive, "击杀事实保留。");
        AssertCleanup();
    }

    private async Task CheckCancellation(int phase)
    {
        Prepare("hit", BattleFacing.South, 7); await Render(); await Cast($"cancel{phase}");
        Activate(_archer); await Render(); Issue(true);
        for (int i = 0; phase > 0 && i < 150; i++)
        {
            if (Current is BattleOrbitReactionPresentationPlayer orb && (phase == 1 || orb.ImpactApplied)) break;
            Panel._Process(0.02);
        }
        Panel.CancelPresentationPlayback(); await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "任意阶段取消解除播放屏障。");
        _test.Eq(OrbCount, _mage.GetStatusEffect(ReadyId).stacks, "取消同步已消耗的法珠。");
        _test.Eq(Token(_archer).TokenHealthText().Text, $"{_archer.GetCurrentHp()}/200", "取消同步已结算反击血量。");
        AssertCleanup();
    }

    private async Task CheckRemovalAndRejected()
    {
        Prepare("hit", BattleFacing.East, 7); await Render(); await Cast("removal");
        var token = Token(_mage); var orbit = token.GetNode<BattleOrbitVisual>("OrbitVisual");
        if (Board.GetViewport() is not SubViewport viewport)
        {
            _test.Fail("战斗棋盘由按需 SubViewport 承载。");
            return;
        }
        float firstPhase = orbit.Phase;
        viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        Panel._Process(0.05);
        _test.True(orbit.Phase > firstPhase, "静止角色的常驻法珠仍推进第一帧轨道相位。");
        _test.Eq(viewport.RenderTargetUpdateMode, SubViewport.UpdateMode.Once,
            "活动常驻法珠请求第一帧按需刷新。");
        bool nativeRendering = DisplayServer.GetName() != "headless";
        byte[] firstFrame = Array.Empty<byte>();
        if (nativeRendering)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (Image image = viewport.GetTexture().GetImage()) firstFrame = image.GetData();
            await Capture("idle_orbit_001", keyFrame: true);
        }
        float secondPhase = orbit.Phase;
        viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        Panel._Process(0.05);
        _test.True(orbit.Phase > secondPhase, "静止角色的常驻法珠连续推进下一帧轨道相位。");
        _test.Eq(viewport.RenderTargetUpdateMode, SubViewport.UpdateMode.Once,
            "活动常驻法珠连续请求按需刷新。");
        if (nativeRendering)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (Image image = viewport.GetTexture().GetImage())
                _test.False(firstFrame.SequenceEqual(image.GetData()), "静止棋盘上的常驻法珠连续两帧画面发生变化。");
            await Capture("idle_orbit_002", keyFrame: true);
        }
        Vector2 relative = orbit.GlobalPosition - token.GlobalPosition;
        token.Position += new Vector2(40, 20);
        _test.Eq(orbit.GlobalPosition - token.GlobalPosition, relative, "常驻法珠跟随角色移动。");
        _mage.EraseStatusEffect(ReadyId); Activate(_mage); await Render();
        _test.Eq(OrbCount, 0, "状态移除或到期后不再显示法珠。");
        for (int frame = 0; frame < 20
            && Token(_mage)?.GetNodeOrNull<BattleOrbitVisual>("OrbitVisual") is { }; frame++)
        {
            Panel._Process(0.02);
            await _wait.NextFrameAsync();
        }
        _test.True(Token(_mage)?.GetNodeOrNull<BattleOrbitVisual>("OrbitVisual") == null,
            "清空后的淡出法珠完成释放。");
        viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        Panel._Process(0.02);
        _test.Eq(viewport.RenderTargetUpdateMode, SubViewport.UpdateMode.Disabled,
            "清空常驻法珠后棋盘停止请求动态刷新。");
        _mage.SetCooldownTyped(SkillId, 0); _mage.SetCurrentMp(0);
        _test.False(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "法力不足拒绝施法。");
        _world._runtime_proxy.IssueBattleCommand(Command());
        _test.False(Panel.IsPresentationPlaying, "拒绝命令不虚构召唤动画。");
    }

    private void AssertCleanup()
    {
        _test.False(Board.unit_layer.GetChildren().Any(n => n.Name.ToString().StartsWith("OrbitReaction")
            || n.Name.ToString().StartsWith("OrbitFormation") || n.Name == "RangedShotResult"), "瞬时特效、音源和转交的飘字释放。");
        foreach (var unit in new[] { _mage, _archer })
            if (Token(unit) is { } token) _test.Eq(token.Modulate, Colors.White, "无残留死亡透明度。");
    }

    private async Task Capture(string name, bool keyFrame = false)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_ORBIT_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        bool primary = name.StartsWith("cast_hit_East_") || name.StartsWith("reaction_hit_East_");
        if (!primary && !keyFrame && !name.EndsWith("_024")) return;
        if (System.Environment.GetEnvironmentVariable("MAGIC_ORBIT_4K") == "1"
            && !keyFrame && !name.EndsWith("_012") && !name.EndsWith("_024")) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生画面。");
    }

    private sealed class MissResolver : FixedHitResolver
    {
        public override AttackResolutionMetadata ResolveAttackMetadata(BattleUnitState sourceUnit, BattleUnitState targetUnit,
            AttackCheckInput attackCheck, AttackContext attackContext) => BuildFixedAttackMetadata(attackCheck, attackContext, "miss", false, false, true);
    }
}
