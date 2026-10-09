using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled production-scene fixture: every core branch starts with the real
// mage_force_lance command and consumes its frozen presentation fact.
public partial class run_force_lance_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_force_lance";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor;
    private BattleUnitState[] _targets = Array.Empty<BattleUnitState>();
    private Vector2I _direction;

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
            _wait = new(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_force_lance_presentation/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享世界。");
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
            bool fourK = System.Environment.GetEnvironmentVariable("MAGIC_FORCE_LANCE_4K") == "1";
            new DisplaySettingsService().ApplySettings(
                new(fourK ? new Vector2I(3840, 2160) : new Vector2I(1280, 720), false), Root);
            await _wait.FramesAsync(3);

            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await CheckPlayback("hit", facing);
            foreach (string branch in new[] { "miss_second", "shield", "critical", "kill",
                "ally_stop", "barrier_stop", "range_end", "height", "near", "far" })
                await CheckPlayback(branch, BattleFacing.East);
            await CheckCancellation(false);
            await CheckCancellation(true);
            CheckPreviewSamples();
        }
        catch (Exception exception)
        {
            _test.Fail($"Force lance presentation: {exception}");
        }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享存档。");
            RequestTestExit(_test.Finish("Force lance presentation regression"));
        }
    }

    private void Prepare(string branch, BattleFacing facing)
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
        _state.ReplaceLayeredBarrierFieldsTyped(
            Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());

        _direction = BattleFacingRules.Direction(facing);
        Vector2I center = _state.map_size / 2;
        Vector2I source = branch == "far"
            ? EdgeStart(center, _state.map_size, _direction)
            : center - _direction * 4;
        _actor = Unit("force_lance_actor", "player", source, 500,
            "battle.unit.player.mage");
        _actor.display_name = "力场矛施术者";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacing.West);
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, 7);
        _actor.attribute_snapshot.SetValue("mp_max", 1000);
        _actor.attribute_snapshot.SetValue("intelligence", 18);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        _actor.SetCurrentMp(1000);
        _actor.SetCurrentAp(2);

        int firstDistance = branch == "near" ? 1 : branch == "far" ? 6 : 2;
        int secondDistance = branch == "near" ? 3 : branch == "far" ? 8 : 5;
        int thirdDistance = branch == "near" ? 6 : branch == "far" ? 11 : 8;
        int firstHp = branch == "kill" ? 5 : 200;
        var first = Unit("force_lance_target_1", "enemy", source + _direction * firstDistance,
            firstHp, "battle.unit.player.shield_warrior");
        var second = Unit("force_lance_target_2", "enemy", source + _direction * secondDistance,
            200, "battle.unit.player.warrior");
        var third = Unit("force_lance_target_3", "enemy", source + _direction * thirdDistance,
            200, "battle.unit.player.spear_warrior");
        _targets = branch is "range_end" or "ally_stop" or "barrier_stop"
            ? new[] { first }
            : new[] { first, second, third };
        if (branch == "shield")
            first.ReplaceShieldStateTyped(100, 100, 100, "force_lance_test_shield",
                first.unit_id, "test");
        if (branch == "height")
            _state.GetCell(first.GetAnchorCoord()).SetBaseHeight(5);

        var allies = new List<BattleUnitState> { _actor };
        var enemies = new List<BattleUnitState>(_targets);
        if (branch == "ally_stop")
        {
            allies.Add(Unit("force_lance_ally", "player", source + _direction * 4,
                200, "battle.unit.player.archer"));
            enemies.Add(Unit("force_lance_tail", "enemy", source + _direction * 6,
                200, "battle.unit.player.warrior"));
        }
        if (branch == "barrier_stop")
        {
            enemies.Add(Unit("force_lance_tail", "enemy", source + _direction * 6,
                200, "battle.unit.player.warrior"));
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "force_lance_barrier",
                ProfileId = "force_lance_barrier",
                DisplayName = "力场屏障",
                SourceUnitId = "other_unit",
                AnchorCoord = source + _direction * 4,
                RadiusCells = 0,
                AreaPattern = "single",
                RemainingTu = 100,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState { LayerId = "active", DisplayName = "力场屏障" },
            });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        enemies.Add(Unit("force_lance_sentinel", "enemy", Vector2I.Zero,
            200, "battle.unit.player.warrior"));

        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, allies, enemies);
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(
            Runtime.GetBattleRuntime(), new FixedHitMaxDamageResolver());
        BattleHitResolver hitResolver = branch == "miss_second"
            ? new SequenceHitResolver(new[] { true, false, true })
            : branch == "critical" ? new FixedCriticalHitResolver() : new FixedHitResolver();
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), hitResolver);
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(source);
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();
    }

    private async Task Render()
    {
        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(),
            600, "棋盘显示");
        await _wait.FramesAsync(3);
        BattleUnitState last = _targets[^1];
        BattlePresentationTestFraming.Fit(Board,
            (Token(_actor), Vector2.Zero), (Token(last), Vector2.Zero),
            (Token(_actor), new Vector2(0, 190)), (Token(last), new Vector2(0, 190)));
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
    }

    private BattleCommand Command() => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = _actor.unit_id,
        skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
        target_unit_id = _targets[0].unit_id,
        target_coord = _targets[0].GetAnchorCoord(),
    };

    private BattleSequentialLancePresentation Issue()
    {
        BattleCommand command = Command();
        BattlePreview preview = _world._runtime_proxy.PreviewBattleCommand(command);
        _test.True(preview.allowed,
            "正式预览允许力场矛：" + string.Join(" / ", preview.LogLinesTyped));
        _test.True(_world._runtime_proxy.IssueBattleCommand(command).Ok, "正式命令执行成功。");
        var facts = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleSequentialLancePresentation>();
        _test.Eq(facts.Count, 1, "整次命令发布一个冻结力场矛事实。");
        _test.True(Panel.IsPresentationPlaying, "世界地图自动进入力场矛动画。");
        return facts.Single();
    }

    private async Task CheckPlayback(string branch, BattleFacing facing)
    {
        Prepare(branch, facing);
        await Render();
        BattleSequentialLancePresentation fact = Issue();
        if (Board._controller.CurrentActionPlayer is BattleSequentialLancePresentationPlayer framingPlayer)
        {
            // Include the committed expiry point even when only one target exists.
            BattlePresentationTestFraming.Fit(Board,
                (Token(_actor), Vector2.Zero), (Token(_targets[^1]), Vector2.Zero),
                (Token(_actor), framingPlayer.EndPoint - Token(_actor).Position),
                (Token(_actor), new Vector2(0, 190)), (Token(_targets[^1]), new Vector2(0, 190)));
            await _wait.FramesAsync(2);
        }
        _test.Eq(fact.AnimationProfileId, "force_lance", "正式内容选择力场矛预设。");
        _test.False(fact.SourceBefore.Anchor == _targets[0].GetAnchorCoord(),
            "冻结事实保留独立施术者与首目标位置。");
        int expectedContacts = branch == "miss_second" ? 2
            : branch is "ally_stop" or "barrier_stop" or "range_end" ? 1 : 3;
        _test.Eq(fact.Contacts.Count, expectedContacts, "只冻结实际结算过的接触段。");
        foreach (BattleSequentialLanceContact contact in fact.Contacts.Where(contact =>
            contact.Damage > 0 || contact.ShieldAbsorbed > 0))
        {
            _test.Eq(contact.DamagePresentation.Components.Count, 1,
                "正式力场矛接触只冻结一个已结算伤害类型。");
            BattleDamageComponent damage = contact.DamagePresentation.Components.Single();
            _test.Eq(damage.Kind, DamageTagKind.Force, "正式力场矛命令冻结力场伤害类型。");
            _test.Eq(damage.HpDamage, contact.Damage, "力场分量生命伤害与接触事实一致。");
            _test.Eq(damage.ShieldAbsorbed, contact.ShieldAbsorbed,
                "力场分量护盾吸收与接触事实一致。");
        }
        if (branch == "miss_second")
        {
            _test.Eq(fact.Contacts[1].Outcome, BattleSequentialLanceOutcome.Miss,
                "第二段落空进入事实。");
            _test.Eq(fact.Stop, BattleSequentialLanceStop.Miss, "落空立即停止续行。");
            _test.False(fact.Contacts.Any(contact => contact.TargetBefore.UnitId == _targets[2].unit_id),
                "第三目标没有虚构接触。");
        }
        if (branch == "shield")
            _test.True(fact.Contacts[0].ShieldAbsorbed > 0 && fact.Contacts[0].Damage == 0,
                "真实护盾吸收进入冻结事实。");
        if (branch == "critical")
            _test.True(fact.Contacts.All(contact => contact.Critical), "每段正式暴击进入冻结事实。");
        if (branch == "kill")
            _test.True(!fact.Contacts[0].TargetAtImpact.IsAlive
                && fact.Contacts.Skip(1).All(contact => contact.Outcome == BattleSequentialLanceOutcome.Hit),
                "首目标死亡后仍沿线攻击不同后续目标。");
        if (branch == "ally_stop")
            _test.Eq(fact.Stop, BattleSequentialLanceStop.NonHostile, "友军截停冻结于正式终点。");
        if (branch == "barrier_stop")
            _test.Eq(fact.Stop, BattleSequentialLanceStop.Obstruction, "屏障截停冻结于正式边界。");
        if (branch == "range_end")
        {
            _test.Eq(fact.Stop, BattleSequentialLanceStop.RangeEnd, "续行范围终点进入事实。");
            _test.Eq(fact.TerminalCoord, (Vector2)(_targets[0].GetAnchorCoord() + _direction * 3),
                "无后续敌人时终点来自三级续行范围。");
        }
        if (branch == "height")
            _test.Eq(fact.Contacts[0].TargetBefore.Height, 5,
                "一格高差由正式目标快照进入接触路线。");
        if (branch == "near")
            _test.Eq(Math.Abs(fact.Contacts[0].TargetBefore.Anchor.X - fact.SourceBefore.Anchor.X)
                + Math.Abs(fact.Contacts[0].TargetBefore.Anchor.Y - fact.SourceBefore.Anchor.Y), 1,
                "7级正式命令允许邻接首目标。");
        if (branch == "far")
            _test.Eq(Math.Abs(fact.Contacts[0].TargetBefore.Anchor.X - fact.SourceBefore.Anchor.X)
                + Math.Abs(fact.Contacts[0].TargetBefore.Anchor.Y - fact.SourceBefore.Anchor.Y), 6,
                "7级正式命令覆盖六格最远首目标。");

        int[] finalHp = _targets.Select(unit => unit.GetCurrentHp()).ToArray();
        int mp = _actor.GetCurrentMp();
        int tu = _state.timeline.current_tu;
        _test.False(_world._runtime_proxy.Advance(10), "动画期间不推进战斗时间。");
        var stages = new HashSet<BattleActionPresentationStage>();
        var poses = new HashSet<Texture2D>();
        int previousContacts = 0;
        int recoveryFrames = 0;
        bool recordFrames = System.Environment.GetEnvironmentVariable("MAGIC_FORCE_LANCE_RECORD_FRAMES") == "1"
            && branch == "hit";
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            var player = Board._controller.CurrentActionPlayer as BattleSequentialLancePresentationPlayer;
            _test.True(player != null, "使用正式连续力场矛播放器。");
            if (player == null) break;
            _test.True(player.DurationSeconds > 0, "播放器公开有限时长供制作工具定位。");
            stages.Add(player.Stage);
            if (Token(_actor).TokenBody()?.Texture is { } texture) poses.Add(texture);
            for (int index = 0; index < fact.Contacts.Count; index++)
            {
                BattleSequentialLanceContact contact = fact.Contacts[index];
                Node2D token = Board.unit_layer.GetNodeOrNull<Node2D>(
                    contact.TargetBefore.UnitId.ToString());
                int expectedHp = index < player.AppliedContactCount
                    ? contact.TargetAtImpact.Hp : contact.TargetBefore.Hp;
                _test.Eq(token.TokenHealthText().Text,
                    $"{expectedHp}/{contact.TargetBefore.MaxHp}",
                    "每次接触时才投影对应目标生命。");
            }
            if (player.AppliedContactCount > previousContacts)
            {
                _test.Eq(player.AppliedContactCount, previousContacts + 1,
                    "固定步进下每次只推进一个接触。");
                previousContacts = player.AppliedContactCount;
                int contactIndex = previousContacts - 1;
                BattleSequentialLanceContact presentedContact = fact.Contacts[contactIndex];
                if (presentedContact.DamagePresentation.Components.Count > 0)
                {
                    var caption = Board.FindChild($"SequentialLanceResult{contactIndex}", true, false)
                        as BattleDamageCaption;
                    Label details = caption?.GetNodeOrNull<Label>("Details");
                    _test.True(caption != null, "正式力场接触创建共享伤害飘字。");
                    _test.True(details?.Text.Contains("力场") == true,
                        "正式力场接触的飘字明确显示力场类型。");
                    if (presentedContact.Damage > 0 && caption != null)
                        _test.False(caption.GetThemeColor("font_color").IsEqualApprox(
                                new Color(1, 0.99f, 0.94f)),
                            "正式力场生命伤害使用区别于中性数字的类型色。");
                }
                await Capture($"{branch}_{facing}_contact_{previousContacts}");
            }
            if (branch == "hit" && frame is 8 or 18 or 28 or 38 or 50 or 64)
                await Capture($"{facing}_{frame:D3}");
            if (player.Stage == BattleActionPresentationStage.Recovery)
            {
                if (recoveryFrames is 0 or 6)
                    await Capture($"{branch}_{facing}_terminal_{recoveryFrames:D2}");
                recoveryFrames++;
            }
            if (recordFrames) await RecordFrame(facing, frame);
            Panel._Process(1.0 / 60.0);
            await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "播放和最终投影结束。");
        _test.Eq(previousContacts, fact.Contacts.Count, "每个已结算接触恰好展示一次。");
        _test.True(stages.Contains(BattleActionPresentationStage.Anticipation)
            && stages.Contains(BattleActionPresentationStage.Strike)
            && stages.Contains(BattleActionPresentationStage.Recovery),
            "起手、飞行、收势阶段均可见。");
        _test.True(poses.Count >= 5, "正式四向施法动作帧参与播放。");
        _test.True(finalHp.SequenceEqual(_targets.Select(unit => unit.GetCurrentHp())),
            "展示不再次结算生命伤害。");
        _test.Eq(_actor.GetCurrentMp(), mp, "展示不再次扣法力。");
        _test.Eq(_state.timeline.current_tu, tu, "展示不推进TU。");
        AssertCleanup(fact);
    }

    private async Task CheckCancellation(bool afterContact)
    {
        Prepare("hit", BattleFacing.South);
        await Render();
        BattleSequentialLancePresentation fact = Issue();
        if (afterContact)
        {
            for (int frame = 0; frame < 120; frame++)
            {
                if (Board._controller.CurrentActionPlayer is BattleSequentialLancePresentationPlayer player
                    && player.AppliedContactCount > 0) break;
                Panel._Process(1.0 / 60.0);
            }
        }
        Panel.CancelPresentationPlayback();
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "取消释放动作门控。");
        AssertCleanup(fact);
    }

    private void AssertCleanup(BattleSequentialLancePresentation fact)
    {
        foreach (BattleActionUnitSnapshot unit in fact.UnitsAfter)
        {
            Node2D token = Board.unit_layer.GetNodeOrNull<Node2D>(unit.UnitId.ToString());
            if (token == null) continue;
            _test.Eq(token.TokenHealthText().Text, $"{unit.Hp}/{unit.MaxHp}",
                "结束或取消后同步正式最终生命。");
            _test.Eq(token.Modulate, Colors.White, "结束或取消后恢复单位调制色。");
        }
        _test.Eq(TemporaryLanceNodes(Board), 0, "结束或取消后释放力场矛、接触与音源节点。");
    }

    private void CheckPreviewSamples()
    {
        BattleAnimationProfiles profiles = BattleAnimationProfiles.Production;
        _test.Eq(profiles.Resolve("force_lance", BattleAnimationTemplateKind.SequentialLance).Template,
            BattleAnimationTemplateKind.SequentialLance, "力场矛预设通过严格模板解析。");
        foreach (BattleAnimationPreviewResult result in new[] { BattleAnimationPreviewResult.Damage,
            BattleAnimationPreviewResult.Shield, BattleAnimationPreviewResult.Kill,
            BattleAnimationPreviewResult.Blocked, BattleAnimationPreviewResult.Miss,
            BattleAnimationPreviewResult.Critical, BattleAnimationPreviewResult.Fizzle })
        {
            BattleAnimationPreviewSample sample = BattleAnimationPreviewSample.Create(new(
                BattleAnimationPreviewKind.ForceLance, result, "battle.unit.player.mage",
                BattleFacing.North, 6, 2, 3));
            var fact = sample.Action as BattleSequentialLancePresentation;
            _test.True(fact != null,
                "制作预览与正式播放共用连续力场矛事实和播放器。");
            _test.Eq(sample.Before.Count, 4, "预览保留施术者与三个目标的完整起始状态。");
            if (result is BattleAnimationPreviewResult.Miss or BattleAnimationPreviewResult.Blocked)
            {
                int untouchedStart = (fact?.Contacts.Count ?? 0) + 1;
                for (int index = untouchedStart; index < sample.Before.Count; index++)
                    _test.Eq(sample.After[index].Hp, sample.Before[index].Hp,
                        "Miss/Blocked 预览保留未触及目标生命。");
            }
            if (result == BattleAnimationPreviewResult.Fizzle)
            {
                _test.Eq(fact?.Contacts.Count ?? -1, 0, "中断预览没有虚构接触。");
                _test.Eq(fact?.Stop ?? BattleSequentialLanceStop.TargetLimit,
                    BattleSequentialLanceStop.Interrupted, "零接触预览使用中断事实。");
            }
            using var playback = new BattleAnimationPreviewPlayback(Board);
            playback.Load(sample, profiles, true);
            playback.Seek(playback.Duration * 0.62);
            playback.Seek(playback.Duration * 0.18);
            playback.Seek(playback.Duration);
            _test.True(playback.Finished, "预览支持定位、回拖与结束清理。");
            _test.Eq(TemporaryLanceNodes(Board), 0, "预览结束释放临时资源。");
        }
    }

    private static BattleUnitState Unit(string id, string faction, Vector2I coord,
        int hp, string sprite)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, hp);
        unit.display_name = id;
        unit.battle_sprite_asset_id = sprite;
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, hp);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        unit.SetCurrentHp(hp);
        return unit;
    }

    private static Vector2I EdgeStart(Vector2I center, Vector2I size, Vector2I direction) =>
        direction.X > 0 ? new Vector2I(0, center.Y)
        : direction.X < 0 ? new Vector2I(size.X - 1, center.Y)
        : direction.Y > 0 ? new Vector2I(center.X, 0)
        : new Vector2I(center.X, size.Y - 1);

    private static int TemporaryLanceNodes(Node node)
    {
        string name = node.Name.ToString();
        int count = name.StartsWith("SequentialForceLance", StringComparison.Ordinal)
            || name.StartsWith("SequentialLance", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryLanceNodes(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_FORCE_LANCE_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        Vector2I expected = System.Environment.GetEnvironmentVariable("MAGIC_FORCE_LANCE_4K") == "1"
            ? new(3840, 2160) : new(1280, 720);
        _test.Eq(image.GetSize(), expected, "原生捕获分辨率符合配置。");
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")),
            Error.Ok, "保存原生力场矛阶段画面。");
    }

    // 60 fps fixed-step source frames for an external encoder.
    private async Task RecordFrame(BattleFacing facing, int frame)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_FORCE_LANCE_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string facingDirectory = System.IO.Path.Combine(directory, facing.ToString());
        System.IO.Directory.CreateDirectory(facingDirectory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(facingDirectory,
            $"frame_{frame:D4}.png")), Error.Ok, "保存60fps正式渲染连续帧。");
    }

    private sealed class SequenceHitResolver : FixedHitResolver
    {
        private readonly IReadOnlyList<bool> _outcomes;
        private int _index;

        internal SequenceHitResolver(IReadOnlyList<bool> outcomes) =>
            _outcomes = outcomes ?? Array.Empty<bool>();

        public override AttackResolutionMetadata ResolveAttackMetadata(
            BattleUnitState sourceUnit, BattleUnitState targetUnit,
            AttackCheckInput attackCheck, AttackContext attackContext)
        {
            bool success = _index < _outcomes.Count && _outcomes[_index++];
            return BuildFixedAttackMetadata(attackCheck, attackContext,
                success ? AttackResolutionHit : new StringName("miss"),
                success, false, !success);
        }
    }
}
