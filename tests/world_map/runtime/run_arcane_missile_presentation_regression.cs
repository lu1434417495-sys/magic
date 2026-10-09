using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled native fixture using real commands and the production world/panel/board.
public partial class run_arcane_missile_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_arcane_missile";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _a, _b;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private Node2D Token(BattleUnitState unit) => Board.unit_layer.GetNodeOrNull<Node2D>(unit.unit_id.ToString());

    public override void _Initialize() => RunAfterProcessStartup(Run);
    private async void Run()
    {
        try
        {
            _wait = new(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_arcane_missile/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享世界。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world); await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false); Runtime.CommandConfirmBattleStartTyped(); _state = Runtime.GetBattleState();
            bool high = System.Environment.GetEnvironmentVariable("MAGIC_ARCANE_4K") == "1";
            new DisplaySettingsService().ApplySettings(new(high ? new(3840, 2160) : new(1280, 720), false), Root);
            await _wait.FramesAsync(3);
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await CheckPlayback("hit", facing, facing == BattleFacing.East ? 4 : 3, facing == BattleFacing.North ? 5 : 4);
            foreach (string branch in new[] { "single", "shield", "kill", "barrier", "locked", "fallback", "stall" })
                await CheckPlayback(branch, BattleFacing.East, 3, 4);
            await CheckCancellation(false); await CheckCancellation(true);
            await CheckRejected();
            CheckPreviewSamples();
        }
        catch (Exception exception) { _test.Fail($"Arcane missile presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed) _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理测试存档。");
            RequestTestExit(_test.Finish("Arcane missile presentation regression"));
        }
    }

    private void Prepare(string branch, BattleFacing facing, int distance, int height)
    {
        foreach (var cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land"); cell.SetPassable(true);
            cell.ClearOccupant(); cell.prop_ids.Clear(); cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        Vector2I center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        Vector2I direction = BattleFacingRules.Direction(facing), across = new(-direction.Y, direction.X);
        _actor = BattleTestFixture.BuildUnit("arcane_actor", "player", center - direction * distance, 2, 100);
        _actor.display_name = "奥术飞弹"; _actor.battle_sprite_asset_id = branch == "fallback" ? "" : "battle.unit.player.mage";
        _actor.control_mode = "manual"; _actor.SetFacing(BattleFacing.West);
        _actor.SetKnownActiveSkillIds(new[] { SkillId }); _actor.SetKnownSkillLevelTyped(SkillId, 10);
        _actor.attribute_snapshot.SetValue("mp_max", 300); _actor.attribute_snapshot.SetValue("stamina_max", 300);
        _actor.attribute_snapshot.SetValue("intelligence", 18); _actor.attribute_snapshot.SetValue("armor_class", 10);
        _actor.UnlockCombatResource("mp"); _actor.UnlockCombatResource("stamina");
        _actor.SetCurrentMp(300); _actor.SetCurrentStamina(300);
        _a = BattleTestFixture.BuildUnit("arcane_target_a", "enemy", center, 2, branch == "kill" ? 5 : 100);
        _a.display_name = "目标甲"; _a.battle_sprite_asset_id = "battle.unit.player.shield_warrior";
        _b = BattleTestFixture.BuildUnit("arcane_target_b", "enemy", center + across, 2, 100);
        _b.display_name = "目标乙"; _b.battle_sprite_asset_id = "battle.unit.player.warrior";
        _a.attribute_snapshot.SetValue("armor_class", 10); _b.attribute_snapshot.SetValue("armor_class", 10);
        _state.GetCell(center).SetBaseHeight(height);
        if (branch == "shield") _a.ReplaceShieldStateTyped(25, 25, 100, "test_shield", _a.unit_id, "test");
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState { BarrierInstanceId = "arcane_barrier", ProfileId = "arcane_barrier",
                DisplayName = "投射屏障", SourceUnitId = _a.unit_id, AnchorCoord = center - direction, RadiusCells = 0,
                AreaPattern = "diamond", RemainingTu = 100, CatchAllProjectedEffects = true };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "active", DisplayName = "屏障" } });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        if (branch == "locked") _actor.SetStatusEffect(new BattleStatusEffectState { status_id = "facing_lock_test",
            duration = 100, stacks = 1, lock_facing = true });
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        var sentinel = BattleTestFixture.BuildUnit("arcane_sentinel", "enemy", Vector2I.Zero, 2, 100);
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { _a, _b, sentinel });
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _actor.unit_id; _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), new FixedHitMaxDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), new FixedHitResolver());
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task Render()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        BattlePresentationTestFraming.Fit(Board, (Token(_actor), Vector2.Zero), (Token(_a), Vector2.Zero), (Token(_b), Vector2.Zero));
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private BattleCommand Command(bool single = false)
    {
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id,
            skill_id = SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_coord = _a.GetAnchorCoord() };
        foreach (var target in single ? new[] { _a } : new[] { _a, _a, _b, _a, _b, _b }) command.AddTargetUnitId(target.unit_id);
        return command;
    }

    private BattleOrderedProjectilePresentation Issue(bool single = false)
    {
        var command = Command(single);
        _test.True(_world._runtime_proxy.PreviewBattleCommand(command).allowed, "正式预览允许指定序列。");
        _test.True(_world._runtime_proxy.IssueBattleCommand(command).Ok, "正式命令执行成功。");
        var facts = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleOrderedProjectilePresentation>();
        _test.Eq(facts.Count, 1, "整次编排发布一个逐发动作。");
        _test.True(Panel.IsPresentationPlaying, "自动进入世界公共队列。");
        return facts.Single();
    }

    private async Task CheckPlayback(string branch, BattleFacing facing, int distance, int height)
    {
        Prepare(branch, facing, distance, height); await Render();
        var fact = Issue(branch == "single");
        int hpA = _a.GetCurrentHp(), hpB = _b.GetCurrentHp(), mp = _actor.GetCurrentMp(), tu = _state.timeline.current_tu;
        _test.Eq(fact.AnimationProfileId, "arcane_missile", "生产内容选择逐发模板。");
        _test.Eq(fact.Slots.Count, branch == "single" ? 1 : 6, "数量来自实际选择，不写死三发。");
        _test.False(_world._runtime_proxy.Advance(10), "动画期间不推进战斗时间。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "动画期间阻止重复命令。");
        if (branch == "kill") _test.Eq(fact.Slots[1].Outcome, BattleOrderedProjectileOutcome.Fizzle, "提前倒下后的重复槽位消散。");
        if (branch == "barrier") _test.Eq(fact.Slots[0].Outcome, BattleOrderedProjectileOutcome.Blocked, "保存实际屏障落点。");
        if (branch == "shield") _test.True(fact.Slots[0].ShieldAbsorbed > 0 && fact.Slots[0].Damage == 0, "保存真实护盾吸收。");
        var poses = new HashSet<Texture2D>();
        var phases = new HashSet<BattleActionPresentationStage>();
        int previousCount = 0;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 400; frame++)
        {
            var player = Board._controller.CurrentActionPlayer as BattleOrderedProjectilePresentationPlayer;
            _test.True(player != null, "使用正式逐发播放器。");
            if (player == null) break;
            phases.Add(player.Stage);
            if (Token(_actor).TokenBody()?.Texture is { } texture) poses.Add(texture);
            foreach (var target in new[] { _a, _b })
            {
                var expected = fact.Slots.Take(player.AppliedSlotCount).LastOrDefault(slot => slot.TargetBefore.UnitId == target.unit_id)?.TargetAtImpact
                    ?? fact.Slots.FirstOrDefault(slot => slot.TargetBefore.UnitId == target.unit_id)?.TargetBefore;
                if (expected != null) _test.Eq(Token(target).TokenHealthText().Text, $"{expected.Hp}/{expected.MaxHp}",
                    "每发接触前后血量匹配当前阶段，不能提前透出最终伤害。");
            }
            if (player.AppliedSlotCount > previousCount)
            {
                _test.Eq(player.AppliedSlotCount, previousCount + 1, "长帧也不吞掉逐发命中。");
                previousCount = player.AppliedSlotCount;
            }
            foreach (var caption in Board.unit_layer.GetChildren().OfType<BattleDamageCaption>().Where(node => node.Visible))
                _test.True(caption.Position.Y < Math.Max(Board._controller.PresentationCaptionAnchor(Token(_a)).Y,
                    Board._controller.PresentationCaptionAnchor(Token(_b)).Y), "飘字位于实际血条上方。");
            bool sequence = branch == "hit" && facing == BattleFacing.East;
            if (sequence && frame % 3 == 0 || frame is 10 or 24 or 37 or 80)
                await Capture($"{branch}_{facing}_{frame:D3}");
            Panel._Process(branch == "stall" ? 2 : 0.02); await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "播放和最终投影结束。");
        _test.Eq(previousCount, fact.Slots.Count, "每个命中或消散槽位恰好播放一次。");
        _test.True(phases.Contains(BattleActionPresentationStage.Anticipation) && phases.Contains(BattleActionPresentationStage.Strike)
            && phases.Contains(BattleActionPresentationStage.Recovery), "起手、飞行、收势可见。");
        if (branch != "fallback") _test.True(poses.Count >= 5, "使用实际四向施法动作帧。");
        _test.Eq(_a.GetCurrentHp(), hpA, "播放不再次伤害甲。"); _test.Eq(_b.GetCurrentHp(), hpB, "播放不再次伤害乙。");
        _test.Eq(_actor.GetCurrentMp(), mp, "播放不再次扣法力。"); _test.Eq(_state.timeline.current_tu, tu, "播放不推进TU。");
        AssertCleanup(fact);
    }

    private void AssertCleanup(BattleOrderedProjectilePresentation fact)
    {
        _test.False(Board.unit_layer.GetChildren().Any(node => node.Name.ToString().StartsWith("OrderedProjectile")), "特效、音源和飘字全部释放。");
        _test.Eq(Token(_actor).GetMeta("facing").AsInt32(), (int)fact.UnitsAfter.First(unit => unit.UnitId == _actor.unit_id).Facing,
            "恢复实际防御朝向。");
        foreach (var target in new[] { _a, _b })
            if (Token(target) is { } token) _test.Eq(token.Modulate, Colors.White, "死亡淡出不残留透明度。");
    }

    private async Task CheckCancellation(bool contact)
    {
        Prepare("hit", BattleFacing.South, 3, 4); await Render(); var fact = Issue();
        if (contact) for (int i = 0; !Board._controller.PresentationImpactApplied && i < 100; i++) Panel._Process(0.02);
        Panel.CancelPresentationPlayback(); await _wait.FramesAsync(2); AssertCleanup(fact);
        _test.False(Panel.IsPresentationBusy, "取消释放播放屏障。");
        _test.Eq(Token(_a).TokenHealthText().Text, $"{_a.GetCurrentHp()}/{fact.UnitsAfter.First(unit => unit.UnitId == _a.unit_id).MaxHp}", "取消同步最终生命。");
    }

    private async Task CheckRejected()
    {
        Prepare("hit", BattleFacing.East, 3, 4); _actor.SetCurrentMp(0); await Render();
        _test.False(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "法力不足拒绝预览。");
        _world._runtime_proxy.IssueBattleCommand(Command());
        _test.False(Panel.IsPresentationPlaying, "失败命令不播放飞弹。");
    }

    private void CheckPreviewSamples()
    {
        foreach (var result in new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Shield,
            BattleAnimationPreviewResult.Kill, BattleAnimationPreviewResult.Blocked, BattleAnimationPreviewResult.Fizzle })
        {
            var sample = BattleAnimationPreviewSample.Create(new(BattleAnimationPreviewKind.ArcaneMissile, result,
                "battle.unit.player.mage", BattleFacing.East, 4, 2, 6));
            var fact = sample.Action as BattleOrderedProjectilePresentation;
            _test.Eq(fact?.Slots.Count ?? -1, result == BattleAnimationPreviewResult.Fizzle ? 0 : 6, "预览使用同一逐发事实。");
        }
    }

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_ARCANE_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        if (System.Environment.GetEnvironmentVariable("MAGIC_ARCANE_4K") == "1"
            && name is not ("hit_East_010" or "hit_East_024" or "hit_East_037" or "hit_North_024"
                or "hit_West_024" or "hit_South_024" or "shield_East_037" or "kill_East_080")) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生阶段画面。");
    }
}
