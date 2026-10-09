using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Production command -> detached ranged-shot facts -> production board player.
// Native captures are a controlled rendering fixture, not a natural player journey.
public partial class run_far_horizon_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "archer_far_horizon";
    private const string ProfileId = "far_horizon";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _target;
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
            string directory = $"user://test_far_horizon/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享测试世界。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();
            new DisplaySettingsService().ApplySettings(new(new(1280, 720), false), Root);
            await _wait.FramesAsync(3);

            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await CheckPlayback("hit", facing, facing == BattleFacing.East ? 7 : facing == BattleFacing.North ? 5 : 3,
                    facing == BattleFacing.North ? 5 : 4);
            foreach (string branch in new[] { "miss", "critical", "shield", "kill", "barrier" })
                await CheckPlayback(branch, BattleFacing.East, branch == "critical" ? 4 : 5, 4);
            await CheckCancellation(false);
            await CheckCancellation(true);
            await CheckRejected();
            CheckProfileContract();
        }
        catch (Exception exception)
        {
            _test.Fail($"Far Horizon presentation: {exception}");
        }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享存档。");
            RequestTestExit(_test.Finish("Far Horizon presentation regression"));
        }
    }

    private void Prepare(string branch, BattleFacing facing, int distance, int height)
    {
        foreach (var cell in _state.Cells())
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
        Vector2I center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        Vector2I direction = BattleFacingRules.Direction(facing);
        Vector2I targetCoord = center;
        Vector2I actorCoord = center - direction * distance;
        if (distance == 7)
        {
            actorCoord = center;
            if (direction.X > 0) actorCoord.X = 0;
            else if (direction.X < 0) actorCoord.X = _state.map_size.X - 1;
            if (direction.Y > 0) actorCoord.Y = 0;
            else if (direction.Y < 0) actorCoord.Y = _state.map_size.Y - 1;
            targetCoord = actorCoord + direction * distance;
            _test.True(targetCoord.X >= 0 && targetCoord.X < _state.map_size.X
                && targetCoord.Y >= 0 && targetCoord.Y < _state.map_size.Y,
                "正式棋盘容纳7格最大射程取景。");
        }
        _actor = BattleTestFixture.BuildUnit("far_horizon_actor", "player", actorCoord, 2, 100);
        _actor.display_name = "天际远射";
        _actor.battle_sprite_asset_id = "battle.unit.player.archer";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacing.West);
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, 0, preserveZero: true);
        _actor.attribute_snapshot.SetValue("aura_max", 20);
        _actor.attribute_snapshot.SetValue("armor_class", 10);
        _actor.attribute_snapshot.SetValue("strength", 10);
        _actor.attribute_snapshot.SetValue("agility", 14);
        _actor.attribute_snapshot.SetValue("perception", 14);
        _actor.attribute_snapshot.SetValue("proficiency_bonus", 2);
        _actor.UnlockCombatResource("aura");
        _actor.SetCurrentAura(20);
        _actor.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped",
            weapon_item_id = "test_bow",
            weapon_profile_type_id = "shortbow",
            weapon_family = "bow",
            weapon_range_type = "ranged",
            weapon_attack_range = 8,
            weapon_current_grip = "one_handed",
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
            weapon_physical_damage_tag = "physical_pierce",
        });
        _target = BattleTestFixture.BuildUnit("far_horizon_target", "enemy", targetCoord, 2, branch == "kill" ? 5 : 100);
        _target.display_name = "训练守卫";
        _target.battle_sprite_asset_id = "battle.unit.player.shield_warrior";
        _target.attribute_snapshot.SetValue("armor_class", 10);
        _state.GetCell(targetCoord).SetBaseHeight(height);
        if (branch == "shield")
            _target.ReplaceShieldStateTyped(40, 40, 100, "test_shield", _target.unit_id, "test");
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "far_horizon_barrier",
                ProfileId = "far_horizon_barrier",
                DisplayName = "投射屏障",
                SourceUnitId = _target.unit_id,
                AnchorCoord = targetCoord - direction,
                RadiusCells = 0,
                AreaPattern = "diamond",
                RemainingTu = 100,
                CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "active", DisplayName = "屏障" } });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        var sentinel = BattleTestFixture.BuildUnit("far_horizon_sentinel", "enemy", Vector2I.Zero, 2, 100);
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { _target, sentinel });
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), branch == "miss"
            ? new FixedMissOneDamageResolver()
            : branch == "critical" ? new FixedCriticalOneDamageResolver() : new FixedHitMaxDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), branch == "miss"
            ? new FixedMissResolver() : branch == "critical" ? new FixedCriticalHitResolver() : new FixedHitResolver());
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();
    }

    private async Task Render()
    {
        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        BattlePresentationTestFraming.Fit(Board, (Token(_actor), Vector2.Zero), (Token(_target), Vector2.Zero));
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
    }

    private BattleCommand Command() => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = _actor.unit_id,
        skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
        target_unit_id = _target.unit_id,
        target_coord = _target.GetAnchorCoord(),
    };

    private BattleRangedShotPresentation Issue()
    {
        _test.True(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "正式命令预览允许天际远射。");
        _test.True(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "正式天际远射执行成功。");
        var facts = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleRangedShotPresentation>();
        _test.Eq(facts.Count, 1, "单发只发布一个远程动作事实。");
        _test.True(Panel.IsPresentationPlaying, "正式命令自动进入公共动作队列。");
        return facts.Single();
    }

    private async Task CheckPlayback(string branch, BattleFacing facing, int distance, int height)
    {
        Prepare(branch, facing, distance, height);
        await Render();
        int beforeHp = _target.GetCurrentHp();
        var fact = Issue();
        _test.Eq(fact.AttackFacing, facing, "攻击帧使用真实目标方向。");
        _test.Eq(fact.AnimationProfileId, ProfileId, "天际远射预设进入冻结动作。");
        _test.Eq(fact.TargetBefore.Height, height, "事实保存目标实际高度。");
        _test.True(fact.UsesArrow, "当前弓武器使用实体箭矢与弓口脚点。");
        int hp = _target.GetCurrentHp(), ap = _actor.GetCurrentAp(), aura = _actor.GetCurrentAura();
        int tu = _state.timeline.current_tu;
        _test.Eq(ap, 0, "正式技能只扣2 AP。");
        _test.Eq(aura, 19, "正式技能只扣1斗气。");
        _test.False(_world._runtime_proxy.Advance(10), "动画期间暂停战斗时间。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "动画期间不能重复发射。");
        _test.Eq(fact.Blocked, branch == "barrier", "事实保存实际屏障结果。");
        if (branch == "hit") _test.Eq(fact.Damage, 15, "固定15点穿刺伤害保持原玩法结算。");
        if (branch == "miss") _test.False(fact.Hit, "真实落空结果。");
        if (branch == "critical") _test.True(fact.CriticalHit, "真实暴击结果。");
        if (branch == "shield") _test.True(fact.ShieldAbsorbed > 0 && fact.Damage == 0, "实际护盾吸收。");
        if (branch == "kill") _test.False(fact.TargetAtImpact.IsAlive, "实际击倒。");

        var phases = new HashSet<BattleActionPresentationStage>();
        var poses = new HashSet<Texture2D>();
        string name = $"far_horizon_{branch}_{facing}_{distance}_{height}";
        bool sequence = branch == "hit" && facing == BattleFacing.East
            && System.Environment.GetEnvironmentVariable("MAGIC_FAR_HORIZON_CAPTURE_SEQUENCE") == "1";
        bool contactChecked = false;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 220; frame++)
        {
            var stage = Board._controller.CurrentActionStage;
            bool first = phases.Add(stage);
            bool impact = Board._controller.PresentationImpactApplied;
            _test.Eq(Token(_target).TokenHealthText().Text,
                $"{(impact ? fact.TargetAtImpact.Hp : beforeHp)}/{fact.TargetBefore.MaxHp}",
                "箭到达前保留旧生命，接触后显示结算值。");
            if (Token(_actor).TokenBody()?.Texture is { } texture) poses.Add(texture);
            if (impact && !contactChecked)
            {
                contactChecked = true;
                var caption = Board.unit_layer.GetNodeOrNull<BattleDamageCaption>("RangedShotResult");
                _test.True(caption != null, "接触时产生统一结果飘字。");
                string details = caption?.GetNodeOrNull<Label>("Details")?.Text ?? "";
                if (fact.Damage > 0) _test.True(details.Contains("穿刺"), "飘字使用实际穿刺伤害类型。");
                if (branch != "barrier")
                    _test.True(caption.Position.Y < Board._controller.PresentationCaptionAnchor(Token(_target)).Y,
                        "伤害文字位于实际血条上方。");
            }
            if (sequence || first || frame is 30 or 40)
                await Capture(sequence ? $"hit_sequence_{frame:D3}" : $"{name}_{frame:D3}");
            Panel._Process(0.02);
            await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "动画与最终同步完整结束。");
        _test.True(phases.Contains(BattleActionPresentationStage.Anticipation)
            && phases.Contains(BattleActionPresentationStage.Strike)
            && phases.Contains(BattleActionPresentationStage.Recovery) && contactChecked,
            "长蓄势、远射、接触和收势均可见。");
        _test.True(poses.Count >= 5, "真实四向拉弓松弦动作帧，非待机平移。");
        _test.Eq(_target.GetCurrentHp(), hp, "动画不重复伤害。");
        _test.Eq(_actor.GetCurrentAp(), ap, "动画不重复扣AP。");
        _test.Eq(_actor.GetCurrentAura(), aura, "动画不重复扣斗气。");
        _test.Eq(_state.timeline.current_tu, tu, "动画不推进TU。");
        AssertCleanup(fact);
        int frozen = fact.TargetAfter.Hp;
        _target.SetCurrentHp(42);
        _test.Eq(fact.TargetAfter.Hp, frozen, "展示事实与运行时单位分离。");
    }

    private void AssertCleanup(BattleRangedShotPresentation fact)
    {
        _test.False(Board.unit_layer.GetChildren().Any(node => node.Name.ToString().StartsWith("RangedShot")),
            "释放全部临时特效、飘字和音源。");
        _test.Eq(Token(_actor).GetMeta("facing").AsInt32(), (int)fact.SourceAfter.Facing, "恢复正式防御朝向。");
        if (Token(_target) is { } target) _test.Eq(target.Modulate, Colors.White, "清除目标死亡透明度。");
        else _test.False(fact.TargetAfter.IsAlive, "只有正式死亡的目标会被最终同步移除。");
        if (Token(_actor).TokenBody() is { Texture: BattleUnitSpriteTexture art } body)
            _test.True((body.Position + (art.GroundAnchor - art.GetSize() * .5f) * body.Scale)
                .IsEqualApprox(Board._controller.PresentationGroundBias), "恢复脚锚而非悬空。");
    }

    private async Task CheckCancellation(bool afterContact)
    {
        Prepare("hit", BattleFacing.South, 3, 4);
        await Render();
        var fact = Issue();
        if (afterContact)
            for (int i = 0; !Board._controller.PresentationImpactApplied && i < 120; i++) Panel._Process(0.02);
        Panel.CancelPresentationPlayback();
        await _wait.FramesAsync(2);
        AssertCleanup(fact);
        _test.Eq(Token(_target).TokenHealthText().Text, $"{fact.TargetAfter.Hp}/{fact.TargetAfter.MaxHp}",
            "接触前后取消都同步已结算生命。");
    }

    private async Task CheckRejected()
    {
        Prepare("hit", BattleFacing.East, 5, 4);
        _actor.SetCurrentAura(0);
        await Render();
        _test.False(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "斗气不足拒绝预览。");
        _world._runtime_proxy.IssueBattleCommand(Command());
        _test.False(Panel.IsPresentationPlaying, "拒绝命令不播放拉弓。");
        _test.Eq(_actor.GetCurrentAp(), 2, "拒绝命令不扣AP。");
    }

    private void CheckProfileContract()
    {
        SkillDefinition production = Runtime.GetBattleRuntime().GetSkillDefinitionTyped(SkillId);
        _test.True(BattleRangedShotContentRules.Supports(production),
            "生产天际远射的固定伤害攻击满足单发远射资格。");
        CombatEffectDefinition damage = production.CombatProfile.EffectDefinitions.Single();
        _test.True(damage.Power == 15 && !damage.AddWeaponDice && !damage.ResolveAsWeaponAttack,
            "表现资格不把固定15点伤害改成武器骰伤害。");
        _test.False(BattleRangedShotContentRules.Supports(BuildEligibilityProbe("direct_effect", 0)),
            "direct-effect 固定伤害不能误接攻击检定射击表现。");
        _test.False(BattleRangedShotContentRules.Supports(BuildEligibilityProbe("", 12)),
            "豁免型固定伤害不能误接攻击检定射击表现。");
        var profile = BattleAnimationProfiles.Production.Resolve(ProfileId, BattleAnimationTemplateKind.RangedShot);
        _test.Eq(profile.Template, BattleAnimationTemplateKind.RangedShot, "预设使用远程射击模板。");
    }

    private static SkillDefinition BuildEligibilityProbe(StringName attackResolutionMode, int saveDc)
    {
        using var effect = new CombatEffectDef
        {
            effect_type = "damage",
            power = 15,
            damage_tag = "physical_pierce",
            save_dc = saveDc,
            save_ability = saveDc > 0 ? "agility" : "",
        };
        using var combat = new CombatSkillDef
        {
            skill_id = "far_horizon_eligibility_probe",
            target_mode = "unit",
            target_team_filter = "enemy",
            target_selection_mode = "single_unit",
            min_target_count = 1,
            max_target_count = 1,
            range_value = 7,
            area_pattern = "single",
            projectile_kind = "current_weapon",
            attack_resolution_mode = attackResolutionMode,
        };
        combat.effect_defs.Add(effect);
        using var skill = new SkillDef
        {
            skill_id = combat.skill_id,
            max_level = 1,
            combat_profile = combat,
        };
        return SkillDefinition.FromDiagnosticFixture(skill);
    }

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_FAR_HORIZON_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生天际远射画面。");
    }
}
