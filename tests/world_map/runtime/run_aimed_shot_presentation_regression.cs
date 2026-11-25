using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Real command -> detached facts -> world/panel/board. Native captures are a
// controlled production-renderer fixture, not a natural gameplay journey.
public partial class run_aimed_shot_presentation_regression : LifecycleTestSceneTree
{
    private enum ShotKind { Aimed, Pinning, ArmorPiercer }
    private ShotKind _shot;
    private bool _pinning => _shot == ShotKind.Pinning;
    private bool _armorPiercer => _shot == ShotKind.ArmorPiercer;
    private StringName SkillId => _armorPiercer ? "archer_armor_piercer" : _pinning ? "archer_pinning_shot" : "archer_aimed_shot";
    private string ProfileId => _armorPiercer ? "armor_piercer" : _pinning ? "pinning_shot" : "aimed_shot";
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
            string directory = $"user://test_aimed_shot/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享测试世界。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world); await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false); Runtime.CommandConfirmBattleStartTyped(); _state = Runtime.GetBattleState();
            new DisplaySettingsService().ApplySettings(new(new(1280, 720), false), Root);
            await _wait.FramesAsync(3);
            foreach (ShotKind shot in Enum.GetValues<ShotKind>())
            {
                _shot = shot;
                foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                    await CheckPlayback("hit", facing, facing == BattleFacing.East ? 4 : 3, facing == BattleFacing.North ? 5 : 4);
                foreach (string branch in new[] { "miss", "critical", "shield", "kill", "barrier", "locked" })
                    await CheckPlayback(branch, BattleFacing.East, branch == "critical" ? 1 : 3, 4);
                if (_pinning)
                    foreach (string branch in new[] { "level3", "stagger", "miss_existing", "refresh" })
                        await CheckPlayback(branch, BattleFacing.East, 3, 4);
                else if (_armorPiercer)
                    foreach (string branch in new[] { "level1", "level3", "level4", "max_level", "miss_existing", "refresh" })
                        await CheckPlayback(branch, BattleFacing.East, 3, 4);
                else await CheckPlayback("natural", BattleFacing.East, 3, 4);
                await CheckCancellation(false); await CheckCancellation(true);
                await CheckRejected();
                CheckProfileContract();
            }
        }
        catch (Exception exception) { _test.Fail($"Ranged shot presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享存档。");
            RequestTestExit(_test.Finish("Ranged shot presentation regression (aimed + pinning + armor piercer)"));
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
        _actor = BattleTestFixture.BuildUnit("aimed_actor", "player", center - direction * distance, 2, 100);
        _actor.display_name = _armorPiercer ? "破甲箭" : _pinning ? "钉射" : "精准射击";
        _actor.battle_sprite_asset_id = branch == "natural" ? "" : "battle.unit.player.archer";
        _actor.control_mode = "manual"; _actor.SetFacing(BattleFacing.West);
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, branch switch { "stagger" or "max_level" => 5,
            "level4" => 4, "level3" => 3, "level1" => 1, _ => 0 }, preserveZero: true);
        _actor.attribute_snapshot.SetValue("stamina_max", 200);
        _actor.attribute_snapshot.SetValue("armor_class", 10);
        _actor.attribute_snapshot.SetValue("strength", 10);
        _actor.attribute_snapshot.SetValue("agility", 14);
        _actor.attribute_snapshot.SetValue("perception", 14);
        _actor.attribute_snapshot.SetValue("proficiency_bonus", 2);
        _actor.UnlockCombatResource("stamina"); _actor.SetCurrentStamina(200);
        if (branch == "natural")
        {
            _actor.enemy_template_id = "mist_harrier";
            Runtime.GetBattleRuntime()._unit_factory.RefreshWeaponProjection(_actor);
        }
        else
        {
            NativePresentationEquipmentFixture.EquipAuthoredWeapon(Runtime, _actor, "aimed_archer_member", "ash_longbow");
        }
        _target = BattleTestFixture.BuildUnit("aimed_target", "enemy", center, 2, branch == "kill" ? 5 : 100);
        _target.display_name = "训练守卫"; _target.battle_sprite_asset_id = "battle.unit.player.shield_warrior";
        _target.attribute_snapshot.SetValue("armor_class", 10);
        if (branch is "miss_existing" or "refresh")
            _target.SetStatusEffect(new BattleStatusEffectState { status_id = _armorPiercer ? "armor_break" : "pinned",
                duration = 5, stacks = 1, power = 1 });
        _state.GetCell(center).SetBaseHeight(height);
        if (branch == "shield") _target.ReplaceShieldStateTyped(40, 40, 100, "test_shield", _target.unit_id, "test");
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "aimed_barrier", ProfileId = "aimed_barrier", DisplayName = "投射屏障",
                SourceUnitId = _target.unit_id, AnchorCoord = center - direction, RadiusCells = 0,
                AreaPattern = "diamond", RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "active", DisplayName = "屏障" } });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        if (branch == "locked")
            _actor.SetStatusEffect(new BattleStatusEffectState { status_id = "facing_lock_test",
                duration = 100, stacks = 1, lock_facing = true });
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        var sentinel = BattleTestFixture.BuildUnit("aimed_sentinel", "enemy", Vector2I.Zero, 2, 100);
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { _target, sentinel });
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _actor.unit_id; _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), branch.StartsWith("miss")
            ? new FixedMissOneDamageResolver() : branch == "critical" ? new FixedCriticalOneDamageResolver() : new FixedHitMaxDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), branch.StartsWith("miss")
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
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_unit_id = _target.unit_id,
        target_coord = _target.GetAnchorCoord(),
    };

    private BattleRangedShotPresentation Issue()
    {
        _test.True(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "正式命令预览允许射击。");
        _test.True(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "正式射击执行成功。");
        var facts = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleRangedShotPresentation>();
        _test.Eq(facts.Count, 1, "单发只发布一个远程动作事实。");
        _test.True(Panel.IsPresentationPlaying, "正式命令自动进入公共动作队列。");
        return facts.Single();
    }

    private async Task CheckPlayback(string branch, BattleFacing facing, int distance, int height)
    {
        Prepare(branch, facing, distance, height); await Render();
        int beforeHp = _target.GetCurrentHp();
        var fact = Issue();
        _test.Eq(fact.AttackFacing, facing, "攻击帧使用真实目标方向。");
        _test.Eq(fact.AnimationProfileId, ProfileId, "内容预设进入冻结动作。");
        _test.Eq(fact.TargetBefore.Height, height, "事实保存目标实际高差。");
        int hp = _target.GetCurrentHp(), ap = _actor.GetCurrentAp(), stamina = _actor.GetCurrentStamina(), tu = _state.timeline.current_tu;
        _test.Eq(stamina, _armorPiercer ? 170 : _pinning ? 176 : 180, "正式技能只扣一次已配置的体力。");
        _test.Eq(ap, 1, "正式技能只扣1AP。");
        _test.False(_world._runtime_proxy.Advance(10), "动画期间暂停战斗时间。");
        _test.False(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "动画期间不能重复发射。");
        _test.Eq(fact.Blocked, branch == "barrier", "事实保存实际屏障结果。");
        if (branch.StartsWith("miss")) _test.False(fact.Hit, "真实落空结果。");
        if (branch == "critical") _test.True(fact.CriticalHit, "真实暴击结果。");
        if (branch == "shield") _test.True(fact.ShieldAbsorbed > 0 && fact.Damage == 0, "实际护盾吸收。");
        if (branch == "kill") _test.False(fact.TargetAtImpact.IsAlive, "实际击倒。");
        var attempted = !_pinning ? BattleRangedShotControl.None : branch == "stagger"
            ? BattleRangedShotControl.Stagger : BattleRangedShotControl.Pin;
        bool controlApplied = _pinning && !branch.StartsWith("miss") && branch is not ("kill" or "barrier");
        _test.Eq(fact.ControlAttempt, attempted, "当前等级效果决定瞄准意图。");
        _test.Eq(fact.ControlApplied, controlApplied ? attempted : BattleRangedShotControl.None,
            $"{ProfileId}/{branch}: 控制事实来自本次结算，不能借用目标已有状态。");
        _test.Eq(fact.ControlDurationTu, controlApplied ? branch == "level3" ? 60 : 40 : 0, "冻结实际控制持续时间。");
        if (controlApplied) _test.True(_target.HasStatusEffect(branch == "stagger" ? "staggered" : "pinned"), "正式状态已生效。");
        bool armorBreakApplied = _armorPiercer && !branch.StartsWith("miss") && branch is not ("kill" or "barrier");
        _test.Eq(fact.ArmorBreakAttempt, _armorPiercer, "破甲意图与当前效果相符，不影响钉射的脚部瞄准。");
        _test.Eq(fact.ArmorBreakAtImpact != null, armorBreakApplied, $"{ProfileId}/{branch}: 本次破甲事实与状态生效一致。");
        if (armorBreakApplied)
        {
            int penalty = branch == "max_level" ? 4 : 2;
            int duration = branch switch { "level1" => 60, "level3" or "level4" => 80, "max_level" => 100, _ => 40 };
            _test.Eq(fact.ArmorBreakAtImpact.ArmorClassPenalty, penalty, "冻结实际AC减值，满级加深。");
            _test.Eq(fact.ArmorBreakAtImpact.DurationTu, duration, "破甲时长取实际状态。");
            _test.Eq(BattleHitResolver.GetArmorBreakPenalty(_target), penalty, "展示与正式命中检定共享破甲口径。");
            _test.Eq(_target.GetStatusEffect("armor_break").duration, duration, "正式状态的持续时间正确。");
        }
        var phases = new HashSet<BattleActionPresentationStage>();
        var poses = new HashSet<Texture2D>();
        string name = $"{ProfileId}_{branch}_{facing}_{distance}_{height}";
        string captureProfile = System.Environment.GetEnvironmentVariable("MAGIC_RANGED_SHOT_CAPTURE_PROFILE");
        bool sequence = (string.IsNullOrEmpty(captureProfile) ? _pinning : ProfileId == captureProfile)
            && branch is "hit" or "stagger" or "max_level" && facing == BattleFacing.East
            && System.Environment.GetEnvironmentVariable("MAGIC_RANGED_SHOT_CAPTURE_SEQUENCE") == "1";
        bool contactChecked = false;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 200; frame++)
        {
            var stage = Board._controller.CurrentActionStage;
            bool first = phases.Add(stage);
            bool impact = Board._controller.PresentationImpactApplied;
            _test.Eq(Token(_target).TokenHealthText().Text, $"{(impact ? fact.TargetAtImpact.Hp : beforeHp)}/{fact.TargetBefore.MaxHp}",
                "箭到达前保留旧血量，接触后显示结算值。");
            if (Token(_actor).TokenBody()?.Texture is { } texture) poses.Add(texture);
            if (impact && !contactChecked)
            {
                contactChecked = true;
                var caption = Board.unit_layer.GetNodeOrNull<BattleDamageCaption>("RangedShotResult");
                _test.True(caption != null, "接触时产生统一结果飘字。");
                string details = caption?.GetNodeOrNull<Label>("Details")?.Text ?? "";
                _test.Eq(details.Contains("钉足") || details.Contains("踉跄"), controlApplied, "控制飘字与实际状态一致。");
                if (controlApplied) _test.True(details.Contains(branch == "stagger" ? "踉跄" : "钉足"), "满级展示踉跄，其他等级展示钉足。");
                _test.Eq(details.Contains("破甲"), armorBreakApplied, "旧破甲不能让本次落空显示为成功。");
                if (armorBreakApplied) _test.True(details.Contains($"AC −{fact.ArmorBreakAtImpact.ArmorClassPenalty}")
                    && details.Contains($"{fact.ArmorBreakAtImpact.DurationTu} TU"), "飘字准确显示实际破甲幅度与持续时间。");
                if (branch != "barrier") _test.True(caption.Position.Y < Board._controller.PresentationCaptionAnchor(Token(_target)).Y,
                    "伤害文字位于实际血条上方。");
            }
            if (sequence || first || frame is 26 or 36) await Capture(sequence ? $"{branch}_sequence_{frame:D3}" : name + "_" + frame);
            Panel._Process(0.02); await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "动画与最终同步完整结束。");
        _test.True(phases.Contains(BattleActionPresentationStage.Anticipation) && phases.Contains(BattleActionPresentationStage.Strike)
            && phases.Contains(BattleActionPresentationStage.Recovery) && contactChecked, "起手、飞行、接触、收势均可见。");
        if (branch != "natural") _test.True(poses.Count >= 5, "真实四向拉弓松弦动作帧，非待机平移。");
        _test.Eq(_target.GetCurrentHp(), hp, "动画不重复伤害。"); _test.Eq(_actor.GetCurrentAp(), ap, "动画不重复扣AP。");
        _test.Eq(_actor.GetCurrentStamina(), stamina, "动画不重复扣体力。"); _test.Eq(_state.timeline.current_tu, tu, "动画不推进TU。");
        AssertCleanup(fact);
        int frozen = fact.TargetAfter.Hp; _target.SetCurrentHp(42);
        _test.Eq(fact.TargetAfter.Hp, frozen, "展示事实与运行时单位分离。");
        if (armorBreakApplied)
        {
            var armorBreak = fact.ArmorBreakAtImpact;
            _target.EraseStatusEffect("armor_break");
            _test.Eq(fact.ArmorBreakAtImpact, armorBreak, "之后清除状态不改变冻结的破甲结果。");
        }
    }

    private void AssertCleanup(BattleRangedShotPresentation fact)
    {
        _test.False(Board.unit_layer.GetChildren().Any(node => node.Name.ToString().StartsWith("RangedShot")), "释放全部临时特效、飘字和音源。");
        _test.Eq(Token(_actor).GetMeta("facing").AsInt32(), (int)fact.SourceAfter.Facing, "恢复正式防御朝向。");
        if (Token(_target) is { } target) _test.Eq(target.Modulate, Colors.White, "清除目标死亡透明度。");
        else _test.False(fact.TargetAfter.IsAlive, "只有正式死亡的目标会被最终同步移除。");
        if (Token(_actor).TokenBody() is { Texture: BattleUnitSpriteTexture art } body)
            _test.True((body.Position + (art.GroundAnchor - art.GetSize() * .5f) * body.Scale)
                .IsEqualApprox(Board._controller.PresentationGroundBias), "恢复脚锚而非悬空。");
    }

    private async Task CheckCancellation(bool afterContact)
    {
        Prepare("hit", BattleFacing.South, 3, 4); await Render(); var fact = Issue();
        if (afterContact)
            for (int i = 0; !Board._controller.PresentationImpactApplied && i < 100; i++) Panel._Process(0.02);
        Panel.CancelPresentationPlayback();
        await _wait.FramesAsync(2);
        AssertCleanup(fact);
        _test.Eq(Token(_target).TokenHealthText().Text, $"{fact.TargetAfter.Hp}/{fact.TargetAfter.MaxHp}", "取消也同步已结算生命。");
    }

    private async Task CheckRejected()
    {
        Prepare("hit", BattleFacing.East, 3, 4); _actor.SetCurrentAp(0); await Render();
        _test.False(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "AP不足拒绝预览。");
        _world._runtime_proxy.IssueBattleCommand(Command());
        _test.False(Panel.IsPresentationPlaying, "拒绝命令不播放拉弓。");

        Prepare("hit", BattleFacing.East, 6, 4);
        await Render();
        int ap = _actor.GetCurrentAp();
        int stamina = _actor.GetCurrentStamina();
        int hp = _target.GetCurrentHp();
        BattleCommand command = Command();
        BattlePreview preview = _world._runtime_proxy.PreviewBattleCommand(command);
        try
        {
            _test.False(preview.allowed, "超过正式长弓射程的目标应被预览拒绝。");
            _world._runtime_proxy.IssueBattleCommand(command);
            _test.False(Panel.IsPresentationPlaying, "超出射程不发布射击动画。");
            _test.Eq(_actor.GetCurrentAp(), ap, "射程拒绝保留行动点。");
            _test.Eq(_actor.GetCurrentStamina(), stamina, "射程拒绝保留体力。");
            _test.Eq(_target.GetCurrentHp(), hp, "射程拒绝保留目标生命。");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void CheckProfileContract()
    {
        var profiles = BattleAnimationProfiles.Production;
        _test.Eq(profiles.Resolve(ProfileId, BattleAnimationTemplateKind.RangedShot).Template,
            BattleAnimationTemplateKind.RangedShot, "预设使用远程射击模板。");
        var sample = BattleAnimationPreviewSample.Create(new(_armorPiercer ? BattleAnimationPreviewKind.ArmorPiercer
            : _pinning ? BattleAnimationPreviewKind.PinningShot : BattleAnimationPreviewKind.AimedShot,
            BattleAnimationPreviewResult.Miss, "battle.unit.player.archer", BattleFacing.North, 4, 1, 1));
        _test.True(sample.Action is BattleRangedShotPresentation { Hit: false, Damage: 0 }, "制作工具提供真实模板的落空样例。");
        _test.True(sample.Action is BattleRangedShotPresentation { ControlApplied: BattleRangedShotControl.None }, "落空样例不虚构控制。");
        _test.True(sample.Action is BattleRangedShotPresentation { ArmorBreakAtImpact: null }, "落空样例不虚构破甲。");
    }

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_RANGED_SHOT_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        string profile = System.Environment.GetEnvironmentVariable("MAGIC_RANGED_SHOT_CAPTURE_PROFILE");
        if (!string.IsNullOrEmpty(profile) && profile != ProfileId) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生射击画面。");
    }
}
