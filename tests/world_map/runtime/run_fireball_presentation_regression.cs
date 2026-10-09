using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled scene integration: production command -> delta -> world/proxy/panel/player.
// Optional captures render the real scene; this is not a production-main application E2E.
public partial class run_fireball_presentation_regression : LifecycleTestSceneTree
{
    private StringName SkillId = "mage_fireball";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor;
    private BattleUnitState _target;
    private List<BattleUnitState> _units;
    private Vector2I _center;
    private Vector2I _aim;
    private FireballPresentationReactionFixture _reaction;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleFireballPresentationPlayer FireballPlayer => Board._controller.CurrentActionPlayer as BattleFireballPresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_fireball_presentation/{Guid.NewGuid():N}";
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
            if (System.Environment.GetEnvironmentVariable("MAGIC_FIREBALL_CAPTURE_CASE") == "templates")
            {
                await SetResolution(new(1600, 900));
                await TestTemplateReuse();
                return;
            }
            if (System.Environment.GetEnvironmentVariable("MAGIC_FIREBALL_CAPTURE_CASE") == "distance5")
            {
                await SetResolution(new(1920, 1080));
                await TestPlayback("distance5", new(1920, 1080));
                return;
            }
            foreach (string branch in new[] { "single", "cross", "wide", "distance5", "same_cell", "empty", "save", "independent_save", "shield", "kill", "large_height", "barrier_outer", "barrier_center", "barrier_all", "protected_fumble", "interrupted", "backlash", "refund", "nested" })
                await TestPlayback(branch, new(1280, 720));
            await TestPlayback("cross", new(1280, 720), 10);
            await TestMixedActionQueue();
            await TestCancellation();
            await TestRejectedCommand();
            await TestTemplateReuse();
            await SetResolution(new(3840, 2160));
            foreach (string branch in new[] { "cross", "wide", "large_height", "barrier_center" })
                await TestPlayback(branch, new(3840, 2160));
        }
        catch (Exception exception) { _test.Fail($"Fireball presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Fireball presentation regression"));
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
            ConsoleProcessOutput.WriteStandard($"Fireball native window: {Root.Size}, {Root.Mode}");
        }
    }

    private void Prepare(string branch)
    {
        _reaction = null;
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        _aim = _center;
        _actor = Unit("fireball_actor", "player", _center + new Vector2I(-3, 0), "battle.unit.player.mage");
        _actor.control_mode = "manual";
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        int level = branch is "single" or "same_cell" or "backlash" ? 0 : branch == "wide" ? 7 : branch == "distance5" ? 6 : 3;
        _actor.SetKnownSkillLevelTyped(SkillId, level, preserveZero: true);
        _actor.attribute_snapshot.SetValue("mp_max", 300);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 16);
        _actor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
        _actor.attribute_snapshot.SetValue("faith_luck_bonus", 0);
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        _actor.SetCurrentMp(300);
        _target = Unit("fireball_target", "enemy", _center, "battle.unit.player.shield_warrior");
        _units = new() { _actor, _target,
            Unit("fireball_sentinel", "enemy", new(0, _state.map_size.Y - 1), "battle.unit.player.warrior") };
        if (branch == "distance5")
        {
            _aim = new Vector2I(Math.Max(5, _center.X), _center.Y);
            _actor.SetAnchorCoord(_aim + Vector2I.Left * 5);
            _target.SetAnchorCoord(_aim);
            _actor.display_name = "施法者 · 火球术 6 级";
            _test.True(_state.ContainsCell(_actor.GetAnchorCoord()) && _state.ContainsCell(_aim),
                "五格演示的施法者和落点均位于正式棋盘内。");
        }
        if (branch is "cross" or "wide")
        {
            _actor.SetAnchorCoord(_center + Vector2I.Left);
            _units.Add(Unit("fireball_ally", "player", _center + Vector2I.Right, "battle.unit.player.archer"));
            _units.Add(Unit("fireball_north", "enemy", _center + Vector2I.Up, "battle.unit.player.warrior"));
            _units.Add(Unit("fireball_corner", "enemy", _center + Vector2I.One, "battle.unit.player.archer"));
        }
        if (branch == "wide") _units.Add(Unit("fireball_tip", "enemy", _center + Vector2I.Down * 2, "battle.unit.player.warrior"));
        if (branch == "nested")
        {
            _units.Add(Unit("fireball_later", "enemy", _center + Vector2I.Up, "battle.unit.player.warrior"));
            var reactor = Unit("fireball_reactor", "player", _center + Vector2I.Right * 2, "battle.unit.player.mage");
            // Automatic casts do not pay again, but ground validation still requires
            // an unlocked resource and enough MP to legally cast the stored spell.
            reactor.attribute_snapshot.SetValue("mp_max", 300);
            reactor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
            reactor.attribute_snapshot.SetValue("intelligence", 16);
            reactor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
            reactor.attribute_snapshot.SetValue("faith_luck_bonus", 0);
            reactor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
            reactor.SetCurrentMp(300);
            _units.Add(reactor);
            var reactionOnly = Unit("fireball_reaction_only", "enemy", _center + Vector2I.Up * 2, "battle.unit.player.archer");
            reactionOnly.SetCurrentHp(8);
            _units.Add(reactionOnly);
        }
        if (branch == "same_cell") _aim = _actor.GetAnchorCoord();
        if (branch == "empty") _target.SetAnchorCoord(_center + Vector2I.Right * 3);
        if (branch == "large_height")
        {
            _target.SetAnchorCoord(_center + Vector2I.Left);
            _target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _state.GetCell(_target.GetAnchorCoord() + Vector2I.One).SetBaseHeight(5);
            _state.GetCell(_center + Vector2I.Up).SetBaseHeight(6);
            _units.Add(Unit("fireball_high", "enemy", _center + Vector2I.Up, "battle.unit.player.archer"));
        }
        if (branch == "kill") _target.SetCurrentHp(8);
        if (branch == "shield") _target.ReplaceShieldStateTyped(60, 60, 100, "test_shield", _target.unit_id, "test");
        if (branch.StartsWith("barrier", StringComparison.Ordinal))
        {
            _units.Add(Unit("fireball_outer", "enemy", _center + Vector2I.Right, "battle.unit.player.archer"));
            if (branch == "barrier_center")
                _units.Add(Unit("fireball_unblocked", "enemy", _center + Vector2I.Up, "battle.unit.player.warrior"));
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "fireball_barrier", ProfileId = "fireball_barrier", DisplayName = "火球屏障",
                SourceUnitId = "other_unit", AnchorCoord = branch == "barrier_outer" ? _center + Vector2I.Right : _center,
                RadiusCells = branch == "barrier_all" ? 2 : 0, AreaPattern = "diamond", RemainingTu = 100,
                CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "fireball_layer", DisplayName = "火球屏障" } });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        if (branch == "independent_save") _target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "single_save_boost", source_unit_id = _target.unit_id, stacks = 1,
            duration = -1, power = 1, save_bonus = 100, consume_on_next_save = true,
        });
        if (branch == "interrupted")
        {
            _actor.SetCurrentHp(1);
            // Keep another living ally so the real interruption does not end the battle.
            _units.Add(Unit("fireball_interrupt_ally", "player", _center + Vector2I.Down * 3, "battle.unit.player.archer"));
            SkillDefinition readiness = TestSkillDefinitionProjection.LoadSkillDefinition("archer_disrupting_arrow", "fireball_scene_interruption");
            _target.AddKnownActiveSkill(readiness.SkillId);
            _target.SetKnownSkillLevelTyped(readiness.SkillId, 3);
            _target.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "fireball_interrupt_bow",
                weapon_profile_type_id = "fireball_interrupt_bow", weapon_family = "bow",
                weapon_range_type = "ranged", weapon_current_grip = "two_handed",
                weapon_attack_range = 5, weapon_uses_two_hands = true,
                weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
                weapon_physical_damage_tag = "physical_pierce",
            });
            _target.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = readiness.CombatProfile.SpellReaction.ReadinessStatusId,
                source_unit_id = _target.unit_id, source_skill_id = readiness.SkillId,
                source_skill_level = 3, stacks = 1, power = 1,
            });
        }
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, _units.Where(unit => unit.faction_id == "player").ToArray(),
            _units.Where(unit => unit.faction_id != "player").ToArray());
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _actor.unit_id; _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(),
            new FireballSaveResolver(branch == "save" ? 20 : branch == "independent_save" ? 10 : 1));
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(),
            new FixedHitResolver(branch is "protected_fumble" or "backlash" ? 1 : branch == "refund" ? 20 : 10));
        if (branch == "nested")
        {
            var reactor = _units.Single(unit => unit.unit_id == "fireball_reactor");
            _test.Eq(Runtime.GetBattleRuntime().GetSkillCastBlockReason(reactor,
                Runtime.GetBattleRuntime().GetSkillDefinitionTyped(SkillId)), BattleSkillCastBlockReasonKind.None,
                "反应施术者具备正式自动施法所需资源与属性。");
            _reaction = new FireballPresentationReactionFixture(Runtime.GetBattleRuntime(), _actor,
                reactor, _center + Vector2I.Up);
            Runtime.GetBattleRuntime().GetDamageResolver().SetEquipmentAbilityPorts(null, _reaction);
        }
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard(bool frameLongCast = false)
    {
        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        Vector2 viewport = Board._viewport_size;
        float desiredZoom = frameLongCast ? 0.75f : Mathf.Clamp(viewport.Y / 720f, 0.9f, 2f);
        Board.ZoomViewport(Mathf.RoundToInt((desiredZoom - Board.GetCameraZoom()) / 0.2f), viewport * 0.5f);
        Node2D[] tokens = _units.Where(unit => unit.unit_id != "fireball_sentinel")
            .Select(unit => Token(unit.unit_id)).Where(token => token != null).ToArray();
        Vector2 midpoint = new(tokens.Average(token => token.Position.X), tokens.Average(token => token.Position.Y));
        Vector2 current = Board.Position + midpoint * Board.GetCameraZoom();
        Board.BeginViewportPan(Vector2.Zero);
        Board.HandleViewportMouseMotion(new Vector2(viewport.X * 0.5f, viewport.Y * (frameLongCast ? 0.57f : 0.68f)) - current,
            (int)MouseButtonMask.Middle);
        Board.EndViewportPan();
        if (Board.GetViewport() is SubViewport subViewport)
            subViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await _wait.FramesAsync(2);
        // Advance production playback explicitly while the actual viewport continues drawing.
        Panel.SetProcess(false);
    }

    private async Task TestPlayback(string branch, Vector2I size, double frameDelta = 0.01)
    {
        string caseName = branch + (frameDelta > 1 ? "_stalled" : "");
        Prepare(branch); await RenderBoard(branch == "distance5");
        var beforeHp = _units.ToDictionary(unit => unit.unit_id, unit => unit.GetCurrentHp());
        var positions = _units.ToDictionary(unit => unit.unit_id, unit => Token(unit.unit_id).Position);
        var bodyPositions = _units.ToDictionary(unit => unit.unit_id, unit => Body(unit.unit_id).Position);
        Texture2D standing = Body(_actor.unit_id).Texture;
        Transform2D canvas = Board.GetViewport().CanvasTransform;
        RuntimeCommandResult outcome = _world._runtime_proxy.IssueBattleCommand(Command());
        _test.True(outcome.Ok && Panel.IsPresentationPlaying, branch + " 正式施法启动火球动画。");
        if (!Panel.IsPresentationPlaying) throw new InvalidOperationException(branch + ": playback did not start");
        BattlePresentationDelta delta = Runtime.GetLastCommandBattlePresentationDelta();
        _test.Eq(delta.Presentations<BattleGroundImpactPresentation>().Count, 1, "一次施法只发布一个范围动作。");
        BattleGroundImpactPresentation fact = delta.Presentations<BattleGroundImpactPresentation>().Single();
        _test.True(delta.ActionPresentations.Single().As<BattleGroundImpactPresentation>() != null, "火球进入共同动作队列。");
        _test.False(Panel.IsMovementPlaying, "火球不伪装成普通移动。");
        AssertBranchFacts(branch, fact);
        AssertHealth(fact, false, beforeHp);
        foreach (var unit in _units) _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]), "接触前保持每名单位的原始锚点。");
        var settledHp = _units.ToDictionary(unit => unit.unit_id, unit => unit.GetCurrentHp());
        int mp = _actor.GetCurrentMp(), ap = _actor.GetCurrentAp(), tu = _state.timeline.current_tu;
        _test.False(_world._runtime_proxy.Advance(10), "播放暂停自动推进。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "播放拒绝重复命令。");
        _world.RenderFromRuntime(false);
        AssertHealth(fact, false, beforeHp);
        var stages = new HashSet<string>();
        bool sawImpact = false;
        bool sawContact = false;
        bool sawCastPose = false, sawShake = false, sawRecoil = false, checkedLaunch = false;
        BattleFireballPresentationPlayer firstPlayer = FireballPlayer;
        _test.True(firstPlayer?.UsesCastPoses == true, "法师外观使用自带法杖水晶的施法动作帧。");
        BattleUnitAttackFrames castFrames = firstPlayer == null ? null
            : Board._controller.ResolvePresentationAttackFrames(fact.SourceBefore, firstPlayer.CastFacing);
        float tile = Board._controller.PresentationTileWidth;
        string sequence = System.Environment.GetEnvironmentVariable("MAGIC_FIREBALL_CAPTURE_SEQUENCE");
        bool captureSequence = (branch == "cross" || branch == "distance5") && frameDelta < 1 && (sequence == "1" || sequence == "720" && size.X == 1280 || sequence == "4k" && size.X == 3840);
        string sequenceStem = branch == "distance5" ? "sequence_distance5" : "sequence";
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            bool impact = (FireballPlayer?.ImpactApplied == true);
            bool contact = (FireballPlayer?.ContactStateApplied == true);
            string stage = (FireballPlayer?.FireballStage ?? BattleFireballPresentationStage.None).ToString();
            AssertHealth(fact, contact, beforeHp);
            Texture2D actorTexture = Body(_actor.unit_id)?.Texture;
            if (stage == "Charge" && !contact && castFrames != null)
                sawCastPose |= Array.IndexOf(castFrames.Textures, actorTexture) >= 0;
            if (stage == "Flight" && !checkedLaunch && FireballPlayer != null
                && Board._controller.PresentationCastPoint(Token(_actor.unit_id)) is { } castPoint)
            {
                checkedLaunch = true;
                _test.True(FireballPlayer.ProjectilePosition.DistanceTo(castPoint) < tile * 0.4f,
                    "火球从出手姿势的法杖水晶处发射。");
            }
            sawShake |= Board.GetViewport().CanvasTransform.Origin != canvas.Origin;
            if (impact && !sawImpact)
                foreach (BattleGroundImpactTarget target in fact.Targets.Where(t => t.Damage > 0
                    && t.TargetAtImpact?.IsAlive == true && t.TargetBefore.UnitId != _actor.unit_id))
                    sawRecoil |= Body(target.TargetBefore.UnitId).Position.DistanceTo(
                        bodyPositions[target.TargetBefore.UnitId]) > tile * 0.02f;
            if (contact && !sawContact)
            {
                foreach (var target in fact.UnitsAtImpact.Where(t => !t.IsAlive))
                    _test.True(Token(target.UnitId)?.Visible == true && Token(target.UnitId).Modulate.A > 0,
                        "死亡接触帧保留目标，之后再淡出。");
                sawContact = true;
            }
            if (impact)
            {
                _test.Eq((FireballPlayer?.AppliedUnitCount ?? 0), fact.Targets.Count, "全部范围目标在同一个接触帧应用结果。");
                foreach (BattleGroundImpactTarget target in fact.Targets)
                {
                    StringName id = target.TargetBefore.UnitId;
                    Control bar = Token(id)?.GetNodeOrNull<Control>("HealthBarRoot");
                    foreach (string suffix in new[] { "", "/Details" })
                    {
                        Label caption = Board.unit_layer.GetNodeOrNull<Label>("FireballDamage_" + id + suffix);
                        if (caption != null && bar != null)
                            _test.True(caption.GetGlobalRect().End.Y < bar.GetGlobalRect().Position.Y,
                                "受击数字和状态说明位于血条上方，不遮挡目标人物。");
                    }
                }
                sawImpact = true;
            }
            if (stages.Add(stage)) await SaveCapture($"{caseName}_{size.X}x{size.Y}_{stage}");
            if (captureSequence) await SaveCapture($"{sequenceStem}_{size.X}x{size.Y}_{frame:D3}");
            Panel._Process(frameDelta); await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "动画完成释放门控。");
        _test.True(stages.Contains("Charge"), "实际展示聚火阶段。");
        _test.True(sawContact, "爆炸或熄灭时应用真实反应完成态。");
        _test.Eq(sawImpact, fact.Outcome == BattleGroundImpactOutcome.Released, "仅已释放动作进入接触阶段。");
        if (fact.Outcome == BattleGroundImpactOutcome.Released)
            foreach (string stage in new[] { "Flight", "Compression", "Burst", "Embers" }) _test.True(stages.Contains(stage), stage + " 阶段不能被大帧间隔跳过。");
        foreach (var unit in _units) _test.Eq(unit.GetCurrentHp(), settledHp[unit.unit_id], "动画不二次伤害。");
        _test.Eq(_actor.GetCurrentMp(), mp, "不重复支付法力。");
        _test.Eq(_actor.GetCurrentAp(), ap, "不重复支付AP。");
        _test.Eq(_state.timeline.current_tu, tu, "不增加TU读条。");
        if (branch == "kill") _test.True(Token(_target.unit_id) == null || !Token(_target.unit_id).Visible, "击杀最终移除目标。");
        bool exploded = fact.Outcome == BattleGroundImpactOutcome.Released && fact.AllowedCells.Count > 0;
        _test.True(sawCastPose, "聚火期间施法者朝落点举杖蓄势。");
        _test.Eq(sawShake, exploded, "只有实际爆开的火球短促震动棋盘。");
        _test.Eq(Board.GetViewport().CanvasTransform, canvas, "动画结束恢复棋盘画布位置。");
        if (exploded && fact.Targets.Any(t => t.Damage > 0 && t.TargetAtImpact?.IsAlive == true
            && t.TargetBefore.UnitId != _actor.unit_id))
            _test.True(sawRecoil, "受击单位在接触帧按格宽从爆心后仰。");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
            _test.True(Body(unit.unit_id).Position.IsEqualApprox(bodyPositions[unit.unit_id]),
                "动画结束恢复人物贴图位置：" + unit.unit_id);
        if (_actor.IsAlive() && fact.SourceAfter.Facing == fact.SourceBefore.Facing)
            _test.Eq(Body(_actor.unit_id).Texture, standing, "施法动作结束恢复正式朝向站姿。");
        await _wait.FramesAsync(2);
        _test.Eq(TemporaryEffects(Board), 0, "完成释放火球、尾迹、火浪和浮字。");
        await SaveCapture($"{caseName}_{size.X}x{size.Y}_finished");
        ConsoleProcessOutput.WriteStandard($"Fireball {caseName} {size}: {fact.AllowedCells.Count} cells / {fact.Targets.Count} targets; {string.Join(",", stages)}");
    }

    private async Task TestTemplateReuse()
    {
        SkillId = "mage_searing_orb";
        float minimumZoom = Board.MinimumCameraZoom;
        try
        {
            SkillDefinition skill = Runtime.GetBattleRuntime().GetSkillDefinitionTyped(SkillId);
            var profiles = BattleAnimationProfiles.Production;
            _test.Eq(skill.CombatProfile.AnimationProfileId.ToString(), "searing_orb", "正式内容声明动画预设引用。");
            var profile = profiles.Resolve(skill.CombatProfile.AnimationProfileId, BattleAnimationTemplateKind.ProjectileBurst);
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
            {
                Prepare("cross");
                _actor.SetAnchorCoord(_aim - BattleFacingRules.Direction(facing) * 3);
                _actor.display_name = "灼热法珠施法者";
                if ((int)facing == 2) _state.GetCell(_aim).SetBaseHeight(5);
                _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
                BattleTestFixture.InstallUnits(_state, new[] { _actor }, _units.Where(unit => unit != _actor).ToArray());
                Runtime.RefreshBattleRuntimeState();
                await RenderBoard();
                // Controlled evidence framing leaves room for captions and the battle HUD.
                // Production camera defaults are restored after this authoring sample.
                Board.MinimumCameraZoom = 0.65f;
                Rect2 bounds = default;
                bool hasBounds = false;
                foreach (var unit in _units.Where(unit => unit.unit_id != "fireball_sentinel"))
                {
                    var token = Token(unit.unit_id); var body = Body(unit.unit_id);
                    Rect2 rect = body.GetRect(); Transform2D transform = token.Transform * body.Transform;
                    foreach (Vector2 corner in new[] { rect.Position, rect.End,
                        new Vector2(rect.Position.X, rect.End.Y), new Vector2(rect.End.X, rect.Position.Y) })
                    {
                        Vector2 point = transform * corner;
                        bounds = hasBounds ? bounds.Expand(point) : new Rect2(point, Vector2.Zero);
                        hasBounds = true;
                    }
                }
                Board.FrameViewportBounds(bounds.GrowIndividual(70, 360, 70, 220));
                if (Board.GetViewport() is SubViewport viewport) viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
                await _wait.FramesAsync(2);
                Transform2D canvas = Board.GetViewport().CanvasTransform;
                var outcome = _world._runtime_proxy.IssueBattleCommand(Command());
                _test.True(outcome.Ok && Panel.IsPresentationPlaying, "灼热法珠的正式命令启动共用模板。");
                if (!Panel.IsPresentationPlaying) throw new InvalidOperationException("Searing orb presentation did not start.");
                var fact = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleGroundImpactPresentation>().Single();
                _test.Eq(fact.AnimationProfileId, "searing_orb", "预设引用进入真实冻结事实。");
                _test.True(FireballPlayer != null, "复用既有投射爆发播放器，无技能专用播放器。");
                _test.Eq(FireballPlayer.CastFacing, facing, "同一个模板支持四向施法。");
                var finalHp = _units.ToDictionary(unit => unit.unit_id, unit => unit.GetCurrentHp());
                int mp = _actor.GetCurrentMp(), ap = _actor.GetCurrentAp();
                bool checkedTiming = false;
                var stages = new HashSet<BattleFireballPresentationStage>();
                for (int frame = 0; Panel.IsPresentationPlaying && frame < 300; frame++)
                {
                    var stage = FireballPlayer.FireballStage;
                    if (stages.Add(stage)) await SaveCapture($"searing_orb_{facing}_{stage}");
                    foreach (Label caption in Board.FindChildren("FireballDamage_*", "Label", true, false).OfType<Label>())
                        _test.True(caption.GetGlobalRect().Position.Y >= Board._viewport_size.Y * 0.08f,
                            "验证取景保留飘字与顶部战斗HUD之间的空间。");
                    if (!checkedTiming && frame / 120.0 > profile.ChargeSeconds + 0.01)
                    {
                        _test.Eq(stage, BattleFireballPresentationStage.Flight, "正式播放采用预设更短的聚集时间。");
                        checkedTiming = true;
                    }
                    Panel._Process(1.0 / 120); await _wait.NextFrameAsync();
                }
                _test.False(Panel.IsPresentationPlaying, "新预设正常结束并释放动作门控。");
                foreach (var stage in new[] { BattleFireballPresentationStage.Charge, BattleFireballPresentationStage.Flight,
                    BattleFireballPresentationStage.Compression, BattleFireballPresentationStage.Burst, BattleFireballPresentationStage.Embers })
                    _test.True(stages.Contains(stage), "模板保留完整阶段：" + stage);
                foreach (var unit in _units) _test.Eq(unit.GetCurrentHp(), finalHp[unit.unit_id], "模板不重复结算技能伤害。");
                _test.Eq(_actor.GetCurrentMp(), mp, "模板不重复扣除法力。");
                _test.Eq(_actor.GetCurrentAp(), ap, "模板不重复扣除行动点。");
                _test.Eq(TemporaryEffects(Board), 0, "完成后释放全部临时节点与音源。");
                _test.Eq(Board.GetViewport().CanvasTransform, canvas, "新预设完成后恢复镜头震动。");
            }
        }
        finally { SkillId = "mage_fireball"; Board.MinimumCameraZoom = minimumZoom; }
    }

    private void AssertBranchFacts(string branch, BattleGroundImpactPresentation fact)
    {
        _test.Eq(fact.SourceBefore.SpriteAssetId, _actor.battle_sprite_asset_id, "使用真实施术者外观。");
        _test.Eq(fact.OriginalTargetCoord, _aim, "保留原选中地格。");
        _test.Eq(fact.BacklashTriggered, branch == "backlash", "反噬读取真实结果。");
        if (branch == "protected_fumble")
        {
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.ProtectedFumble, "保护大失败只聚火熄灭。");
            _test.Eq(fact.Targets.Count, 0, "保护取消没有虚构受击。"); return;
        }
        if (branch == "interrupted")
        {
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Interrupted, "真实扰咒箭击倒施术者后只聚火熄灭。");
            _test.False(_actor.IsAlive(), "中断来自实际反应击杀。");
            _test.Eq(fact.Targets.Count, 0, "中断没有火球受击目标。");
            _test.Eq(fact.RawCells.Count, 0, "中断没有爆炸范围。");
            _test.Eq(_target.GetCurrentHp(), 100, "中断不伤害原目标。");
            return;
        }
        _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Released, "支付并释放的火球保留动作，包括空地与全挡。");
        _test.Eq(fact.RawCells.Count, branch is "single" or "same_cell" or "backlash" ? 1 : branch == "wide" ? 9 : 5, "当前有效等级决定单格或十字范围。");
        _test.Eq(fact.Targets.Select(t => t.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count, "同单位不因多格覆盖重复受击。");
        if (branch == "distance5")
        {
            Vector2I offset = fact.TargetCoord - fact.SourceBefore.Anchor;
            _test.Eq(Math.Abs(offset.X) + Math.Abs(offset.Y), 5, "正式命令从五格距离释放火球。");
            _test.True(fact.Targets.Any(target => target.TargetBefore.UnitId == _target.unit_id && target.Damage > 0),
                "五格落点目标受到本次实际火球伤害。");
            ConsoleProcessOutput.WriteStandard($"Fireball distance5: {fact.SourceBefore.Anchor} -> {fact.TargetCoord}; distance=5; skill level=6");
        }
        if (branch is "cross" or "wide")
        {
            _test.True(fact.Targets.Any(t => t.TargetBefore.UnitId == _actor.unit_id), "包含真实自伤。");
            _test.True(fact.Targets.Any(t => t.TargetBefore.UnitId == "fireball_ally"), "包含真实友伤。");
            _test.False(fact.Targets.Any(t => t.TargetBefore.UnitId == "fireball_corner"), "十字不误伤对角格。");
        }
        if (branch == "empty") _test.Eq(fact.Targets.Count, 0, "空地仍爆发但无伤害单位。");
        if (branch == "same_cell") _test.True(fact.Targets.Any(t => t.TargetBefore.UnitId == _actor.unit_id), "原地释放仍按结果命中自身。");
        if (branch is "save" or "independent_save")
        {
            var target = fact.Targets.Single(t => t.TargetBefore.UnitId == _target.unit_id);
            _test.True(target.DamageSaveSucceeded, "伤害豁免成功仍播放真实半伤。");
            _test.Eq(target.BurningApplied, branch == "independent_save", "灼烧由另一次豁免决定。");
            _test.Eq(target.SaveResults.Count, 2, "保存伤害与灼烧两次独立豁免。");
        }
        if (branch == "shield")
        {
            var target = fact.Targets.Single();
            _test.True(target.ShieldAbsorbed > 0, "护盾吸收有真实事实。"); _test.Eq(target.Damage, 0, "吸收量不冒充HP伤害。");
        }
        if (branch == "large_height")
        {
            _test.True(fact.Targets.Single(t => t.TargetBefore.UnitId == _target.unit_id).TargetBefore.FootprintHeights.Contains(5), "大体型保留脚底不同高度。");
            _test.True(fact.AllowedCells.Any(c => c.Height == 6), "贴地火浪保留高台高度。");
        }
        if (branch.StartsWith("barrier", StringComparison.Ordinal))
        {
            _test.True(fact.BlockedCells.Count > 0 && fact.BarrierContacts.Count > 0, "屏障裁剪包含阻断格与接触点。");
            _test.Eq(fact.AllowedCells.Count + fact.BlockedCells.Count, fact.RawCells.Count, "裁剪不新增或丢失原始地格。");
            _test.Eq(fact.TargetCoord, _aim, "屏障不把伤害锚点移到交点。");
            if (branch == "barrier_center")
            {
                _test.False(fact.AllowedCells.Any(c => c.Coord == _aim), "中心确实被挡。");
                _test.True(fact.AllowedCells.Count > 0, "中心被挡仍保留其他允许格。");
                _test.Eq(_target.GetCurrentHp(), 100, "阻断中心目标未受伤。");
                _test.True(fact.Targets.Any(t => t.TargetBefore.UnitId == "fireball_unblocked" && t.Damage > 0),
                    "中心阻断不取消允许格上的实际受击。");
            }
            if (branch == "barrier_all") _test.Eq(fact.AllowedCells.Count, 0, "全挡没有落地火浪。");
        }
        if (branch == "backlash") _test.True(fact.TargetCoord != _aim, "反噬实际偏移而非原地假爆炸。");
        if (branch == "refund") _test.True(fact.MpRefund > 0, "大成功表达真实法力返还。");
        if (branch == "nested")
        {
            _test.True(_reaction.Fired, "真实伤害结果触发了反应入口。");
            _test.True(_reaction.Applied, "真实伤害反应内执行了独立火球。");
            _test.True(_reaction.NestedImpact != null, "反应自身有实际结果，已被外层表现聚合。");
            _test.False(fact.Targets.Any(t => t.TargetBefore.UnitId == "fireball_reaction_only"),
                "反应专属目标不冒充外层火球直接目标。");
            _test.True(fact.UnitsAtImpact.Any(t => t.UnitId == "fireball_reaction_only" && !t.IsAlive),
                "反应范围外的额外死亡参与者也在共同接触点显示。");
            foreach (var unit in _units)
                _test.True(fact.UnitsAtImpact.All(t => t.UnitId != unit.unit_id || t.Hp == unit.GetCurrentHp()),
                    "共同接触快照包括全部同步反应结果，不在队列尾部回退HP。");
        }
    }

    private void AssertHealth(BattleGroundImpactPresentation fact, bool impact, IReadOnlyDictionary<StringName, int> beforeHp)
    {
        var expected = new Dictionary<StringName, int>(beforeHp);
        var dead = new HashSet<StringName>();
        if (impact) foreach (var target in fact.UnitsAtImpact)
        {
            expected[target.UnitId] = target.Hp;
            if (!target.IsAlive) dead.Add(target.UnitId);
        }
        foreach (var unit in _units)
        {
            Node2D token = Token(unit.unit_id);
            if (dead.Contains(unit.unit_id) && token == null) continue;
            _test.Eq(token?.GetNodeOrNull<Label>("HealthBarRoot/HealthBarTextLabel")?.Text, $"{expected[unit.unit_id]}/100", "血条只在共同接触点更新：" + unit.unit_id);
            if (!dead.Contains(unit.unit_id)) _test.True(token?.Visible == true, "未死亡单位保持可见。");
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
            target_coord = _actor.GetAnchorCoord() + Vector2I.Right,
        });
        using BattleEventBatch chain = runtime.IssueCommand(Command());
        _test.Eq(firstMove.Presentations<BattleMovementPresentation>().Count, 1, "混合队列首段为真实行走命令。");
        _test.Eq(chain.Presentations<BattleGroundImpactPresentation>().Count, 1, "混合队列中段为真实火球命令。");
        BattleUnitState nextActor = _state.GetUnit("fireball_sentinel");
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
            _test.True(Panel.PlayPresentation(delta.ActionPresentations), "面板接受行走/火球混合队列。");
            var order = new List<string>();
            int maximumContacts = 0;
            for (int frame = 0; Panel.IsPresentationPlaying && frame < 140; frame++)
            {
                string kind = Panel.IsMovementPlaying ? "move" : "fireball";
                if (order.Count == 0 || order[^1] != kind)
                {
                    order.Add(kind);
                    _test.Eq(completions, 0, "段间切换不提前触发完成刷新。");
                }
                maximumContacts = Math.Max(maximumContacts, (FireballPlayer?.AppliedUnitCount ?? 0));
                Panel._Process(10); // A stalled frame must retain the contact beat.
                await _wait.NextFrameAsync();
            }
            _test.Eq(string.Join(",", order), "move,fireball,move", "实际播放器保持混合动作顺序。");
            _test.True(maximumContacts > 0, "大帧间隔仍展示接触结果。");
            _test.False(Panel.IsPresentationPlaying, "混合队列最终完成。");
            _test.Eq(completions, 1, "整个混合批次只完成刷新一次。");
        }
        finally { Panel.PresentationPlaybackFinished -= Completed; }
    }

    private async Task TestCancellation()
    {
        foreach ((bool reconfigure, bool duringCast) in new[] { (false, false), (true, false), (false, true) })
        {
            Prepare("cross");
            await RenderBoard();
            Texture2D standing = Body(_actor.unit_id).Texture;
            Transform2D canvas = Board.GetViewport().CanvasTransform;
            _world._runtime_proxy.IssueBattleCommand(Command());
            if (duringCast)
            {
                // Cancel mid-swing, while the caster shows an authored cast frame.
                for (int frame = 0; frame < 12; frame++) Panel._Process(0.01);
                _test.Eq(FireballPlayer?.FireballStage, BattleFireballPresentationStage.Charge, "聚火中途取消火球。");
                _test.True(Body(_actor.unit_id).Texture != standing, "取消前施法者处于施法动作帧。");
            }
            else
            {
                for (int frame = 0; Panel.IsPresentationPlaying && (FireballPlayer?.AppliedUnitCount ?? 0) < 1 && frame < 100; frame++)
                    Panel._Process(0.01);
                _test.True((FireballPlayer?.AppliedUnitCount ?? 0) > 0, "范围接触后中断真实火球。");
                _test.True(Board.GetViewport().CanvasTransform != canvas, "取消前棋盘处于爆炸震动中。");
            }
            if (reconfigure) Board.Configure(new BattleBoardSnapshotBuilder().Build(_state), _actor.GetAnchorCoord());
            else Panel.HideBattle();
            _test.False(Panel.IsPresentationPlaying, "隐藏面板和重建棋盘都取消火球队列。");
            _world.RenderFromRuntime(false);
            await _wait.FramesAsync(2);
            _test.False(Panel.IsPresentationPlaying, "取消后刷新不会重播旧链。");
            _test.Eq(TemporaryEffects(Board), 0, "取消清理所有火焰与接触效果。");
            _test.Eq(Board.GetViewport().CanvasTransform, canvas, "取消恢复棋盘画布位置。");
            if (!reconfigure) _test.Eq(Body(_actor.unit_id).Texture, standing, "取消恢复施法者正式站姿。");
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
        _test.Eq(delta.Presentations<BattleGroundImpactPresentation>().Count, 0, "拒绝施法不产生火球事实。");
        _test.False(Panel.IsPresentationPlaying, "被拒绝的命令不播放成功火球。");
        _test.Eq(_target.GetCurrentHp(), 100, "失败命令不伤害目标。");
        _test.Eq(_actor.GetCurrentAp(), ap, "失败命令不支付 AP。");
        _test.Eq(_actor.GetCurrentMp(), 0, "失败命令不改变法力。");
        _test.Eq(_actor.GetCooldownTyped(SkillId), cooldown, "失败命令不进入冷却。");
    }

    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());
    private Sprite2D Body(StringName id) => Token(id)?.GetNodeOrNull<Sprite2D>("UnitSprite");
    private BattleCommand Command() => new()
    {
        CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id, skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_unit_id = "",
        target_coord = _aim,
    };

    private static BattleUnitState Unit(string id, string faction, Vector2I coord, StringName sprite)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 100);
        unit.battle_sprite_asset_id = sprite;
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.attribute_snapshot.SetValue("base_attack_bonus", 0);
        unit.attribute_snapshot.SetValue("attack_bonus", 0);
        unit.attribute_snapshot.SetValue("constitution", 10);
        return unit;
    }

    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("Fireball", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task SaveCapture(string name)
    {
        if (DisplayServer.GetName() == "headless") return;
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_FIREBALL_CAPTURE_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生火球画面。");
    }

    private sealed partial class FireballSaveResolver : FixedRollDamageResolver
    {
        private readonly int _roll;
        internal FireballSaveResolver(int roll) => _roll = roll;
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState sourceUnit,
            BattleUnitState targetUnit, IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context)
            => base.ResolveEffects(sourceUnit, targetUnit, effects,
                (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { _roll }));
    }
}
