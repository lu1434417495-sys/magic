using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled native fixture through the formal command and production renderer.
public partial class run_aura_slash_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "warrior_aura_slash";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _target, _bystander;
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
            string directory = $"user://test_aura_slash/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享测试世界。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world); await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false); Runtime.CommandConfirmBattleStartTyped(); _state = Runtime.GetBattleState();
            new DisplaySettingsService().ApplySettings(new(new(1280, 720), false), Root);
            await _wait.FramesAsync(3);
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await CheckPlayback("hit", facing, 1, facing == BattleFacing.North ? 5 : 4);
            await CheckPlayback("reach", BattleFacing.East, 3, 4);
            foreach (string branch in new[] { "near", "miss", "critical", "shield", "kill", "barrier", "locked", "level3", "level5", "greatsword" })
                await CheckPlayback(branch, BattleFacing.East, branch == "near" ? 1 : 3, 4);
            await CheckCancellation(false); await CheckCancellation(true); await CheckRejected();
            CheckPreview();
        }
        catch (Exception exception) { _test.Fail($"Aura slash presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享存档。");
            RequestTestExit(_test.Finish("Aura slash presentation regression"));
        }
    }

    private void Prepare(string branch, BattleFacing facing, int distance, int height)
    {
        foreach (var cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        Vector2I center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        Vector2I direction = BattleFacingRules.Direction(facing);
        _actor = BattleTestFixture.BuildUnit("slash_actor", "player", center - direction * distance, 2, 100);
        _actor.display_name = "斗气斩";
        _actor.battle_sprite_asset_id = branch == "greatsword" ? "battle.unit.player.greatsword_warrior" : "battle.unit.player.warrior";
        _actor.control_mode = "manual"; _actor.SetFacing(BattleFacing.West);
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, branch == "level5" ? 5 : branch == "level3" ? 3 : 1);
        _actor.attribute_snapshot.SetValue("aura_max", 20);
        _actor.attribute_snapshot.SetValue("armor_class", 10);
        _actor.attribute_snapshot.SetValue("strength", 10);
        _actor.attribute_snapshot.SetValue("agility", 14);
        _actor.attribute_snapshot.SetValue("proficiency_bonus", 2);
        _actor.UnlockCombatResource("aura"); _actor.SetCurrentAura(20);
        _actor.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped", weapon_item_id = "test_sword", weapon_profile_type_id = "longsword",
            // This skill currently follows equipped reach. The longer fixture exercises
            // travel without changing production content or pretending the default is 3.
            weapon_family = "sword", weapon_range_type = "melee", weapon_attack_range = distance, weapon_current_grip = "one_handed",
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 }, weapon_physical_damage_tag = "physical_slash",
        });
        _target = BattleTestFixture.BuildUnit("slash_target", "enemy", center, 2, branch == "kill" ? 5 : 100);
        _target.display_name = "训练守卫"; _target.battle_sprite_asset_id = "battle.unit.player.shield_warrior";
        _target.attribute_snapshot.SetValue("armor_class", 10);
        _state.GetCell(center).SetBaseHeight(height);
        if (branch == "shield") _target.ReplaceShieldStateTyped(100, 100, 100, "test_shield", _target.unit_id, "test");
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "slash_barrier", ProfileId = "slash_barrier", DisplayName = "投射屏障",
                SourceUnitId = _target.unit_id, AnchorCoord = center - direction, RadiusCells = 0,
                AreaPattern = "diamond", RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "active", DisplayName = "屏障" } });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        if (branch == "locked")
            _actor.SetStatusEffect(new BattleStatusEffectState { status_id = "facing_lock_test", duration = 100, stacks = 1, lock_facing = true });
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        _bystander = BattleTestFixture.BuildUnit("slash_bystander", "enemy", distance > 1 ? center - direction : Vector2I.Zero, 2, 100);
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { _target, _bystander });
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _actor.unit_id; _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), branch == "miss"
            ? new FixedMissOneDamageResolver() : branch == "critical" ? new FixedCriticalOneDamageResolver() : new FixedHitMaxDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), branch == "miss"
            ? new FixedMissResolver() : branch == "critical" ? new FixedCriticalHitResolver() : new FixedHitResolver());
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task Render()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        BattlePresentationTestFraming.Fit(Board, (Token(_actor), Vector2.Zero), (Token(_target), Vector2.Zero));
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private BattleCommand Command() => new()
    {
        CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id, skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_unit_id = _target.unit_id, target_coord = _target.GetAnchorCoord(),
    };

    private BattleEnergySlashPresentation Issue()
    {
        var preview = _world._runtime_proxy.PreviewBattleCommand(Command());
        _test.True(preview.allowed, "正式命令预览允许斗气斩：" + string.Join(" / ", preview.LogLinesTyped));
        _test.True(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "正式斗气斩执行成功。");
        var delta = Runtime.GetLastCommandBattlePresentationDelta();
        var facts = delta.Presentations<BattleEnergySlashPresentation>();
        _test.Eq(facts.Count, 1, "只发布一次斗气斩事实。");
        _test.Eq(delta.Presentations<BattleMeleeStrikePresentation>().Count, 0, "锁向也不重复播放普通攻击。");
        _test.True(Panel.IsPresentationPlaying, "正式命令自动进入公共动作队列。");
        return facts.Single();
    }

    private async Task CheckPlayback(string branch, BattleFacing facing, int distance, int height)
    {
        Prepare(branch, facing, distance, height); await Render();
        int beforeHp = _target.GetCurrentHp(), beforeAura = _actor.GetCurrentAura();
        Vector2 sourceCellPosition = Token(_actor).Position;
        Transform2D camera = Board.GetViewport().CanvasTransform;
        var fact = Issue();
        _test.Eq(fact.AttackFacing, facing, "真实目标决定四向挥剑。");
        _test.Eq(fact.AnimationProfileId, "aura_slash", "内容预设进入冻结事实。");
        _test.Eq(fact.TargetBefore.Height, height, "实际高差进入事实。");
        int hp = _target.GetCurrentHp(), ap = _actor.GetCurrentAp(), aura = _actor.GetCurrentAura(), tu = _state.timeline.current_tu;
        _test.Eq(aura, beforeAura - 1, "正式技能只扣1斗气。");
        _test.Eq(ap, branch == "level5" ? 1 : 0, "保留原有等级AP消耗。");
        _test.False(_world._runtime_proxy.Advance(10), "动画期间暂停战斗时间。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "动画期间拒绝重复出手。");
        _test.Eq(_bystander.GetCurrentHp(), 100, "路径上的旁观单位不会受到穿透伤害。");
        if (branch == "miss") _test.False(fact.Hit, "冻结落空结果。");
        if (branch == "critical") _test.True(fact.CriticalHit, "冻结暴击结果。");
        if (branch == "shield") _test.True(fact.ShieldAbsorbed > 0 && fact.Damage == 0, "冻结实际护盾吸收。");
        if (branch == "kill") _test.False(fact.TargetAtImpact.IsAlive, "击倒在接触阶段出现。");
        _test.Eq(fact.Blocked, branch == "barrier", "保留实际屏障阻挡分支。");
        if (branch == "locked") _test.Eq(fact.SourceAfter.Facing, BattleFacing.West, "临时攻击方向不覆盖锁定防御方向。");
        var phases = new HashSet<BattleActionPresentationStage>(); var poses = new HashSet<Texture2D>();
        bool contactChecked = false, releaseChecked = false;
        string prefix = $"{branch}_{facing}";
        bool sequence = branch == "reach" && facing == BattleFacing.East
            && System.Environment.GetEnvironmentVariable("MAGIC_AURA_SLASH_CAPTURE_SEQUENCE") == "1";
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 200; frame++)
        {
            var stage = Board._controller.CurrentActionStage;
            bool first = phases.Add(stage), impact = Board._controller.PresentationImpactApplied;
            _test.Eq(Token(_target).TokenHealthText().Text, $"{(impact ? fact.TargetAtImpact.Hp : beforeHp)}/{fact.TargetBefore.MaxHp}",
                "接触前保留旧血量，接触时同步。");
            _test.Eq(Token(_actor).Position, sourceCellPosition, "挥剑保持真实地格位置。");
            if (Token(_actor).TokenBody()?.Texture is { } texture) poses.Add(texture);
            if (stage == BattleActionPresentationStage.Strike && !releaseChecked && branch != "greatsword")
            {
                releaseChecked = true;
                var body = Token(_actor).TokenBody(); var art = (BattleUnitSpriteTexture)body.Texture;
                _test.True(art.BladeTipPoint != Vector2.Zero, "四向接触帧有刃口坐标。");
                Vector2 expected = Token(_actor).Transform * (body.Transform *
                    (art.BladeBasePoint.Lerp(art.BladeTipPoint, 0.78f) - art.GetSize() * 0.5f));
                _test.True(((BattleEnergySlashPresentationPlayer)Board._controller.CurrentActionPlayer).ReleasePoint.IsEqualApprox(expected),
                    "斩波从实际挥剑帧刃口发出。");
            }
            if (impact && !contactChecked)
            {
                contactChecked = true;
                var attackFrames = Board._controller.ResolvePresentationAttackFrames(fact.SourceBefore, facing);
                _test.True(attackFrames.Textures.Skip(1).Take(7).Contains(Token(_actor).TokenBody().Texture),
                    "接触投影保留挥剑收势帧，不闪回待机。");
                var caption = Board.unit_layer.GetNodeOrNull<BattleDamageCaption>("EnergySlashResult");
                _test.True(caption != null, "接触时创建统一飘字。");
                if (!fact.Blocked) _test.True(caption.Position.Y < Board._controller.PresentationCaptionAnchor(Token(_target)).Y,
                    "伤害数字位于血条上方。");
            }
            if (sequence || first || frame is 8 or 12 or 17)
                await Capture(sequence ? $"sequence_{frame:D3}" : $"{prefix}_{frame:D3}");
            Panel._Process(0.02); await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "动作和最终投影完整结束。");
        _test.True(phases.Contains(BattleActionPresentationStage.Anticipation) && phases.Contains(BattleActionPresentationStage.Strike)
            && phases.Contains(BattleActionPresentationStage.Recovery) && contactChecked, "聚气、斩波、接触、收势全部播放。");
        _test.True(poses.Count >= 5, "使用真实挥剑帧。");
        _test.Eq(_target.GetCurrentHp(), hp, "展示不重复伤害。"); _test.Eq(_actor.GetCurrentAp(), ap, "展示不重复扣AP。");
        _test.Eq(_actor.GetCurrentAura(), aura, "展示不重复扣斗气。"); _test.Eq(_state.timeline.current_tu, tu, "展示不推进TU。");
        _test.Eq(Board.GetViewport().CanvasTransform, camera, "震动结束恢复画布。");
        AssertCleanup(fact);
        int frozen = fact.TargetAfter.Hp; _target.SetCurrentHp(42);
        _test.Eq(fact.TargetAfter.Hp, frozen, "冻结结果与运行时后续修改分离。");
    }

    private void AssertCleanup(BattleEnergySlashPresentation fact)
    {
        _test.False(Board.unit_layer.GetChildren().Any(node => node.Name.ToString().StartsWith("EnergySlash")), "释放瞬时特效、飘字和音源。");
        _test.Eq(Token(_actor).GetMeta("facing").AsInt32(), (int)fact.SourceAfter.Facing, "恢复正式朝向。");
        if (Token(_target) is { } target) _test.Eq(target.Modulate, Colors.White, "清除受击透明度。");
        if (Token(_actor).TokenBody() is { Texture: BattleUnitSpriteTexture art } body)
            _test.True((body.Position + (art.GroundAnchor - art.GetSize() * .5f) * body.Scale)
                .IsEqualApprox(Board._controller.PresentationGroundBias), "恢复站姿脚锚。");
    }

    private async Task CheckCancellation(bool afterContact)
    {
        Prepare("hit", BattleFacing.South, 3, 4); await Render(); var fact = Issue();
        if (afterContact)
            for (int i = 0; !Board._controller.PresentationImpactApplied && i < 100; i++) Panel._Process(0.02);
        Panel.CancelPresentationPlayback(); await _wait.FramesAsync(2); AssertCleanup(fact);
        _test.Eq(Token(_target).TokenHealthText().Text, $"{fact.TargetAfter.Hp}/{fact.TargetAfter.MaxHp}", "取消也同步已结算生命。");
    }

    private async Task CheckRejected()
    {
        Prepare("hit", BattleFacing.East, 3, 4); _actor.SetCurrentAura(0); await Render();
        _test.False(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "斗气不足时拒绝。");
        _world._runtime_proxy.IssueBattleCommand(Command());
        _test.False(Panel.IsPresentationPlaying, "拒绝命令不播放动画。");
    }

    private void CheckPreview()
    {
        var profiles = BattleAnimationProfiles.Production;
        _test.Eq(profiles.Resolve("aura_slash", BattleAnimationTemplateKind.EnergySlash).Template,
            BattleAnimationTemplateKind.EnergySlash, "预设可通过严格解析。");
        var sample = BattleAnimationPreviewSample.Create(new(BattleAnimationPreviewKind.EnergySlash,
            BattleAnimationPreviewResult.Miss, "battle.unit.player.warrior", BattleFacing.North, 3, 1, 1));
        _test.True(sample.Action is BattleEnergySlashPresentation { Hit: false, Damage: 0 }, "制作工具共用实际斩波模板。");
        using var playback = new BattleAnimationPreviewPlayback(Board);
        playback.Load(sample, profiles, true); playback.Seek(0.35); playback.Seek(0.12); playback.Seek(playback.Duration);
        _test.True(playback.Finished, "预览回拖、定位和结束正常。");
        _test.False(Board.unit_layer.GetChildren().Any(node => node.Name.ToString().StartsWith("EnergySlash")), "预览清理临时节点。");
    }

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_AURA_SLASH_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生斗气斩画面。");
    }
}
